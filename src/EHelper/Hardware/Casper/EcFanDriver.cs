using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using EHelper.Services;

namespace EHelper.Hardware.Casper
{
    /// <summary>
    /// Casper Excalibur'un gömülü denetleyicisine (EC) PawnIO sürücüsü üzerinden erişir.
    /// Fan hedeflerini yalnızca iki register'a yazar: CPU fanı 0x2C, GPU fanı 0x2D (yüzde 0–100, 0xFF = EC otomatik).
    /// Gereksinim: PawnIO kurulu olmalı (C:\Program Files\PawnIO\PawnIOLib.dll); LpcACPIEC modülü exe'nin içindedir.
    /// PawnIO yoksa <see cref="TryOpen"/> null döner ve fanlara hiç dokunulmaz.
    /// Yaklaşım, ExcaliburReimagined'ın (MIT) doğrudan EC yolunu izler; yalnızca fan katmanı alınmıştır.
    /// </summary>
    public sealed class EcFanDriver : IDisposable
    {
        private const string PawnIoLibPath = @"C:\Program Files\PawnIO\PawnIOLib.dll";
        private const string ModuleResource = "LpcACPIEC.bin";

        // ACPI EC standart portları ve komutları
        private const ushort DataPort = 0x62;
        private const ushort CommandPort = 0x66;
        private const byte StatusObf = 0x01; // çıkış tamponu dolu (okunacak veri var)
        private const byte StatusIbf = 0x02; // giriş tamponu dolu (EC hâlâ meşgul)
        private const byte CmdRead = 0x80;
        private const byte CmdWrite = 0x81;

        public const byte CpuFanTarget = 0x2C;
        public const byte GpuFanTarget = 0x2D;
        public const byte CpuFanApplied = 0x2E;
        public const byte GpuFanApplied = 0x2F;
        public const byte EcVersionStart = 0xFA;
        public const int EcVersionLength = 6;
        public const byte AutoValue = 0xFF;

        private static readonly TimeSpan StatusTimeout = TimeSpan.FromMilliseconds(100);
        private static readonly TimeSpan MutexWait = TimeSpan.FromSeconds(2);
        // İşleme başlamadan önce EC bu kadar süre kesintisiz boş görünmeli (Windows'un işleminin ortasına girmemek için).
        private static readonly TimeSpan IdleQuiet = TimeSpan.FromMilliseconds(3);
        // EC bu sürede boşalmazsa işlem yapılmaz. Bu sürenin tamamında okunmayan bir bayt sahipsiz sayılır.
        private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(1);

        // PawnIOLib.dll dışa aktarımları
        [DllImport(PawnIoLibPath)] private static extern int pawnio_open(out IntPtr handle);
        [DllImport(PawnIoLibPath)] private static extern int pawnio_load(IntPtr handle, byte[] blob, nuint size);
        [DllImport(PawnIoLibPath)] private static extern int pawnio_execute(
            IntPtr handle, [MarshalAs(UnmanagedType.LPStr)] string name,
            ulong[] input, nuint inSize, ulong[] output, nuint outSize, out nuint returnSize);
        [DllImport(PawnIoLibPath)] private static extern int pawnio_close(IntPtr handle);

        private IntPtr _handle;
        private readonly object _gate = new();

        private EcFanDriver(IntPtr handle) => _handle = handle;

        /// <summary>Sürücüyü açar. Hazır değilse (kurulum eksik, yetki yok) null döner ve nedeni <paramref name="reason"/> içine yazar.</summary>
        public static EcFanDriver? TryOpen(out string reason)
        {
            reason = "";
            try
            {
                if (!File.Exists(PawnIoLibPath))
                {
                    reason = "PawnIO kurulu değil.";
                    return null;
                }

                if (pawnio_open(out var handle) < 0)
                {
                    reason = "PawnIO açılamadı (yönetici olarak çalıştırın).";
                    return null;
                }

                byte[] blob = ReadModule();
                if (pawnio_load(handle, blob, (nuint)blob.Length) < 0)
                {
                    pawnio_close(handle);
                    reason = "LpcACPIEC modülü yüklenemedi.";
                    return null;
                }

                return new EcFanDriver(handle);
            }
            catch (DllNotFoundException)
            {
                reason = "PawnIOLib.dll yüklenemedi.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EntryPointNotFoundException or BadImageFormatException)
            {
                reason = ex.Message;
            }
            return null;
        }

        private static byte[] ReadModule()
        {
            using var stream = typeof(EcFanDriver).Assembly.GetManifestResourceStream(ModuleResource)
                ?? throw new IOException("LpcACPIEC modülü uygulamanın içinde bulunamadı.");
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }

        /// <summary>Bir EC register'ını okur (yalnızca okuma).</summary>
        public byte ReadRegister(byte address)
        {
            lock (_gate)
            {
                using var ecLock = AcquireEcMutex();
                WaitForEcIdle();
                WritePort(CommandPort, CmdRead);
                WaitStatus(StatusIbf, expectSet: false);
                WritePort(DataPort, address);
                try
                {
                    WaitStatus(StatusObf, expectSet: true);
                }
                catch (TimeoutException)
                {
                    DiscardLateReply();
                    throw;
                }
                return ReadPort(DataPort);
            }
        }

        /// <summary>
        /// Fan hedefini yazar. Yalnızca 0x2C/0x2D ve 0–100 ya da 0xFF kabul edilir; başka her şey reddedilir.
        /// </summary>
        public void WriteFanTarget(byte register, byte value)
        {
            if (register is not (CpuFanTarget or GpuFanTarget))
                throw new ArgumentOutOfRangeException(nameof(register), $"0x{register:X2} bir fan hedefi değil.");
            if (value > 100 && value != AutoValue)
                throw new ArgumentOutOfRangeException(nameof(value), $"Fan hedefi 0–100 ya da 0xFF olmalı, gelen {value}.");

            lock (_gate)
            {
                using var ecLock = AcquireEcMutex();
                WaitForEcIdle();
                WritePort(CommandPort, CmdWrite);
                WaitStatus(StatusIbf, expectSet: false);
                WritePort(DataPort, register);
                WaitStatus(StatusIbf, expectSet: false);
                WritePort(DataPort, value);
                WaitStatus(StatusIbf, expectSet: false);
            }
        }

        /// <summary>EC sürüm metnini (örn. "P003K0") okur; okunamazsa null.</summary>
        public string? ReadEcVersion()
        {
            var sb = new StringBuilder();
            try
            {
                for (int i = 0; i < EcVersionLength; i++)
                    sb.Append((char)ReadRegister((byte)(EcVersionStart + i)));
            }
            catch (TimeoutException) { return null; }

            string v = sb.ToString();
            foreach (char c in v)
                if (!(c is >= '0' and <= '9' or >= 'A' and <= 'Z')) return null;
            return v;
        }

        private static IDisposable AcquireEcMutex()
        {
            // Diğer EC araçlarıyla ortak "Access_EC" mutex'i; Windows'un kendi EC sürücüsü bunu almaz.
            var mutex = new Mutex(false, "Access_EC");
            try
            {
                if (!mutex.WaitOne(MutexWait))
                {
                    mutex.Dispose();
                    throw new TimeoutException("EC mutex 2 sn içinde alınamadı.");
                }
                return new MutexHold(mutex);
            }
            catch (AbandonedMutexException)
            {
                return new MutexHold(mutex);
            }
        }

        private sealed class MutexHold(Mutex mutex) : IDisposable
        {
            public void Dispose()
            {
                try { mutex.ReleaseMutex(); }
                catch (ApplicationException) { }
                mutex.Dispose();
            }
        }

        /// <summary>
        /// EC boşalana kadar bekler. Çıkış tamponundaki bayt büyük olasılıkla Windows'un beklediği bir cevaptır
        /// (Windows'un EC sürücüsü "Access_EC" mutex'ini almaz), bu yüzden okunmaz; sahibinin alması beklenir.
        /// Yalnızca süre boyunca hiç kimse almadıysa sahipsiz sayılıp atılır ve bu deneme yine iptal edilir.
        /// </summary>
        private void WaitForEcIdle()
        {
            var clock = Stopwatch.StartNew();
            TimeSpan? idleSince = null;
            bool outputFullThroughout = true;
            while (true)
            {
                TimeSpan now = clock.Elapsed;
                byte status = ReadPort(CommandPort);
                if ((status & StatusObf) == 0) outputFullThroughout = false;

                if ((status & (StatusObf | StatusIbf)) == 0)
                {
                    idleSince ??= now;
                    if (now - idleSince.Value >= IdleQuiet) return;
                }
                else
                {
                    idleSince = null;
                    if (now >= IdleTimeout)
                    {
                        if (outputFullThroughout) ReadPort(DataPort);
                        throw new TimeoutException($"EC meşgul (durum 0x{status:X2}), işlem atlandı.");
                    }
                }

                if (now >= IdleTimeout + StatusTimeout)
                    throw new TimeoutException("EC yeterince uzun süre boş kalmadı, işlem atlandı.");
                Thread.SpinWait(200);
            }
        }

        /// <summary>Kendi okuma isteğimizin cevabı geç gelirse alır; yoksa bayt tamponda kalıp sonraki işlemleri bekletir.</summary>
        private void DiscardLateReply()
        {
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed < IdleTimeout)
            {
                if ((ReadPort(CommandPort) & StatusObf) != 0)
                {
                    ReadPort(DataPort);
                    return;
                }
                Thread.Sleep(1);
            }
        }

        private void WaitStatus(byte flag, bool expectSet)
        {
            var deadline = DateTime.UtcNow + StatusTimeout;
            while (DateTime.UtcNow < deadline)
            {
                bool isSet = (ReadPort(CommandPort) & flag) != 0;
                if (isSet == expectSet) return;
                Thread.SpinWait(200);
            }
            throw new TimeoutException($"EC durum biti 0x{flag:X2} zaman aşımına uğradı.");
        }

        private byte ReadPort(ushort port)
        {
            var output = Execute("ioctl_pio_read", new ulong[] { port }, 1);
            return (byte)output[0];
        }

        private void WritePort(ushort port, byte value)
            => Execute("ioctl_pio_write", new ulong[] { port, value }, 0);

        private ulong[] Execute(string function, ulong[] input, int outputCount)
        {
            var output = new ulong[Math.Max(outputCount, 1)];
            int hr = pawnio_execute(_handle, function, input, (nuint)input.Length, output, (nuint)outputCount, out var written);
            if (hr < 0)
                throw new InvalidOperationException($"PawnIO '{function}' başarısız (0x{hr:X8}).");
            return output[..(int)written];
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_handle != IntPtr.Zero)
                {
                    pawnio_close(_handle);
                    _handle = IntPtr.Zero;
                }
            }
        }
    }
}
