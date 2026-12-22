using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EHelper.Config;
using EHelper.Core;
using EHelper.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using FontStyles = System.Windows.FontStyles;
using Orientation = System.Windows.Controls.Orientation;
using Path = System.Windows.Shapes.Path;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace EHelper.UI
{
    /// <summary>
    /// Ek Özellikler: Windows güç planı (performans modundan bağımsız), sistem seçenekleri, tuş ataması,
    /// uyku aydınlatması ve hazır uygulama profilleri.
    /// Sol tarafta, ayarlar penceresi gibi açılır.
    /// </summary>
    public partial class ExtrasWindow : Window
    {
        private const string EditIconData = "M3,17.25 L3,21 L6.75,21 L17.81,9.94 L14.06,6.19 L3,17.25 Z M20.71,7.04 L16.96,3.29 L15.13,5.12 L18.88,8.87 L20.71,7.04 Z";
        private const string DeleteIconData = "M6,19 C6,20.1 6.9,21 8,21 L16,21 C17.1,21 18,20.1 18,19 L18,7 L6,7 L6,19 Z M19,4 L15.5,4 L14.5,3 L9.5,3 L8.5,4 L5,4 L5,6 L19,6 L19,4 Z";

        private readonly ConfigManager _config;
        private readonly Action<WindowsPowerPlan> _applyPowerPlan;
        private readonly bool _isDark;
        private readonly string _accentHex;


        public ExtrasWindow(ConfigManager config, bool isDark, string? accentHex, Action<WindowsPowerPlan> applyPowerPlan, ExtraFeatures features)
        {
            InitializeComponent();
            _features = features ?? throw new ArgumentNullException(nameof(features));
            MaxHeight = Math.Min(MaxHeight, SystemParameters.WorkArea.Height - 16);
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _applyPowerPlan = applyPowerPlan ?? throw new ArgumentNullException(nameof(applyPowerPlan));
            _isDark = isDark;
            _accentHex = accentHex ?? "#22D3EE";

            var accent = ThemeHelper.ApplyBasePalette(Resources, isDark, accentHex);
            ThemeHelper.Set(Resources, "AccentCyan", accent);
            ThemeHelper.Set(Resources, "CheckFg", isDark ? ThemeHelper.Rgb(20, 21, 27) : ThemeHelper.Rgb(255, 255, 255));
            ThemeHelper.PublishToApplication(Resources);

            ApplyText();
            RefreshPlan();
            InitializeFeatures();
            RenderProfilesList();
        }

        private void ApplyText()
        {
            Title = LocalizationManager.ExtrasButton;
            TxtExtrasHeader.Text = LocalizationManager.ExtrasHeader;
            BtnClose.ToolTip = LocalizationManager.Close;
            TxtPlanTitle.Text = LocalizationManager.PlanTitle;
            BtnPlanSaver.Content = LocalizationManager.PlanSaver;
            BtnPlanBalanced.Content = LocalizationManager.PlanBalanced;
            BtnPlanHigh.Content = LocalizationManager.PlanHigh;
            TxtProfilesHeader.Text = LocalizationManager.ProfilesTitle;
            TxtProfilesDesc.Text = LocalizationManager.ProfilesDesc;
            BtnAddProfile.Content = LocalizationManager.AddProfileBtn;
        }

        #region Windows güç planı

        /// <summary>
        /// Seçimi Windows'un gerçekte etkin planından alır (ayarlar ile OS planı ayrışmış olabilir).
        /// Tanınmayan bir plansa hiçbir çip seçilmez, başlıkta yalnızca plan adı gösterilir.
        /// </summary>
        private void RefreshPlan()
        {
            var current = WindowsPowerPlanService.GetActive(out string? activeName);
            SetChipSelected(BtnPlanSaver, current == WindowsPowerPlan.PowerSaver);
            SetChipSelected(BtnPlanBalanced, current == WindowsPowerPlan.Balanced);
            SetChipSelected(BtnPlanHigh, current == WindowsPowerPlan.HighPerformance);
            // Tanınan planlarda uygulamanın kendi çevirisi kullanılır; powercfg adı Windows dilinde gelir (ör. "Dengeli").
            // Yalnızca tanınmayan (özel) planlarda Windows'un adı gösterilir.
            string? planName = current == WindowsPowerPlan.Unchanged
                ? activeName
                : LocalizationManager.PlanName(current);
            TxtPlanTitle.Text = string.IsNullOrWhiteSpace(planName)
                ? LocalizationManager.PlanTitle
                : $"{LocalizationManager.PlanTitle}: {planName}";
        }

        private void SetChipSelected(Button button, bool selected)
        {
            button.Background = selected
                ? (Brush)FindResource("AccentColor")
                : (Brush)FindResource("CardHoverBg");
            button.Foreground = selected
                ? (Brush)FindResource("WindowBg")
                : (Brush)FindResource("TextSecondary");
        }

        private void SelectPlan(WindowsPowerPlan plan)
        {
            _config.CurrentSettings.PowerPlan = plan;
            _config.SaveSettings();
            _applyPowerPlan(plan);
            RefreshPlan();
        }

        private void BtnPlanSaver_Click(object sender, RoutedEventArgs e) => SelectPlan(WindowsPowerPlan.PowerSaver);
        private void BtnPlanBalanced_Click(object sender, RoutedEventArgs e) => SelectPlan(WindowsPowerPlan.Balanced);
        private void BtnPlanHigh_Click(object sender, RoutedEventArgs e) => SelectPlan(WindowsPowerPlan.HighPerformance);

        #endregion

        #region Hazır profiller

        /// <summary>Yeni profili doğrudan profil penceresinde oluşturur; ana pencereye geçilmez.</summary>
        private void BtnAddProfile_Click(object sender, RoutedEventArgs e)
        {
            var profile = new AppProfile();
            var win = new ProfileEditWindow(profile, isNew: true, _isDark, _accentHex, _config.CurrentSettings.CustomFanModes);
            PlaceProfileWindow(win);
            if (win.ShowDialog() != true) return;

            _config.CurrentSettings.Profiles.Add(profile);
            _config.SaveSettings();
            RenderProfilesList();
        }

        /// <summary>Profil penceresini Ek Özellikler'in üstüne, ortada ve ekran içinde kalacak şekilde yerleştirir.</summary>
        private void PlaceProfileWindow(Window win)
        {
            win.Owner = this;
            win.WindowStartupLocation = WindowStartupLocation.Manual;
            double width = 540;
            win.Left = Math.Max(SystemParameters.WorkArea.Left, Left + (ActualWidth - width) / 2);

            // Üst kenarı Ek Özellikler'le hizala; pencere yüksekliği ölçüldükten sonra ekranın altından taşmayacak şekilde sınırla.
            double desiredTop = Top;
            win.Top = desiredTop;
            win.Loaded += (_, _) =>
            {
                var work = SystemParameters.WorkArea;
                double maxTop = work.Bottom - win.ActualHeight - 8;
                win.Top = Math.Max(work.Top + 8, Math.Min(desiredTop, maxTop));
            };
        }

        /// <summary>Kart üstünde gösterilen performans modu metni. Özel profil, seçtiği özel modun adını gösterir.</summary>
        private string ProfileModeLabel(AppProfile p)
        {
            if (p.FanProfile != FanProfile.Custom)
                return LocalizationManager.GetPowerModeName(p.PowerMode);

            string? modeName = _config.CurrentSettings.CustomFanModes.FirstOrDefault(m => m.Id == p.CustomModeId)?.Name;
            return $"{LocalizationManager.CustomCardTitle}: {modeName ?? "—"}";
        }

        private void RenderProfilesList()
        {
            PnlProfilesList.Children.Clear();
            var profiles = _config.CurrentSettings.Profiles;

            if (profiles == null || profiles.Count == 0)
            {
                var noProfiles = new TextBlock
                {
                    Text = LocalizationManager.NoProfiles,
                    FontSize = 11,
                    FontStyle = FontStyles.Italic,
                    Margin = new Thickness(0, 4, 0, 0)
                };
                noProfiles.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
                PnlProfilesList.Children.Add(noProfiles);
                return;
            }

            foreach (var p in profiles)
                PnlProfilesList.Children.Add(CreateProfileCard(p));
        }

        private UIElement CreateProfileCard(AppProfile p)
        {
            var border = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6)
            };
            border.SetResourceReference(Border.BackgroundProperty, "CardHoverBg");
            border.SetResourceReference(Border.BorderBrushProperty, "CardBorder");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var infoPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            var titlePanel = new StackPanel { Orientation = Orientation.Horizontal };
            var titleBlock = new TextBlock
            {
                Text = p.Name,
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 300,
            };
            titleBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            titlePanel.Children.Add(titleBlock);

            var badgeBorder = new Border
            {
                CornerRadius = new CornerRadius(3),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            badgeBorder.SetResourceReference(Border.BackgroundProperty, "BadgeBg");
            badgeBorder.SetResourceReference(Border.BorderBrushProperty, "BadgeBorder");
            var badgeText = new TextBlock { Text = p.CleanProcessName, FontSize = 9.5, FontWeight = FontWeights.SemiBold };
            badgeText.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            badgeBorder.Child = badgeText;
            titlePanel.Children.Add(badgeBorder);
            infoPanel.Children.Add(titlePanel);

            // Özet: performans modu, güç planı (varsa), fan eğrisi ve klavye aydınlatması
            var parts = new System.Collections.Generic.List<string>
            {
                $"⚡ {LocalizationManager.SumMode}: {ProfileModeLabel(p)}",
            };
            if (p.PowerPlan != WindowsPowerPlan.Unchanged)
                parts.Add($"🔌 {LocalizationManager.SumPlan}: {LocalizationManager.PlanName(p.PowerPlan)}");

            string brightness = p.LedBrightness switch { 0 => "%0", 1 => "%50", _ => "%100" };
            bool animated = p.LedMode is LedMode.Rainbow or LedMode.Cycle;
            string rgb = $"{LocalizationManager.GetLedModeName(p.LedMode)}, {LocalizationManager.SumBrightness} {brightness}";
            if (animated) rgb += $", {LocalizationManager.SumSpeed} {LocalizationManager.GetSpeedName(p.CycleSpeed)}";
            parts.Add($"🌈 {LocalizationManager.SumRgb}: {rgb}");

            var summaryBlock = new TextBlock
            {
                Text = string.Join("  ·  ", parts),
                FontSize = 10,
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = string.Join("\n", parts),
            };
            summaryBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            infoPanel.Children.Add(summaryBlock);

            Grid.SetColumn(infoPanel, 0);
            grid.Children.Add(infoPanel);

            var actionsPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var btnEdit = CreateIconButton(EditIconData, LocalizationManager.EditProfileTooltip, new Thickness(0, 0, 4, 0));
            btnEdit.Click += (s, e) =>
            {
                var editWin = new ProfileEditWindow(p, isNew: false, _isDark, _accentHex, _config.CurrentSettings.CustomFanModes);
                PlaceProfileWindow(editWin);
                if (editWin.ShowDialog() == true)
                {
                    _config.SaveSettings();
                    RenderProfilesList();
                }
            };
            actionsPanel.Children.Add(btnEdit);

            var btnDelete = CreateIconButton(DeleteIconData, LocalizationManager.DeleteProfileTooltip, new Thickness(0));
            btnDelete.Click += (s, e) =>
            {
                _config.CurrentSettings.Profiles.Remove(p);
                _config.SaveSettings();
                RenderProfilesList();
            };
            actionsPanel.Children.Add(btnDelete);

            Grid.SetColumn(actionsPanel, 1);
            grid.Children.Add(actionsPanel);

            border.Child = grid;
            return border;
        }

        private Button CreateIconButton(string pathData, string tooltip, Thickness margin)
        {
            var icon = new Path
            {
                Data = Geometry.Parse(pathData),
                Stretch = Stretch.Uniform,
                Width = 11,
                Height = 11
            };
            icon.SetResourceReference(Path.FillProperty, "TextSecondary");

            return new Button
            {
                Content = icon,
                ToolTip = tooltip,
                Style = (Style)Resources["MiniIconBtnStyle"],
                Margin = margin
            };
        }

        #endregion

        private void BtnExtrasClose_Click(object sender, RoutedEventArgs e) => Close();

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }
    }
}
