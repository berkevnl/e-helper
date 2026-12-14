using System;
using System.Diagnostics;
using System.Threading;
using EHelper.Core;

namespace EHelper.Services
{
    /// <summary>
    /// Tanılama: manuel fan kontrolü kapalıyken güç modlarını (EC 0x0300) sırayla uygular.
    /// Test boyunca tüm çekirdeklerde sabit ve hafif bir yük üretilir; her saniye RPM, sıcaklık,
    /// gerçek CPU frekansı, performans yüzdesi ve yük %LOCALAPPDATA%\E-Helper\fan.log dosyasına yazılır.
    /// "--mode-test" argümanıyla çalıştırılır. Bitince kayıtlı güç modu geri yüklenir.
    /// </summary>
    public static class ModeTest
    {
        private const int SecondsPerMode = 60;

        // Sabit yük: her çekirdekte ~%73 duty cycle (8 ms meşgul, 3 ms uyku)
        private const int BusyMs = 8;
        private const int IdleMs = 3;

        private static readonly PowerMode[] Sequence =
        {
            PowerMode.Silent,
            PowerMode.Balanced,
            PowerMode.Turbo,
            PowerMode.Silent,
        };

        public static void Run(IHardwareProvider hardware, PowerMode restoreMode)
        {
            FanLog.Write($"=== MODE TEST START (pid {Environment.ProcessId}) ===");
            FanLog.Write($"Provider={hardware.GetType().Name} connected={hardware.IsHardwareConnected} model={hardware.DeviceModel}");
            FanLog.Write($"Fixed load: {Environment.ProcessorCount} threads, ~73% duty cycle, {SecondsPerMode}s per mode");

            using var counters = new CpuCounters();
            using var stop = new CancellationTokenSource();
            var workers = StartLoad(stop.Token);

            try
            {
                // Manuel fan kontrolünü kapat: sadece EC'nin güç moduna verdiği tepki ölçülür
                hardware.ResetFansToAuto();
                FanLog.Write("ResetFansToAuto (manual fan control off)");

                foreach (var mode in Sequence)
                {
                    bool ok = hardware.SetPowerMode(mode);
                    FanLog.Write($"MODE set {mode} -> {(ok ? "ok" : "FAILED")}");

                    for (int second = 1; second <= SecondsPerMode; second++)
                    {
                        Thread.Sleep(1000);
                        var t = hardware.GetTelemetry();
                        var c = counters.Read();
                        FanLog.Write($"  +{second}s cpuRpm={t.CpuFanRpm} gpuRpm={t.GpuFanRpm} cpuTemp={t.CpuTemperature}C gpuTemp={t.GpuTemperature}C cpuMHz={c.Mhz} cpuPerf={c.Perf}% cpuUtil={c.Util}%");
                    }
                }
            }
            catch (Exception ex)
            {
                FanLog.Write($"EXCEPTION: {ex}");
            }
            finally
            {
                stop.Cancel();
                foreach (var w in workers)
                {
                    w.Join(1000);
                }

                hardware.SetPowerMode(restoreMode);
                FanLog.Write($"MODE restored to {restoreMode}");
                FanLog.Write("=== MODE TEST END ===");
            }
        }

        private static Thread[] StartLoad(CancellationToken token)
        {
            var threads = new Thread[Environment.ProcessorCount];
            for (int i = 0; i < threads.Length; i++)
            {
                threads[i] = new Thread(() =>
                {
                    var sw = new Stopwatch();
                    while (!token.IsCancellationRequested)
                    {
                        sw.Restart();
                        while (sw.ElapsedMilliseconds < BusyMs)
                        {
                            // meşgul bekleme
                        }
                        Thread.Sleep(IdleMs);
                    }
                })
                {
                    IsBackground = true,
                    Name = "ModeTestLoad",
                };
                threads[i].Start();
            }
            return threads;
        }

        /// <summary>
        /// Windows performans sayaçlarından gerçek frekans, performans yüzdesi (turbo dahil) ve yük okur.
        /// Bir sayaç açılamazsa o değer -1 döner.
        /// </summary>
        private sealed class CpuCounters : IDisposable
        {
            private readonly PerformanceCounter? _freq;
            private readonly PerformanceCounter? _perf;
            private readonly PerformanceCounter? _util;

            public CpuCounters()
            {
                _freq = Open("Processor Information", "Processor Frequency");
                _perf = Open("Processor Information", "% Processor Performance");
                _util = Open("Processor", "% Processor Time");

                // İlk örnek 0 döner; sayaçları ısıt
                Next(_freq);
                Next(_perf);
                Next(_util);
            }

            public (int Mhz, int Perf, int Util) Read() => (Next(_freq), Next(_perf), Next(_util));

            private static PerformanceCounter? Open(string category, string counter)
            {
                try
                {
                    return new PerformanceCounter(category, counter, "_Total", true);
                }
                catch
                {
                    return null;
                }
            }

            private static int Next(PerformanceCounter? counter)
            {
                if (counter == null) return -1;
                try
                {
                    return (int)Math.Round(counter.NextValue());
                }
                catch
                {
                    return -1;
                }
            }

            public void Dispose()
            {
                _freq?.Dispose();
                _perf?.Dispose();
                _util?.Dispose();
            }
        }
    }
}
