using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using EHelper.Core;
using EHelper.Services;

using MessageBox = System.Windows.MessageBox;

namespace EHelper
{
    /// <summary>Ekran kartı modu ve ekran yenileme hızı bölümleri. Desteklenmeyen bölüm hiç görünmez.</summary>
    public partial class MainWindow
    {
        private GpuModeReading? _gpuReading;
        private GpuSwitchResult? _gpuLastResult;
        private bool _gpuBusy;
        private InternalPanel? _panel;

        private void InitializeDisplaySections()
        {
            // Olay tabanlı: yoklama döngüsü yok.
            SystemEvents.PowerModeChanged += OnSystemPowerModeChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SizeChanged += (s, e) => { if (IsVisible) PositionBottomRight(); };

            RefreshGpuSection(probe: true);
            RefreshDisplaySection(applyAuto: true);
        }

        private void DisposeDisplaySections()
        {
            SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        }

        private void OnSystemPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode is Microsoft.Win32.PowerModes.StatusChange or Microsoft.Win32.PowerModes.Resume)
            {
                Dispatcher.InvokeAsync(() =>
                {
                    RefreshDisplaySection(applyAuto: true);
                    _extras.UpdateClamshell();
                });
            }
        }

        private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
            Dispatcher.InvokeAsync(() => RefreshDisplaySection(applyAuto: false));

        /// <summary>Kart, en az bir satırı varsa görünür; iki satır arasında boşluk bırakılır.</summary>
        private void UpdateDisplayCard()
        {
            bool gpu = SectionGpuMode.Visibility == Visibility.Visible, display = SectionDisplay.Visibility == Visibility.Visible;
            CardDisplay.Visibility = gpu || display ? Visibility.Visible : Visibility.Collapsed;
            SectionDisplay.Margin = new Thickness(0, gpu ? 6 : 0, 0, 0);
        }

        #region GPU mode

        private async void RefreshGpuSection(bool probe = false)
        {
            if (_gpuBusy) return;
            var reading = await Task.Run(() => _bridge.GetGpuMode());
            if (probe)
            {
                Diagnostics.Record("gpu_mode_probe", new Dictionary<string, object?>
                {
                    ["mode"] = reading?.Mode.ToString() ?? "unsupported",
                    ["hdmi"] = reading?.HdmiConnected
                });
            }
            _gpuReading = reading;
            UpdateGpuSectionUI();
            // Eko'da açılışta servisler Windows ile birlikte yeniden başlamış olabilir.
            if (probe && reading?.Mode == GpuMode.Integrated && _config.CurrentSettings.StopNvidiaServicesInEco) ApplyNvidiaServices();
        }

        private void UpdateGpuSectionUI()
        {
            SectionGpuMode.Visibility = _gpuReading is null ? Visibility.Collapsed : Visibility.Visible;
            UpdateDisplayCard();
            if (_gpuReading is null) return;

            var mode = _gpuReading.Mode;
            TxtHeaderGpuMode.Text = LocalizationManager.GpuModeHeader;
            TxtGpuModeCurrent.Text = LocalizationManager.GpuModeDescription(mode);
            TxtGpuEco.Text = LocalizationManager.GpuEco;
            TxtGpuStandard.Text = LocalizationManager.GpuStandard;
            TxtGpuUltimate.Text = LocalizationManager.GpuUltimate;
            BtnGpuEco.ToolTip = LocalizationManager.GpuEcoTip;
            BtnGpuStandard.ToolTip = LocalizationManager.GpuStandardTip;
            BtnGpuUltimate.ToolTip = LocalizationManager.GpuUltimateTip;

            SetSegmentActive(BtnGpuEco, mode == GpuMode.Integrated);
            SetSegmentActive(BtnGpuStandard, mode == GpuMode.Hybrid);
            SetSegmentActive(BtnGpuUltimate, mode == GpuMode.Discrete);
            BtnGpuEco.IsEnabled = BtnGpuStandard.IsEnabled = BtnGpuUltimate.IsEnabled = !_gpuBusy;

            string status = _gpuBusy
                ? LocalizationManager.GpuSwitching
                : _gpuLastResult is { } result ? LocalizationManager.GpuResult(result) : "";
            TxtGpuModeStatus.Text = status;
            TxtGpuModeStatus.Visibility = status.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BtnGpuEco_Click(object sender, RoutedEventArgs e) => ChangeGpuMode(GpuMode.Integrated);

        private void BtnGpuStandard_Click(object sender, RoutedEventArgs e) => ChangeGpuMode(GpuMode.Hybrid);

        private void BtnGpuUltimate_Click(object sender, RoutedEventArgs e) => ChangeGpuMode(GpuMode.Discrete);

        private async void ChangeGpuMode(GpuMode target)
        {
            if (_gpuBusy || _gpuReading is null) return;

            string? question = LocalizationManager.GpuConfirm(_gpuReading.Mode, target, _config.CurrentSettings.CloseGpuAppsForEco);
            if (question != null &&
                MessageBox.Show(this, question, "E-Helper", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                return;
            }

            _gpuBusy = true;
            _gpuLastResult = null;
            UpdateGpuSectionUI();

            var settings = _config.CurrentSettings;
            bool closeApps = settings.CloseGpuAppsForEco, manageServices = settings.StopNvidiaServicesInEco;
            string[] stopped = settings.StoppedNvidiaServices.ToArray(), nowStopped = stopped;
            GpuSwitchResult result;
            try
            {
                result = await Task.Run(() => SwitchGpuWithHelpers(target, closeApps, manageServices, stopped, out nowStopped));
                if (!nowStopped.SequenceEqual(stopped))
                {
                    settings.StoppedNvidiaServices = nowStopped.ToList();
                    _config.SaveSettings();
                }
            }
            catch (Exception ex)
            {
                Diagnostics.Mark("gpu_mode_switch", false, ex.Message);
                result = GpuSwitchResult.DeviceFailed;
            }

            Diagnostics.Record("gpu_mode_switch", new Dictionary<string, object?>
            {
                ["target"] = target.ToString(),
                ["result"] = result.ToString()
            });

            _gpuBusy = false;
            _gpuLastResult = result;
            RefreshGpuSection();

            if (result == GpuSwitchResult.RestartRequired) RestartWindows();
        }

        private static void RestartWindows()
        {
            try
            {
                // /t 0: /f eklenmez, kaydedilmemiş işi olan uygulamalar yeniden başlatmayı durdurabilir.
                using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                Diagnostics.Mark("restart", false, ex.Message);
            }
        }

        #endregion

        #region Refresh rate

        /// <param name="applyAuto">Otomatik seçiliyse güç kaynağına uyan hızı uygular.</param>
        private async void RefreshDisplaySection(bool applyAuto)
        {
            bool auto = _config.CurrentSettings.AutoRefreshRate;
            var panel = await Task.Run(() =>
            {
                var found = DisplayRefreshService.GetInternalPanel();
                if (found is { CanSwitch: true } && applyAuto && auto)
                {
                    bool onBattery = System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus
                        == System.Windows.Forms.PowerLineStatus.Offline;
                    int hz = onBattery ? found.LowHz : found.MaxHz;
                    if (hz != found.CurrentHz && DisplayRefreshService.TrySetRefreshRate(found, hz))
                    {
                        found = found with { CurrentHz = hz };
                    }
                }
                return found;
            });
            _panel = panel;
            UpdateDisplaySectionUI();
        }

        private void UpdateDisplaySectionUI()
        {
            SectionDisplay.Visibility = _panel is { CanSwitch: true } ? Visibility.Visible : Visibility.Collapsed;
            UpdateDisplayCard();
            if (_panel is not { CanSwitch: true } panel) return;

            bool auto = _config.CurrentSettings.AutoRefreshRate;
            TxtHeaderDisplay.Text = LocalizationManager.DisplayHeader;
            TxtDisplayCurrent.Text = $"{panel.CurrentHz} Hz";
            BtnHzAuto.Content = LocalizationManager.RefreshAuto;
            BtnHzAuto.ToolTip = LocalizationManager.RefreshAutoTip(panel.MaxHz, panel.LowHz);
            BtnHzLow.Content = $"{panel.LowHz} Hz";
            BtnHzHigh.Content = $"{panel.MaxHz} Hz";

            SetSegmentActive(BtnHzAuto, auto);
            SetSegmentActive(BtnHzLow, !auto && panel.CurrentHz == panel.LowHz);
            SetSegmentActive(BtnHzHigh, !auto && panel.CurrentHz == panel.MaxHz);
        }

        private void BtnHzAuto_Click(object sender, RoutedEventArgs e) => SetAutoRefresh();

        private void BtnHzLow_Click(object sender, RoutedEventArgs e) => SetFixedRefresh(high: false);

        private void BtnHzHigh_Click(object sender, RoutedEventArgs e) => SetFixedRefresh(high: true);

        private void SetAutoRefresh()
        {
            _config.CurrentSettings.AutoRefreshRate = true;
            _config.SaveSettings();
            UpdateDisplaySectionUI();
            RefreshDisplaySection(applyAuto: true);
        }

        private async void SetFixedRefresh(bool high)
        {
            if (_panel is not { } panel) return;
            _config.CurrentSettings.AutoRefreshRate = false;
            _config.SaveSettings();

            await Task.Run(() => DisplayRefreshService.TrySetRefreshRate(panel, high ? panel.MaxHz : panel.LowHz));
            RefreshDisplaySection(applyAuto: false);
        }

        #endregion
    }
}
