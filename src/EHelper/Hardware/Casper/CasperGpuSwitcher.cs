using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Threading;
using EHelper.Core;
using EHelper.Hardware.Common;
using EHelper.Services;

namespace EHelper.Hardware.Casper
{
    /// <summary>
    /// Ekran kartı modu değiştirme. BIOS modu SMI 0x0203 ile okunur/yazılır (1 Hibrit, 2 Harici, 3 Dahili).
    /// Dahili modda ayrıca NVIDIA aygıtı Windows'ta devre dışı bırakılır. Modu bildirmeyen BIOS'larda
    /// (yanıt isteğin aynısı, a2 = 0) hiçbir şey yazılmaz. 0x0202 kullanılmaz.
    /// </summary>
    internal sealed class CasperGpuSwitcher
    {
        private const int CmProblemDisabled = 22;
        private static readonly TimeSpan PnputilTimeout = TimeSpan.FromSeconds(60);

        private readonly Func<GpuModeReading?> _read;
        private readonly Func<GpuMode, bool> _write;
        private readonly object _gate = new();
        private GpuMode? _pending; // BIOS'a söylendi, sonraki açılışta geçerli

        public CasperGpuSwitcher(Func<GpuModeReading?> read, Func<GpuMode, bool> write)
        {
            _read = read;
            _write = write;
        }

        /// <summary>Modu değiştirir. Birkaç saniye sürebilir; arayüz iş parçacığında çağrılmamalı.</summary>
        public GpuSwitchResult Switch(GpuMode target)
        {
            lock (_gate)
            {
                var now = _read();
                if (now is null) return GpuSwitchResult.Unsupported;

                return target switch
                {
                    GpuMode.Integrated => ToIntegrated(now),
                    GpuMode.Discrete => ToDiscrete(now),
                    _ => ToHybrid(now)
                };
            }
        }

        private GpuSwitchResult ToIntegrated(GpuModeReading now)
        {
            if (_pending is not null) return GpuSwitchResult.RestartPending;
            if (now.Mode == GpuMode.Integrated) return GpuSwitchResult.Done;
            if (now.Mode == GpuMode.Discrete) return GpuSwitchResult.LeaveDiscreteFirst;
            if (now.HdmiConnected) return GpuSwitchResult.HdmiConnected;

            // Açık kalan NVML tutamacı aygıtın kapatılmasını engelleyebilir.
            NvmlHelper.Suspend();
            if (!SetNvidiaDevices(enable: false))
            {
                RestoreNvidia();
                return GpuSwitchResult.DeviceFailed;
            }

            if (_write(GpuMode.Integrated) && _read()?.Mode == GpuMode.Integrated) return GpuSwitchResult.Done;

            RestoreNvidia();
            _write(GpuMode.Hybrid);
            return GpuSwitchResult.NotAccepted;
        }

        private GpuSwitchResult ToHybrid(GpuModeReading now)
        {
            if (_pending == GpuMode.Discrete)
            {
                // Henüz yeniden başlatılmadı: açılış modu hâlâ Hibrit, BIOS'un Harici'yi unutması yeterli.
                if (!_write(GpuMode.Hybrid)) return GpuSwitchResult.NotAccepted;
                _pending = null;
                return GpuSwitchResult.Done;
            }

            if (now.Mode == GpuMode.Discrete)
            {
                if (_pending == GpuMode.Hybrid) return GpuSwitchResult.RestartRequired;
                if (BitLockerOn()) return GpuSwitchResult.BitLockerOn;
                if (!_write(GpuMode.Hybrid)) return GpuSwitchResult.NotAccepted;
                _pending = GpuMode.Hybrid;
                return GpuSwitchResult.RestartRequired;
            }

            // Kart kapalı kalmışsa (yarım kalan geçiş) Hibrit seçili görünse de açılır.
            if (!SetNvidiaDevices(enable: true)) return GpuSwitchResult.DeviceFailed;
            NvmlHelper.Resume();

            // Hibrit görünse de yazılır: uygulama kapanıp açıldıysa bekleyen bir Harici seçimi bilinmiyor olabilir.
            return _write(GpuMode.Hybrid) && _read()?.Mode == GpuMode.Hybrid
                ? (now.Mode == GpuMode.Integrated ? GpuSwitchResult.DoneRestartAdvised : GpuSwitchResult.Done)
                : GpuSwitchResult.NotAccepted;
        }

        private GpuSwitchResult ToDiscrete(GpuModeReading now)
        {
            if (now.Mode == GpuMode.Discrete)
            {
                // Harici ile açıldı; bekleyen Hibrit seçimi geri alınır.
                if (_pending == GpuMode.Hybrid)
                {
                    if (!_write(GpuMode.Discrete)) return GpuSwitchResult.NotAccepted;
                    _pending = null;
                }
                return GpuSwitchResult.Done;
            }

            if (_pending == GpuMode.Discrete) return GpuSwitchResult.RestartRequired;
            if (BitLockerOn()) return GpuSwitchResult.BitLockerOn;

            if (now.Mode == GpuMode.Integrated)
            {
                if (!SetNvidiaDevices(enable: true)) return GpuSwitchResult.DeviceFailed;
                NvmlHelper.Resume();
            }

            if (!_write(GpuMode.Discrete)) return GpuSwitchResult.NotAccepted;
            _pending = GpuMode.Discrete;
            return GpuSwitchResult.RestartRequired;
        }

        private static void RestoreNvidia()
        {
            SetNvidiaDevices(enable: true);
            NvmlHelper.Resume();
        }

        /// <summary>NVIDIA ekran kartını ve platform aygıtını (ACPI\NVDA0820) pnputil ile açar/kapatır.</summary>
        private static bool SetNvidiaDevices(bool enable)
        {
            try
            {
                string? gpu = null, framework = null;
                bool gpuEnabled = false, frameworkEnabled = false;

                using var searcher = new ManagementObjectSearcher(
                    "SELECT PNPDeviceID, PNPClass, ConfigManagerErrorCode FROM Win32_PnPEntity " +
                    @"WHERE PNPDeviceID LIKE 'PCI\\VEN_10DE%' OR PNPDeviceID LIKE 'ACPI\\NVDA0820%'");
                foreach (ManagementObject obj in searcher.Get())
                {
                    using (obj)
                    {
                        string id = obj["PNPDeviceID"] as string ?? "";
                        bool enabled = Convert.ToUInt32(obj["ConfigManagerErrorCode"] ?? 0u) != CmProblemDisabled;
                        if (id.StartsWith(@"ACPI\NVDA0820", StringComparison.OrdinalIgnoreCase))
                        {
                            framework = id;
                            frameworkEnabled = enabled;
                        }
                        else if (string.Equals(obj["PNPClass"] as string, "Display", StringComparison.OrdinalIgnoreCase))
                        {
                            gpu = id;
                            gpuEnabled = enabled;
                        }
                    }
                }

                if (gpu is null)
                {
                    Diagnostics.Mark("gpu_device", false, "NVIDIA ekran kartı bulunamadı");
                    return false;
                }

                if (gpuEnabled != enable && !Pnputil(enable, gpu)) return false;
                if (framework is not null && frameworkEnabled != enable)
                {
                    Thread.Sleep(1000);
                    if (!Pnputil(enable, framework)) return false;
                }
                return true;
            }
            catch (Exception ex) when (ex is ManagementException or System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
            {
                Diagnostics.Mark("gpu_device", false, ex.Message);
                return false;
            }
        }

        private static bool Pnputil(bool enable, string deviceId)
        {
            string verb = enable ? "/enable-device" : "/disable-device";
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "pnputil.exe"), $"{verb} \"{deviceId}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = Process.Start(info);
            if (process is null || !process.WaitForExit((int)PnputilTimeout.TotalMilliseconds))
            {
                Diagnostics.Mark("gpu_device", false, $"pnputil {verb} zaman aşımı");
                return false;
            }

            // 3010: yapıldı, tamamlanması için yeniden başlatma gerekir.
            bool ok = process.ExitCode is 0 or 3010;
            Diagnostics.Mark("gpu_device", ok, $"pnputil {verb} çıkış kodu {process.ExitCode}");
            return ok;
        }

        /// <summary>
        /// Sistem diski BitLocker ile korunuyorsa ekran ayarını BIOS'ta değiştirmek kurtarma anahtarı sordurabilir.
        /// Durum okunamazsa korunuyor sayılır.
        /// </summary>
        private static bool BitLockerOn()
        {
            try
            {
                string drive = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');
                using var searcher = new ManagementObjectSearcher(
                    @"root\CIMV2\Security\MicrosoftVolumeEncryption",
                    $"SELECT ProtectionStatus FROM Win32_EncryptableVolume WHERE DriveLetter = '{drive}'");
                foreach (ManagementObject volume in searcher.Get())
                {
                    using (volume)
                    {
                        // 0 = koruma kapalı, 1 = açık, 2 = bilinmiyor
                        return Convert.ToUInt32(volume["ProtectionStatus"]) != 0;
                    }
                }
                return false;
            }
            catch (ManagementException ex) when (ex.ErrorCode is ManagementStatus.InvalidNamespace or ManagementStatus.InvalidClass)
            {
                return false; // BitLocker bileşeni yok
            }
            catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
            {
                Diagnostics.Mark("bitlocker_query", false, ex.Message);
                return true;
            }
        }
    }
}
