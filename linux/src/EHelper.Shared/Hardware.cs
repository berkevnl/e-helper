namespace EHelper.Platform;

// Nullable measurements retain the distinction between unavailable and a stopped fan.
public sealed record Measurement(string Name, double Value, string Unit, string Source);
public sealed record Capability(string Name, bool Available, bool Writable, string Reason);
public sealed record Battery(string Name, double? Capacity, string? Status, int? ChargeEnd, string Source);
public sealed record HardwareSnapshot(DateTimeOffset Timestamp, string Vendor, string Model, string Bios,
    bool IsMock, IReadOnlyList<Measurement> Sensors, IReadOnlyList<Capability> Capabilities,
    IReadOnlyList<Battery> Batteries, string? Profile, IReadOnlyList<string> Profiles,
    IReadOnlyList<string> KeyboardDevices, IReadOnlyList<string> Diagnostics,
    IReadOnlyDictionary<string, int>? KeyboardMaxBrightness = null,
    IReadOnlyDictionary<string, string[]>? KeyboardModes = null,
    IReadOnlyDictionary<string, string>? KeyboardCurrentModes = null,
    string? ProfileBackend = null);
public sealed record OperationResult(bool Success, string Message)
{
    public static OperationResult Unavailable(string reason) => new(false, reason);
}
public interface IHardwareBackend : IDisposable
{
    HardwareSnapshot Read();
    OperationResult SetProfile(string profile);
    OperationResult SetKeyboardColor(string device, string rgb);
    OperationResult SetKeyboardMode(string device, string mode) => new(false, "Lighting mode control unavailable");
    OperationResult SetKeyboardBrightness(string device, int brightness);
    OperationResult SetChargeEnd(string battery, int percent);
}
// Intentionally explicit; never selected automatically after a detection failure.
public sealed class MockHardwareBackend : IHardwareBackend
{
    public HardwareSnapshot Read() => new(DateTimeOffset.UtcNow, "MOCK", "Simulated Excalibur", "MOCK", true,
        [new("CPU package (simulated)", 42, "°C", "mock"), new("CPU fan (simulated)", 1500, "RPM", "mock")],
        [new("Manual fans", false, false, "Simulation has no hardware access")], [], "balanced", ["balanced"], [], ["MOCK — values are simulated"]);
    public OperationResult SetProfile(string profile) => new(false, "Mock: no hardware operation performed");
    public OperationResult SetKeyboardColor(string device, string rgb) => new(false, "Mock: no hardware operation performed");
    public OperationResult SetKeyboardBrightness(string device, int brightness) => new(false, "Mock: no hardware operation performed");
    public OperationResult SetChargeEnd(string battery, int percent) => new(false, "Mock: no hardware operation performed");
    public void Dispose() { }
}
