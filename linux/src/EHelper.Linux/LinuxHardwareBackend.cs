using System.Globalization;
using System.Text.RegularExpressions;
using EHelper.Platform;

namespace EHelper.Linux;

public sealed class LinuxHardwareBackend(ISysfs? sysfs = null, bool useNvml = true) : IHardwareBackend
{
    private readonly ISysfs fs = sysfs ?? new Sysfs();
    private readonly Nvml? nvml = useNvml ? new() : null;
    private readonly object gate = new();
    private bool disposed;
    private bool SerializedBrightnessDriver => fs.Read("/sys/module/excalibur/version") == "1.0.1";
    private const string Leds = "/sys/class/leds";
    private const string Power = "/sys/class/power_supply";
    private const string Profile = "/sys/firmware/acpi/platform_profile";
    private string Dmi(string key) => fs.Read("/sys/class/dmi/id/" + key) ?? "Unknown";
    // CP231 support is confirmed by the G770 owner; CP221/CQ141 are source-listed.
    private bool KnownExcalibur => Dmi("sys_vendor") == "CASPER BILGISAYAR SISTEMLERI" &&
        ((Dmi("product_name") == "EXCALIBUR G770" && Dmi("bios_version") is "CP221" or "CP231") ||
         (Dmi("product_name") == "EXCALIBUR G870" && Dmi("bios_version") == "CQ141"));
    private bool CustomRgbAllowed => KnownExcalibur;
    private static bool CustomLed(string path) => new[] { "left", "middle", "right", "corners" }
        .Any(zone => Path.GetFileName(path) == "excalibur::kbd_backlight-" + zone);
    private string[] Keyboards() => fs.Directories(Leds)
        .Where(p => Path.GetFileName(p).Contains("kbd_backlight", StringComparison.Ordinal)).ToArray();
    private bool MultiColor(string path) => Parse.Words(fs.Read(path + "/multi_index")) is var words &&
        words.Length == 3 && words.Order().SequenceEqual(new[] { "blue", "green", "red" });
    private string? ColorAttribute(string path) => CustomLed(path) ? CustomRgbAllowed ? "color" : null
        : MultiColor(path) ? "multi_intensity" : null;

    private static readonly IReadOnlyDictionary<string, int> DriverPlans = new Dictionary<string, int>(StringComparer.Ordinal)
    { ["high-power"] = 1, ["gaming"] = 2, ["text"] = 3, ["low-power"] = 4 };
    private static readonly string[] DriverModes = ["off", "static", "blink", "fade", "heartbeat", "wave", "random", "rainbow"];
    private string? DriverProfilePath() => KnownExcalibur ? fs.Directories("/sys/class/hwmon")
        .Where(p => fs.Read(p + "/name") == "excalibur_wmi")
        .Select(p => p + "/pwm1").FirstOrDefault(p => fs.Files(Path.GetDirectoryName(p)!, "pwm1").Count > 0) : null;
    private string[] AvailableModes(string path) => CustomLed(path) && CustomRgbAllowed
        ? Parse.Words(fs.Read(path + "/available_modes")).Where(m => DriverModes.Contains(m, StringComparer.Ordinal)).Distinct().ToArray() : [];

    public HardwareSnapshot Read()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var sensors = new List<Measurement>();
            var diagnostics = new List<string>();
            foreach (var dir in fs.Directories("/sys/class/hwmon"))
            {
                var chip = fs.Read(dir + "/name") ?? Path.GetFileName(dir);
                foreach (var kind in new[] { "temp", "fan" })
                foreach (var input in fs.Files(dir, kind + "*_input"))
                {
                    if (!Regex.IsMatch(Path.GetFileName(input), "^" + kind + @"\d+_input$")) continue;
                    var stem = input[..^6];
                    if (fs.Read(stem + "_fault") is { } fault && fault != "0")
                    { diagnostics.Add(input + ": sensor fault"); continue; }
                    var raw = Parse.Number(fs.Read(input));
                    if (raw is null) { diagnostics.Add(input + ": unavailable or unreadable"); continue; }
                    var value = raw.Value / (kind == "temp" ? 1000d : 1d);
                    if (kind == "temp" ? value is < -40 or > 150 : value is < 0 or > 40000)
                    { diagnostics.Add(input + ": out-of-range reading rejected"); continue; }
                    sensors.Add(new(chip + " / " + (fs.Read(stem + "_label") ?? Path.GetFileName(stem)),
                        value, kind == "temp" ? "°C" : "RPM", input));
                }
            }
            // Thermal zones are separate sensors; never relabel an ACPI zone as a CPU/GPU die.
            foreach (var dir in fs.Directories("/sys/class/thermal"))
            {
                if (!Path.GetFileName(dir).StartsWith("thermal_zone", StringComparison.Ordinal)) continue;
                if (Parse.Number(fs.Read(dir + "/temp")) is { } t && t is >= -40000 and <= 150000)
                    sensors.Add(new(fs.Read(dir + "/type") ?? Path.GetFileName(dir), t / 1000, "°C", dir + "/temp"));
            }
            if (nvml?.ReadSensors() is { } gpu) sensors.AddRange(gpu);
            if (nvml?.LastError is { } error) diagnostics.Add(error);
            var batteries = fs.Directories(Power).Where(p => fs.Read(p + "/type") == "Battery")
                .Select(p => new Battery(Path.GetFileName(p), ValidCapacity(fs.Read(p + "/capacity")),
                    fs.Read(p + "/status"), Parse.Integer(fs.Read(p + "/charge_control_end_threshold")), p)).ToArray();
            var keyboards = Keyboards();
            var wmi = fs.Directories("/sys/bus/wmi/devices").Where(p => Path.GetFileName(p).StartsWith("644C5791-B7B0-4123-A90B-E93876E0DAAD", StringComparison.OrdinalIgnoreCase)).ToArray();
            diagnostics.Add(wmi.Length > 0 ? "Excalibur WMI GUID present: " + string.Join(", ", wmi) + "; presence does not establish model/BIOS compatibility" : "Excalibur WMI GUID not found");
            var profiles = Parse.Words(fs.Read(Profile + "_choices"));
            var driverProfile = profiles.Length == 0 ? DriverProfilePath() : null;
            var profileSource = driverProfile != null ? "excalibur_wmi" : "platform_profile";
            var profilePath = driverProfile ?? Profile;
            var currentProfile = fs.Read(Profile);
            if (driverProfile != null)
            {
                profiles = DriverPlans.Keys.ToArray();
                currentProfile = DriverPlans.FirstOrDefault(p => p.Value == Parse.Integer(fs.Read(driverProfile))).Key;
            }
            var modes = keyboards.Where(p => AvailableModes(p).Length > 0).ToDictionary(p => Path.GetFileName(p), AvailableModes);
            var currentModes = keyboards.Select(p => (Path: p, Mode: fs.Read(p + "/mode")))
                .Where(s => s.Mode != null && modes.TryGetValue(Path.GetFileName(s.Path), out var advertised) && advertised.Contains(s.Mode))
                .ToDictionary(s => Path.GetFileName(s.Path), s => s.Mode!);
            var caps = new List<Capability>
            {
                new("Temperature monitoring", sensors.Any(s => s.Unit == "°C"), false, "hwmon, thermal zones, optional NVIDIA NVML; see per-sensor source"),
                new("GPU utilization", sensors.Any(s => s.Unit == "%" && s.Source.StartsWith("NVML", StringComparison.Ordinal)), false, "Native NVML utilization sampling; unavailable is never reported as zero"),
                new("Fan monitoring", sensors.Any(s => s.Unit == "RPM"), false, "Kernel hwmon fan inputs; no estimated RPM"),
                new("Manual fans / curves", false, false, "No verified Linux fan-control ABI. Excalibur pwm1 selects a power plan; it is NOT fan PWM."),
                new("Performance profile", profiles.Length > 0, profiles.Length > 0 && fs.CanWrite(profilePath), driverProfile != null ? "Excalibur driver power plans: high-power=1, gaming=2, text=3, low-power=4; pwm1 is not fan speed" : "Standard ACPI platform_profile; firmware-provided choices only"),
                new("Battery monitoring", batteries.Length > 0, false, "power_supply battery class"),
                new("Battery charge limit", batteries.Any(b => b.ChargeEnd != null), batteries.Any(b => b.ChargeEnd != null && fs.CanWrite(b.Source + "/charge_control_end_threshold")), "Existing charge_control_end_threshold only; no EC fallback")
            };
            if (KnownExcalibur)
            {
                var present = keyboards.Any(CustomLed) || fs.Directories("/sys/class/hwmon").Any(p => fs.Read(p + "/name") == "excalibur_wmi");
                if (present && !SerializedBrightnessDriver)
                    diagnostics.Add("Legacy/unversioned Excalibur module is active: install 1.0.1 and reboot for kernel transaction locking and synchronous brightness. No live module replacement is attempted.");
                caps.Add(new("Excalibur driver", present, false, present ? "CP231 owner-confirmed support; detected kernel interfaces" : "Supported model. Driver interfaces absent in this session; load your installed Excalibur module to expose controls."));
            }
            foreach (var k in keyboards)
            {
                var attr = ColorAttribute(k);
                caps.Add(new("RGB: " + Path.GetFileName(k), attr != null && fs.Files(k, attr).Count > 0,
                    attr != null && fs.CanWrite(k + "/" + attr),
                    CustomLed(k) ? CustomRgbAllowed ? "Excalibur driver color ABI; cached LED state, no hardware readback" :
                    "Unknown Excalibur model/BIOS; no write interface enabled" :
                    "Standard multicolor LED ABI; requires RGB multi_index and multi_intensity"));
                // Existing driver caches brightness and may discard firmware errors; report kernel acceptance only.
                caps.Add(new("Brightness: " + Path.GetFileName(k), fs.Read(k + "/max_brightness") != null,
                    (!CustomLed(k) || CustomRgbAllowed) && fs.CanWrite(k + "/brightness"), CustomLed(k) ?
                    SerializedBrightnessDriver ? "Asynchronous kernel LED request; firmware errors are handled by the kernel worker, not returned by brightness sysfs; no physical LED readback" : "Kernel LED brightness request; driver readback is cached and cannot confirm physical LED state" : "LED class brightness, kernel-defined range"));
                var supportedModes = AvailableModes(k);
                caps.Add(new("Lighting mode: " + Path.GetFileName(k), supportedModes.Length > 0,
                    supportedModes.Length > 0 && fs.CanWrite(k + "/mode"), "Driver-advertised animation modes; state readback is cached"));
            }
            if (keyboards.Length == 0) caps.Add(new("Keyboard RGB / brightness", false, false, "No keyboard LED class device found; no driver is loaded by this application"));
            diagnostics.Add("Detection and polling are read-only; startup and exit do not restore or apply hardware settings.");
            return new(DateTimeOffset.UtcNow, Dmi("sys_vendor"), Dmi("product_name"), Dmi("bios_version"),
                false, sensors, caps, batteries, currentProfile, profiles, keyboards.Select(Path.GetFileName).Cast<string>().ToArray(), diagnostics, keyboards.Where(p => (!CustomLed(p) || CustomRgbAllowed) && Parse.Integer(fs.Read(p + "/max_brightness")) is > 0)
                    .ToDictionary(p => Path.GetFileName(p), p => Parse.Integer(fs.Read(p + "/max_brightness"))!.Value), modes, currentModes, profileSource);
        }
    }
    private static double? ValidCapacity(string? value) => Parse.Number(value) is { } c && c is >= 0 and <= 100 ? c : null;
    private OperationResult Write(string path, string value, string message)
    {
        if (!fs.CanWrite(path)) return new(false, "Permission denied or attribute unavailable: " + path + ". Configure access to this attribute; do not run the GUI as root.");
        try { fs.Write(path, value); return new(true, message); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(false, path + ": " + e.Message); }
    }
    public OperationResult SetProfile(string profile)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (Parse.Words(fs.Read(Profile + "_choices")).Length == 0 && DriverProfilePath() is { } path)
            {
                if (!DriverPlans.TryGetValue(profile, out var plan)) return new(false, "Unsupported Excalibur power plan");
                var accepted = Write(path, plan.ToString(CultureInfo.InvariantCulture), "Excalibur driver accepted power plan: " + profile);
                return accepted.Success && Parse.Integer(fs.Read(path)) != plan ? new(false, "Power plan readback did not match request") : accepted;
            }
            if (!Parse.Words(fs.Read(Profile + "_choices")).Contains(profile, StringComparer.Ordinal)) return new(false, "Unsupported platform profile");
            var result = Write(Profile, profile, "Kernel accepted profile request");
            return result.Success && fs.Read(Profile) != profile ? new(false, "Profile readback did not match request") : result;
        }
    }
    public OperationResult SetKeyboardColor(string device, string rgb)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!Regex.IsMatch(rgb, "\\A[0-9a-fA-F]{6}\\z")) return new(false, "Color must be six hexadecimal digits (RRGGBB)");
            var path = Keyboards().FirstOrDefault(p => Path.GetFileName(p) == device);
            if (path == null) return new(false, "Keyboard LED device not detected; driver interface absent, no command sent");
            if (ColorAttribute(path) is not { } attr) return new(false, "RGB control unavailable for this device/interface; no command sent");
            var value = rgb.ToUpperInvariant();
            if (attr == "multi_intensity")
            {
                var max = Parse.Integer(fs.Read(path + "/max_brightness"));
                if (max is null or <= 0) return new(false, "Invalid LED intensity range");
                var components = new Dictionary<string, int> { ["red"] = Convert.ToInt32(rgb[..2], 16), ["green"] = Convert.ToInt32(rgb[2..4], 16), ["blue"] = Convert.ToInt32(rgb[4..], 16) };
                value = string.Join(" ", Parse.Words(fs.Read(path + "/multi_index")).Select(c => ((long)components[c] * max.Value / 255).ToString(CultureInfo.InvariantCulture)));
            }
            return Write(path + "/" + attr, value, "Kernel accepted RGB request; color has no hardware readback. Brightness and animation mode were not changed.");
        }
    }
    public OperationResult SetKeyboardMode(string device, string mode)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var path = Keyboards().FirstOrDefault(p => Path.GetFileName(p) == device);
            if (path == null || !AvailableModes(path).Contains(mode, StringComparer.Ordinal)) return new(false, "Lighting mode unavailable or not advertised by driver");
            var result = Write(path + "/mode", mode, "Kernel accepted lighting mode request; driver state is cached");
            return result.Success && fs.Read(path + "/mode") != mode ? new(false, "Mode readback did not match request") : result;
        }
    }
    public OperationResult SetKeyboardBrightness(string device, int brightness)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var path = Keyboards().FirstOrDefault(p => Path.GetFileName(p) == device);
            if (path == null || CustomLed(path) && !CustomRgbAllowed) return new(false, "Brightness unavailable for this device/model");
            var max = Parse.Integer(fs.Read(path + "/max_brightness"));
            if (max is null or < 0 || brightness < 0 || brightness > max) return new(false, "Brightness outside kernel-defined range");
            var result = Write(path + "/brightness", brightness.ToString(CultureInfo.InvariantCulture), CustomLed(path) ? SerializedBrightnessDriver ? "Kernel queued brightness request; LED class is asynchronous. Firmware outcome is not synchronously acknowledged; no physical LED readback" : "Kernel accepted brightness request; Excalibur driver readback is cached, firmware acknowledgment unavailable" : "Kernel accepted brightness request");
            if (!result.Success) return result;
            // LED class brightness_store queues blocking callbacks. Do not mistake
            // an unchanged cached value for failure, or a queued request for a
            // synchronous firmware acknowledgment. Never replay an old mode.
            if (CustomLed(path) && SerializedBrightnessDriver) return result;
            if (Parse.Integer(fs.Read(path + "/brightness")) != brightness) return new(false, "Brightness readback did not match request");
            if (CustomLed(path) && !SerializedBrightnessDriver)
            {
                // The old brightness callback broadcasts one zone's color and discards
                // firmware errors. Recommit each zone's unchanged cached mode/RGB via
                // mode_store, which propagates WMI errors and restores per-zone colors.
                var zones = path.EndsWith("-corners", StringComparison.Ordinal) ? new[] { path } : Keyboards().Where(p => CustomLed(p) && !p.EndsWith("-corners", StringComparison.Ordinal)).ToArray();
                var states = zones.Select(p => (Path: p, Mode: fs.Read(p + "/mode"))).ToArray();
                if (states.Length > 0 && states.All(s => s.Mode != null && AvailableModes(s.Path).Contains(s.Mode) && fs.CanWrite(s.Path + "/mode")))
                {
                    foreach (var state in states)
                    {
                        var commit = Write(state.Path + "/mode", state.Mode!, "");
                        if (!commit.Success) return new(false, "Brightness request accepted but cached LED-state commit failed: " + commit.Message);
                    }
                    return new(true, "Kernel accepted brightness and cached per-zone state commits; no independent physical LED readback");
                }
            }
            return result;
        }
    }
    public OperationResult SetChargeEnd(string battery, int percent)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var path = fs.Directories(Power).FirstOrDefault(p => Path.GetFileName(p) == battery && fs.Read(p + "/type") == "Battery");
            if (path == null || percent is < 1 or > 100 || Parse.Integer(fs.Read(path + "/charge_control_end_threshold")) == null)
                return new(false, "Charge limit unavailable or invalid (1–100)");
            var start = Parse.Integer(fs.Read(path + "/charge_control_start_threshold"));
            if (start != null && percent < start) return new(false, "End threshold must not be below existing start threshold");
            var attr = path + "/charge_control_end_threshold";
            var result = Write(attr, percent.ToString(CultureInfo.InvariantCulture), "Kernel accepted charge limit request");
            return result.Success && Parse.Integer(fs.Read(attr)) != percent ? new(false, "Charge limit readback did not match request") : result;
        }
    }
    public void Dispose() { lock (gate) { if (disposed) return; disposed = true; nvml?.Dispose(); } }
}
