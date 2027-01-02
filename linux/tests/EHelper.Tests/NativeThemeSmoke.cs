using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using EHelper.Desktop;
using EHelper.Platform;
using System.Reflection;

internal static class NativeThemeSmoke
{
    public static int Run(string[] args)
    {
        var program = typeof(MainWindow).Assembly.GetType("EHelper.Desktop.Program")!;
        var backend = new ThemeSmokeBackend();
        program.GetField("Backend", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, backend);
        var builder = AppBuilder.Configure<App>().UsePlatformDetect();
        if (!args.Contains("--x11")) builder = builder.UseWayland();
        builder.AfterSetup(_ =>
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            int count = 0;
            timer.Tick += (_, _) =>
            {
                if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lifetime) return;
                if (lifetime.MainWindow is not MainWindow window) return;
                var previous = Application.Current!.RequestedThemeVariant;
                Console.WriteLine("Native theme toggle " + count + " BEFORE " + previous);
                window.FindControl<Button>("BtnThemeToggle")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Console.WriteLine("Native theme toggle " + count + " AFTER " + Application.Current.RequestedThemeVariant);
                if (Application.Current.RequestedThemeVariant == previous || backend.Writes != 0) throw new InvalidOperationException("Theme change did not apply cleanly or requested hardware writes");
                if (++count == 6) { timer.Stop(); lifetime.Shutdown(); }
            };
            timer.Start();
        });
        return builder.LogToTrace().StartWithClassicDesktopLifetime(args);
    }
}

// All controls are enabled to exercise their styles, but every operation is
// simulated and counted. No hardware backend is constructed by this fixture.
internal sealed class ThemeSmokeBackend : IHardwareBackend
{
    public int Writes;
    public HardwareSnapshot Read()
    {
        var snapshot = new MockHardwareBackend().Read();
        var zones = new[] { "left", "middle", "right" }.Select(z => "excalibur::kbd_backlight-" + z).ToArray();
        var modes = new[] { "off", "static", "blink", "fade", "heartbeat", "wave", "random", "rainbow" };
        var capabilities = zones.SelectMany(z => new[] { "RGB: ", "Brightness: ", "Lighting mode: " }.Select(prefix => new Capability(prefix + z, true, true, "MOCK")))
            .Append(new Capability("Performance profile", true, true, "MOCK")).ToArray();
        return snapshot with { ProfileBackend = "excalibur_wmi", Profile = "gaming",
            Profiles = new[] { "high-power", "gaming", "text", "low-power" },
            KeyboardDevices = zones, Capabilities = capabilities,
            KeyboardMaxBrightness = zones.ToDictionary(z => z, _ => 2),
            KeyboardModes = zones.ToDictionary(z => z, _ => modes),
            KeyboardCurrentModes = zones.ToDictionary(z => z, _ => "static") };
    }
    private OperationResult Reject() { Interlocked.Increment(ref Writes); return new(false, "MOCK: no hardware access"); }
    public OperationResult SetProfile(string profile) => Reject();
    public OperationResult SetKeyboardColor(string device, string color) => Reject();
    public OperationResult SetKeyboardMode(string device, string mode) => Reject();
    public OperationResult SetKeyboardBrightness(string device, int brightness) => Reject();
    public OperationResult SetChargeEnd(string battery, int percent) => Reject();
    public void Dispose() { }
}
