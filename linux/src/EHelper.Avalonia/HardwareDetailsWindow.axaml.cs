using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using EHelper.Linux;
using EHelper.Platform;

namespace EHelper.Desktop;
public sealed partial class HardwareDetailsWindow : Window
{
    private readonly IHardwareBackend backend;
    private readonly DispatcherTimer timer;
    private bool busy, closed;
    private LinuxSettings settings = new();
    public HardwareDetailsWindow() : this(Program.Backend ?? throw new InvalidOperationException("Hardware backend not initialized")) { }
    public HardwareDetailsWindow(IHardwareBackend hardware)
    {
        InitializeComponent();
        backend = hardware;
        try { settings = XdgSettings.Load(); ColorInput.Text = settings.LastColor; }
        catch (Exception e) when (e is System.Text.Json.JsonException or IOException or UnauthorizedAccessException) { Result.Text = "Configuration was not changed: " + e.Message; }
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(settings.PollSeconds) };
        timer.Tick += async (_, _) => await Refresh();
        Opened += async (_, _) => { await Refresh(); if (!closed) timer.Start(); };
        Closed += (_, _) => { closed = true; timer.Stop(); };
        Keyboards.SelectionChanged += (_, _) => UpdateKeyboardControls();
    }
    private HardwareSnapshot? snapshot;
    private static void SelectItems(ComboBox box, IEnumerable<string> values)
    {
        var items = values.ToArray();
        var selected = box.SelectedItem as string;
        if ((box.ItemsSource as string[])?.SequenceEqual(items) == true) return;
        box.ItemsSource = items;
        box.SelectedItem = selected != null && items.Contains(selected) ? selected : items.FirstOrDefault();
    }
    private async Task Refresh()
    {
        if (busy || closed) return;
        busy = true;
        try
        {
            var s = await Task.Run(backend.Read);
            if (closed) return;
            snapshot = s;
            Identity.Text = $"{s.Vendor}\n{s.Model} · BIOS {s.Bios}";
            Banner.Text = s.IsMock ? "MOCK — simulated data; no hardware operations" : "Read-only monitoring · changes require an explicit Apply action";
            Sensors.Children.Clear();
            AllSensors.Children.Clear();
            if (s.Sensors.Count == 0) Sensors.Children.Add(new TextBlock { Text = "No readable sensors available" });
            var primary = s.Sensors.Where(v => v.Name.Contains("Package id", StringComparison.Ordinal) || v.Source.StartsWith("NVML", StringComparison.Ordinal) || v.Unit == "RPM").ToArray();
            if (primary.Length == 0) primary = s.Sensors.Take(2).ToArray();
            if (!s.Sensors.Any(v => v.Source.StartsWith("NVML", StringComparison.Ordinal))) Sensors.Children.Add(new TextBlock { Text = "NVIDIA GPU temperature: unavailable" });
            if (!s.Sensors.Any(v => v.Unit == "RPM")) Sensors.Children.Add(new TextBlock { Text = "Fan RPM: unavailable (no readable kernel sensor)" });
            foreach (var sensor in s.Sensors)
            {
                var block = new TextBlock { Text = $"{sensor.Name}     {sensor.Value:0.#} {sensor.Unit}", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
                ToolTip.SetTip(block, sensor.Source);
                AllSensors.Children.Add(block);
                if (primary.Contains(sensor)) Sensors.Children.Add(new TextBlock { Text = block.Text, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            }
            SampleTime.Text = "Updated " + s.Timestamp.ToLocalTime().ToString("HH:mm:ss");
            CurrentProfile.Text = "Current: " + (s.Profile ?? "Unavailable");
            SelectItems(Profiles, s.Profiles); SelectItems(Keyboards, s.KeyboardDevices);
            ApplyProfile.IsEnabled = s.Capabilities.Any(c => c.Name == "Performance profile" && c.Writable);
            UpdateKeyboardControls();
            SelectItems(Batteries, s.Batteries.Where(b => b.ChargeEnd != null).Select(b => b.Name));
            ApplyCharge.IsEnabled = s.Capabilities.Any(c => c.Name == "Battery charge limit" && c.Writable);
            BatteryStatus.Text = s.Batteries.Count == 0 ? "Unavailable" : string.Join("\n", s.Batteries.Select(b => $"{b.Name}: {b.Capacity?.ToString("0") ?? "—"}% · {b.Status ?? "Unknown"} · charge end {b.ChargeEnd?.ToString() ?? "unavailable"}"));
            Capabilities.Children.Clear();
            foreach (var c in s.Capabilities)
            {
                var block = new TextBlock { Text = $"{c.Name}: {(c.Writable ? "control available" : c.Available ? "read-only" : "unavailable")}\n{c.Reason}", TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 12 };
                Capabilities.Children.Add(block);
            }
            Details.Text = string.Join("\n", s.Diagnostics.Concat(s.Sensors.Select(v => v.Source)));
        }
        catch (Exception e) { Result.Text = "Monitoring failed: " + e.Message; Sensors.Children.Clear(); AllSensors.Children.Clear(); SampleTime.Text = "Telemetry unavailable"; snapshot = null; ApplyProfile.IsEnabled = ApplyColor.IsEnabled = ApplyBrightness.IsEnabled = ApplyCharge.IsEnabled = false; }
        finally { busy = false; }
    }
    private void UpdateKeyboardControls()
    {
        var name = Keyboards.SelectedItem as string;
        ApplyColor.IsEnabled = snapshot?.Capabilities.Any(c => c.Name == "RGB: " + name && c.Writable) == true;
        ApplyBrightness.IsEnabled = snapshot?.Capabilities.Any(c => c.Name == "Brightness: " + name && c.Writable) == true;
    }
    private async Task Apply(Func<OperationResult> action)
    {
        if (busy || closed) return;
        busy = true;
        try { var result = await Task.Run(action); Result.Text = (result.Success ? "Accepted: " : "Failed: ") + result.Message; }
        catch (Exception e) { Result.Text = "Failed: " + e.Message; }
        finally { busy = false; }
        await Refresh();
    }
    private async void ProfileClicked(object? sender, RoutedEventArgs e) { if (Profiles.SelectedItem is string p) await Apply(() => backend.SetProfile(p)); }
    private async void ColorClicked(object? sender, RoutedEventArgs e)
    {
        if (Keyboards.SelectedItem is not string device) return;
        var color = ColorInput.Text ?? "";
        await Apply(() => backend.SetKeyboardColor(device, color));
        // UI preferences only. No hardware settings are replayed on startup.
        if (System.Text.RegularExpressions.Regex.IsMatch(color, "^[0-9a-fA-F]{6}$"))
        {
            try { XdgSettings.Save(settings with { LastColor = color }); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Result.Text += " Preferences not saved: " + ex.Message; }
        }
    }
    private async void BrightnessClicked(object? sender, RoutedEventArgs e) { if (Keyboards.SelectedItem is string d && BrightnessInput.Value is { } v) await Apply(() => backend.SetKeyboardBrightness(d, (int)v)); }
    private async void ChargeClicked(object? sender, RoutedEventArgs e) { if (Batteries.SelectedItem is string b && ChargeInput.Value is { } v) await Apply(() => backend.SetChargeEnd(b, (int)v)); }
}
