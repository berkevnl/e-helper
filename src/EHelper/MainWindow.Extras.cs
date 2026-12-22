using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using EHelper.Core;
using EHelper.Hardware.Simulation;
using EHelper.Services;

namespace EHelper
{
    /// <summary>Ek Özellikler'in ana pencere tarafı: Copilot tuşu işleri, uyku aydınlatması, Eko yardımcıları.</summary>
    public partial class MainWindow
    {
        private const byte VkVolumeMute = 0xAD, VkMediaPlayPause = 0xB3;
        private const int SleepLightPreviewMs = 8000;

        private ExtraFeatures _extras = null!;
        private volatile bool _sleepLightActive;
        private int _sleepLightVersion;

        /// <summary>Pencere açık değilken yapılan işler için kısa bildirim (tepsi simgesi).</summary>
        public Action<string>? NotifyUser { get; set; }

        /// <summary>Simülasyonda gerçek NVIDIA servislerine ve uygulamalara dokunulmaz.</summary>
        private bool IsSimulated => _bridge is MockHardwareProvider;

        private void InitializeExtras()
        {
            Topmost = _config.CurrentSettings.KeepWindowOnTop;
            _extras = new ExtraFeatures(_config, new DispatcherSynchronizationContext(Dispatcher));
            _extras.CopilotActionRequested += RunCopilotAction;
            _extras.PowerEvents.Suspending += OnSuspending;
            _extras.PowerEvents.Resumed += OnResumed;
        }

        private void DisposeExtras()
        {
            _extras.Dispose();
        }

        #region Copilot key

        private void RunCopilotAction(CopilotKeyAction action)
        {
            switch (action)
            {
                case CopilotKeyAction.OpenApp:
                    OpenAsUser(_config.CurrentSettings.CopilotKeyAppPath);
                    break;
                case CopilotKeyAction.OpenEHelper:
                    if (!IsVisible || OwnedWindows.Count == 0) ToggleFlyout();
                    break;
                case CopilotKeyAction.NextPerformanceMode:
                    var next = _state.PowerMode switch
                    {
                        PowerMode.Silent => PowerMode.Balanced,
                        PowerMode.Balanced => PowerMode.Turbo,
                        _ => PowerMode.Silent
                    };
                    SetPowerMode(next);
                    if (!IsVisible) NotifyUser?.Invoke($"{LocalizationManager.SumMode}: {LocalizationManager.GetPowerModeName(next)}");
                    break;
                case CopilotKeyAction.Screenshot:
                    OpenAsUser("ms-screenclip:");
                    break;
                case CopilotKeyAction.MuteSound:
                    CopilotKeyService.SendKey(VkVolumeMute);
                    break;
                case CopilotKeyAction.PlayPause:
                    CopilotKeyService.SendKey(VkMediaPlayPause);
                    break;
                case CopilotKeyAction.KeyboardLight:
                    SetBrightness(_state.LedBrightness == 0 ? (byte)2 : (byte)0);
                    break;
            }
        }

        /// <summary>E-Helper yönetici olarak çalışır; explorer üzerinden açılan uygulama normal kullanıcı yetkisiyle başlar.</summary>
        private void OpenAsUser(string? target)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            if (!target.StartsWith("ms-", StringComparison.Ordinal) && !File.Exists(target))
            {
                NotifyUser?.Invoke(LocalizationManager.CopilotAppMissing);
                return;
            }
            try
            {
                using var process = Process.Start(new ProcessStartInfo(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"\"{target}\"")
                {
                    UseShellExecute = false
                });
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                Diagnostics.Mark("copilot_key_open", false, ex.Message);
            }
        }

        #endregion

        #region Sleep lighting

        // Uykuda bilgisayar kod çalıştırmaz; yanıp sönmeyi klavye denetleyicisi (EC) kendi "nefes" moduyla yapar.
        // Uygulama yalnızca uykudan hemen önce kırmızı nefes modunu yazar, uyanınca kullanıcının ışığını geri getirir.

        private void OnSuspending()
        {
            _fanCurve.Pause();
            if (!_config.CurrentSettings.SleepLighting) return;
            // Windows bu çağrıyı bekler: yazma, uyku başlamadan biter.
            Dispatcher.Invoke(ShowSleepLight, DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromMilliseconds(1800));
            if (PowerEventsService.IsModernStandby()) Dispatcher.InvokeAsync(KeepSleepLight);
        }

        /// <summary>
        /// Modern Standby'a girerken denetleyici ışığı kesebilir. Uygulama yaklaşık 10 saniye uyanık kalıp kırmızı
        /// ışığı yeniden yazar, sonra uykuya bırakır. Klasik uykuda (S3) işlemci durduğu için bu yapılamaz.
        /// </summary>
        private async void KeepSleepLight()
        {
            if (!_sleepLightActive) return;
            int version = _sleepLightVersion;
            using var request = PowerRequest.Create(PowerRequest.Kind.Execution, "E-Helper: uyku aydınlatması");
            foreach (int delayMs in new[] { 1500, 3000, 5000 })
            {
                long due = Environment.TickCount64 + delayMs;
                await Task.Delay(delayMs);
                // Gecikme uzadıysa arada uyunmuştur; ışığa artık dokunulmaz.
                if (version != _sleepLightVersion || !_sleepLightActive || Environment.TickCount64 - due > 2000) return;
                bool ok = await Task.Run(() => _bridge.SetAllKeyboardLed(LedMode.Breathing, 2, 255, 0, 0));
                Diagnostics.Record("sleep_light_rewrite", new Dictionary<string, object?> { ["ok"] = ok, ["afterMs"] = delayMs });
                if (version != _sleepLightVersion && !_sleepLightActive) ApplyLedHardwareOnly(); // yazarken uyanıldı
            }
        }

        private void OnResumed()
        {
            _fanCurve.Resume();
            Dispatcher.InvokeAsync(RestoreLightAfterResume);
        }

        private async void RestoreLightAfterResume()
        {
            if (!_sleepLightActive) return;
            RestoreAfterSleepLight();
            // EC uyanırken durumunu sıfırlayabilir; açılıştaki gibi bir kez daha yazılır.
            int version = _sleepLightVersion;
            await Task.Delay(2000);
            if (version == _sleepLightVersion && !_idleWatcher.IsSleeping) ApplyLedHardwareOnly();
        }

        private void ShowSleepLight()
        {
            _sleepLightVersion++;
            StopActiveAnimation();
            _sleepLightActive = true;
            bool ok = _bridge.SetAllKeyboardLed(LedMode.Breathing, 2, 255, 0, 0);
            Diagnostics.Record("sleep_light", new Dictionary<string, object?> { ["ok"] = ok, ["modernStandby"] = PowerEventsService.IsModernStandby() });
            Diagnostics.Mark("sleep_light", ok, "uyku aydınlatması yazılamadı");
        }

        private void RestoreAfterSleepLight()
        {
            _sleepLightVersion++;
            _sleepLightActive = false;
            if (_idleWatcher.IsSleeping) _bridge.TurnOffAllLights();
            else ApplyLedHardwareOnly();
        }

        /// <summary>Uyku ışığını birkaç saniye gösterir.</summary>
        private async void PreviewSleepLight()
        {
            ShowSleepLight();
            int version = _sleepLightVersion;
            await Task.Delay(SleepLightPreviewMs);
            if (version == _sleepLightVersion) RestoreAfterSleepLight();
        }

        #endregion

        #region Eco helpers

        /// <summary>Modu değiştirir; seçiliyse Eko öncesi/sonrası yardımcı işleri yapar. Arka planda çalışır.</summary>
        private GpuSwitchResult SwitchGpuWithHelpers(GpuMode target, bool closeApps, bool manageServices, string[] stoppedServices, out string[] nowStopped)
        {
            nowStopped = stoppedServices;
            // Reddedilecek bir geçiş için uygulamalar kapatılmaz.
            if (target == GpuMode.Integrated && closeApps && !IsSimulated &&
                _bridge.GetGpuMode() is { Mode: GpuMode.Hybrid, HdmiConnected: false })
            {
                NvidiaHelperService.CloseGpuApps();
            }

            var result = _bridge.SetGpuMode(target);
            if (IsSimulated) return result;

            if (target == GpuMode.Integrated && result == GpuSwitchResult.Done && manageServices)
            {
                nowStopped = stoppedServices.Union(NvidiaHelperService.StopServices()).ToArray();
            }
            else if (target != GpuMode.Integrated && stoppedServices.Length > 0 &&
                     result is GpuSwitchResult.Done or GpuSwitchResult.DoneRestartAdvised)
            {
                NvidiaHelperService.StartServices(stoppedServices);
                nowStopped = Array.Empty<string>();
            }
            return result;
        }

        /// <summary>Seçenek değişince ya da Eko ile açılışta: servisleri şu anki moda ve seçime uydurur.</summary>
        private async void ApplyNvidiaServices()
        {
            if (IsSimulated || _gpuBusy) return;
            var settings = _config.CurrentSettings;
            var stopped = settings.StoppedNvidiaServices.ToArray();
            if (settings.StopNvidiaServicesInEco)
            {
                if (_gpuReading?.Mode != GpuMode.Integrated) return;
                var added = await Task.Run(NvidiaHelperService.StopServices);
                settings.StoppedNvidiaServices = stopped.Union(added).ToList();
            }
            else
            {
                if (stopped.Length == 0) return;
                await Task.Run(() => NvidiaHelperService.StartServices(stopped));
                settings.StoppedNvidiaServices = new();
            }
            _config.SaveSettings();
        }

        #endregion
    }
}
