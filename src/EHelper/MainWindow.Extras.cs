using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using EHelper.Core;
using EHelper.Hardware.Simulation;
using EHelper.Services;

namespace EHelper
{
    /// <summary>Ek Özellikler'in ana pencere tarafı: Copilot tuşu işleri, Eko yardımcıları.</summary>
    public partial class MainWindow
    {
        private const byte VkVolumeMute = 0xAD, VkMediaPlayPause = 0xB3;

        private ExtraFeatures _extras = null!;

        /// <summary>Pencere açık değilken yapılan işler için kısa bildirim (tepsi simgesi).</summary>
        public Action<string>? NotifyUser { get; set; }

        /// <summary>Simülasyonda gerçek NVIDIA servislerine ve uygulamalara dokunulmaz.</summary>
        private bool IsSimulated => _bridge is MockHardwareProvider;

        private void InitializeExtras()
        {
            Topmost = _config.CurrentSettings.KeepWindowOnTop;
            _extras = new ExtraFeatures(_config, new DispatcherSynchronizationContext(Dispatcher));
            _extras.CopilotActionRequested += RunCopilotAction;
            _extras.PowerEvents.Suspending += _fanCurve.Pause;
            _extras.PowerEvents.Resumed += _fanCurve.Resume;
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
