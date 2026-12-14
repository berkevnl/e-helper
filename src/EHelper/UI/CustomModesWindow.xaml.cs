using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using EHelper.Core;
using EHelper.Services;

namespace EHelper.UI
{
    /// <summary>
    /// Ana pencerenin "Özel" kartı. Özel fan modlarını listeler, yeni mod oluşturur ve seçileni uygular.
    /// Fan eğrisi, uygulanan özel modla birlikte otomatik çalışır.
    /// </summary>
    public partial class CustomModesWindow : Window
    {
        /// <summary>Kullanıcının "Bu modu uygula" dediği mod; uygulanmadıysa null.</summary>
        public CustomFanMode? AppliedMode { get; private set; }

        public CustomModesWindow(List<CustomFanMode> modes, bool isDark, string accentHex, string? activeModeId)
        {
            InitializeComponent();

            var accent = ThemeHelper.ApplyBasePalette(Resources, isDark, accentHex);
            ThemeHelper.Set(Resources, "AccentCyan", accent);
            ThemeHelper.PublishToApplication(Resources);

            TxtTitle.Text = LocalizationManager.CustomModesTitle;
            BtnClose.ToolTip = LocalizationManager.Close;
            BtnApply.Content = LocalizationManager.CustomModeApply;
            TxtHint.Text = LocalizationManager.CustomModeHint;

            ModePanel.Initialize(modes, isDark, accentHex, activeModeId);
            ModePanel.Changed += UpdateButtons;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            BtnApply.IsEnabled = ModePanel.Selected != null;
        }

        private void BtnApply_Click(object sender, RoutedEventArgs e)
        {
            if (ModePanel.Selected is null) return;
            AppliedMode = ModePanel.Selected;
            DialogResult = true;
            Close();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }
    }
}
