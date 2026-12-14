using Avalonia.Controls;
using EHelper.Platform;
using EHelper.Linux;
using EHelper.Core;
using EHelper.Hardware.Casper;
using Avalonia;
using Avalonia.Headless;
using EHelper.Desktop;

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

Check(ExcaliburSmiHelper.PackLedData(LedMode.Static, 2, 0x22, 0xD3, 0xEE) == 0x1222D3EE, "Preserved upstream RGB packet format");
Check(FanCurve.Evaluate(FanCurve.Balanced.Cpu, 60) == 50, "Preserved shared curve logic");
using var mock = new MockHardwareBackend();
Check(mock.Read().IsMock && !mock.SetProfile("balanced").Success, "Mock explicitly labeled and never reports hardware success");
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
window.Close();
var driverWindowWrites = fs.Writes.Count;
var driverWindow = new MainWindow(backend); driverWindow.Show();
var driverUntil = DateTime.UtcNow.AddSeconds(5);
while (driverWindow.FindControl<TextBlock>("TxtModelBadge")?.Text == "E-Helper" && DateTime.UtcNow < driverUntil)
{ Avalonia.Threading.Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
Check(fs.Writes.Count == driverWindowWrites, "GUI does not replay modes or profiles when driver appears");
Check(driverWindow.FindControl<Button>("BtnOpenColorPicker")!.IsEnabled && driverWindow.FindControl<Button>("BtnBright100")!.IsEnabled && driverWindow.FindControl<ComboBox>("CmbLedMode")!.IsEnabled, "CP231 driver enables original RGB, brightness and animation controls");
Check(driverWindow.FindControl<Button>("BtnPowerGaming")!.IsEnabled && driverWindow.FindControl<TextBlock>("TxtPowerGamingTitle")!.Text is "Oyun" or "Gaming", "Original performance card uses explicit driver Gaming semantics");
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
