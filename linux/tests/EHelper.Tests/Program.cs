using Avalonia.Controls;
using EHelper.Platform;
using EHelper.Linux;
using EHelper.Core;
using EHelper.Hardware.Casper;
using Avalonia;
using Avalonia.Headless;
using EHelper.Desktop;

if (args.Contains("--native-theme-smoke")) return NativeThemeSmoke.Run(args);
var count = 0;
void Check(bool condition, string name) { if (!condition) throw new Exception("FAIL: " + name); Console.WriteLine("PASS: " + name); count++; }
var fs = new FakeSysfs();
using var backend = new LinuxHardwareBackend(fs, useNvml: false);
var empty = backend.Read();
Check(empty.Sensors.Count == 0 && !empty.IsMock, "Missing hardware does not produce fake readings");
Check(fs.Writes.Count == 0, "Detection performs no writes");
fs.Put("/sys/class/dmi/id/sys_vendor", "CASPER BILGISAYAR SISTEMLERI");
fs.Put("/sys/class/dmi/id/product_name", "EXCALIBUR G770");
fs.Put("/sys/class/dmi/id/bios_version", "CP231");
const string hw = "/sys/class/hwmon/hwmon0";
fs.Put(hw + "/name", "coretemp"); fs.Put(hw + "/temp1_input", "42500"); fs.Put(hw + "/temp1_label", "Package id 0");
fs.Put(hw + "/fan1_input", "0"); fs.Put(hw + "/fan2_input", "wrong"); fs.Put(hw + "/temp2_input", "NaN"); fs.Put(hw + "/temp3_input", "999999");
var s = backend.Read();
Check(s.Sensors.Single(v => v.Unit == "°C").Value == 42.5, "hwmon milli-degree conversion");
Check(s.Sensors.Single(v => v.Unit == "RPM").Value == 0, "Stopped fan is a real zero");
Check(s.Sensors.Count == 2, "Invalid and non-finite sensors rejected");
fs.Put(hw + "/temp1_fault", "1");
Check(!backend.Read().Sensors.Any(v => v.Unit == "°C"), "Faulted temperature unavailable");
fs.Remove(hw + "/temp1_fault");
const string led = "/sys/class/leds/excalibur::kbd_backlight-left";
fs.Put(led + "/color", ""); fs.Put(led + "/max_brightness", "2"); fs.Put(led + "/brightness", "0");
Check(backend.SetKeyboardColor("excalibur::kbd_backlight-left", "22D3EE").Success, "Owner-confirmed CP231 RGB enabled without opt-in");
fs.Put("/sys/class/dmi/id/bios_version", "CP221");
using (var locked = new LinuxHardwareBackend(fs, useNvml: false))
 Check(locked.SetKeyboardColor("excalibur::kbd_backlight-left", "22D3EE").Success, "CP221 remains supported without opt-in");
Check(backend.SetKeyboardColor("excalibur::kbd_backlight-left", "22d3ee").Success && fs.Values[led + "/color"] == "22D3EE", "Reviewed custom RGB writes only color ABI");
Check(backend.SetKeyboardBrightness("excalibur::kbd_backlight-left", 2) is { Success: true, Message: var brightnessNotice } && brightnessNotice.Contains("cached"), "Driver brightness enabled; cached acknowledgment clearly disclosed");
fs.Put("/sys/class/dmi/id/bios_version", "CP999");
var unknownBefore = fs.Writes.Count;
Check(!backend.SetKeyboardColor("excalibur::kbd_backlight-left", "22D3EE").Success && fs.Writes.Count == unknownBefore, "Unknown BIOS does not inherit CP231 user confirmation");
fs.Put("/sys/class/dmi/id/bios_version", "CP231");
fs.Put(led + "/available_modes", "off static blink fade heartbeat wave random rainbow raw");
fs.Put(led + "/mode", "static");
Check(backend.Read().KeyboardModes!["excalibur::kbd_backlight-left"].Length == 8, "Only the eight reviewed, advertised LED modes exposed");
Check(backend.SetKeyboardMode("excalibur::kbd_backlight-left", "rainbow").Success && fs.Values[led + "/mode"] == "rainbow", "Driver animation mode enabled on CP231");
var modesBefore = fs.Writes.Count;
Check(!backend.SetKeyboardMode("excalibur::kbd_backlight-left", "raw").Success && !backend.SetKeyboardMode("../../raw", "static").Success && fs.Writes.Count == modesBefore, "Unknown modes and traversal rejected");
fs.IgnoreWrites = true;
Check(!backend.SetKeyboardMode("excalibur::kbd_backlight-left", "fade").Success, "Lighting mode readback mismatch surfaced"); fs.IgnoreWrites = false;
var recommitStart = fs.Writes.Count;
Check(backend.SetKeyboardBrightness("excalibur::kbd_backlight-left", 1).Success && fs.Writes.Skip(recommitStart).Any(w => w.Item1 == led + "/mode"), "Brightness recommits cached state through error-reporting mode ABI");
fs.FailPath = led + "/mode";
Check(!backend.SetKeyboardBrightness("excalibur::kbd_backlight-left", 2).Success, "Firmware commit failure after cached brightness update is not success"); fs.FailPath = null;
var before = fs.Writes.Count;
Check(!backend.SetKeyboardColor("../../raw", "FFFFFF").Success && !backend.SetKeyboardColor("excalibur::kbd_backlight-left", "FFFFFF\nraw").Success && fs.Writes.Count == before, "Traversal and malformed RGB produce no writes");
const string mc = "/sys/class/leds/platform:multicolor:kbd_backlight";
fs.Put(mc + "/multi_index", "blue red green"); fs.Put(mc + "/multi_intensity", "0 0 0"); fs.Put(mc + "/max_brightness", "100"); fs.Put(mc + "/brightness", "0");
Check(backend.SetKeyboardColor("platform:multicolor:kbd_backlight", "FF8000").Success && fs.Values[mc + "/multi_intensity"] == "0 100 50", "Multicolor order and scaling follow kernel index");
Check(backend.SetKeyboardBrightness("platform:multicolor:kbd_backlight", 50).Success, "Standard brightness accepted with readback");
Check(!backend.SetKeyboardBrightness("platform:multicolor:kbd_backlight", 101).Success, "Brightness range enforced");
const string profile = "/sys/firmware/acpi/platform_profile";
fs.Put(profile, "balanced"); fs.Put(profile + "_choices", "low-power balanced performance");
Check(!backend.SetProfile("turbo").Success && backend.SetProfile("performance").Success, "Profiles restricted to advertised choices");
fs.Denied.Add(profile);
Check(!backend.SetProfile("balanced").Success, "Permission failure is not success");
fs.Denied.Clear(); fs.FailWrites = true;
Check(!backend.SetProfile("balanced").Success, "Kernel write errors surfaced");
fs.FailWrites = false; fs.IgnoreWrites = true;
Check(!backend.SetProfile("balanced").Success, "Profile readback mismatch surfaced"); fs.IgnoreWrites = false;
const string bat = "/sys/class/power_supply/BAT0";
fs.Put(bat + "/type", "Battery"); fs.Put(bat + "/capacity", "78"); fs.Put(bat + "/charge_control_end_threshold", "100"); fs.Put(bat + "/charge_control_start_threshold", "60");
Check(!backend.SetChargeEnd("BAT0", 50).Success && backend.SetChargeEnd("BAT0", 80).Success, "Battery thresholds honor existing start limit");
Check(!backend.SetChargeEnd("BAT0", 101).Success && !backend.SetChargeEnd("../BAT0", 80).Success, "Battery validation");
fs.Put(hw + "/pwm1", "2");
Check(!backend.Read().Capabilities.Single(c => c.Name == "Manual fans / curves").Available, "Excalibur pwm1 never treated as fan PWM");
const string driverHw = "/sys/class/hwmon/hwmon7";
fs.Put(driverHw + "/name", "excalibur_wmi"); fs.Put(driverHw + "/pwm1", "2");
fs.Put(driverHw + "/fan1_input", "2100"); fs.Put(driverHw + "/fan1_label", "cpu_fan");
fs.Put(driverHw + "/fan2_input", "1800"); fs.Put(driverHw + "/fan2_label", "gpu_fan");
Check(backend.Read().ProfileBackend == "platform_profile", "Standard platform_profile preferred when available");
fs.Remove(profile); fs.Remove(profile + "_choices");
var driverState = backend.Read();
fs.Put(driverHw + "/pwm1", "0");
Check(backend.Read().Profiles.Count == 4 && backend.Read().Profile == null, "Unknown current plan does not hide the driver's documented controls");
fs.Put(driverHw + "/pwm1", "2");
Check(driverState.Profile == "gaming" && driverState.Profiles.SequenceEqual(new[] { "high-power", "gaming", "text", "low-power" }), "Driver power plans discovered by name, not generic PWM scanning");
foreach (var (name, raw) in new[] { ("high-power", "1"), ("gaming", "2"), ("text", "3"), ("low-power", "4") })
    Check(backend.SetProfile(name).Success && fs.Values[driverHw + "/pwm1"] == raw, "Exact driver power plan mapping: " + name);
Check(!backend.SetProfile("performance").Success && !backend.SetProfile("5").Success, "Windows/standard profile aliases never guessed for driver plans");
fs.IgnoreWrites = true;
Check(!backend.SetProfile("gaming").Success, "Driver power-plan readback mismatch surfaced"); fs.IgnoreWrites = false;
fs.Denied.Add(driverHw + "/pwm1");
Check(!backend.SetProfile("gaming").Success, "Driver power-plan permissions enforced"); fs.Denied.Clear();
Check(driverState.Sensors.Any(v => v.Name.Contains("cpu_fan") && v.Value == 2100) && driverState.Sensors.Any(v => v.Name.Contains("gpu_fan") && v.Value == 1800), "Real driver CPU/GPU fan RPM retained");
var rediscoveryBefore = fs.Writes.Count; backend.Read();
Check(fs.Writes.Count == rediscoveryBefore, "Driver capability discovery never applies settings");

// Patched driver handles sleepable callbacks; brightness sysfs queues them.
// Do not replay a stale mode or treat an old cached read as a failed write.
fs.Put("/sys/module/excalibur/version", "1.0.1");
var fixedBrightnessStart = fs.Writes.Count;
Check(backend.SetKeyboardBrightness("excalibur::kbd_backlight-left", 1).Success &&
    fs.Writes.Skip(fixedBrightnessStart).All(w => w.Item1 != led + "/mode"),
    "Patched driver brightness never replays cached animation mode");
fs.IgnoreWrites = true;
Check(backend.SetKeyboardBrightness("excalibur::kbd_backlight-left", 2) is { Success: true, Message: var queued } &&
    queued.Contains("queued") && queued.Contains("not synchronously acknowledged"),
    "Queued LED brightness never fabricates synchronous firmware acknowledgment");
fs.IgnoreWrites = false;
fs.Remove("/sys/module/excalibur/version");
var concurrentFs = new ConcurrentSysfs(fs);
using (var concurrentBackend = new LinuxHardwareBackend(concurrentFs, useNvml: false))
{
    Task.WaitAll(Enumerable.Range(0, 24).Select(i => Task.Run(() =>
    {
        if (i % 3 == 0) concurrentBackend.Read();
        else if (i % 3 == 1) concurrentBackend.SetProfile("gaming");
        else concurrentBackend.SetKeyboardColor("excalibur::kbd_backlight-left", "123456");
    })).ToArray());
}
Check(concurrentFs.MaxActive == 1, "HAL serializes telemetry, RGB and profile access across callers");
var disposedBackend = new LinuxHardwareBackend(fs, useNvml: false);
disposedBackend.Dispose(); disposedBackend.Dispose();
bool disposedRead = false, disposedWrite = false;
try { disposedBackend.Read(); } catch (ObjectDisposedException) { disposedRead = true; }
try { disposedBackend.SetProfile("gaming"); } catch (ObjectDisposedException) { disposedWrite = true; }
Check(disposedRead && disposedWrite, "Disposed backend cannot reinitialize NVML or issue hardware requests");
var previousConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
var testConfig = Path.Combine(Path.GetTempPath(), "e-helper-config-" + Guid.NewGuid().ToString("N"));
try
{
    Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", testConfig);
    Directory.CreateDirectory(XdgSettings.ConfigDirectory);
    var configPath = Path.Combine(XdgSettings.ConfigDirectory, "linux.json");
    foreach (var invalid in new[] { "{\"LastColor\":null}", "{\"AccentColor\":\"invalid\"}", "{\"Language\":null}" })
    {
        File.WriteAllText(configPath, invalid);
        bool rejected = false;
        try { XdgSettings.Load(); } catch (System.Text.Json.JsonException) { rejected = true; }
        Check(rejected && File.ReadAllText(configPath) == invalid, "Malformed preferences rejected and preserved: " + invalid);
    }
    File.Delete(configPath);
    XdgSettings.Save(new(PollSeconds: 999));
    Check(XdgSettings.Load().PollSeconds == 60, "Preference polling interval remains bounded");
}
finally
{
    Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", previousConfig);
    Directory.Delete(testConfig, recursive: true);
}

Check(System.Runtime.InteropServices.Marshal.SizeOf<NvmlUtilization>() == 8, "NVML utilization structure matches two uint32 ABI fields");
var nvmlApi = new FakeNvmlApi();
using (var nvml = new Nvml(nvmlApi))
{
    Check(nvml.ReadSensors().Single(m => m.Unit == "%").Value == 73, "NVML GPU utilization is sampled from the native utilization field");
    nvmlApi.Gpu = 0;
    Check(nvml.ReadSensors().Single(m => m.Unit == "%").Value == 0, "Successful idle GPU reading remains a real zero");
    nvmlApi.UtilizationStatus = 3;
    Check(!nvml.ReadSensors().Any(m => m.Unit == "%") && nvml.LastError!.Contains("utilization"), "Unsupported GPU utilization never reuses previous values or fabricates zero");
    nvmlApi.UtilizationStatus = 0; nvmlApi.Gpu = 101;
    Check(!nvml.ReadSensors().Any(m => m.Unit == "%") && nvml.ReadSensors().Any(m => m.Unit == "°C"), "Out-of-range utilization rejected without losing temperature");
    nvmlApi.Gpu = 42; nvmlApi.TemperatureStatus = 3;
    Check(nvml.ReadSensors().Single(m => m.Unit == "%").Value == 42 && !nvml.ReadSensors().Any(m => m.Unit == "°C"), "Utilization remains available when temperature is unsupported");
    nvmlApi.CountStatus = 9;
    Check(nvml.ReadSensors().Count == 0, "Lost GPU enumeration clears both previous readings");
}
Check(System.Runtime.InteropServices.Marshal.SizeOf<NvmlSample>() == 16, "NVML sample ABI includes uint64 timestamp and 8-byte union");
var sampleTime = (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000;
NvmlSample Sample(ulong stamp, uint value) => new() { Timestamp = stamp, Value = new() { UnsignedInt = value } };
var sampleApi = new FakeNvmlApi { Gpu = 0, SampleValues = [Sample(sampleTime - 1_000_000, 0), Sample(sampleTime - 800_000, 6), Sample(sampleTime - 600_000, 0)] };
using (var reader = new Nvml(sampleApi, new FixedTimeProvider(DateTimeOffset.FromUnixTimeMilliseconds((long)(sampleTime / 1000)))))
{
    var usage = reader.ReadSensors().Single(v => v.Unit == "%");
    Check(usage.Value == 2 && usage.Source.Contains("nvmlDeviceGetSamples"), "Buffered NVIDIA samples retain bursts missed by instantaneous zero");
    Check(reader.ReadSensors().Single(v => v.Unit == "%").Value == 0, "Consumed buffered samples never replay stale nonzero GPU load");
    Check(sampleApi.LastSince == sampleTime - 600_000, "GPU sample cursor advances to newest consumed timestamp");
    sampleApi.SampleValues = [Sample(sampleTime - 100_000, 101), Sample(sampleTime + 60_000_000, 90)];
    Check(reader.ReadSensors().Single(v => v.Unit == "%").Source.Contains("nvmlDeviceGetUtilizationRates"), "Invalid or future samples use a valid instantaneous fallback");
    sampleApi.SampleValues = []; sampleApi.UtilizationStatus = 3;
    Check(!reader.ReadSensors().Any(v => v.Unit == "%"), "Missing history and failed instant fallback clear previous GPU utilization");
}
using (var reader = new Nvml(new FakeNvmlApi { MissingSamples = true }))
    Check(reader.ReadSensors().Single(v => v.Unit == "%").Value == 73, "Missing sample entry point preserves native instantaneous utilization");
Check(nvmlApi.InitCalls == 1 && nvmlApi.ShutdownCalls == 1, "NVML initializes once and releases its reference");
var missingUtilApi = new FakeNvmlApi { MissingUtilization = true };
using (var nvml = new Nvml(missingUtilApi))
    Check(nvml.ReadSensors().Any(m => m.Unit == "°C") && !nvml.ReadSensors().Any(m => m.Unit == "%"), "Missing utilization entry point does not disable temperature monitoring");
using (var nvml = new Nvml(new FakeNvmlApi { MissingTemperature = true }))
    Check(nvml.ReadSensors().Any(m => m.Unit == "%") && !nvml.ReadSensors().Any(m => m.Unit == "°C"), "Missing temperature entry point does not disable utilization monitoring");
using (var nvml = new Nvml(new FakeNvmlApi { InitStatus = 9 }))
    Check(nvml.ReadSensors().Count == 0 && nvml.LastError!.Contains("initialization"), "Unavailable NVIDIA driver produces no GPU reading");
var onceApi = new FakeNvmlApi(); var onceNvml = new Nvml(onceApi); onceNvml.ReadSensors(); onceNvml.Dispose(); onceNvml.Dispose();
bool nvmlDisposed = false;
try { onceNvml.ReadSensors(); } catch (ObjectDisposedException) { nvmlDisposed = true; }
Check(nvmlDisposed && onceApi.ShutdownCalls == 1, "Disposed NVML reader neither restarts nor shuts down twice");

Check(ExcaliburSmiHelper.PackLedData(LedMode.Static, 2, 0x22, 0xD3, 0xEE) == 0x1222D3EE, "Preserved upstream RGB packet format");
Check(FanCurve.Evaluate(FanCurve.Balanced.Cpu, 60) == 50, "Preserved shared curve logic");
using var mock = new MockHardwareBackend();
Check(mock.Read().IsMock && !mock.SetProfile("balanced").Success, "Mock explicitly labeled and never reports hardware success");
// Intercept only this assembly's libc import. This tests the real entry point
// with a simulated UID, without changing process privileges or invoking hardware.
var uidDirectory = Path.Combine(Path.GetTempPath(), "e-helper-uid-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(uidDirectory);
try
{
    var code = Path.Combine(uidDirectory, "uid.c");
    var library = Path.Combine(uidDirectory, "uid.so");
    File.WriteAllText(code, "#include <sys/types.h>\nuid_t geteuid(void) { return 0; }\n");
    var compilerInfo = new System.Diagnostics.ProcessStartInfo("cc") { UseShellExecute = false };
    foreach (var argument in new[] { "-shared", "-fPIC", code, "-o", library }) compilerInfo.ArgumentList.Add(argument);
    using var compiler = System.Diagnostics.Process.Start(compilerInfo)!;
    compiler.WaitForExit();
    Check(compiler.ExitCode == 0, "Root guard fixture compiles without privilege changes");
    var uidLibrary = System.Runtime.InteropServices.NativeLibrary.Load(library);
    System.Runtime.InteropServices.NativeLibrary.SetDllImportResolver(typeof(MainWindow).Assembly,
        (name, assembly, searchPath) => name == "libc" ? uidLibrary : IntPtr.Zero);
    var entry = typeof(MainWindow).Assembly.GetType("EHelper.Desktop.Program")!.GetMethod("Main")!;
    var stderr = Console.Error;
    using var output = new StringWriter();
    try
    {
        Console.SetError(output);
        var exit = (int)entry.Invoke(null, new object[] { new[] { "--mock" } })!;
        Check(exit == 1 && output.ToString().Contains("regular desktop user"),
            "GUI rejects root before backend/display initialization (mock UID, no elevation)");
    }
    finally { Console.SetError(stderr); }
    // The runtime caches the resolved symbol; keep the handle until process exit.
}
finally { Directory.Delete(uidDirectory, recursive: true); }
AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).UseSkia().SetupWithoutStarting();
var window = new MainWindow(mock); window.Show();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
Check(window.IsVisible && window.Title == "E-Helper", "Avalonia window and original assets load headlessly");
var until = DateTime.UtcNow.AddSeconds(5);
while (window.FindControl<Avalonia.Controls.TextBlock>("TxtModelBadge")?.Text?.Contains("MOCK", StringComparison.Ordinal) != true && DateTime.UtcNow < until)
{ Avalonia.Threading.Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
Check(window.FindControl<Avalonia.Controls.TextBlock>("TxtModelBadge")?.Text?.Contains("MOCK", StringComparison.Ordinal) == true, "Async telemetry reaches UI");
Check(window.FindControl<Avalonia.Controls.Button>("BtnOpenColorPicker")?.IsEnabled == false, "Unavailable RGB control disabled in UI");
Check(Math.Abs(window.Width - 435) < 0.1, "Original 435px control-center width retained");
Check(window.WindowDecorations == WindowDecorations.None && !window.CanResize, "Original borderless fixed-size window retained");
var firstPower = window.FindControl<Button>("BtnPowerOffice")!;
var nextPower = window.FindControl<Button>("BtnPowerGaming")!;
Check(Math.Abs(nextPower.Bounds.X - firstPower.Bounds.Right - 6) < 0.1, "Original six-pixel performance card gaps retained");
Check(window.FindControl<TextBlock>("TxtGpuTemp")!.Text == "—", "Unavailable GPU is never filled with upstream example values");
Check(window.FindControl<TextBlock>("TxtCpuTemp")!.Text == "42", "Live backend data reaches the original CPU temperature card");
using (var frame = window.CaptureRenderedFrame())
{
    if (frame != null && args.FirstOrDefault(a => a.StartsWith("--capture=")) is { } arg)
    { Directory.CreateDirectory(arg[10..]); frame.Save(System.IO.Path.Combine(arg[10..], "main-mock.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default); }
}
var themeConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
var themeDirectory = Path.Combine(Path.GetTempPath(), "e-helper-theme-" + Guid.NewGuid().ToString("N"));
try
{
    Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", themeDirectory);
    for (var i = 0; i < 6; i++)
    {
        var beforeVariant = Application.Current!.RequestedThemeVariant;
        var beforeBrush = Application.Current.Resources["CardBg"];
        Console.WriteLine("Theme regression toggle " + i);
        window.FindControl<Button>("BtnThemeToggle")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Check(window.IsVisible && Application.Current!.RequestedThemeVariant != beforeVariant,
            "Theme switch updates framework variant and keeps UI responsive: " + i);
        Check(ReferenceEquals(beforeBrush, Application.Current.Resources["CardBg"]), "Theme keeps shared brush identities stable: " + i);
        using var themeFrame = window.CaptureRenderedFrame();
        Check(themeFrame != null, "Theme switch continues rendering: " + i);
    }
}
finally
{
    Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", themeConfig);
    if (Directory.Exists(themeDirectory)) Directory.Delete(themeDirectory, recursive: true);
}
window.Close();
using (var delayed = new DelayedBackend())
{
    var closing = new MainWindow(delayed); closing.Show();
    Check(delayed.Started.Wait(TimeSpan.FromSeconds(2)), "Delayed telemetry fixture starts before close");
    closing.Close(); delayed.Release.Set();
    var deadline = DateTime.UtcNow.AddSeconds(1);
    while (DateTime.UtcNow < deadline)
    { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
    var timerField = typeof(MainWindow).GetField("timer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
    var closingTimer = (Avalonia.Threading.DispatcherTimer)timerField.GetValue(closing)!;
    Check(delayed.Finished.IsSet && !closingTimer.IsEnabled, "Closing during telemetry cannot restart the polling timer");
}
using (var gpuBackend = new GpuSnapshotBackend())
{
    var gpuWindow = new MainWindow(gpuBackend); gpuWindow.Show();
    var gpuUntil = DateTime.UtcNow.AddSeconds(2);
    while (gpuWindow.FindControl<TextBlock>("TxtGpuUsagePercent")!.Text != "73%" && DateTime.UtcNow < gpuUntil)
    { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
    Check(gpuWindow.FindControl<TextBlock>("TxtGpuUsagePercent")!.Text == "73%", "NVML utilization reaches the original dGPU usage label");
    void RefreshGpu()
    {
        var task = (Task)typeof(MainWindow).GetMethod("Refresh", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(gpuWindow, null)!;
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (!task.IsCompleted && DateTime.UtcNow < deadline)
        { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
        Check(task.IsCompletedSuccessfully, "GPU regression refresh completes");
    }
    gpuBackend.Value = 0; RefreshGpu();
    Check(gpuWindow.FindControl<TextBlock>("TxtGpuUsagePercent")!.Text == "0%", "UI displays true zero GPU utilization");
    gpuBackend.Buffered = true; gpuBackend.Value = 0.3; RefreshGpu();
    Check(gpuWindow.FindControl<TextBlock>("TxtGpuUsagePercent")!.Text!.Contains("3%"), "Buffered sub-percent GPU activity is not rounded to zero");
    gpuBackend.Value = 0.01; RefreshGpu();
    Check(gpuWindow.FindControl<TextBlock>("TxtGpuUsagePercent")!.Text == "<0.1%", "Tiny positive GPU sample averages remain visibly nonzero");
    gpuBackend.Value = 0; RefreshGpu();
    Check(gpuWindow.FindControl<TextBlock>("TxtGpuUsagePercent")!.Text == "0%", "Buffered genuine idle remains zero");
    gpuBackend.Value = null; RefreshGpu();
    Check(gpuWindow.FindControl<TextBlock>("TxtGpuUsagePercent")!.Text == "—%", "Unavailable GPU usage clears previous percentage in the UI");
    gpuBackend.Value = 55; gpuBackend.OtherGpu = true; RefreshGpu();
    Check(gpuWindow.FindControl<TextBlock>("TxtGpuUsagePercent")!.Text == "—%", "GPU card never combines utilization and temperature from different GPUs");
    gpuWindow.Close();
}
var driverWindowWrites = fs.Writes.Count;
var driverWindow = new MainWindow(backend); driverWindow.Show();
var driverUntil = DateTime.UtcNow.AddSeconds(5);
while (driverWindow.FindControl<TextBlock>("TxtModelBadge")?.Text == "E-Helper" && DateTime.UtcNow < driverUntil)
{ Avalonia.Threading.Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
Check(fs.Writes.Count == driverWindowWrites, "GUI does not replay modes or profiles when driver appears");
Check(driverWindow.FindControl<Button>("BtnOpenColorPicker")!.IsEnabled && driverWindow.FindControl<Button>("BtnBright100")!.IsEnabled && driverWindow.FindControl<ComboBox>("CmbLedMode")!.IsEnabled, "CP231 driver enables original RGB, brightness and animation controls");
Check(driverWindow.FindControl<Button>("BtnPowerGaming")!.IsEnabled && driverWindow.FindControl<TextBlock>("TxtPowerGamingTitle")!.Text is "Oyun" or "Gaming", "Original performance card uses explicit driver Gaming semantics");
var driverThemeWrites = fs.Writes.Count;
var driverThemeConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
var driverThemeDirectory = Path.Combine(Path.GetTempPath(), "e-helper-driver-theme-" + Guid.NewGuid().ToString("N"));
try
{
    Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", driverThemeDirectory);
    for (var i = 0; i < 4; i++)
    {
        driverWindow.FindControl<Button>("BtnThemeToggle")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }
    Check(fs.Writes.Count == driverThemeWrites, "Theme switching with RGB/profile controls enabled never writes hardware");
}
finally
{
    Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", driverThemeConfig);
    if (Directory.Exists(driverThemeDirectory)) Directory.Delete(driverThemeDirectory, recursive: true);
}
driverWindow.Close();
var settingsWindow = new SettingsWindow(new(), _ => { }, mock); settingsWindow.Show();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
Check(settingsWindow.FindControl<CheckBox>("ChkStartWithWindows")?.IsEnabled == false, "Ported settings window keeps unsupported autostart disabled");
if (args.FirstOrDefault(a => a.StartsWith("--capture=")) is { } capSettings)
{ using var frame = settingsWindow.CaptureRenderedFrame(); frame?.Save(System.IO.Path.Combine(capSettings[10..], "settings.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default); }
settingsWindow.Close();
var extrasWindow = new ExtrasWindow(mock); extrasWindow.Show();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
Check(extrasWindow.FindControl<Button>("BtnAddProfile")?.IsEnabled == false, "Ported extras window marks unimplemented app profiles unavailable");
if (args.FirstOrDefault(a => a.StartsWith("--capture=")) is { } capExtras)
{ using var frame = extrasWindow.CaptureRenderedFrame(); frame?.Save(System.IO.Path.Combine(capExtras[10..], "extras.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default); }
extrasWindow.Close();
var colorWindow = new ColorPickerWindow(0x22, 0xD3, 0xEE); colorWindow.Show();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
Check(colorWindow.FindControl<TextBox>("TxtHexInput")?.Text == "#22D3EE", "Original HSV color picker initializes from the selected color");
colorWindow.FindControl<TextBox>("TxtHexInput")!.Text = "#FF8000";
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
Check(colorWindow.SelectedRed == 255 && colorWindow.SelectedGreen == 128 && colorWindow.SelectedBlue == 0, "Ported color picker retains upstream RGB/HSV logic");
if (args.FirstOrDefault(a => a.StartsWith("--capture=")) is { } capColor)
{ using var frame = colorWindow.CaptureRenderedFrame(); frame?.Save(System.IO.Path.Combine(capColor[10..], "color-picker.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default); }
colorWindow.Close();
if (args.FirstOrDefault(a => a.StartsWith("--capture=")) is { } capture)
{
    using var real = new LinuxHardwareBackend();
    var liveWindow = new MainWindow(real); liveWindow.Show();
    var deadline = DateTime.UtcNow.AddSeconds(5);
    while (liveWindow.FindControl<TextBlock>("TxtModelBadge")?.Text == "E-Helper" && DateTime.UtcNow < deadline)
    { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    using var frame = liveWindow.CaptureRenderedFrame();
    frame?.Save(System.IO.Path.Combine(capture[10..], "main-live.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    liveWindow.Close();
}
Console.WriteLine($"{count} checks passed");
return 0;

sealed class FakeSysfs : ISysfs
{
    public Dictionary<string, string> Values = new(StringComparer.Ordinal);
    public List<(string, string)> Writes = [];
    public HashSet<string> Denied = [];
    public bool FailWrites, IgnoreWrites;
    public string? FailPath;
    public void Put(string path, string value) => Values[path] = value;
    public void Remove(string path) => Values.Remove(path);
    public string? Read(string path) => Values.GetValueOrDefault(path);
    public IReadOnlyList<string> Directories(string path) => Values.Keys.Where(p => p.StartsWith(path + "/", StringComparison.Ordinal)).Select(p => p[(path.Length + 1)..].Split('/')[0]).Where(p => Values.Keys.Any(k => k.StartsWith(path + "/" + p + "/", StringComparison.Ordinal))).Distinct().Select(p => path + "/" + p).Order().ToArray();
    public IReadOnlyList<string> Files(string path, string pattern) => Values.Keys.Where(p => Path.GetDirectoryName(p) == path && System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(pattern, Path.GetFileName(p))).Order().ToArray();
    public bool CanWrite(string path) => Values.ContainsKey(path) && !Denied.Contains(path);
    public void Write(string path, string value)
    {
        if (FailWrites || path == FailPath) throw new IOException("Simulated kernel rejection");
        if (!CanWrite(path)) throw new UnauthorizedAccessException();
        Writes.Add((path, value)); if (!IgnoreWrites) Values[path] = value;
    }
}

sealed class ConcurrentSysfs(ISysfs inner) : ISysfs
{
    private int active;
    public int MaxActive;
    private T Probe<T>(Func<T> action)
    {
        var current = Interlocked.Increment(ref active);
        int prior;
        do { prior = MaxActive; } while (current > prior && Interlocked.CompareExchange(ref MaxActive, current, prior) != prior);
        try { Thread.SpinWait(2000); return action(); }
        finally { Interlocked.Decrement(ref active); }
    }
    public string? Read(string path) => Probe(() => inner.Read(path));
    public IReadOnlyList<string> Directories(string path) => Probe(() => inner.Directories(path));
    public IReadOnlyList<string> Files(string path, string pattern) => Probe(() => inner.Files(path, pattern));
    public bool CanWrite(string path) => Probe(() => inner.CanWrite(path));
    public void Write(string path, string value) => Probe(() => { inner.Write(path, value); return true; });
}

sealed class DelayedBackend : IHardwareBackend
{
    public readonly ManualResetEventSlim Started = new(), Release = new(), Finished = new();
    public HardwareSnapshot Read()
    {
        Started.Set();
        if (!Release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Fixture was not released");
        Finished.Set();
        return new MockHardwareBackend().Read();
    }
    public OperationResult SetProfile(string profile) => new(false, "Mock");
    public OperationResult SetKeyboardColor(string device, string rgb) => new(false, "Mock");
    public OperationResult SetKeyboardBrightness(string device, int brightness) => new(false, "Mock");
    public OperationResult SetChargeEnd(string battery, int percent) => new(false, "Mock");
    public void Dispose() { Release.Set(); Started.Dispose(); Release.Dispose(); Finished.Dispose(); }
}

sealed class FakeNvmlApi : INvmlApi
{
    public int InitStatus, CountStatus, TemperatureStatus, UtilizationStatus, InitCalls, ShutdownCalls;
    public uint Gpu = 73;
    public bool MissingUtilization, MissingTemperature, MissingSamples;
    public NvmlSample[]? SampleValues;
    public ulong LastSince;
    public int Samples(IntPtr handle, ulong since, out NvmlSample[] samples)
    {
        if (MissingSamples) throw new EntryPointNotFoundException();
        LastSince = since; samples = SampleValues ?? [];
        return SampleValues is null ? 3 : 0;
    }
    public int Initialize() { InitCalls++; return InitStatus; }
    public int DeviceCount(out uint count) { count = 1; return CountStatus; }
    public int DeviceHandle(uint index, out IntPtr handle) { handle = new IntPtr(1); return 0; }
    public int Temperature(IntPtr handle, out uint temperature)
    { if (MissingTemperature) throw new EntryPointNotFoundException(); temperature = 45; return TemperatureStatus; }
    public int Utilization(IntPtr handle, out NvmlUtilization utilization)
    { if (MissingUtilization) throw new EntryPointNotFoundException(); utilization = new() { Gpu = Gpu, Memory = 10 }; return UtilizationStatus; }
    public int Shutdown() { ShutdownCalls++; return 0; }
}
sealed class GpuSnapshotBackend : IHardwareBackend
{
    public double? Value = 73;
    public bool OtherGpu, Buffered;
    public HardwareSnapshot Read()
    {
        var measurements = new List<Measurement> { new("NVIDIA GPU 0", 45, "°C", "NVML nvmlDeviceGetTemperature / GPU 0") };
        if (Value is { } utilization)
        {
            var index = OtherGpu ? "1" : "0";
            measurements.Add(new("NVIDIA GPU " + index, utilization, "%", (Buffered ? "NVML nvmlDeviceGetSamples / GPU " : "NVML nvmlDeviceGetUtilizationRates / GPU ") + index));
        }
        return new MockHardwareBackend().Read() with { Sensors = measurements };
    }
    public OperationResult SetProfile(string profile) => new(false, "MOCK");
    public OperationResult SetKeyboardColor(string device, string rgb) => new(false, "MOCK");
    public OperationResult SetKeyboardBrightness(string device, int brightness) => new(false, "MOCK");
    public OperationResult SetChargeEnd(string battery, int percent) => new(false, "MOCK");
    public void Dispose() { }
}

sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{ public override DateTimeOffset GetUtcNow() => now; }
