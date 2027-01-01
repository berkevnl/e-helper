using System;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using EHelper.Core;
using EHelper.Hardware.Common;
using EHelper.Services;

namespace EHelper.Hardware.Casper
{
    public class ExcaliburBridge : IHardwareProvider
    {
        private const string WmiNamespace = @"root\wmi";
        private const string WmiClassName = "RW_GMWMI";
        
        private readonly object _syncLock = new();
        private ManagementObject? _wmiInstance;
        private bool _isDisposed;
        private LedMode _activeMode = LedMode.Off;

        public string VendorName => "Casper";
        public string DeviceModel { get; private set; }
        public bool IsHardwareConnected { get; private set; }

        public HardwareCapabilities Capabilities { get; } = new(
            HasRgbKeyboard: true,
            HasBrightnessControl: true,
            MaxBrightnessLevel: 2,
            HasManualFanControl: true,
            FanCount: 2
        );

        private EcFanDriver? _ecFan;
        private string _ecFanReason = "";
        private readonly CasperGpuSwitcher _gpuSwitcher;

        public ExcaliburBridge(string detectedModel)
        {
            DeviceModel = detectedModel;
            _gpuSwitcher = new CasperGpuSwitcher(GetGpuMode, mode => WriteSmi(ExcaliburSmiHelper.SUB_GPU_MODE, (uint)mode));
            InitializeWmi();
            OpenEcFan();
        }

        /// <summary>
        /// PawnIO ile EC fan sürücüsünü açar. Açılırsa fanları otomatiğe alır: önceki bir oturumun bıraktığı
        /// hedef değer (crash vb.) fanı sabit tutmasın diye.
        /// </summary>
        private void OpenEcFan()
        {
            _ecFan = EcFanDriver.TryOpen(out _ecFanReason);
            Diagnostics.Mark("ec_fan_driver", _ecFan is not null, _ecFanReason);
            if (_ecFan is null)
            {
                FanLog.Write($"EC fan driver unavailable: {_ecFanReason}");
                return;
            }
            FanLog.Write($"EC fan driver open (EC {_ecFan.ReadEcVersion() ?? "?"})");
            ResetFansToAuto();
        }

        private void InitializeWmi()
        {
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    var scope = new ManagementScope(WmiNamespace);
                    scope.Connect();

                    using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery($"SELECT * FROM {WmiClassName}"));
                    foreach (ManagementObject inst in searcher.Get())
                    {
                        _wmiInstance = inst;
                        break;
                    }

                    IsHardwareConnected = (_wmiInstance != null);
                    if (IsHardwareConnected)
                    {
                        Debug.WriteLine($"[ExcaliburBridge] WMI connection established on attempt {attempt}");
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ExcaliburBridge] WMI attempt {attempt} failed: {ex.Message}");
                    IsHardwareConnected = false;
                }

                if (attempt < 3)
                {
                    System.Threading.Thread.Sleep(200);
                }
            }
        }

        private bool PerformSmi(ref SMI_STRUCT_S smi)
        {
            if (_wmiInstance == null)
            {
                InitializeWmi();
                if (_wmiInstance == null)
                {
                    return false;
                }
            }

            lock (_syncLock)
            {
                int size = Marshal.SizeOf<SMI_STRUCT_S>();
                byte[] inBuffer = new byte[size];
                IntPtr ptr = Marshal.AllocHGlobal(size);

                try
                {
                    Marshal.StructureToPtr(smi, ptr, false);
                    Marshal.Copy(ptr, inBuffer, 0, size);

                    // 1. Write inBuffer to WMI ACPI SMI
                    _wmiInstance["BufferBytes"] = inBuffer;
                    _wmiInstance.Put(); // Executes SMI interrupt on Quanta EC

                    // If this was a write command (LED, Fan, Power), the EC has already taken the command via SMI Put()
                    if (smi.a0 == ExcaliburSmiHelper.CMD_WRITE)
                    {
                        return true;
                    }

                    // 2. Fetch fresh output buffer from ACPI WMI for read commands (Telemetry)
                    byte[]? outBuffer = null;

                    try
                    {
                        var opts = new EnumerationOptions { ReturnImmediately = true, Timeout = TimeSpan.FromMilliseconds(500) };
                        using var searcher = new ManagementObjectSearcher(WmiNamespace, $"SELECT BufferBytes FROM {WmiClassName}", opts);
                        foreach (ManagementObject obj in searcher.Get())
                        {
                            if (obj["BufferBytes"] is byte[] fresh && fresh.Length >= size)
                            {
                                outBuffer = fresh;
                                break;
                            }
                        }
                    }
                    catch { }

                    if (outBuffer == null || outBuffer.Length < size)
                    {
                        try
                        {
                            _wmiInstance.Get();
                            outBuffer = _wmiInstance["BufferBytes"] as byte[];
                        }
                        catch { }
                    }

                    if (outBuffer != null && outBuffer.Length >= size)
                    {
                        Marshal.Copy(outBuffer, 0, ptr, size);
                        smi = Marshal.PtrToStructure<SMI_STRUCT_S>(ptr);
                        return true;
                    }

                    return false;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ExcaliburBridge] SMI Execution error: {ex.Message}");
                    return false;
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
        }

        /// <summary>Sends a write command (LED / fan / power) to the EC.</summary>
        private bool WriteSmi(ushort subFunction, uint a2 = 0, uint a3 = 0, uint a4 = 0)
        {
            var smi = new SMI_STRUCT_S
            {
                a0 = ExcaliburSmiHelper.CMD_WRITE,
                a1 = subFunction,
                a2 = a2,
                a3 = a3,
                a4 = a4
            };
            return PerformSmi(ref smi);
        }

        public HardwareTelemetry GetTelemetry()
        {
            var smi = new SMI_STRUCT_S
            {
                a0 = ExcaliburSmiHelper.CMD_READ,
                a1 = ExcaliburSmiHelper.SUB_CPU_GPU_TELEMETRY
            };

            bool smiSuccess = PerformSmi(ref smi);

            byte cpuTemp = 0;
            byte gpuTemp = 0;
            ushort cpuRpm = 0;
            ushort gpuRpm = 0;

            if (smiSuccess)
            {
                cpuTemp = (byte)(smi.a2 & 0xFF);
                gpuTemp = (byte)(smi.a3 & 0xFF);
                cpuRpm = (ushort)(smi.a4 & 0xFFFF);
                gpuRpm = (ushort)(smi.a5 & 0xFFFF);
            }

            // Fallback for CPU temperature if 0 or outside realistic thermal range
            if (cpuTemp is < 15 or > 115)
            {
                byte fallbackCpu = GetThermalZoneTemperature();
                if (fallbackCpu > 0) cpuTemp = fallbackCpu;
            }

            // GPU Temperature & Fan Metrics:
            // Dedicated NVIDIA GPUs report authoritative, real-time die temperatures via NVML.
            // On Casper Excalibur hardware, the EC register (smi.a3) is typically uncalibrated or
            // hardcoded to a static 30°C (0x1E) dummy value because the GPU die is not wired to the EC ADC.
            var nvGpu = NvmlHelper.GetGpuMetrics();
            if (nvGpu.Temp > 0)
            {
                gpuTemp = (byte)nvGpu.Temp;
            }
            else if (NvmlHelper.IsGpuSleeping || gpuTemp == 30)
            {
                // Clear the EC value only when the GPU is verified asleep in D3 (or disabled) or the EC returned the
                // known 30°C dummy, so the UI displays "--°C" instead of a false static reading. In every other
                // case (NVML unavailable, init failed, idle in D0) a real EC temperature is kept.
                gpuTemp = 0;
            }

            // GPU fan RPM yalnızca EC'den okunur. NVML'in fan yüzdesi RPM değildir; yüzdeyi 45 ile çarpmak
            // gerçek olmayan (CPU fanından sapan) değerler üretiyordu. EC 0 dönerse arayüz "--" gösterir.

            bool isAvailable = smiSuccess || cpuTemp > 0 || gpuTemp > 0 || cpuRpm > 0 || gpuRpm > 0;
            return isAvailable
                ? new HardwareTelemetry(cpuTemp, gpuTemp, cpuRpm, gpuRpm)
                : new HardwareTelemetry(0, 0, 0, 0, IsAvailable: false);
        }

        private static byte GetThermalZoneTemperature()
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(WmiNamespace, "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
                foreach (ManagementObject obj in searcher.Get())
                {
                    if (obj["CurrentTemperature"] is uint k && k > 2732)
                    {
                        int c = (int)((k - 2732) / 10);
                        if (c is > 10 and < 115) return (byte)c;
                    }
                }
            }
            catch { }
            return 0;
        }

        public bool SetPowerMode(PowerMode mode) => WriteSmi(ExcaliburSmiHelper.SUB_POWER_MODE, (uint)mode);

        /// <summary>
        /// Fan kontrolü EC üzerinden yapılır (PawnIO). Sürücü açık değilse false döner ve fanlara dokunulmaz.
        /// BIOS'un 0x0206 fan geçersiz kılma komutu artık yazılmaz: G770'te etkisi gözlenmedi.
        /// </summary>
        public bool SetManualFanControl(bool enabled)
        {
            if (!enabled)
            {
                ResetFansToAuto();
                return true;
            }
            return _ecFan is not null;
        }

        /// <summary>Yüzde değerlerini EC'nin CPU ve GPU fan hedeflerine (0x2C / 0x2D) yazar. Sys fanı yok sayılır.</summary>
        public bool SetFanSpeed(byte cpuPercent, byte gpuPercent, byte sysPercent = 255)
        {
            if (_ecFan is null || cpuPercent > 100 || gpuPercent > 100) return false;
            try
            {
                _ecFan.WriteFanTarget(EcFanDriver.CpuFanTarget, cpuPercent);
                _ecFan.WriteFanTarget(EcFanDriver.GpuFanTarget, gpuPercent);
                return true;
            }
            catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or ArgumentOutOfRangeException)
            {
                FanLog.Write($"EC fan write failed: {ex.Message}");
                return false;
            }
        }

        /// <summary>Her iki fanı EC otomatik moduna (0xFF) döndürür. Hata olsa da sessizce devam eder.</summary>
        public void ResetFansToAuto()
        {
            if (_ecFan is null) return;
            ResetFanToAuto(_ecFan, EcFanDriver.CpuFanTarget);
            ResetFanToAuto(_ecFan, EcFanDriver.GpuFanTarget);
        }

        // EC meşgulken yazma atlanabilir; bu yazma kaçarsa fan son manuel değerde kalır, o yüzden tekrar denenir.
        private static void ResetFanToAuto(EcFanDriver ec, byte register)
        {
            const int Attempts = 3;
            for (int attempt = 1; attempt <= Attempts; attempt++)
            {
                try
                {
                    ec.WriteFanTarget(register, EcFanDriver.AutoValue);
                    return;
                }
                catch (Exception ex) when (ex is InvalidOperationException or TimeoutException)
                {
                    FanLog.Write($"EC fan reset 0x{register:X2} failed (attempt {attempt}/{Attempts}): {ex.Message}");
                    System.Threading.Thread.Sleep(100);
                }
            }
        }

        /// <summary>Tanılama: EC fan register'larını (salt okuma) döndürür.</summary>
        public string ReadFanRegisters()
        {
            if (_ecFan is null) return $"EC sürücüsü yok: {_ecFanReason}";
            try
            {
                return $"EC {_ecFan.ReadEcVersion() ?? "?"}: hedef CPU={_ecFan.ReadRegister(EcFanDriver.CpuFanTarget)} " +
                       $"GPU={_ecFan.ReadRegister(EcFanDriver.GpuFanTarget)} uygulanan CPU={_ecFan.ReadRegister(EcFanDriver.CpuFanApplied)} " +
                       $"GPU={_ecFan.ReadRegister(EcFanDriver.GpuFanApplied)}";
            }
            catch (Exception ex) when (ex is InvalidOperationException or TimeoutException)
            {
                return $"EC okuma hatası: {ex.Message}";
            }
        }

        public bool SetLed(LedZone zone, LedMode mode, byte brightness, byte r, byte g, byte b)
            => WriteSmi(ExcaliburSmiHelper.SUB_LED, (uint)zone, ExcaliburSmiHelper.PackLedData(mode, brightness, r, g, b));

        /// <summary>
        /// Writes the same setting to Zone 0 (Master), Zone 6 (ALLKBLED) and individual zones (3, 4, 5)
        /// so the EC reliably wakes up. Result reflects the master / keyboard / first zone writes.
        /// </summary>
        private bool SetAllKeyboardZones(LedMode mode, byte brightness, byte r, byte g, byte b)
        {
            bool ok = SetLed(LedZone.All, mode, brightness, r, g, b);
            ok |= SetLed(LedZone.AllKeyboard, mode, brightness, r, g, b);
            ok |= SetLed(LedZone.KeyboardLeft, mode, brightness, r, g, b);
            SetLed(LedZone.KeyboardCenter, mode, brightness, r, g, b);
            SetLed(LedZone.KeyboardRight, mode, brightness, r, g, b);
            return ok;
        }

        public bool SetAllKeyboardLed(LedMode mode, byte brightness, byte r, byte g, byte b)
        {
            if (mode == LedMode.Off || brightness == 0)
            {
                _activeMode = LedMode.Off;
                return TurnOffAllLights();
            }

            // Only prime the EC PWM when first transitioning into Cycle, Dynamic or Rainbow, NEVER for Breathing or when already in the mode
            if (_activeMode != mode && mode is LedMode.Cycle or LedMode.ColorfulCycle or LedMode.Rainbow)
            {
                SetLed(LedZone.All, LedMode.Static, brightness, r, g, b);
                SetLed(LedZone.AllKeyboard, LedMode.Static, brightness, r, g, b);
            }
            _activeMode = mode;

            return SetAllKeyboardZones(mode, brightness, r, g, b);
        }

        public bool SetKeyboardTripleZone(byte brightness, (byte r, byte g, byte b) left, (byte r, byte g, byte b) center, (byte r, byte g, byte b) right)
        {
            if (brightness == 0)
            {
                return TurnOffAllLights();
            }

            // Hardware mapping on Casper Excalibur laptops:
            // EC SMI Zone 5 (LedZone.KeyboardRight) physically controls the left zone (WASD area).
            // EC SMI Zone 4 (LedZone.KeyboardCenter) physically controls the center zone.
            // EC SMI Zone 3 (LedZone.KeyboardLeft) physically controls the right zone (Numpad area).
            bool resL = SetLed(LedZone.KeyboardRight, LedMode.Static, brightness, left.r, left.g, left.b);
            bool resC = SetLed(LedZone.KeyboardCenter, LedMode.Static, brightness, center.r, center.g, center.b);
            bool resR = SetLed(LedZone.KeyboardLeft, LedMode.Static, brightness, right.r, right.g, right.b);

            return resL || resC || resR;
        }

        public bool TurnOffAllLights() => SetAllKeyboardZones(LedMode.Off, 0, 0, 0, 0);

        public GpuModeReading? GetGpuMode()
        {
            var smi = new SMI_STRUCT_S { a0 = ExcaliburSmiHelper.CMD_READ, a1 = ExcaliburSmiHelper.SUB_GPU_MODE };
            // Desteklemeyen BIOS isteği aynen döndürür (a2 = 0).
            if (!PerformSmi(ref smi) || smi.a1 != ExcaliburSmiHelper.SUB_GPU_MODE || smi.a2 is < 1 or > 3) return null;
            return new GpuModeReading((GpuMode)smi.a2, smi.a3 == 1);
        }

        public GpuSwitchResult SetGpuMode(GpuMode mode) => _gpuSwitcher.Switch(mode);

        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;

            try
            {
                ResetFansToAuto();
                _ecFan?.Dispose();
                _wmiInstance?.Dispose();
            }
            catch
            {
                // Suppress disposal errors
            }
        }
    }
}
