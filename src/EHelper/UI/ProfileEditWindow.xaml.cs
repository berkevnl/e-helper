using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EHelper.Core;
using EHelper.Services;
using Microsoft.Win32;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace EHelper.UI
{
    /// <summary>
    /// Yeni / mevcut hazır profil. Performans modu, Windows güç planı, RGB ve bağlı uygulama burada seçilir.
    /// Değerler yalnızca Kaydet'te profile yazılır; İptal profili değiştirmez.
    /// </summary>
    public partial class ProfileEditWindow : Window
    {
        // Ana pencereyle aynı sıra ve aynı simgeler (XAML'deki geometri anahtarları).
        private static readonly (LedMode Mode, string IconKey)[] LedItems =
        {
            (LedMode.Rainbow, "IconModeRainbow"),
            (LedMode.Cycle, "IconModeCycle"),
            (LedMode.Static, "IconModeStatic"),
            (LedMode.Breathing, "IconModeBreathing"),
            (LedMode.ColorfulCycle, "IconModeDynamic"),
            (LedMode.TripleZone, "IconModeTripleZone"),
        };

        private readonly AppProfile _profile;
        private readonly bool _isNew;
        private readonly bool _isDark;
        private readonly string _accentHex;
        private readonly List<CustomFanMode> _customModes;
        private readonly IReadOnlyList<AppProfile> _allProfiles;
        private string? _browsedAppPath;

        private bool _useCustom;
        private PowerMode _perf = PowerMode.Balanced;
        private WindowsPowerPlan _plan = WindowsPowerPlan.Unchanged;
        private LedMode _led = LedMode.Static;
        private byte _brightness = 2;
        private int _speed;

        /// <param name="customModes">Ayarlardaki özel fan modu listesi. Profil penceresinden oluşturulan modlar bu listeye eklenir.</param>
        /// <param name="allProfiles">Kayıtlı profiller; aynı uygulamaya ikinci profil kaydedilmesini engellemek için.</param>
        public ProfileEditWindow(AppProfile profile, bool isNew, bool isDark, string accentHex, List<CustomFanMode> customModes, IReadOnlyList<AppProfile> allProfiles)
        {
            InitializeComponent();
            _profile = profile ?? throw new ArgumentNullException(nameof(profile));
            _isNew = isNew;
            _isDark = isDark;
            _accentHex = accentHex;
            _customModes = customModes;
            _allProfiles = allProfiles;

            MaxHeight = SystemParameters.WorkArea.Height - 16; // Ekrandan taşmasın; içerik kaydırılır
            ApplyTheme(isDark, accentHex);
            ApplyLocalization();
            PopulateRunningApps();
            LoadWorkingValues();
            InitControls();
        }

        private void ApplyTheme(bool isDark, string accentHex)
        {
            var accent = ThemeHelper.ApplyBasePalette(Resources, isDark, accentHex);
            ThemeHelper.Set(Resources, "AccentCyan", accent);
            ThemeHelper.PublishToApplication(Resources);
        }

        private void ApplyLocalization()
        {
            TxtDialogTitle.Text = _isNew ? LocalizationManager.ProfileNewTitle : LocalizationManager.ProfileEditTitle;
            TxtSectionTarget.Text = $"🎯  {LocalizationManager.ProfileSectionTarget}";
            LblProfileName.Text = LocalizationManager.ProfileName;
            LblProfileApp.Text = LocalizationManager.ProfileAppLabel;
            BtnBrowse.Content = LocalizationManager.ProfileBrowse;
            TxtSectionPerf.Text = $"⚡  {LocalizationManager.ProfileSectionPerf}";
            BtnPerfSilent.Content = LocalizationManager.PowerSilent;
            BtnPerfBalanced.Content = LocalizationManager.PowerBalanced;
            BtnPerfTurbo.Content = LocalizationManager.PowerTurbo;
            BtnPerfCustom.Content = $"⚙  {LocalizationManager.CustomCardTitle}";
            TxtSectionPlan.Text = $"🔌  {LocalizationManager.ProfileSectionPlan}";
            BtnPlanKeep.Content = LocalizationManager.PlanKeep;
            BtnPlanSaver.Content = LocalizationManager.PlanSaver;
            BtnPlanBalanced.Content = LocalizationManager.PlanBalanced;
            BtnPlanHigh.Content = LocalizationManager.PlanHigh;
            TxtSectionRgb.Text = $"🌈  {LocalizationManager.ProfileSectionRgb}";
            LblRgbMode.Text = LocalizationManager.ProfileRgbMode;
            LblBrightness.Text = LocalizationManager.ProfileBrightness;
            LblSpeed.Text = LocalizationManager.ProfileSpeed;
            BtnSpeed0.Content = LocalizationManager.SpeedSlow;
            BtnSpeed1.Content = LocalizationManager.SpeedMedium;
            BtnSpeed2.Content = LocalizationManager.SpeedFast;
            BtnCancel.Content = LocalizationManager.Cancel;
            BtnClose.ToolTip = LocalizationManager.Close;
            BtnSave.Content = LocalizationManager.Save;
        }

        private void LoadWorkingValues()
        {
            _useCustom = _profile.FanProfile == FanProfile.Custom;
            _perf = _profile.PowerMode;
            _plan = _profile.PowerPlan;
            _led = LedItems.Any(i => i.Mode == _profile.LedMode) ? _profile.LedMode : LedMode.Static;
            _brightness = (byte)Math.Clamp((int)_profile.LedBrightness, 0, 2);
            _speed = Math.Clamp(_profile.CycleSpeed, 0, 2);

            TxtProfileName.Text = _profile.Name;
            TxtProcessName.Text = _profile.ProcessName;
        }

        private void InitControls()
        {
            CustomPanel.Initialize(_customModes, _isDark, _accentHex, _useCustom ? _profile.CustomModeId : null);
            CustomPanel.Changed += RefreshChips;

            CmbLedMode.Items.Clear();
            foreach (var (mode, iconKey) in LedItems)
            {
                CmbLedMode.Items.Add(new ComboBoxItem { Content = BuildLedContent(mode, iconKey), Tag = mode });
            }
            RefreshChips();
        }

        private UIElement BuildLedContent(LedMode mode, string iconKey)
        {
            var path = new System.Windows.Shapes.Path
            {
                Data = (System.Windows.Media.Geometry)FindResource(iconKey),
                StrokeThickness = 1.5,
            };
            path.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty, "TextPrimary");

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Viewbox { Width = 13, Height = 13, Margin = new Thickness(0, 0, 8, 0), Child = path });
            row.Children.Add(new TextBlock { Text = LocalizationManager.GetLedModeName(mode), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        private void CmbLedMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbLedMode.SelectedItem is ComboBoxItem { Tag: LedMode mode }) _led = mode;
        }

        /// <summary>Seçili değerlere göre tüm chip'leri ve özel mod alanını günceller.</summary>
        private void RefreshChips()
        {
            SetChip(BtnPerfSilent, !_useCustom && _perf == PowerMode.Silent);
            SetChip(BtnPerfBalanced, !_useCustom && _perf == PowerMode.Balanced);
            SetChip(BtnPerfTurbo, !_useCustom && _perf == PowerMode.Turbo);
            SetChip(BtnPerfCustom, _useCustom);
            PnlCustom.Visibility = _useCustom ? Visibility.Visible : Visibility.Collapsed;

            SetChip(BtnPlanKeep, _plan == WindowsPowerPlan.Unchanged);
            SetChip(BtnPlanSaver, _plan == WindowsPowerPlan.PowerSaver);
            SetChip(BtnPlanBalanced, _plan == WindowsPowerPlan.Balanced);
            SetChip(BtnPlanHigh, _plan == WindowsPowerPlan.HighPerformance);

            foreach (ComboBoxItem item in CmbLedMode.Items)
            {
                if (item.Tag is LedMode m && m == _led && CmbLedMode.SelectedItem != item)
                    CmbLedMode.SelectedItem = item;
            }

            SetChip(BtnBright0, _brightness == 0);
            SetChip(BtnBright1, _brightness == 1);
            SetChip(BtnBright2, _brightness == 2);

            SetChip(BtnSpeed0, _speed == 0);
            SetChip(BtnSpeed1, _speed == 1);
            SetChip(BtnSpeed2, _speed == 2);
        }

        private static void SetChip(Button button, bool selected) => ChipHelper.SetSelected(button, selected);

        private void BtnPerf_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string tag }) return;
            _useCustom = tag == "Custom";
            if (!_useCustom) _perf = Enum.Parse<PowerMode>(tag);
            RefreshChips();
        }

        private void BtnPlan_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string tag }) return;
            _plan = Enum.Parse<WindowsPowerPlan>(tag);
            RefreshChips();
        }

        private void BtnBright_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string tag }) return;
            _brightness = byte.Parse(tag);
            RefreshChips();
        }

        private void BtnSpeed_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string tag }) return;
            _speed = int.Parse(tag);
            RefreshChips();
        }

        private void PopulateRunningApps()
        {
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    if (!string.IsNullOrEmpty(proc.MainWindowTitle)) names.Add(proc.ProcessName + ".exe");
                }
                catch { }
                finally { proc.Dispose(); }
            }

            CmbRunningApps.Items.Clear();
            foreach (var name in names)
            {
                CmbRunningApps.Items.Add(new ComboBoxItem { Content = name, Tag = name });
            }
        }

        private void CmbRunningApps_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbRunningApps.SelectedItem is not ComboBoxItem { Tag: string exe }) return;
            _browsedAppPath = null;
            TxtProcessName.Text = exe;
            if (string.IsNullOrWhiteSpace(TxtProfileName.Text))
            {
                TxtProfileName.Text = Path.GetFileNameWithoutExtension(exe);
            }
        }

        private void BtnBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = LocalizationManager.ProfileAppLabel,
                Filter = "Uygulamalar (*.exe)|*.exe|Tüm Dosyalar (*.*)|*.*",
                CheckFileExists = true
            };

            if (dlg.ShowDialog() == true)
            {
                string filename = Path.GetFileName(dlg.FileName);
                TxtProcessName.Text = filename;
                _browsedAppPath = dlg.FileName;
                if (string.IsNullOrWhiteSpace(TxtProfileName.Text))
                {
                    TxtProfileName.Text = Path.GetFileNameWithoutExtension(filename);
                }
            }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            string name = TxtProfileName.Text.Trim();
            string exe = TxtProcessName.Text.Trim();

            if (string.IsNullOrWhiteSpace(name))
            {
                MessageBox.Show(LocalizationManager.ProfileNameRequired, "E-Helper", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtProfileName.Focus();
                return;
            }

            if (string.IsNullOrWhiteSpace(exe))
            {
                MessageBox.Show(LocalizationManager.ProfileAppRequired, "E-Helper", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Profil izleyici yalnızca listedeki ilk eşleşmeyi uygular; ikinci profil hiç çalışmazdı.
            var existing = _allProfiles.FirstOrDefault(p => p.Id != _profile.Id && SameApp(p.ProcessName, exe));
            if (existing != null)
            {
                MessageBox.Show(this, LocalizationManager.ProfileAppDuplicate(existing.Name), "E-Helper", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var selectedMode = CustomPanel.Selected;
            if (_useCustom && selectedMode is null)
            {
                MessageBox.Show(LocalizationManager.CustomModeRequired, "E-Helper", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe += ".exe";

            _profile.Name = name;
            _profile.ProcessName = exe;
            if (_browsedAppPath != null) _profile.AppPath = _browsedAppPath;

            _profile.FanProfile = _useCustom ? FanProfile.Custom : FanProfile.FollowMode;
            _profile.CustomModeId = _useCustom ? selectedMode!.Id : null;
            _profile.PowerMode = _useCustom ? selectedMode!.Curve.BasePowerMode : _perf;
            if (selectedMode != null) _profile.CustomFanCurve = selectedMode.Curve.Clone();
            _profile.PowerPlan = _plan;
            _profile.LedMode = _led;
            _profile.LedBrightness = _brightness;
            _profile.CycleSpeed = _speed;

            DialogResult = true;
            Close();
        }

        /// <summary>Profil izleyiciyle aynı karşılaştırma: .exe uzantısı ve büyük/küçük harf önemsizdir.</summary>
        private static bool SameApp(string a, string b) => string.Equals(
            Path.GetFileNameWithoutExtension(a).Trim(), Path.GetFileNameWithoutExtension(b).Trim(), StringComparison.OrdinalIgnoreCase);

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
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
