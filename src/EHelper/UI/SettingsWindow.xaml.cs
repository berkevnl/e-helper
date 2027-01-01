using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EHelper.Config;
using EHelper.Core;
using EHelper.Services;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;

namespace EHelper.UI
{
    public partial class SettingsWindow : Window
    {
        private readonly ConfigManager _config;
        private bool _isInitialized;
        private bool _isDark;

        public event Action<string>? AccentColorChanged;

        public SettingsWindow(ConfigManager config, bool isDark)
        {
            InitializeComponent();
            _config = config;
            _isDark = isDark;

            ApplyTheme(isDark);
            ApplyLocalization();

            // Load initial states
            _isInitialized = false;
            ChkStartWithWindows.IsChecked = StartupManager.IsStartupEnabled();
            UpdatePresetCheckmarks(_config.CurrentSettings.ThemeAccentColor);
            _isInitialized = true;
        }

        public void ApplyTheme(bool isDark)
        {
            _isDark = isDark;
            var accent = ThemeHelper.ApplyBasePalette(Resources, isDark, _config.CurrentSettings.ThemeAccentColor);
            ThemeHelper.Set(Resources, "AccentCyan", accent);
            ThemeHelper.Set(Resources, "CheckFg", isDark ? ThemeHelper.Rgb(20, 21, 27) : ThemeHelper.Rgb(255, 255, 255));

            ThemeHelper.PublishToApplication(Resources);
        }

        private void ApplyLocalization()
        {
            TxtTitle.Text = LocalizationManager.SettingsTitle;
            TxtStartTitle.Text = LocalizationManager.StartWithWindowsTitle;
            TxtStartDesc.Text = LocalizationManager.StartWithWindowsDesc;
            TxtSendDataTitle.Text = LocalizationManager.SendDataTitle;
            TxtSendDataDesc.Text = LocalizationManager.SendDataDesc;
            BtnSendData.Content = LocalizationManager.SendDataBtn;
            TxtThemeColorTitle.Text = LocalizationManager.AppColorThemeTitle;
            TxtThemeColorDesc.Text = LocalizationManager.AppColorThemeDesc;
        }

        /// <summary>
        /// Raporu yerel dosyaya yazar ve GitHub'da önceden doldurulmuş Issue sayfasını açar.
        /// Gönderimi kullanıcı sayfada kendisi onaylar; uygulama hiçbir şeyi otomatik göndermez.
        /// </summary>
        private void BtnSendData_Click(object sender, RoutedEventArgs e)
        {
            string path = Diagnostics.SaveReport(Diagnostics.BuildReport(_config.CurrentSettings));
            Diagnostics.OpenInBrowser(Diagnostics.BuildIssueUrl(Diagnostics.BuildIssueBody(_config.CurrentSettings)));

            TxtSendDataStatus.Text = LocalizationManager.SendDataSaved(path);
            TxtSendDataStatus.Visibility = Visibility.Visible;
        }

        private void ChkStartWithWindows_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isInitialized) return;

            bool enable = ChkStartWithWindows.IsChecked == true;
            StartupManager.SetStartup(enable);

            _config.CurrentSettings.StartWithWindows = enable;
            _config.SaveSettings();
        }

        private void PresetColor_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string hex)
            {
                SetAccentColor(hex);
            }
        }

        private void SetAccentColor(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return;

            _config.CurrentSettings.ThemeAccentColor = hex;
            _config.CurrentSettings.UsesDefaultAccent = false;
            _config.SaveSettings();

            ApplyTheme(_isDark);
            UpdatePresetCheckmarks(hex);

            AccentColorChanged?.Invoke(hex);
        }

        private void UpdatePresetCheckmarks(string? currentHex)
        {
            string current = currentHex ?? "#22D3EE";
            var presets = new (UIElement Check, string Hex)[]
            {
                (CheckCyan, "#22D3EE"), (CheckBlue, "#3B82F6"), (CheckPurple, "#8B5CF6"), (CheckPink, "#EC4899"),
                (CheckRed, "#EF4444"), (CheckOrange, "#F97316"), (CheckAmber, "#EAB308"), (CheckGreen, "#10B981")
            };

            foreach (var (check, hex) in presets)
            {
                check.Visibility = IsHexMatch(hex, current) ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private static bool IsHexMatch(string a, string b)
        {
            return string.Equals(a.Trim().TrimStart('#'), b.Trim().TrimStart('#'), StringComparison.OrdinalIgnoreCase);
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
