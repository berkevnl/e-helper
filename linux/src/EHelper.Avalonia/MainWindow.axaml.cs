using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using EHelper.Linux;
using EHelper.Platform;
using EHelper.Services;
using Avalonia.VisualTree;

namespace EHelper.Desktop;

// The visual tree is ported directly from upstream MainWindow.xaml.
// Linux capability checks only change availability and data, never its layout.
public sealed partial class MainWindow : Window
{
    private readonly IHardwareBackend backend;
    private readonly LinuxResourceMonitor resources = new();
    private readonly DispatcherTimer timer;
    private HardwareSnapshot? snapshot;
    private LinuxSettings settings = new();
    private bool busy, closed, initialized, modeSync, modeInitialized, applyingPreferences;
    private string? lastMessage;
    private readonly List<ComboBoxItem> extraModes = [];
    public MainWindow() : this(Program.Backend ?? throw new InvalidOperationException("Hardware backend not initialized")) { }
    public MainWindow(IHardwareBackend hardware)
    {
        InitializeComponent();
        backend = hardware;
        foreach (var mode in new[] { "off", "heartbeat", "wave" })
        {
            var item = new ComboBoxItem { Tag = mode, Content = new TextBlock { FontSize = 11.5 } };
            extraModes.Add(item); CmbLedMode.Items.Add(item);
        }
        try { settings = XdgSettings.Load(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { lastMessage = "Ayarlar okunamadı: " + e.Message; }
        SetPreferences(settings, save: false);
        CmbLedMode.SelectedItem = CmbItemStatic;
        TxtSingleColorHex.Text = "#" + settings.LastColor;
        if (ThemeHelper.TryParseHex(settings.LastColor, out var r, out var g, out var b)) EllipseSingleColor.Fill = new SolidColorBrush(Color.FromRgb(r, g, b));
        initialized = true;
        UpdateLightingLayout();
        SetUnavailableControls();
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(settings.PollSeconds) };
        timer.Tick += async (_, _) => await Refresh();
        Opened += async (_, _) =>
        {
            var placement = await HyprlandWindowPlacement.FloatAsync(Title ?? "E-Helper", 435, (int)Math.Ceiling(RootCard.DesiredSize.Height));
            if (placement != null) ToolTip.SetTip(RootCard, placement);
            if (!closed) { await Refresh(); if (!closed) timer.Start(); }
        };
        Closed += (_, _) => { closed = true; timer.Stop(); };
    }
    private string T(string tr, string en) => LocalizationManager.IsTurkish ? tr : en;
    private void SetPreferences(LinuxSettings next, bool save = true)
    {
        if (applyingPreferences) return;
        applyingPreferences = true;
        try
        {
            settings = next;
            LocalizationManager.CurrentLanguage = next.Language;
            var app = Application.Current!;
            app.RequestedThemeVariant = next.IsDark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
            var res = app.Resources;
            var accent = ThemeHelper.ApplyBasePalette(res, next.IsDark, next.AccentColor);
            ThemeHelper.Set(res, "ProgressTrack", next.IsDark ? Color.Parse("#252834") : Color.Parse("#E2E8F0"));
            ThemeHelper.Set(res, "AccentCyan", next.IsDark ? Color.Parse("#22D3EE") : Color.Parse("#0284C7"));
            ThemeHelper.Set(res, "AccentGreen", next.IsDark ? Color.Parse("#4ADE80") : Color.Parse("#16A34A"));
            ThemeHelper.Set(res, "SegmentBg", Color.Parse(next.IsDark ? "#1E202A" : "#F8FAFC"));
            ThemeHelper.Set(res, "SegmentBorder", Color.Parse(next.IsDark ? "#2E3242" : "#CBD5E1"));
            ThemeHelper.Set(res, "SegmentActiveBg", ThemeHelper.WithAlpha(accent, next.IsDark ? (byte)60 : (byte)40));
            ThemeHelper.Set(res, "SegmentActiveBorder", accent);
            IconThemePath.Data = (Geometry)res[next.IsDark ? "IconSun" : "IconMoon"]!;
            IconThemePath.Stroke = next.IsDark ? (IBrush)res["TextMuted"]! : Brushes.Transparent;
            IconThemePath.Fill = next.IsDark ? Brushes.Transparent : (IBrush)res["TextMuted"]!;
            ApplyLocalization();
            ToolTip.SetTip(BtnClose, LocalizationManager.Close);
            UpdatePowerCards();
            if (save)
            {
                try { XdgSettings.Save(settings); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetMessage("Ayarlar kaydedilemedi: " + e.Message); }
            }
        }
        finally { applyingPreferences = false; }
    }

    private void ApplyLocalization()
    {
        TxtHeaderPowerOptions.Text = LocalizationManager.PowerOptionsHeader;
        TxtPowerOfficeTitle.Text = LocalizationManager.PowerSilent; TxtPowerOfficeSub.Text = LocalizationManager.PowerSilentSub;
        TxtPowerGamingTitle.Text = LocalizationManager.PowerBalanced; TxtPowerGamingSub.Text = LocalizationManager.PowerBalancedSub;
        TxtPowerTurboTitle.Text = LocalizationManager.PowerTurbo; TxtPowerTurboSub.Text = LocalizationManager.PowerTurboSub;
        TxtPowerCustomTitle.Text = LocalizationManager.CustomCardTitle; TxtPowerCustomSub.Text = LocalizationManager.CustomCardSub;
        TxtHeaderSystemResources.Text = LocalizationManager.SystemResourcesHeader;
        TxtCpuHeader.Text = LocalizationManager.CpuHeader; TxtGpuHeader.Text = LocalizationManager.GpuCardHeader;
        TxtCpuUsageLabel.Text = TxtGpuUsageLabel.Text = LocalizationManager.UsageLabel;
        TxtCpuFanLabel.Text = TxtGpuFanLabel.Text = LocalizationManager.FanLabel;
        TxtRamLabel.Text = LocalizationManager.RamBellek; TxtSsdLabel.Text = LocalizationManager.SsdDepolama;
        TxtHeaderRgb.Text = LocalizationManager.RgbKeyboardHeader; TxtBrightnessTitle.Text = LocalizationManager.BrightnessSliderTitle;
        TxtItemStaticLabel.Text = LocalizationManager.LedStatic; TxtItemBreathingLabel.Text = LocalizationManager.LedBreathing;
        TxtItemCycleLabel.Text = LocalizationManager.LedCycle; TxtItemRainbowLabel.Text = LocalizationManager.LedRainbow;
        foreach (var item in extraModes)
            ((TextBlock)item.Content!).Text = (item.Tag as string) switch { "off" => T("Kapalı", "Off"), "heartbeat" => T("Kalp atışı", "Heartbeat"), _ => T("Dalga", "Wave") };
        TxtItemDynamicLabel.Text = LocalizationManager.LedDynamic; TxtItemTripleZoneLabel.Text = LocalizationManager.LedTripleZone;
        TxtExtrasButton.Text = LocalizationManager.ExtrasButton; TxtExitLabel.Text = LocalizationManager.Exit;
        TxtLangCode.Text = LocalizationManager.IsTurkish ? "TR" : "EN";
        TxtRgbSleepTimerLabel.Text = LocalizationManager.ExtrasOff;
        BtnSpeedSlow.Content = LocalizationManager.SpeedSlow; BtnSpeedMedium.Content = LocalizationManager.SpeedMedium; BtnSpeedFast.Content = LocalizationManager.SpeedFast;
        TxtZoneLeftLabel.Text = LocalizationManager.ZoneLeftShort; TxtZoneCenterLabel.Text = LocalizationManager.ZoneCenterShort; TxtZoneRightLabel.Text = LocalizationManager.ZoneRightShort;
        UpdateLightingLayout();
    }
    private async Task Refresh()
    {
        if (closed || busy) return;
        busy = true;
        try
        {
            var data = await Task.Run(() => { var s = backend.Read(); return (s, r: s.IsMock ? new LinuxResourceTelemetry() : resources.Read()); });
            if (closed) return;
            snapshot = data.s;
            UpdateTelemetry(data.s, data.r);
            UpdatePowerCards(); SetUnavailableControls();
        }
        catch (Exception e)
        {
            snapshot = null;
            TxtCpuTemp.Text = TxtGpuTemp.Text = "—";
            TxtCpuRpm.Text = TxtGpuRpm.Text = "— RPM";
            TxtCpuUsagePercent.Text = TxtGpuUsagePercent.Text = "—%";
            TxtRamPercent.Text = TxtSsdPercent.Text = "—%";
            TxtRamUsage.Text = TxtSsdUsage.Text = "•  — / — GB";
            PbRamUsage.Value = PbSsdUsage.Value = 0;
            SetUnavailableControls(); UpdatePowerCards(); SetMessage(T("İzleme başarısız: ", "Monitoring failed: ") + e.Message);
        }
        finally { busy = false; }
    }
    private void UpdateTelemetry(HardwareSnapshot s, LinuxResourceTelemetry r)
    {
        var cpu = s.Sensors.FirstOrDefault(v => v.Unit == "°C" && v.Name.Contains("Package id", StringComparison.OrdinalIgnoreCase))
            ?? s.Sensors.FirstOrDefault(v => v.Unit == "°C" && v.Name.Contains("CPU package", StringComparison.OrdinalIgnoreCase));
        var gpuIdentity = s.Sensors.FirstOrDefault(v => v.Source.StartsWith("NVML", StringComparison.Ordinal))?.Name;
        var gpu = s.Sensors.FirstOrDefault(v => v.Name == gpuIdentity && v.Unit == "°C" && v.Source.StartsWith("NVML", StringComparison.Ordinal));
        var gpuUsage = s.Sensors.FirstOrDefault(v => v.Name == gpuIdentity && v.Unit == "%" && v.Value is >= 0 and <= 100 && (v.Source.StartsWith("NVML nvmlDeviceGetUtilizationRates / GPU ", StringComparison.Ordinal) || v.Source.StartsWith("NVML nvmlDeviceGetSamples / GPU ", StringComparison.Ordinal)));
        var cpuFan = s.Sensors.FirstOrDefault(v => v.Unit == "RPM" && v.Name.Contains("cpu", StringComparison.OrdinalIgnoreCase));
        var gpuFan = s.Sensors.FirstOrDefault(v => v.Unit == "RPM" && v.Name.Contains("gpu", StringComparison.OrdinalIgnoreCase));
        TxtCpuTemp.Text = cpu?.Value.ToString("0") ?? "—"; TxtGpuTemp.Text = gpu?.Value.ToString("0") ?? "—";
        TxtCpuRpm.Text = cpuFan is null ? "— RPM" : $"{cpuFan.Value:0} RPM";
        TxtGpuRpm.Text = gpuFan is null ? "— RPM" : $"{gpuFan.Value:0} RPM";
        ToolTip.SetTip(TxtCpuTemp, cpu?.Source ?? T("İşlemci sensörü kullanılamıyor", "CPU sensor unavailable"));
        ToolTip.SetTip(TxtGpuTemp, gpu?.Source ?? T("GPU sensörü kullanılamıyor", "GPU sensor unavailable"));
        ToolTip.SetTip(TxtCpuRpm, cpuFan?.Source ?? T("Fan sensörü kullanılamıyor", "Fan sensor unavailable"));
        ToolTip.SetTip(TxtGpuRpm, gpuFan?.Source ?? T("Fan sensörü kullanılamıyor", "Fan sensor unavailable"));
        TxtCpuUsagePercent.Text = r.CpuUsage is { } usage ? $"{usage:0}%" : "—%";
        TxtGpuUsagePercent.Text = gpuUsage is null ? "—%"
            : gpuUsage.Value is > 0 and < 0.1 ? "<0.1%"
            : gpuUsage.Value is > 0 and < 1 ? $"{gpuUsage.Value:0.0}%" : $"{gpuUsage.Value:0}%";
        ToolTip.SetTip(TxtGpuUsagePercent, gpuUsage is null ? T("GPU kullanım sensörü kullanılamıyor", "GPU utilization unavailable")
            : gpuUsage.Source.Contains("nvmlDeviceGetSamples", StringComparison.Ordinal)
                ? T("Son yenilemeden bu yana NVIDIA örneklerinin ortalaması", "Mean of NVIDIA samples since the previous refresh") + "\n" + gpuUsage.Source
                : gpuUsage.Source);
        TxtCpuModel.Text = ShortCpu(r.CpuName); TxtGpuModel.Text = ShortGpu(r.GpuName);
        ToolTip.SetTip(TxtCpuModel, r.CpuName ?? T("Model bilinmiyor", "Model unknown"));
        ToolTip.SetTip(TxtGpuModel, r.GpuName ?? T("Model bilinmiyor", "Model unknown"));
        SetResource(TxtRamPercent, TxtRamUsage, PbRamUsage, r.RamUsedGb, r.RamTotalGb);
        SetResource(TxtSsdPercent, TxtSsdUsage, PbSsdUsage, r.DiskUsedGb, r.DiskTotalGb);
        ToolTip.SetTip(PbRamUsage, "/proc/meminfo · MemTotal − MemAvailable"); ToolTip.SetTip(PbSsdUsage, T("Kök dosya sistemi: /", "Root filesystem: /"));
        TxtModelBadge.Text = s.IsMock ? "MOCK" : s.Model.Replace("EXCALIBUR", "Excalibur", StringComparison.OrdinalIgnoreCase);
        TxtModelStatus.Text = lastMessage != null ? T(" · Ayrıntılar", " · Details") : s.IsMock ? T(" · Simülasyon", " · Simulation") : s.Capabilities.Any(c => c.Writable) ? " · Linux" : s.Capabilities.Any(c => c.Name == "Excalibur driver" && !c.Available) ? T(" · Sürücü yok", " · No driver") : s.Capabilities.Any(c => c.Name == "Excalibur driver" && c.Available) ? T(" · Yetki gerekli", " · Access needed") : T(" · Salt okunur", " · Read-only");
        ToolTip.SetTip(TxtModelBadge, $"{s.Vendor} · {s.Model} · BIOS {s.Bios}");
        ToolTip.SetTip(TxtModelStatus, lastMessage ?? string.Join("\n", s.Diagnostics));
    }
    private static string ShortCpu(string? s) => s == null ? "—" : System.Text.RegularExpressions.Regex.Match(s, @"i[3579]-\d+[A-Za-z0-9]*") is { Success: true } m ? m.Value : s.Replace("Intel(R)", "").Replace("Core(TM)", "").Trim();
    private static string ShortGpu(string? s) => s == null ? "—" : System.Text.RegularExpressions.Regex.Match(s, @"(?:RTX|GTX)\s+\d+", System.Text.RegularExpressions.RegexOptions.IgnoreCase) is { Success: true } m ? m.Value : s;
    private static void SetResource(TextBlock percent, TextBlock text, ProgressBar bar, double? used, double? total)
    {
        var valid = used.HasValue && total is > 0;
        var value = valid ? 100 * used!.Value / total!.Value : 0;
        percent.Text = valid ? $"{value:0}%" : "—%";
        text.Text = valid ? $"•  {used:0.0} / {total:0.#} GB" : "•  — / — GB";
        bar.Value = value;
    }
    private string PreferredProfile(string name) => snapshot?.ProfileBackend == "excalibur_wmi" ? name switch
    { "balanced" => "gaming", "performance" => "high-power", _ => name } : name;
    private void UpdatePowerCards()
    {
        var writable = snapshot?.Capabilities.Any(c => c.Name == "Performance profile" && c.Writable) == true;
        var driverPlans = snapshot?.ProfileBackend == "excalibur_wmi";
        TxtPowerOfficeTitle.Text = driverPlans ? T("Düşük güç", "Low power") : LocalizationManager.PowerSilent;
        TxtPowerGamingTitle.Text = driverPlans ? T("Oyun", "Gaming") : LocalizationManager.PowerBalanced;
        TxtPowerTurboTitle.Text = driverPlans ? T("Yüksek güç", "High power") : LocalizationManager.PowerTurbo;
        foreach (var (button, profile, title, sub, icon) in new[]
        {
            (BtnPowerOffice, "low-power", TxtPowerOfficeTitle, TxtPowerOfficeSub, IconPowerOffice),
            (BtnPowerGaming, PreferredProfile("balanced"), TxtPowerGamingTitle, TxtPowerGamingSub, IconPowerGaming),
            (BtnPowerTurbo, PreferredProfile("performance"), TxtPowerTurboTitle, TxtPowerTurboSub, IconPowerTurbo)
        })
        {
            button.IsEnabled = writable && snapshot!.Profiles.Contains(profile);
            var selected = button.IsEnabled && snapshot!.Profile == profile;
            var res = Application.Current!.Resources;
            button.Background = (IBrush)res[selected ? "CardActiveBg" : "CardBg"]!;
            button.BorderBrush = (IBrush)res[selected ? "CardActiveBorder" : "CardBorder"]!;
            title.Foreground = (IBrush)res[selected ? "TextPrimary" : "TextSecondary"]!;
            sub.Foreground = (IBrush)res[selected ? "TextSecondary" : "TextMuted"]!;
            if (icon == IconPowerTurbo) icon.Fill = (IBrush)res[selected ? "TextPrimary" : "TextMuted"]!;
            else icon.Stroke = (IBrush)res[selected ? "TextPrimary" : "TextMuted"]!;
            ToolTip.SetTip(button, button.IsEnabled ? (snapshot?.ProfileBackend ?? "platform_profile") + ": " + profile : T("Kullanılamıyor: desteklenen güç profili arayüzü yok", "Unavailable: no supported power profile interface"));
        }
    }
    private void SetUnavailableControls()
    {
        var rgb = WritableKeyboards("RGB: ").Length > 0;
        var modeDevices = WritableKeyboards("Lighting mode: ");
        foreach (var item in new[] { CmbItemStatic, CmbItemRainbow, CmbItemCycle, CmbItemBreathing, CmbItemDynamic }.Concat(extraModes))
            item.IsEnabled = modeDevices.Length > 0 && modeDevices.All(d => snapshot?.KeyboardModes?.GetValueOrDefault(d)?.Contains(DriverMode(item.Tag as string)) == true);
        CmbItemTripleZone.IsEnabled = TripleZonesAvailable() && modeDevices.Length >= 3 && modeDevices.All(d => snapshot?.KeyboardModes?.GetValueOrDefault(d)?.Contains("static") == true);
        CmbLedMode.IsEnabled = modeDevices.Length > 0;
        if (modeDevices.Length == 0) modeInitialized = false;
        TxtItemCycleLabel.Text = T("Yanıp sönme", "Blink");
        if (!modeInitialized && snapshot?.KeyboardCurrentModes?.Values.FirstOrDefault() is { } current)
        {
            modeSync = true;
            CmbLedMode.SelectedItem = new[] { CmbItemStatic, CmbItemRainbow, CmbItemCycle, CmbItemBreathing, CmbItemDynamic }.Concat(extraModes).FirstOrDefault(i => DriverMode(i.Tag as string) == current) ?? CmbItemStatic;
            modeSync = false; modeInitialized = true; UpdateLightingLayout();
        }
        BtnOpenColorPicker.IsEnabled = rgb;
        var bright = WritableKeyboards("Brightness: ").Any(d => snapshot?.KeyboardMaxBrightness?.ContainsKey(d) == true);
        BtnBright0.IsEnabled = BtnBright50.IsEnabled = BtnBright100.IsEnabled = bright;
        if (CmbLedMode.Parent is Control rgbGroup) ToolTip.SetTip(rgbGroup, rgb ? null : T("RGB kontrolü kullanılamıyor: doğrulanmış kernel arayüzü bulunamadı.", "RGB control unavailable: no verified kernel interface."));
        BtnPowerCustom.IsEnabled = BtnRgbSleepTimer.IsEnabled = false;
        BtnSpeedSlow.IsEnabled = BtnSpeedMedium.IsEnabled = BtnSpeedFast.IsEnabled = false;
        BtnZoneLeft.IsEnabled = BtnZoneCenter.IsEnabled = BtnZoneRight.IsEnabled = TripleZonesAvailable();
        foreach (var c in new Control[] { BtnOpenColorPicker }) ToolTip.SetTip(c, rgb ? null : T("Kullanılamıyor: doğrulanmış RGB arayüzü yok", "Unavailable: no verified RGB interface"));
        ToolTip.SetTip(CmbLedMode, CmbLedMode.IsEnabled ? T("Sürücünün bildirdiği modlar; okunan durum sürücü önbelleğidir", "Driver-advertised modes; readback is driver-cached state") : T("Mod arayüzü veya yazma izni yok", "Mode interface or write permission unavailable"));
        ToolTip.SetTip(BtnPowerCustom, T("Linux'ta fan eğrisi denetimi kullanılamıyor", "Linux fan curve control unavailable"));
        ToolTip.SetTip(BtnRgbSleepTimer, T("Linux'ta klavye uyku zamanlayıcısı kullanılamıyor", "Linux keyboard idle timer unavailable"));
    }
    private string[] WritableKeyboards(string prefix) => snapshot?.KeyboardDevices.Where(d => !d.EndsWith("-corners", StringComparison.Ordinal) && snapshot.Capabilities.Any(c => c.Name == prefix + d && c.Writable)).ToArray() ?? [];
    private static string DriverMode(string? tag) => tag switch
    { "Static" or "TripleZone" => "static", "Rainbow" => "rainbow", "Cycle" => "blink", "Breathing" => "fade", "ColorfulCycle" => "random", _ => tag ?? "static" };
    private bool TripleZonesAvailable() => new[] { "left", "middle", "right" }.All(z => WritableKeyboards("RGB: ").Contains("excalibur::kbd_backlight-" + z));
    private void UpdateLightingLayout()
    {
        if (GridSpeedSelector == null) return;
        var mode = (CmbLedMode.SelectedItem as ComboBoxItem)?.Tag as string ?? "Static";
        GridSpeedSelector.IsVisible = mode is "Rainbow" or "Cycle";
        GridSingleColorSelector.IsVisible = !GridSpeedSelector.IsVisible && mode != "TripleZone";
        GridTripleZoneSelector.IsVisible = mode == "TripleZone";
        TxtDynamicControlTitle.Text = GridSpeedSelector.IsVisible ? LocalizationManager.CycleSpeedTitle : mode == "TripleZone" ? LocalizationManager.ZoneColorsTitle : LocalizationManager.ColorLabel;
    }
    private void SetMessage(string text) { lastMessage = text; ToolTip.SetTip(TxtModelStatus, text); TxtModelStatus.Text = T(" · Ayrıntılar", " · Details"); }
    private async Task Apply(Func<OperationResult> action)
    {
        if (busy || closed) return;
        busy = true;
        try { var result = await Task.Run(action); SetMessage((result.Success ? T("İstek kabul edildi: ", "Accepted: ") : T("Başarısız: ", "Failed: ")) + result.Message); }
        catch (Exception e) { SetMessage(e.Message); }
        finally { busy = false; }
        await Refresh();
    }
    private async Task Brightness(int percentage)
    {
        var writable = WritableKeyboards("Brightness: ");
        // Excalibur keyboard brightness is shared across its three zones.
        var shared = writable.FirstOrDefault(d => d.StartsWith("excalibur::kbd_backlight-", StringComparison.Ordinal));
        var devices = writable.Where(d => !d.StartsWith("excalibur::kbd_backlight-", StringComparison.Ordinal) || d == shared).ToArray();
        await Apply(() =>
        {
            var results = devices.Where(d => snapshot?.KeyboardMaxBrightness?.ContainsKey(d) == true)
                .Select(d => backend.SetKeyboardBrightness(d, (int)Math.Round(snapshot!.KeyboardMaxBrightness![d] * percentage / 100d))).ToArray();
            return new(results.Length > 0 && results.All(r => r.Success), string.Join("\n", results.Select(r => r.Message)));
        });
    }
    private async void BtnOpenColorPicker_Click(object? sender, RoutedEventArgs e)
    {
        if (!ThemeHelper.TryParseHex(settings.LastColor, out var r, out var g, out var b)) (r, g, b) = (34, 211, 238);
        var dialog = new ColorPickerWindow(r, g, b);
        if (!await dialog.ShowDialog<bool>(this)) return;
        var color = $"{dialog.SelectedRed:X2}{dialog.SelectedGreen:X2}{dialog.SelectedBlue:X2}";
        var devices = WritableKeyboards("RGB: ");
        await Apply(() =>
        {
            var results = devices.Select(d => backend.SetKeyboardColor(d, color)).ToArray();
            return new(results.Length > 0 && results.All(r => r.Success), string.Join("\n", results.Select(r => r.Message)));
        });
        TxtSingleColorHex.Text = "#" + color;
        EllipseSingleColor.Fill = new SolidColorBrush(Color.Parse("#" + color));
        SetPreferences(settings with { LastColor = color });
    }
    private void Window_MouseLeftButtonDown(object? sender, PointerPressedEventArgs e)
    {
        // Only blank window/header surfaces initiate a compositor-native drag.
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.GetPosition(this).Y < 60 && e.Source is not Button && !(e.Source is Visual visual && visual.FindAncestorOfType<Button>() != null)) BeginMoveDrag(e);
    }
    private void BtnClose_Click(object? sender, RoutedEventArgs e) => Close();
    private void BtnExitApp_Click(object? sender, RoutedEventArgs e) => Close();
    private async void BtnPowerOffice_Click(object? sender, RoutedEventArgs e) => await Apply(() => backend.SetProfile("low-power"));
    private async void BtnPowerGaming_Click(object? sender, RoutedEventArgs e) => await Apply(() => backend.SetProfile(PreferredProfile("balanced")));
    private async void BtnPowerTurbo_Click(object? sender, RoutedEventArgs e) => await Apply(() => backend.SetProfile(PreferredProfile("performance")));
    private async void BtnBright0_Click(object? sender, RoutedEventArgs e) => await Brightness(0);
    private async void BtnBright50_Click(object? sender, RoutedEventArgs e) => await Brightness(50);
    private async void BtnBright100_Click(object? sender, RoutedEventArgs e) => await Brightness(100);
    private async void CmbLedMode_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!initialized) return;
        UpdateLightingLayout();
        if (modeSync || applyingPreferences) return;
        var mode = DriverMode((CmbLedMode.SelectedItem as ComboBoxItem)?.Tag as string);
        var devices = WritableKeyboards("Lighting mode: ");
        await Apply(() =>
        {
            var results = devices.Select(d => backend.SetKeyboardMode(d, mode)).ToArray();
            return new(results.Length > 0 && results.All(r => r.Success), string.Join("\n", results.Select(r => r.Message)));
        });
    }
    private async void BtnSettings_Click(object? sender, RoutedEventArgs e) => await new SettingsWindow(settings, SetPreferencesFromDialog, backend).ShowDialog(this);
    private void SetPreferencesFromDialog(LinuxSettings next) => SetPreferences(next);
    private async void BtnExtras_Click(object? sender, RoutedEventArgs e) => await new ExtrasWindow(backend).ShowDialog(this);
    private void BtnThemeToggle_Click(object? sender, RoutedEventArgs e) => SetPreferences(settings with { IsDark = !settings.IsDark });
    private void BtnLangToggle_Click(object? sender, RoutedEventArgs e) => SetPreferences(settings with { Language = LocalizationManager.IsTurkish ? "EN" : "TR" });
    // These upstream controls stay in place but are disabled until their Linux ABI exists.
    private void BtnPowerCustom_Click(object? s, RoutedEventArgs e) { }
    private void BtnRgbSleepTimer_Click(object? s, RoutedEventArgs e) { }
    private void SleepOption_Click(object? s, RoutedEventArgs e) { }
    private void BtnSpeedSlow_Click(object? s, RoutedEventArgs e) { }
    private void BtnSpeedMedium_Click(object? s, RoutedEventArgs e) { }
    private void BtnSpeedFast_Click(object? s, RoutedEventArgs e) { }
    private async Task ZoneColor(string zone, Avalonia.Controls.Shapes.Ellipse preview)
    {
        var initial = (preview.Fill as SolidColorBrush)?.Color ?? ThemeHelper.DefaultAccent;
        var dialog = new ColorPickerWindow(initial.R, initial.G, initial.B);
        if (!await dialog.ShowDialog<bool>(this)) return;
        var color = $"{dialog.SelectedRed:X2}{dialog.SelectedGreen:X2}{dialog.SelectedBlue:X2}";
        await Apply(() => backend.SetKeyboardColor("excalibur::kbd_backlight-" + zone, color));
        preview.Fill = new SolidColorBrush(Color.Parse("#" + color));
    }
    private async void BtnZoneLeft_Click(object? s, RoutedEventArgs e) => await ZoneColor("left", EllipseZoneLeft);
    private async void BtnZoneCenter_Click(object? s, RoutedEventArgs e) => await ZoneColor("middle", EllipseZoneCenter);
    private async void BtnZoneRight_Click(object? s, RoutedEventArgs e) => await ZoneColor("right", EllipseZoneRight);
    private void BtnUpdateAction_Click(object? s, RoutedEventArgs e) { }
}
