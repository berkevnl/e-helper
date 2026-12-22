using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using EHelper.Core;
using EHelper.Services;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace EHelper.UI
{
    /// <summary>Ek Özellikler: sekmeler, hızlı bakım, sistem seçenekleri ve Copilot tuşu.</summary>
    public partial class ExtrasWindow
    {
        private readonly ExtraFeatures _features;

        private static readonly CopilotKeyAction[] CopilotOrder =
        {
            CopilotKeyAction.OpenEHelper, CopilotKeyAction.OpenApp, CopilotKeyAction.NextPerformanceMode,
            CopilotKeyAction.Screenshot, CopilotKeyAction.MuteSound, CopilotKeyAction.PlayPause,
            CopilotKeyAction.KeyboardLight, CopilotKeyAction.Nothing, CopilotKeyAction.WindowsDefault
        };

        private bool _refreshingCopilot;

        public event Action? TopmostChanged;
        public event Action? NvidiaServicesChanged;

        /// <summary>Eko ile ilgili seçenekler yalnız ekran kartı modu destekleniyorsa görünür.</summary>
        public bool ShowGpuOptions
        {
            set => ChkNvServices.Visibility = ChkCloseGpuApps.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Son açılan sekme; pencere yeniden açılınca aynı yerden devam eder.</summary>
        private static int _lastTab;

        private void BtnTab_Click(object sender, RoutedEventArgs e) =>
            ShowTab(sender == BtnTabKeyboard ? 1 : sender == BtnTabProfiles ? 2 : 0);

        private void ShowTab(int index)
        {
            _lastTab = index;
            PnlGeneral.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
            PnlKeyboard.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
            PnlProfiles.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
            SetTabSelected(BtnTabGeneral, index == 0);
            SetTabSelected(BtnTabKeyboard, index == 1);
            SetTabSelected(BtnTabProfiles, index == 2);
        }

        /// <summary>Sekme, seçim kutularından farklı görünür: dolgusuz, altı vurgu renkli çizgili.</summary>
        private static void SetTabSelected(Button tab, bool selected)
        {
            if (selected) tab.SetResourceReference(BorderBrushProperty, "AccentColor");
            else tab.BorderBrush = System.Windows.Media.Brushes.Transparent;
            tab.SetResourceReference(ForegroundProperty, selected ? "TextPrimary" : "TextMuted");
        }

        private void InitializeFeatures()
        {
            BtnTabGeneral.Content = LocalizationManager.TabGeneral;
            BtnTabKeyboard.Content = LocalizationManager.TabKeyboard;
            BtnTabProfiles.Content = LocalizationManager.TabProfiles;
            ShowTab(_lastTab);

            var s = _config.CurrentSettings;

            TxtSystemSection.Text = LocalizationManager.SystemSection;
            TxtPcie.Text = LocalizationManager.OptPcie;
            TxtPcieDesc.Text = LocalizationManager.OptPcieDesc;
            TxtStandbyNet.Text = LocalizationManager.OptStandbyNet;
            TxtStandbyNetDesc.Text = LocalizationManager.OptStandbyNetDesc;
            TxtClamshell.Text = LocalizationManager.OptClamshell;
            TxtClamshellDesc.Text = LocalizationManager.OptClamshellDesc;
            TxtNvServices.Text = LocalizationManager.OptNvServices;
            TxtNvServicesDesc.Text = LocalizationManager.OptNvServicesDesc;
            TxtCloseGpuApps.Text = LocalizationManager.OptCloseGpuApps;
            TxtCloseGpuAppsDesc.Text = LocalizationManager.OptCloseGpuAppsDesc;
            TxtTopmost.Text = LocalizationManager.OptTopmost;

            ChkPcie.IsChecked = s.DisablePciePowerSaving;
            ChkStandbyNet.IsChecked = s.DisableStandbyNetwork;
            ChkClamshell.IsChecked = s.ClamshellMode;
            ChkNvServices.IsChecked = s.StopNvidiaServicesInEco;
            ChkCloseGpuApps.IsChecked = s.CloseGpuAppsForEco;
            ChkTopmost.IsChecked = s.KeepWindowOnTop;

            ChkPcie.Visibility = _features.SupportsPcie ? Visibility.Visible : Visibility.Collapsed;
            ChkStandbyNet.Visibility = _features.SupportsStandbyNetwork ? Visibility.Visible : Visibility.Collapsed;
            ChkClamshell.Visibility = _features.SupportsClamshell ? Visibility.Visible : Visibility.Collapsed;

            TxtCareSection.Text = LocalizationManager.CareSection;
            TxtCleanTemp.Text = LocalizationManager.CareTemp;
            TxtCleanTempDesc.Text = LocalizationManager.CareTempDesc;
            BtnCleanTemp.Content = LocalizationManager.CareTempButton;
            TxtPurgeRam.Text = LocalizationManager.CareRam;
            TxtPurgeRamDesc.Text = LocalizationManager.CareRamDesc;
            BtnPurgeRam.Content = LocalizationManager.CareRamButton;
            TxtPauseServices.Text = LocalizationManager.CareServices;
            RefreshPausedServices();

            TxtKeysSection.Text = LocalizationManager.KeysSection;
            TxtCopilotKey.Text = LocalizationManager.CopilotKeyLabel;
            BtnCopilotApp.Content = LocalizationManager.CopilotChooseApp;
            foreach (var action in CopilotOrder)
                CmbCopilotAction.Items.Add(new ComboBoxItem { Content = LocalizationManager.CopilotAction(action), Tag = action });
            RefreshCopilotKey();

            _features.CopilotKeyDetected += RefreshCopilotKey;
            _features.SetKeyLearning(true);
            Closed += (_, _) =>
            {
                _features.CopilotKeyDetected -= RefreshCopilotKey;
                _features.SetKeyLearning(false);
            };
        }

        private void SystemOption_Click(object sender, RoutedEventArgs e)
        {
            var s = _config.CurrentSettings;
            bool on = ((CheckBox)sender).IsChecked == true;
            if (sender == ChkPcie) s.DisablePciePowerSaving = on;
            else if (sender == ChkStandbyNet) s.DisableStandbyNetwork = on;
            else if (sender == ChkClamshell) s.ClamshellMode = on;
            else if (sender == ChkNvServices) s.StopNvidiaServicesInEco = on;
            else if (sender == ChkCloseGpuApps) s.CloseGpuAppsForEco = on;
            else if (sender == ChkTopmost) s.KeepWindowOnTop = on;
            _config.SaveSettings();

            if (sender == ChkPcie || sender == ChkStandbyNet) _features.ApplyPowerPlanSettings();
            else if (sender == ChkClamshell) _features.UpdateClamshell();
            else if (sender == ChkNvServices) NvidiaServicesChanged?.Invoke();
            else if (sender == ChkTopmost) TopmostChanged?.Invoke();
        }

        #region Hızlı bakım

        private async void BtnCleanTemp_Click(object sender, RoutedEventArgs e)
        {
            BtnCleanTemp.IsEnabled = false;
            TxtCleanTempDesc.Text = LocalizationManager.CareWorking;
            long freed = await Task.Run(QuickMaintenance.CleanTempFiles);
            TxtCleanTempDesc.Text = LocalizationManager.CareFreed(freed);
            BtnCleanTemp.IsEnabled = true;
        }

        private async void BtnPurgeRam_Click(object sender, RoutedEventArgs e)
        {
            BtnPurgeRam.IsEnabled = false;
            TxtPurgeRamDesc.Text = LocalizationManager.CareWorking;
            long? freed = await Task.Run(QuickMaintenance.PurgeStandbyMemory);
            TxtPurgeRamDesc.Text = freed is { } bytes ? LocalizationManager.CareFreed(bytes) : LocalizationManager.CareFailed;
            BtnPurgeRam.IsEnabled = true;
        }

        private async void BtnPauseServices_Click(object sender, RoutedEventArgs e)
        {
            bool pause = !_features.ServicesPaused;
            BtnPauseServices.IsEnabled = false;
            TxtPauseServicesDesc.Text = LocalizationManager.CareWorking;
            await _features.SetServicesPausedAsync(pause);
            RefreshPausedServices();
            if (pause && !_features.ServicesPaused) TxtPauseServicesDesc.Text = LocalizationManager.CareServicesNone;
            BtnPauseServices.IsEnabled = true;
        }

        /// <summary>Duraklatılmışken aynı düğme servisleri geri açar.</summary>
        private void RefreshPausedServices()
        {
            bool paused = _features.ServicesPaused;
            BtnPauseServices.Content = paused ? LocalizationManager.CareServicesResume : LocalizationManager.CareServicesPause;
            TxtPauseServicesDesc.Text = paused ? LocalizationManager.CareServicesPaused : LocalizationManager.CareServicesDesc;
        }

        #endregion

        private void RefreshCopilotKey()
        {
            var s = _config.CurrentSettings;
            TxtCopilotStatus.Text = s.CopilotKeySeen ? LocalizationManager.CopilotKeySeen : LocalizationManager.CopilotKeyNotSeen;
            _refreshingCopilot = true;
            CmbCopilotAction.SelectedIndex = Array.IndexOf(CopilotOrder, s.CopilotKeyAction);
            _refreshingCopilot = false;

            PnlCopilotApp.Visibility = s.CopilotKeyAction == CopilotKeyAction.OpenApp ? Visibility.Visible : Visibility.Collapsed;
            bool hasApp = !string.IsNullOrWhiteSpace(s.CopilotKeyAppPath);
            TxtCopilotApp.Text = hasApp ? Path.GetFileNameWithoutExtension(s.CopilotKeyAppPath) : LocalizationManager.CopilotAppNone;
            TxtCopilotApp.ToolTip = hasApp ? s.CopilotKeyAppPath : null;
        }

        private void CmbCopilotAction_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_refreshingCopilot || CmbCopilotAction.SelectedItem is not ComboBoxItem { Tag: CopilotKeyAction action }) return;
            // Açılır liste kapansın; dosya seçme penceresi listenin altında kalmasın.
            Dispatcher.BeginInvoke(() => SelectCopilotAction(action));
        }

        private void SelectCopilotAction(CopilotKeyAction action)
        {
            var s = _config.CurrentSettings;
            // "Uygulama aç" uygulama seçilmeden atanmaz; seçim iptal edilirse eski atama kalır.
            if (action == CopilotKeyAction.OpenApp && string.IsNullOrWhiteSpace(s.CopilotKeyAppPath) && !ChooseApp())
            {
                RefreshCopilotKey();
                return;
            }
            s.CopilotKeyAction = action;
            _config.SaveSettings();
            _features.ApplyCopilotKey();
            RefreshCopilotKey();
        }

        private void BtnCopilotApp_Click(object sender, RoutedEventArgs e)
        {
            if (!ChooseApp()) return;
            _config.SaveSettings();
            RefreshCopilotKey();
        }

        private bool ChooseApp()
        {
            var dialog = new OpenFileDialog
            {
                Title = LocalizationManager.CopilotChooseApp,
                Filter = LocalizationManager.IsTurkish ? "Uygulamalar (*.exe;*.lnk)|*.exe;*.lnk" : "Apps (*.exe;*.lnk)|*.exe;*.lnk",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                DereferenceLinks = false
            };
            if (dialog.ShowDialog(this) != true) return false;
            _config.CurrentSettings.CopilotKeyAppPath = dialog.FileName;
            return true;
        }
    }
}
