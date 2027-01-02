using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using EHelper.Config;
using EHelper.Core;
using EHelper.Hardware.Casper;
using EHelper.Hardware.Simulation;
using EHelper.Services;
using EHelper.UI;

using Button = System.Windows.Controls.Button;
using MediaColor = System.Windows.Media.Color;
using MessageBox = System.Windows.MessageBox;
using Brushes = System.Windows.Media.Brushes;
using Brush = System.Windows.Media.Brush;

namespace EHelper
{
    public partial class MainWindow : Window
    {
        private readonly IHardwareProvider _bridge;
        private readonly ConfigManager _config;
        private readonly HardwareMonitorService _monitor;
        private readonly FanCurveController _fanCurve;

        // Live power + lighting state (also used as the template when capturing profiles)
        private readonly AppProfile _state = new();

        // Active 3-zone selection (0: Left, 1: Center, 2: Right)
        private int _activeZoneIndex = 0;

        private bool _isDarkTheme;

        private CancellationTokenSource? _animCts;
        private System.Threading.Tasks.Task? _animTask;

        private bool _isInitialized;
        private volatile bool _isEffectivelyVisible;
        private UpdateCheckResult? _latestUpdateResult;
        private bool _isUpdating;

        /// <summary>Thread-safe visibility flag (false when hidden to tray OR minimized).</summary>
        internal bool IsEffectivelyVisible => _isEffectivelyVisible;

        private string? _activeProfileName;
        private AppProfile? _snapshotBeforeProfile;

        private readonly KeyboardIdleWatcherService _idleWatcher;

        public MainWindow(IHardwareProvider bridge, ConfigManager config, HardwareMonitorService monitor, FanCurveController fanCurve)
        {
            _bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
            _fanCurve = fanCurve ?? throw new ArgumentNullException(nameof(fanCurve));

            _idleWatcher = new KeyboardIdleWatcherService(_config.CurrentSettings.KeyboardIdleTimeoutSeconds);
            _idleWatcher.IdleStateChanged += isIdle =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    if (isIdle)
                    {
                        // Keyboard sleep: turn off backlight without clearing user settings
                        StopActiveAnimation();
                        _bridge.TurnOffAllLights();
                    }
                    else
                    {
                        // Wake up: resume active lighting mode, speed, and brightness
                        ApplyLedHardwareOnly();
                    }
                });
            };

            InitializeComponent();

            IsVisibleChanged += (_, _) => _isEffectivelyVisible = IsVisible && WindowState != WindowState.Minimized;
            StateChanged += (_, _) => _isEffectivelyVisible = IsVisible && WindowState != WindowState.Minimized;

            Loaded += (s, e) => PositionBottomRight();
            ContentRendered += (s, e) => PositionBottomRight();

            ApplyInitialState();
            _isInitialized = true;
            StartHardwareSync();

            SubscribeTelemetry();
            InitializeExtras();
            InitializeDisplaySections();
            TriggerBackgroundUpdateCheck();
        }

        private void ApplyInitialState()
        {
            var s = _config.CurrentSettings;
            s.CopyLightingTo(_state);
            // Açılışta her zaman hazır performans modunun eğrisi kullanılır; özel eğri yalnızca profillerde kalıcıdır.
            _state.FanProfile = FanProfile.FollowMode;
            _state.CustomFanCurve ??= s.CustomFanCurve;
            s.FanProfile = FanProfile.FollowMode;
            _state.LedBrightness = Math.Min(s.LedBrightness, (byte)2);
            _state.CycleSpeed = Math.Clamp(s.CycleSpeed, 0, 2);

            _isDarkTheme = s.IsDarkTheme;

            if (_state.LedMode == LedMode.Off)
            {
                _state.LedMode = LedMode.Static;
                _state.LedBrightness = 0;
            }

            // Load Language
            LocalizationManager.CurrentLanguage = s.Language ?? "TR";

            // Apply Theme & Localization
            ApplyTheme(_isDarkTheme);
            ApplyLocalization();

            // Version Pill
            TxtAppVersionPill.Text = $"v{UpdateService.CurrentVersion}";

            // UI Initial Values (power/brightness/speed/LED mode/sleep UI are refreshed by ApplyTheme & ApplyLocalization)
            TxtModelBadge.Text = _bridge.DeviceModel;
            UpdateColorSwatches();

            // Initial System Metrics query
            UpdateSystemResourcesUI();

            // One-time startup working set trim (flushes initial WPF startup bloat).
            System.Threading.Tasks.Task.Run(async () =>
            {
                await System.Threading.Tasks.Task.Delay(1500);
                MemoryOptimizer.TrimMemory();
            });
        }

        /// <summary>
        /// Pushes the saved power mode and lighting to the EC. Runs after <see cref="_isInitialized"/> is set,
        /// otherwise ApplyLedHardwareOnly() would skip the immediate push.
        /// Nothing is saved here: a profile may already be active, and its colors must not become the user's own.
        /// </summary>
        private void StartHardwareSync()
        {
            // Initial push to hardware asynchronously in background (0ms UI startup delay)
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    // Uygulama açılırken genel Windows güç planı (ayarlarda seçiliyse) uygulanır; performans modundan bağımsızdır.
                    WindowsPowerPlanService.Apply(_config.CurrentSettings.PowerPlan);
                    PushPowerModeToHardware();
                    ApplyLedHardwareOnly();
                }
                catch { }
            });

            // Gaming laptop EC / BIOS post-boot synchronization:
            // Laptop EC firmware often resets state 1-3 seconds after Windows logon.
            // Re-applying settings ensures preservation across reboots.
            System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    await System.Threading.Tasks.Task.Delay(1500);
                    await Dispatcher.InvokeAsync(() =>
                    {
                        PushPowerModeToHardware();
                        ApplyLedHardwareOnly();
                    });

                    await System.Threading.Tasks.Task.Delay(3500);
                    await Dispatcher.InvokeAsync(ApplyLedHardwareOnly);
                }
                catch { }
            });
        }

        private void SubscribeTelemetry()
        {
            _monitor.TelemetryUpdated += telemetry =>
            {
                Diagnostics.Mark("telemetry", telemetry.IsAvailable, "telemetri okunamadı");

                // Zero UI overhead when minimized/hidden in tray
                if (!_isEffectivelyVisible) return;

                // Gather RAM/SSD/CPU%/GPU% on the polling thread (never block the WPF UI thread).
                SystemResourceTelemetry? metrics = null;
                try { metrics = SystemResourceMonitor.GetMetrics(); } catch { }

                Dispatcher.InvokeAsync(() =>
                {
                    UpdateTelemetryUI(telemetry);
                    if (metrics is not null)
                    {
                        ApplySystemResourcesUI(metrics);
                    }
                });
            };
        }

        private static void SetTextIfChanged(TextBlock? tb, string text)
        {
            if (tb != null && tb.Text != text)
            {
                tb.Text = text;
            }
        }

        private void UpdateTelemetryUI(HardwareTelemetry t)
        {
            if (!t.IsAvailable)
            {
                SetTextIfChanged(TxtCpuTemp, "--");
                SetTextIfChanged(TxtGpuTemp, "--");
                SetTextIfChanged(TxtCpuRpm, "0 RPM");
                SetTextIfChanged(TxtGpuRpm, "0 RPM");
                return;
            }

            SetTextIfChanged(TxtCpuTemp, t.CpuTemperature > 0 ? $"{t.CpuTemperature}" : "--");
            SetTextIfChanged(TxtGpuTemp, t.GpuTemperature > 0 ? $"{t.GpuTemperature}" : "--");

            SetTextIfChanged(TxtCpuRpm, t.CpuFanRpm > 0 ? $"{t.CpuFanRpm} RPM" : "0 RPM");
            SetTextIfChanged(TxtGpuRpm, t.GpuFanRpm > 0 ? $"{t.GpuFanRpm} RPM" : "-- RPM");
        }

        private void UpdateSystemResourcesUI()
        {
            try
            {
                ApplySystemResourcesUI(SystemResourceMonitor.GetMetrics());
            }
            catch { }
        }

        private void ApplySystemResourcesUI(SystemResourceTelemetry metrics)
        {
            try
            {
                // CPU & GPU usage percent
                SetTextIfChanged(TxtCpuUsagePercent, $"{metrics.CpuUsagePercent}%");
                SetTextIfChanged(TxtGpuUsagePercent, $"{metrics.GpuUsagePercent}%");

                // Model labels (if detected)
                if (!string.IsNullOrWhiteSpace(metrics.CpuName))
                {
                    SetTextIfChanged(TxtCpuModel, metrics.CpuName);
                }
                if (!string.IsNullOrWhiteSpace(metrics.GpuName))
                {
                    SetTextIfChanged(TxtGpuModel, metrics.GpuName);
                }

                // RAM metrics
                SetTextIfChanged(TxtRamPercent, $"{metrics.RamPercent}%");
                SetTextIfChanged(TxtRamUsage, $"•  {metrics.RamUsedGb:F1} / {metrics.RamTotalGb:F0} GB");
                PbRamUsage.Value = metrics.RamPercent;

                // SSD metrics
                SetTextIfChanged(TxtSsdPercent, $"{metrics.SsdPercent}%");
                string ssdText = metrics.SsdTotalGb >= 1000 
                    ? $"•  {metrics.SsdUsedGb / 1024.0:F1} / {metrics.SsdTotalGb / 1024.0:F1} TB" 
                    : $"•  {metrics.SsdUsedGb:F0} / {metrics.SsdTotalGb:F0} GB";
                SetTextIfChanged(TxtSsdUsage, ssdText);
                PbSsdUsage.Value = metrics.SsdPercent;
            }
            catch { }
        }

        #region Flyout & Auto-Hide & Memory Trim

        public void PositionBottomRight()
        {
            var workArea = SystemParameters.WorkArea;
            // Küçük ekranlarda ek bölümler taşmasın: içerik kaydırılır.
            MaxHeight = workArea.Height - 16;
            double w = !double.IsNaN(Width) && Width > 0 ? Width : (ActualWidth > 0 ? ActualWidth : 435);
            
            if (ActualHeight <= 0)
            {
                Measure(new System.Windows.Size(w, double.PositiveInfinity));
            }
            double h = ActualHeight > 0 ? ActualHeight : (DesiredSize.Height > 0 ? DesiredSize.Height : 660);

            Left = Math.Max(workArea.Left + 8, workArea.Right - w - 8);
            Top = Math.Max(workArea.Top + 8, workArea.Bottom - h - 8);
        }

        private bool _toggling;
        private long _openedAt;

        /// <summary>
        /// Pencereyi açar ya da gizler. Pencere yaratılırken Windows bekleyen tıklamaları işleyebilir; iç içe ikinci bir
        /// Show() hata verir, bu yüzden yok sayılır. Açılıştan hemen sonraki tıklamalar da pencereyi geri kapatmaz.
        /// </summary>
        public void ToggleFlyout()
        {
            if (_toggling) return;
            _toggling = true;
            try
            {
                if (!IsVisible) OpenFlyout();
                else if (Environment.TickCount64 - _openedAt > System.Windows.Forms.SystemInformation.DoubleClickTime) HideFlyout();
            }
            finally
            {
                _toggling = false;
            }
        }

        private void HideFlyout()
        {
            Hide();
            System.Threading.Tasks.Task.Run(MemoryOptimizer.TrimMemory);
        }

        private void OpenFlyout()
        {
            UpdateSystemResourcesUI();
            RefreshGpuSection();
            RefreshDisplaySection(applyAuto: false);
            Show();
            PositionBottomRight();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(PositionBottomRight));
            Activate();
            Focus();
            long openedAt = Environment.TickCount64;
            _openedAt = openedAt;

            // Trim working set once a few seconds after opening (GC-free so UI stays smooth).
            System.Threading.Tasks.Task.Run(async () =>
            {
                await System.Threading.Tasks.Task.Delay(2500);
                if (_isEffectivelyVisible && _openedAt == openedAt)
                {
                    MemoryOptimizer.TrimWorkingSet();
                }
            });
        }

        protected override void OnClosed(EventArgs e)
        {
            StopActiveAnimation();
            RestorePlanBeforeProfile(); // profil etkinken çıkılırsa plan geride kalmasın
            _idleWatcher?.Dispose();
            DisposeDisplaySections();
            DisposeExtras();
            base.OnClosed(e);
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
            System.Threading.Tasks.Task.Run(MemoryOptimizer.TrimMemory);
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Hide();
            System.Threading.Tasks.Task.Run(MemoryOptimizer.TrimMemory);
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        #endregion

        #region Power Modes

        private void BtnPowerOffice_Click(object sender, RoutedEventArgs e) => SetPowerMode(PowerMode.Silent);

        private void BtnPowerGaming_Click(object sender, RoutedEventArgs e) => SetPowerMode(PowerMode.Balanced);

        private void BtnPowerTurbo_Click(object sender, RoutedEventArgs e) => SetPowerMode(PowerMode.Turbo);

        private void SetPowerMode(PowerMode mode)
        {
            _state.PowerMode = mode;
            // Performans modu fan eğrisini moda bağlar. Windows güç planına dokunmaz: ikisi bağımsızdır.
            _state.FanProfile = FanProfile.FollowMode;
            _config.CurrentSettings.FanProfile = FanProfile.FollowMode;
            _config.CurrentSettings.ActiveCustomModeId = null;
            Diagnostics.Record("power_mode", new Dictionary<string, object?> { ["mode"] = mode.ToString() });
            UpdatePowerModeButtonsUI();
            PushPowerModeToHardware();
            UpdateFanProfileUI();

            _config.CurrentSettings.PowerMode = mode;
            _config.SaveSettings();
        }

        /// <summary>
        /// Applies the current performance mode and fan curve to the hardware. Does not touch the UI, so it is safe on
        /// background threads. Windows power plans are not changed here.
        /// </summary>
        private void PushPowerModeToHardware()
        {
            bool modeOk = _bridge.SetPowerMode(_state.PowerMode);
            Diagnostics.Mark("power_mode_write", modeOk, modeOk ? null : $"SetPowerMode({_state.PowerMode}) başarısız");
            ApplyFanCurve();
        }

        /// <summary>Seçili fan profiline (moda bağlı ya da özel) göre eğriyi EC denetleyicisine verir. UI'a dokunmaz.</summary>
        private void ApplyFanCurve()
        {
            _fanCurve.SetEnabled(true); // Özel fan modu uygulanınca eğri kendiliğinden çalışır; ayrı bir anahtar yok.
            _fanCurve.SetCurve(FanCurve.Resolve(_state.FanProfile, _state.PowerMode, _state.CustomFanCurve));
            Diagnostics.Record("fan_curve", new Dictionary<string, object?>
            {
                ["profile"] = _state.FanProfile.ToString(),
                ["mode"] = _state.PowerMode.ToString(),
            });
        }

        /// <summary>"Özel" kartı: fan eğrisi editörünü açar. Güç modunu değiştirmez.</summary>
        private void BtnPowerCustom_Click(object sender, RoutedEventArgs e)
        {
            var s = _config.CurrentSettings;
            var window = new CustomModesWindow(s.CustomFanModes, _isDarkTheme, s.ThemeAccentColor,
                _state.FanProfile == FanProfile.Custom ? s.ActiveCustomModeId : null)
            {
                Owner = this,
            };
            WindowPlacement.AttachBeside(window);
            window.ShowDialog();

            // Oluşturulan/düzenlenen/silinen modlar her kapanışta kaydedilir.
            _config.SaveSettings();

            if (window.AppliedMode is { } mode)
            {
                ApplyCustomMode(mode);
            }
            else if (_state.FanProfile == FanProfile.Custom &&
                     (s.ActiveCustomModeId is null || s.CustomFanModes.All(m => m.Id != s.ActiveCustomModeId)))
            {
                // Aktif özel mod silindi: varsayılan olarak Dengeli moda dön.
                SetPowerMode(PowerMode.Balanced);
            }
            UpdatePowerModeButtonsUI();
            UpdateFanProfileUI();
        }

        /// <summary>Özel fan modunu şimdi uygular. Performans modu, eğri ve fan kontrolü o modun değerlerine geçer.</summary>
        private void ApplyCustomMode(CustomFanMode mode)
        {
            var s = _config.CurrentSettings;
            var curve = mode.Curve.Clone();
            _state.CustomFanCurve = curve;
            _state.FanProfile = FanProfile.Custom;
            _state.PowerMode = curve.BasePowerMode;
            s.PowerMode = curve.BasePowerMode;
            s.CustomFanCurve = curve.Clone();
            s.FanProfile = FanProfile.Custom;
            s.ActiveCustomModeId = mode.Id;
            _config.SaveSettings();
            PushPowerModeToHardware();
        }

        /// <summary>Ek Özellikler penceresini ana pencerenin soluna açar. Profil işlemleri o pencere içinde yapılır.</summary>
        private void BtnExtras_Click(object sender, RoutedEventArgs e)
        {
            var extras = new ExtrasWindow(_config, _isDarkTheme, _config.CurrentSettings.ThemeAccentColor, ApplyWindowsPowerPlan, _extras)
            {
                Owner = this
            };
            extras.ShowGpuOptions = _gpuReading is not null;
            extras.TopmostChanged += () => Topmost = _config.CurrentSettings.KeepWindowOnTop;
            extras.NvidiaServicesChanged += ApplyNvidiaServices;
            WindowPlacement.AttachBeside(extras);
            extras.ShowDialog();
        }

        /// <summary>Windows güç planını uygular. Performans modundan bağımsızdır.</summary>
        private void ApplyWindowsPowerPlan(WindowsPowerPlan plan)
        {
            _state.PowerPlan = plan;
            // Profil çalışırken elle seçilen plan, uygulama kapanınca eskisiyle değiştirilmez.
            _planBeforeProfile = null;
            if (_snapshotBeforeProfile != null) _snapshotBeforeProfile.PowerPlan = plan;
            WindowsPowerPlanService.Apply(plan);
            Diagnostics.Record("windows_power_plan", new Dictionary<string, object?> { ["plan"] = plan.ToString() });
        }

        private void UpdateFanProfileUI()
        {
            // "Özel" kartı, özel eğri seçiliyken seçili görünür (güç modu değişmez).
            ApplyPowerCardState(BtnPowerCustom, new System.Windows.Shapes.Path(), TxtPowerCustomTitle, TxtPowerCustomSub,
                _state.FanProfile == FanProfile.Custom, isStroke: false);
        }

        private void UpdatePowerModeButtonsUI()
        {
            // Özel fan profili seçiliyken hazır modların hiçbiri seçili görünmez.
            bool custom = _state.FanProfile == FanProfile.Custom;
            ApplyPowerCardState(BtnPowerOffice, IconPowerOffice, TxtPowerOfficeTitle, TxtPowerOfficeSub, !custom && _state.PowerMode == PowerMode.Silent, isStroke: true);
            ApplyPowerCardState(BtnPowerGaming, IconPowerGaming, TxtPowerGamingTitle, TxtPowerGamingSub, !custom && _state.PowerMode == PowerMode.Balanced, isStroke: true);
            ApplyPowerCardState(BtnPowerTurbo, IconPowerTurbo, TxtPowerTurboTitle, TxtPowerTurboSub, !custom && _state.PowerMode == PowerMode.Turbo, isStroke: false);
        }

        private void ApplyPowerCardState(Button? btn, System.Windows.Shapes.Path? icon, TextBlock? title, TextBlock? sub, bool isActive, bool isStroke)
        {
            if (btn == null || icon == null || title == null || sub == null) return;

            var iconProperty = isStroke ? System.Windows.Shapes.Path.StrokeProperty : System.Windows.Shapes.Path.FillProperty;

            btn.SetResourceReference(Button.BackgroundProperty, isActive ? "CardActiveBg" : "CardBg");
            btn.SetResourceReference(Button.BorderBrushProperty, isActive ? "CardActiveBorder" : "CardBorder");
            icon.SetResourceReference(iconProperty, isActive ? "TextPrimary" : "TextMuted");
            title.SetResourceReference(TextBlock.ForegroundProperty, isActive ? "TextPrimary" : "TextSecondary");
            title.FontWeight = isActive ? FontWeights.Bold : FontWeights.SemiBold;
            sub.SetResourceReference(TextBlock.ForegroundProperty, isActive ? "TextPrimary" : "TextMuted");
        }

        #endregion

        #region RGB Keyboard Control

        /// <summary>Cycle (Spectrum) and Rainbow are software-animated by E-Helper.</summary>
        private bool IsAnimatedMode => _state.LedMode is LedMode.Cycle or LedMode.Rainbow;

        private void CmbLedMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitialized || CmbLedMode.SelectedItem is not ComboBoxItem item) return;

            string tag = item.Tag?.ToString() ?? "Static";
            LedMode newMode = tag switch
            {
                "Breathing" => LedMode.Breathing,
                "ColorfulCycle" => LedMode.ColorfulCycle,
                "Cycle" => LedMode.Cycle,
                "Rainbow" => LedMode.Rainbow,
                "TripleZone" => LedMode.TripleZone,
                _ => LedMode.Static
            };

            SetLedMode(newMode);
        }

        private void SetLedMode(LedMode mode)
        {
            _state.LedMode = mode;

            // Aydınlatma 0 ise kullanıcı mod seçtiğinde otomatik olarak %100 seviyesine (2) aç
            if (_state.LedBrightness == 0)
            {
                _state.LedBrightness = 2;
                HighlightBrightnessButtons(_state.LedBrightness);
            }

            UpdateLedModeButtonsUI();
            UpdateColorSwatches();
            ApplyLedSettings();
        }

        private void UpdateLedModeButtonsUI()
        {
            // Sync ComboBox selection
            if (CmbLedMode != null)
            {
                string targetTag = _state.LedMode switch
                {
                    LedMode.Breathing => "Breathing",
                    LedMode.ColorfulCycle => "ColorfulCycle",
                    LedMode.Cycle => "Cycle",
                    LedMode.Rainbow => "Rainbow",
                    LedMode.TripleZone => "TripleZone",
                    _ => "Static"
                };

                for (int i = 0; i < CmbLedMode.Items.Count; i++)
                {
                    if (CmbLedMode.Items[i] is ComboBoxItem item && item.Tag?.ToString() == targetTag)
                    {
                        if (CmbLedMode.SelectedIndex != i)
                        {
                            CmbLedMode.SelectedIndex = i;
                        }
                        break;
                    }
                }
            }

            // Configure dynamic right column: speed (animated) / zone colors (3-zone) / single color (Static, Breathing, Dynamic)
            bool isAnimated = IsAnimatedMode;
            bool isTripleZone = !isAnimated && _state.LedMode == LedMode.TripleZone;
            bool isSingleColor = !isAnimated && !isTripleZone;

            GridSpeedSelector.Visibility = isAnimated ? Visibility.Visible : Visibility.Collapsed;
            GridTripleZoneSelector.Visibility = isTripleZone ? Visibility.Visible : Visibility.Collapsed;
            GridSingleColorSelector.Visibility = isSingleColor ? Visibility.Visible : Visibility.Collapsed;

            if (isAnimated)
            {
                TxtDynamicControlTitle.Text = LocalizationManager.CycleSpeedTitle;
                HighlightSpeedButtons(_state.CycleSpeed);
            }
            else if (isTripleZone)
            {
                TxtDynamicControlTitle.Text = LocalizationManager.ZoneColorsTitle;
                UpdateTripleZoneSwatches();
            }
            else
            {
                TxtDynamicControlTitle.Text = LocalizationManager.ColorLabel;
                UpdateSingleColorSwatch();
            }
        }

        #region Segmented Buttons (Brightness & Speed)

        private void BtnBright0_Click(object sender, RoutedEventArgs e) => SetBrightness(0);

        private void BtnBright50_Click(object sender, RoutedEventArgs e) => SetBrightness(1);

        private void BtnBright100_Click(object sender, RoutedEventArgs e) => SetBrightness(2);

        private void SetBrightness(byte level)
        {
            _state.LedBrightness = level;
            HighlightBrightnessButtons(_state.LedBrightness);
            ApplyLedSettings();
        }

        private void HighlightBrightnessButtons(byte level)
        {
            SetSegmentActive(BtnBright0, level == 0);
            SetSegmentActive(BtnBright50, level == 1);
            SetSegmentActive(BtnBright100, level == 2);
        }

        private void BtnSpeedSlow_Click(object sender, RoutedEventArgs e) => SetCycleSpeed(0);

        private void BtnSpeedMedium_Click(object sender, RoutedEventArgs e) => SetCycleSpeed(1);

        private void BtnSpeedFast_Click(object sender, RoutedEventArgs e) => SetCycleSpeed(2);

        private void SetCycleSpeed(int speed)
        {
            _state.CycleSpeed = Math.Clamp(speed, 0, 2);
            HighlightSpeedButtons(_state.CycleSpeed);

            _config.CurrentSettings.CycleSpeed = _state.CycleSpeed;
            _config.SaveSettings();

            if (IsAnimatedMode)
            {
                StartActiveAnimation();
            }
        }

        private void HighlightSpeedButtons(int speed)
        {
            SetSegmentActive(BtnSpeedSlow, speed == 0);
            SetSegmentActive(BtnSpeedMedium, speed == 1);
            SetSegmentActive(BtnSpeedFast, speed == 2);
        }

        private void SetSegmentActive(Button? btn, bool isActive)
        {
            if (btn == null) return;
            btn.SetResourceReference(Button.BackgroundProperty, isActive ? "SegmentActiveBg" : "SegmentBg");
            btn.SetResourceReference(Button.BorderBrushProperty, isActive ? "SegmentActiveBorder" : "SegmentBorder");
            btn.SetResourceReference(Button.ForegroundProperty, isActive ? "TextPrimary" : "TextMuted");
            btn.FontWeight = isActive ? FontWeights.Bold : FontWeights.Normal;
        }

        #endregion

        #region Color Picker & Zone Handlers

        private void BtnOpenColorPicker_Click(object sender, RoutedEventArgs e) => OpenColorPickerForCurrentZone();

        private void BtnZoneLeft_Click(object sender, RoutedEventArgs e) => SelectZoneAndPickColor(0);

        private void BtnZoneCenter_Click(object sender, RoutedEventArgs e) => SelectZoneAndPickColor(1);

        private void BtnZoneRight_Click(object sender, RoutedEventArgs e) => SelectZoneAndPickColor(2);

        private void SelectZoneAndPickColor(int zoneIndex)
        {
            _activeZoneIndex = zoneIndex;
            HighlightZoneButtons();
            OpenColorPickerForCurrentZone();
        }

        private (byte r, byte g, byte b) GetZoneColor(int zoneIndex) => zoneIndex switch
        {
            0 => _state.ZoneLeft,
            1 => _state.ZoneCenter,
            _ => _state.ZoneRight
        };

        private void SetZoneColor(int zoneIndex, (byte r, byte g, byte b) color)
        {
            switch (zoneIndex)
            {
                case 0: _state.ZoneLeft = color; break;
                case 1: _state.ZoneCenter = color; break;
                default: _state.ZoneRight = color; break;
            }
        }

        private void HighlightZoneButtons()
        {
            SetSegmentActive(BtnZoneLeft, _activeZoneIndex == 0);
            SetSegmentActive(BtnZoneCenter, _activeZoneIndex == 1);
            SetSegmentActive(BtnZoneRight, _activeZoneIndex == 2);
        }

        private void OpenColorPickerForCurrentZone()
        {
            var (initR, initG, initB) = _state.LedMode == LedMode.TripleZone ? GetZoneColor(_activeZoneIndex) : _state.Color;

            var picker = new ColorPickerWindow(initR, initG, initB)
            {
                Owner = this
            };
            WindowPlacement.AttachBeside(picker);

            // Donanım WMI/EC haberleşmesini arka plan iş parçacığına taşıyıp UI akıcılığını koruyoruz
            (byte R, byte G, byte B)? pendingColor = null;
            int isSendingHardware = 0;

            void ScheduleHardwarePreview((byte R, byte G, byte B) rgb)
            {
                pendingColor = rgb;
                if (Interlocked.CompareExchange(ref isSendingHardware, 1, 0) == 0)
                {
                    System.Threading.Tasks.Task.Run(async () =>
                    {
                        try
                        {
                            while (pendingColor.HasValue)
                            {
                                var current = pendingColor.Value;
                                pendingColor = null;

                                if (_state.LedBrightness > 0)
                                {
                                    if (_state.LedMode is LedMode.Static or LedMode.Breathing)
                                    {
                                        _bridge.SetAllKeyboardLed(_state.LedMode, _state.LedBrightness, current.R, current.G, current.B);
                                    }
                                    else if (_state.LedMode == LedMode.TripleZone)
                                    {
                                        var left = _activeZoneIndex == 0 ? current : _state.ZoneLeft;
                                        var center = _activeZoneIndex == 1 ? current : _state.ZoneCenter;
                                        var right = _activeZoneIndex == 2 ? current : _state.ZoneRight;
                                        _bridge.SetKeyboardTripleZone(_state.LedBrightness, left, center, right);
                                    }
                                }

                                await System.Threading.Tasks.Task.Delay(60);
                            }
                        }
                        catch { }
                        finally
                        {
                            Interlocked.Exchange(ref isSendingHardware, 0);
                            if (pendingColor.HasValue)
                            {
                                ScheduleHardwarePreview(pendingColor.Value);
                            }
                        }
                    });
                }
            }

            picker.ColorPreviewChanged += (r, g, b) => ScheduleHardwarePreview((r, g, b));

            if (picker.ShowDialog() == true)
            {
                SetRgbColor(picker.SelectedRed, picker.SelectedGreen, picker.SelectedBlue);
            }
            else
            {
                ApplyLedSettings();
            }
        }

        private void SetRgbColor(byte r, byte g, byte b)
        {
            if (_state.LedMode == LedMode.TripleZone)
            {
                SetZoneColor(_activeZoneIndex, (r, g, b));
                UpdateTripleZoneSwatches();
            }
            else
            {
                _state.Color = (r, g, b);
                UpdateSingleColorSwatch();
            }

            ApplyLedSettings();
        }

        private void UpdateColorSwatches()
        {
            UpdateSingleColorSwatch();
            UpdateTripleZoneSwatches();
        }

        private void UpdateSingleColorSwatch()
        {
            EllipseSingleColor.Fill = ToBrush(_state.Color);
            TxtSingleColorHex.Text = $"#{_state.Red:X2}{_state.Green:X2}{_state.Blue:X2}";
        }

        private void UpdateTripleZoneSwatches()
        {
            EllipseZoneLeft.Fill = ToBrush(_state.ZoneLeft);
            EllipseZoneCenter.Fill = ToBrush(_state.ZoneCenter);
            EllipseZoneRight.Fill = ToBrush(_state.ZoneRight);
            HighlightZoneButtons();
        }

        private static SolidColorBrush ToBrush((byte r, byte g, byte b) c) => new(MediaColor.FromRgb(c.r, c.g, c.b));

        private void ApplyLedHardwareOnly()
        {
            if (!_isInitialized) return;

            if (_state.LedBrightness == 0)
            {
                StopActiveAnimation();
                _bridge.TurnOffAllLights();
            }
            else if (IsAnimatedMode)
            {
                StartActiveAnimation();
            }
            else
            {
                StopActiveAnimation();
                if (_state.LedMode == LedMode.TripleZone)
                {
                    _bridge.SetKeyboardTripleZone(_state.LedBrightness, _state.ZoneLeft, _state.ZoneCenter, _state.ZoneRight);
                }
                else
                {
                    _bridge.SetAllKeyboardLed(_state.LedMode, _state.LedBrightness, _state.Red, _state.Green, _state.Blue);
                }
            }
        }

        private void ApplyLedSettings()
        {
            if (!_isInitialized) return;

            _idleWatcher.ResetWake();
            ApplyLedHardwareOnly();

            // Persist lighting only (power mode and cycle speed are saved by their own handlers)
            _state.CopyLightingTo(_config.CurrentSettings, includePowerAndSpeed: false);
            _config.SaveSettings();
        }

        private void StartActiveAnimation()
        {
            StopActiveAnimation();

            if (_state.LedBrightness == 0 || !IsAnimatedMode)
            {
                return;
            }

            var cts = new CancellationTokenSource();
            var token = cts.Token;
            _animCts = cts;

            _animTask = System.Threading.Tasks.Task.Run(() => RunAnimationAsync(token), token);
        }

        // ---------------------------------------------------------------------------------------------------
        // Spectrum / Rainbow animation
        //
        // Hardware facts (measured on a G770) that shape this loop:
        //  * One LED write (WMI -> ACPI -> EC) takes ~55-80 ms whatever its content and keeps the EC busy for
        //    that long. The rests below cap this at roughly 40% of the time when idle (~6 writes/s; ~55% at Fast) and roughly
        //    12% while the user is active (~2 writes/s), at the cost of a less smooth animation.
        //  * The laptop keyboard is served by the same EC. Writing back-to-back starves it and typing lags,
        //    so the loop rests after every write, and rests longer while the user is typing or using the mouse.
        //  * Colours follow the wall clock, not a per-frame step, so the speed does not change when a write
        //    happens to take longer.
        // ---------------------------------------------------------------------------------------------------

        private double _animHue; // kept across restarts: changing speed or brightness does not snap back to red

        private const int AnimRestIdleMs = 100;
        private const int AnimRestIdleFastMs = 60;       // Fast needs more writes to move quickly without visible steps
        private const int AnimRestActiveMs = 500;
        private const uint AnimActiveInputMs = 2500;     // input this recent = user is active; spans pauses while typing
        private const double AnimMaxDtSeconds = 0.8;     // after a stall, do not jump a whole colour sector
        private const double RainbowZoneSpacing = 50.0;  // hue difference between neighbouring zones
        private const double RainbowMinLuma = 0.35;      // lift dark rainbow colours (blue, red, purple) to this

        // Degrees of hue per second. Spectrum is one write per frame (~6 frames/s idle), Rainbow three (~2 frames/s).
        private static double SpectrumDegreesPerSecond(int speed) => speed switch { 1 => 25.0, 2 => 45.0, _ => 10.0 };
        private static double RainbowDegreesPerSecond(int speed) => speed switch { 1 => 30.0, 2 => 45.0, _ => 10.0 };

        // Largest hue change per write, in degrees. When writes are spaced out (user active, slow EC) the animation
        // slows down instead of jumping. Rainbow zones get every third write, so a zone moves 3x this per update.
        private static double SpectrumMaxDegreesPerWrite(int speed) => speed switch { 1 => 5.0, 2 => 8.0, _ => 3.0 };
        private static double RainbowMaxDegreesPerWrite(int speed) => speed switch { 1 => 4.0, 2 => 4.0, _ => 3.0 };

        /// <summary>
        /// Full-saturation hue; colours darker than <see cref="RainbowMinLuma"/> are mixed with white so the
        /// blue part of the wave does not look like a zone switching off.
        /// </summary>
        private static (byte R, byte G, byte B) RainbowColor(double hue)
        {
            var (r, g, b) = ThemeHelper.HsvToRgb(((hue % 360.0) + 360.0) % 360.0, 1.0, 1.0);
            double luma = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
            if (luma >= RainbowMinLuma) return (r, g, b);

            double w = (RainbowMinLuma - luma) / (1.0 - luma);
            byte Lift(byte v) => (byte)Math.Round(v + w * (255 - v));
            return (Lift(r), Lift(g), Lift(b));
        }

        private async System.Threading.Tasks.Task RunAnimationAsync(CancellationToken token)
        {
            var clock = Stopwatch.StartNew();
            double lastSeconds = 0;
            bool firstFrame = true;

            // Advances the shared hue by the time since the previous call and returns it
            double NextHue(double degreesPerSecond, double maxDegrees)
            {
                double now = clock.Elapsed.TotalSeconds;
                double dt = Math.Min(now - lastSeconds, AnimMaxDtSeconds);
                lastSeconds = now;
                _animHue = (_animHue + Math.Min(degreesPerSecond * dt, maxDegrees)) % 360.0;
                return _animHue;
            }

            System.Threading.Tasks.Task Rest() => System.Threading.Tasks.Task.Delay(
                KeyboardIdleWatcherService.GetIdleTimeMs() < AnimActiveInputMs ? AnimRestActiveMs : _state.CycleSpeed == 2 ? AnimRestIdleFastMs : AnimRestIdleMs, token);

            void WriteZone(LedZone zone, byte brightness, (byte R, byte G, byte B) c)
                => _bridge.SetLed(zone, LedMode.Static, brightness, c.R, c.G, c.B);

            while (!token.IsCancellationRequested && _state.LedBrightness > 0)
            {
                try
                {
                    byte brightness = _state.LedBrightness;

                    if (_state.LedMode == LedMode.Cycle)
                    {
                        var c = ThemeHelper.HsvToRgb(NextHue(SpectrumDegreesPerSecond(_state.CycleSpeed), SpectrumMaxDegreesPerWrite(_state.CycleSpeed)), 1.0, 1.0);
                        if (firstFrame)
                        {
                            // Start all three zones from the same colour
                            _bridge.SetKeyboardTripleZone(brightness, c, c, c);
                            firstFrame = false;
                        }
                        else
                        {
                            // One write for the whole keyboard: every zone changes at the same instant
                            WriteZone(LedZone.AllKeyboard, brightness, c);
                        }
                        await Rest();
                    }
                    else if (_state.LedMode == LedMode.Rainbow)
                    {
                        // Wave from left to right: the left zone leads the hue. EC zone 5 is the physical left,
                        // 4 the centre, 3 the right (same mapping as SetKeyboardTripleZone).
                        double speed = RainbowDegreesPerSecond(_state.CycleSpeed);
                        double maxStep = RainbowMaxDegreesPerWrite(_state.CycleSpeed);
                        if (firstFrame)
                        {
                            double h = NextHue(speed, maxStep);
                            _bridge.SetKeyboardTripleZone(brightness,
                                RainbowColor(h + 2 * RainbowZoneSpacing), RainbowColor(h + RainbowZoneSpacing), RainbowColor(h));
                            firstFrame = false;
                            await Rest();
                            continue;
                        }

                        // Each zone gets the colour of the moment it is written, so the three writes never lag
                        // behind each other, with a rest after every write
                        WriteZone(LedZone.KeyboardRight, brightness, RainbowColor(NextHue(speed, maxStep) + 2 * RainbowZoneSpacing));
                        await Rest();
                        WriteZone(LedZone.KeyboardCenter, brightness, RainbowColor(NextHue(speed, maxStep) + RainbowZoneSpacing));
                        await Rest();
                        WriteZone(LedZone.KeyboardLeft, brightness, RainbowColor(NextHue(speed, maxStep)));
                        await Rest();
                    }
                    else
                    {
                        break;
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    try { await System.Threading.Tasks.Task.Delay(100, token); }
                    catch (OperationCanceledException) { break; }
                }
            }
        }

        private void StopActiveAnimation()
        {
            var cts = _animCts;
            var task = _animTask;
            _animCts = null;
            _animTask = null;
            if (cts == null) return;

            try
            {
                cts.Cancel();
                // Let an in-flight write finish so it cannot overwrite the next static color / lights-off command.
                // A single write can take up to ~170 ms.
                task?.Wait(600);
            }
            catch { }
            finally
            {
                cts.Dispose();
            }
        }

        #endregion

        #region RGB Sleep Timer Handlers

        private void BtnRgbSleepTimer_Click(object sender, RoutedEventArgs e)
        {
            if (PopupRgbSleep != null)
            {
                PopupRgbSleep.IsOpen = !PopupRgbSleep.IsOpen;
            }
        }

        private void SleepOption_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is string tagStr && int.TryParse(tagStr, out int seconds))
            {
                SetKeyboardSleepTimeout(seconds);
            }
        }

        private void SetKeyboardSleepTimeout(int seconds)
        {
            _config.CurrentSettings.KeyboardIdleTimeoutSeconds = seconds;
            _config.SaveSettings();
            _idleWatcher.TimeoutSeconds = seconds;
            UpdateRgbSleepUI();
            if (PopupRgbSleep != null)
            {
                PopupRgbSleep.IsOpen = false;
            }
        }

        private void UpdateRgbSleepUI()
        {
            int seconds = _config.CurrentSettings.KeyboardIdleTimeoutSeconds;

            var options = new (UIElement Check, int Seconds)[]
            {
                (CheckSleepOpt0, 0), (CheckSleepOpt15, 15), (CheckSleepOpt30, 30),
                (CheckSleepOpt45, 45), (CheckSleepOpt60, 60), (CheckSleepOpt300, 300)
            };
            foreach (var (check, value) in options)
            {
                check.Visibility = seconds == value ? Visibility.Visible : Visibility.Collapsed;
            }

            var activeBrush = seconds > 0
                ? TryFindResource("AccentColor") as Brush ?? (Brush)FindResource("AccentCyan")
                : TryFindResource("TextMuted") as Brush ?? Brushes.Gray;

            TxtRgbSleepTimerLabel.Text = LocalizationManager.GetSleepShortLabel(seconds);
            TxtRgbSleepTimerLabel.Foreground = activeBrush;
            IconTimerPath.Stroke = activeBrush;

            BtnRgbSleepTimer.ToolTip = $"{LocalizationManager.KeyboardSleepTimer}: {LocalizationManager.GetSleepOptionLabel(seconds)}";
        }

        #endregion

        #endregion

        #region Theme Switcher

        private void BtnThemeToggle_Click(object sender, RoutedEventArgs e)
        {
            _isDarkTheme = !_isDarkTheme;
            ApplyTheme(_isDarkTheme);
            _config.CurrentSettings.IsDarkTheme = _isDarkTheme;
            _config.SaveSettings();
        }

        private void ApplyTheme(bool isDark)
        {
            var res = Resources;
            var accent = ThemeHelper.ApplyBasePalette(res, isDark, _config.CurrentSettings.ThemeAccentColor);

            ThemeHelper.Set(res, "ProgressTrack", isDark ? ThemeHelper.Rgb(37, 40, 52) : ThemeHelper.Rgb(226, 232, 240));
            ThemeHelper.Set(res, "AccentCyan", isDark ? ThemeHelper.Rgb(34, 211, 238) : ThemeHelper.Rgb(2, 132, 199));   // CPU dot
            ThemeHelper.Set(res, "AccentGreen", isDark ? ThemeHelper.Rgb(74, 222, 128) : ThemeHelper.Rgb(22, 163, 74));
            ThemeHelper.Set(res, "AccentAmber", isDark ? ThemeHelper.Rgb(245, 158, 11) : ThemeHelper.Rgb(217, 119, 6));
            ThemeHelper.Set(res, "SegmentBg", isDark ? ThemeHelper.Rgb(30, 32, 42) : ThemeHelper.Rgb(248, 250, 252));
            ThemeHelper.Set(res, "SegmentBorder", isDark ? ThemeHelper.Rgb(46, 50, 66) : ThemeHelper.Rgb(203, 213, 225));
            ThemeHelper.Set(res, "SegmentActiveBg", ThemeHelper.WithAlpha(accent, isDark ? (byte)60 : (byte)40));
            ThemeHelper.Set(res, "SegmentActiveBorder", accent);
            ThemeHelper.Set(res, "BtnUpdateBg", isDark ? ThemeHelper.WithAlpha(accent, 70) : accent);
            ThemeHelper.Set(res, "BtnUpdateBorder", accent);
            ThemeHelper.Set(res, "BtnUpdateFg", ThemeHelper.Rgb(255, 255, 255));

            // Sun icon is stroked (dark theme), moon icon is filled (light theme)
            IconThemePath.Data = (Geometry)FindResource(isDark ? "IconSun" : "IconMoon");
            if (isDark)
            {
                IconThemePath.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty, "TextMuted");
                IconThemePath.Fill = Brushes.Transparent;
            }
            else
            {
                IconThemePath.SetResourceReference(System.Windows.Shapes.Path.FillProperty, "TextMuted");
                IconThemePath.Stroke = Brushes.Transparent;
            }

            ThemeHelper.PublishToApplication(res);

            var accentBrush = (Brush)res["AccentColor"];
            PbRamUsage.Foreground = accentBrush;
            PbSsdUsage.Foreground = accentBrush;
            TxtRamPercent.Foreground = accentBrush;
            TxtSsdPercent.Foreground = accentBrush;
            IconRamPath.Stroke = accentBrush;
            IconDiskPath.Stroke = accentBrush;

            UpdatePowerModeButtonsUI();
            HighlightBrightnessButtons(_state.LedBrightness);
            HighlightSpeedButtons(_state.CycleSpeed);
            UpdateRgbSleepUI();
        }

        #endregion

        #region Profile Management & Custom Presets

        public void ApplyProfile(AppProfile profile)
        {
            if (profile == null) return;

            // Remember the user's own settings once, so they can be restored when the app closes
            if (_snapshotBeforeProfile == null)
            {
                _snapshotBeforeProfile = new AppProfile();
                _state.CopyLightingTo(_snapshotBeforeProfile);
            }

            _activeProfileName = profile.Name;
            profile.CopyLightingTo(_state);

            // Özel profil, seçtiği özel modun güncel eğrisini kullanır (mod sonradan düzenlendiyse profil de yeni eğriyi alır).
            if (profile.FanProfile == FanProfile.Custom && profile.CustomModeId is { } modeId &&
                _config.CurrentSettings.CustomFanModes.FirstOrDefault(m => m.Id == modeId) is { } liveMode)
            {
                _state.CustomFanCurve = liveMode.Curve.Clone();
                _state.PowerMode = liveMode.Curve.BasePowerMode;
            }
            else if (profile.FanProfile == FanProfile.Custom && profile.CustomModeId != null)
            {
                // Profilin özel modu silinmiş: varsayılan olarak Dengeli.
                _state.FanProfile = FanProfile.FollowMode;
                _state.PowerMode = PowerMode.Balanced;
            }

            PushPowerModeToHardware();
            ApplyProfilePlan(profile.PowerPlan);
            UpdatePowerModeButtonsUI();
            UpdateFanProfileUI();
            RefreshLightingUI();
            ApplyLedHardwareOnly();
            UpdateModelStatus();
        }

        /// <summary>Profil bir Windows planı seçtiyse, ondan önce etkin olan planın GUID'i.</summary>
        private string? _planBeforeProfile;

        /// <summary>Profilin planını uygular. "Değiştirme" seçiliyse önceki profilin planı da geride kalmaz.</summary>
        private void ApplyProfilePlan(WindowsPowerPlan plan)
        {
            if (plan == WindowsPowerPlan.Unchanged)
            {
                RestorePlanBeforeProfile();
                return;
            }
            _planBeforeProfile ??= WindowsPowerPlanService.GetActiveGuid();
            WindowsPowerPlanService.Apply(plan);
        }

        private void RestorePlanBeforeProfile()
        {
            if (_planBeforeProfile is not { } guid) return;
            _planBeforeProfile = null;
            WindowsPowerPlanService.ActivateGuid(guid);
        }

        public void RestoreDefaultSettings()
        {

            _activeProfileName = null;

            var s = _snapshotBeforeProfile;
            _snapshotBeforeProfile = null;

            if (s == null)
            {
                s = new AppProfile();
                _config.CurrentSettings.CopyLightingTo(s);
            }

            s.CopyLightingTo(_state);
            PushPowerModeToHardware();
            RestorePlanBeforeProfile();
            UpdateFanProfileUI();
            _config.CurrentSettings.PowerMode = _state.PowerMode;
            UpdatePowerModeButtonsUI();

            RefreshLightingUI();
            ApplyLedSettings();
            UpdateModelStatus();
        }

        /// <summary>Syncs brightness/speed segments, LED mode selector and color swatches with the current state.</summary>
        private void RefreshLightingUI()
        {
            HighlightBrightnessButtons(_state.LedBrightness);
            HighlightSpeedButtons(_state.CycleSpeed);
            UpdateLedModeButtonsUI();
            UpdateColorSwatches();
        }

        /// <summary>Footer status: active profile name (accent) or "up to date" (muted).</summary>
        private void UpdateModelStatus()
        {
            bool hasProfile = !string.IsNullOrEmpty(_activeProfileName);
            TxtModelStatus.Text = hasProfile
                ? $" {LocalizationManager.ProfileActivated}{_activeProfileName}"
                : $" {LocalizationManager.UpToDate}";
            TxtModelStatus.SetResourceReference(TextBlock.ForegroundProperty, hasProfile ? "AccentCyan" : "TextMuted");
        }

        #endregion

        #region Localization & Settings Modal

        private void BtnSettings_Click(object sender, RoutedEventArgs e) => OpenSettingsWindow();

        private void OpenSettingsWindow()
        {
            var settingsWin = new SettingsWindow(_config, _isDarkTheme)
            {
                Owner = this
            };
            WindowPlacement.AttachBeside(settingsWin);

            settingsWin.AccentColorChanged += (newHex) =>
            {
                ApplyTheme(_isDarkTheme);
            };
            settingsWin.ShowDialog();

        }

        private void ApplyLocalization()
        {
            TxtHeaderPowerOptions.Text = LocalizationManager.PowerOptionsHeader;
            TxtPowerOfficeTitle.Text = LocalizationManager.PowerSilent;
            TxtPowerOfficeSub.Text = LocalizationManager.PowerSilentSub;
            TxtPowerGamingTitle.Text = LocalizationManager.PowerBalanced;
            TxtPowerGamingSub.Text = LocalizationManager.PowerBalancedSub;
            TxtPowerTurboTitle.Text = LocalizationManager.PowerTurbo;
            TxtPowerTurboSub.Text = LocalizationManager.PowerTurboSub;
            TxtPowerCustomTitle.Text = LocalizationManager.CustomCardTitle;
            TxtPowerCustomSub.Text = LocalizationManager.CustomCardSub;
            TxtExtrasButton.Text = LocalizationManager.ExtrasButton;
            UpdateFanProfileUI();

            TxtHeaderSystemResources.Text = LocalizationManager.SystemResourcesHeader;
            TxtCpuHeader.Text = LocalizationManager.CpuHeader;
            TxtGpuHeader.Text = LocalizationManager.GpuCardHeader;
            TxtCpuUsageLabel.Text = LocalizationManager.UsageLabel;
            TxtGpuUsageLabel.Text = LocalizationManager.UsageLabel;
            TxtCpuFanLabel.Text = LocalizationManager.FanLabel;
            TxtGpuFanLabel.Text = LocalizationManager.FanLabel;
            TxtRamLabel.Text = LocalizationManager.RamBellek;
            TxtSsdLabel.Text = LocalizationManager.SsdDepolama;

            TxtHeaderRgb.Text = LocalizationManager.RgbKeyboardHeader;
            TxtItemRainbowLabel.Text = LocalizationManager.LedRainbow;
            TxtItemCycleLabel.Text = LocalizationManager.LedCycle;
            TxtItemStaticLabel.Text = LocalizationManager.LedStatic;
            TxtItemBreathingLabel.Text = LocalizationManager.LedBreathing;
            TxtItemDynamicLabel.Text = LocalizationManager.LedDynamic;
            TxtItemTripleZoneLabel.Text = LocalizationManager.LedTripleZone;

            TxtBrightnessTitle.Text = LocalizationManager.BrightnessSliderTitle;
            BtnSpeedSlow.Content = LocalizationManager.SpeedSlow;
            BtnSpeedMedium.Content = LocalizationManager.SpeedMedium;
            BtnSpeedFast.Content = LocalizationManager.SpeedFast;

            TxtZoneLeftLabel.Text = LocalizationManager.ZoneLeftShort;
            TxtZoneCenterLabel.Text = LocalizationManager.ZoneCenterShort;
            TxtZoneRightLabel.Text = LocalizationManager.ZoneRightShort;

            BtnUpdateAction.Content = LocalizationManager.UpdateNow;
            TxtExitLabel.Text = LocalizationManager.Exit;
            TxtLangCode.Text = LocalizationManager.CurrentLanguage;

            BtnClose.ToolTip = LocalizationManager.CloseTooltip;
            BtnSettings.ToolTip = LocalizationManager.SettingsTitle;
            BtnThemeToggle.ToolTip = LocalizationManager.ThemeTooltip;
            BtnLangToggle.ToolTip = LocalizationManager.LanguageTooltip;
            BtnExitApp.ToolTip = LocalizationManager.Exit;


            UpdatePowerModeButtonsUI();
            UpdateLedModeButtonsUI();
            UpdateUpdateStatusUI();
            UpdateGpuSectionUI();
            UpdateDisplaySectionUI();

            TxtSleepOpt0.Text = LocalizationManager.GetSleepOptionLabel(0);
            TxtSleepOpt15.Text = LocalizationManager.GetSleepOptionLabel(15);
            TxtSleepOpt30.Text = LocalizationManager.GetSleepOptionLabel(30);
            TxtSleepOpt45.Text = LocalizationManager.GetSleepOptionLabel(45);
            TxtSleepOpt60.Text = LocalizationManager.GetSleepOptionLabel(60);
            TxtSleepOpt300.Text = LocalizationManager.GetSleepOptionLabel(300);
            UpdateRgbSleepUI();
        }

        private void BtnLangToggle_Click(object sender, RoutedEventArgs e)
        {
            string nextLang = LocalizationManager.IsTurkish ? "EN" : "TR";
            LocalizationManager.CurrentLanguage = nextLang;
            _config.CurrentSettings.Language = nextLang;
            _config.SaveSettings();

            ApplyLocalization();
        }

        private void BtnExitApp_Click(object sender, RoutedEventArgs e)
        {
            if (System.Windows.Application.Current is App app)
            {
                app.ShutdownApp();
            }
            else
            {
                System.Windows.Application.Current.Shutdown();
            }
        }

        #endregion

        #region Update Management

        private void TriggerBackgroundUpdateCheck()
        {
            System.Threading.Tasks.Task.Run(async () =>
            {
                var result = await UpdateService.CheckUpdateSilentAsync();
                await Dispatcher.InvokeAsync(() =>
                {
                    _latestUpdateResult = result;
                    UpdateUpdateStatusUI();
                });
            });
        }

        private void UpdateUpdateStatusUI()
        {
            if (_isUpdating)
            {
                CardUpdateBanner.Visibility = Visibility.Visible;
                TxtUpdateBannerMessage.Text = LocalizationManager.UpdatingStatus;
                BtnUpdateAction.IsEnabled = false;
                TxtModelStatus.Text = "";
                return;
            }

            if (_latestUpdateResult != null && _latestUpdateResult.HasUpdate)
            {
                // Update detected: display banner, hide "- Güncel" from footer
                CardUpdateBanner.Visibility = Visibility.Visible;
                string ver = _latestUpdateResult.LatestVersion ?? UpdateService.CurrentVersion;
                if (!ver.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                {
                    ver = "v" + ver;
                }
                TxtUpdateBannerMessage.Text = $"{ver} {LocalizationManager.UpdateBannerTitle}";
                BtnUpdateAction.Content = LocalizationManager.UpdateNow;
                BtnUpdateAction.IsEnabled = true;
                TxtModelStatus.Text = "";
            }
            else
            {
                // No update: hide banner, show active profile or "- Güncel" in footer
                CardUpdateBanner.Visibility = Visibility.Collapsed;
                UpdateModelStatus();
            }
        }

        private async void BtnUpdateAction_Click(object sender, RoutedEventArgs e)
        {
            if (_isUpdating) return;

            if (_latestUpdateResult != null && _latestUpdateResult.HasUpdate && !string.IsNullOrEmpty(_latestUpdateResult.DownloadUrl))
            {
                _isUpdating = true;
                UpdateUpdateStatusUI();

                var progress = new Progress<(long bytesDownloaded, long? totalBytes, double percentage)>(p =>
                {
                    double downloadedMb = p.bytesDownloaded / (1024.0 * 1024.0);
                    if (p.percentage >= 100.0)
                    {
                        TxtUpdateBannerMessage.Text = LocalizationManager.ExtractingStatus;
                    }
                    else if (p.totalBytes is long total && total > 0)
                    {
                        double totalMb = total / (1024.0 * 1024.0);
                        TxtUpdateBannerMessage.Text = $"{LocalizationManager.DownloadingStatus} ({downloadedMb:0.#} / {totalMb:0.#} MB - %{p.percentage:0})";
                    }
                    else
                    {
                        TxtUpdateBannerMessage.Text = $"{LocalizationManager.DownloadingStatus} ({downloadedMb:0.#} MB)";
                    }
                });

                bool success = await UpdateService.DownloadAndRestartAsync(_latestUpdateResult.DownloadUrl, _latestUpdateResult.Sha256, progress);
                if (!success)
                {
                    _isUpdating = false;
                    UpdateUpdateStatusUI();
                    await UpdateService.CheckForUpdatesAsync(!LocalizationManager.IsTurkish, this);
                }
            }
            else
            {
                await UpdateService.CheckForUpdatesAsync(!LocalizationManager.IsTurkish, this);
            }
        }

        #endregion
    }
}
