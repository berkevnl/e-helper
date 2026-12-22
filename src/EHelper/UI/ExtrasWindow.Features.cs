using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using EHelper.Core;
using EHelper.Services;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace EHelper.UI
{
    /// <summary>Ek Özellikler: sistem seçenekleri, Copilot tuşu ve uyku aydınlatması.</summary>
    public partial class ExtrasWindow
    {
        private readonly ExtraFeatures _features;
        private readonly Dictionary<CopilotKeyAction, Button> _copilotButtons = new();

        public event Action? TopmostChanged;
        public event Action? NvidiaServicesChanged;
        public event Action? SleepLightPreviewRequested;

        /// <summary>Eko ile ilgili seçenekler yalnız ekran kartı modu destekleniyorsa görünür.</summary>
        public bool ShowGpuOptions
        {
            set => ChkNvServices.Visibility = ChkCloseGpuApps.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }

        private void InitializeFeatures()
        {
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

            TxtSleepLight.Text = LocalizationManager.SleepLightTitle;
            TxtSleepLightDesc.Text = LocalizationManager.SleepLightDesc;
            BtnSleepLightPreview.Content = LocalizationManager.SleepLightPreview;
            ChkSleepLight.IsChecked = s.SleepLighting;

            TxtKeysSection.Text = LocalizationManager.KeysSection;
            TxtCopilotKey.Text = LocalizationManager.CopilotKeyLabel;
            BtnCopilotApp.Content = LocalizationManager.CopilotChooseApp;
            foreach (var action in Enum.GetValues<CopilotKeyAction>())
            {
                var button = new Button
                {
                    Content = LocalizationManager.CopilotAction(action),
                    Style = (Style)Resources["ChipStyle"],
                    Margin = new Thickness(3)
                };
                button.Click += (_, _) => SelectCopilotAction(action);
                _copilotButtons[action] = button;
                PnlCopilotActions.Children.Add(button);
            }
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

        private void ChkSleepLight_Click(object sender, RoutedEventArgs e)
        {
            _config.CurrentSettings.SleepLighting = ChkSleepLight.IsChecked == true;
            _config.SaveSettings();
        }

        private void BtnSleepLightPreview_Click(object sender, RoutedEventArgs e) => SleepLightPreviewRequested?.Invoke();

        private void RefreshCopilotKey()
        {
            var s = _config.CurrentSettings;
            TxtCopilotStatus.Text = s.CopilotKeySeen ? LocalizationManager.CopilotKeySeen : LocalizationManager.CopilotKeyNotSeen;
            foreach (var (action, button) in _copilotButtons) SetChipSelected(button, action == s.CopilotKeyAction);

            PnlCopilotApp.Visibility = s.CopilotKeyAction == CopilotKeyAction.OpenApp ? Visibility.Visible : Visibility.Collapsed;
            bool hasApp = !string.IsNullOrWhiteSpace(s.CopilotKeyAppPath);
            TxtCopilotApp.Text = hasApp ? Path.GetFileNameWithoutExtension(s.CopilotKeyAppPath) : LocalizationManager.CopilotAppNone;
            TxtCopilotApp.ToolTip = hasApp ? s.CopilotKeyAppPath : null;
        }

        private void SelectCopilotAction(CopilotKeyAction action)
        {
            var s = _config.CurrentSettings;
            // "Uygulama aç" uygulama seçilmeden atanmaz; seçim iptal edilirse eski atama kalır.
            if (action == CopilotKeyAction.OpenApp && string.IsNullOrWhiteSpace(s.CopilotKeyAppPath) && !ChooseApp()) return;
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
