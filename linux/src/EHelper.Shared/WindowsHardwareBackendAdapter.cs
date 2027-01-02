using EHelper.Core;
namespace EHelper.Platform;
// Wrap an already-owned Windows provider. Never construct its side-effectful EC bridge here.
public sealed class WindowsHardwareBackendAdapter(IHardwareProvider provider) : IHardwareBackend
{
    public HardwareSnapshot Read()
    {
        var t = provider.GetTelemetry();
        var sensors = new List<Measurement>();
        if (t.IsAvailable)
        {
            if (t.CpuTemperature > 0) sensors.Add(new("CPU", t.CpuTemperature, "°C", "Windows provider"));
            if (t.GpuTemperature > 0) sensors.Add(new("GPU", t.GpuTemperature, "°C", "Windows provider"));
            if (t.CpuFanRpm > 0) sensors.Add(new("CPU fan", t.CpuFanRpm, "RPM", "Windows provider"));
            if (t.GpuFanRpm > 0) sensors.Add(new("GPU fan", t.GpuFanRpm, "RPM", "Windows provider"));
        }
        return new(DateTimeOffset.UtcNow, provider.VendorName, provider.DeviceModel, "Unknown", false, sensors,
            [new("Windows adapter", t.IsAvailable, false, "Existing backend retained; controls pending Windows integration testing")], [], null, [], [], []);
    }
    public OperationResult SetProfile(string profile) => new(false, "Windows/Linux profile values are not interchangeable");
    public OperationResult SetKeyboardColor(string device, string rgb) => new(false, "Windows adapter read-only pending validation");
    public OperationResult SetKeyboardBrightness(string device, int brightness) => new(false, "Windows adapter read-only");
    public OperationResult SetChargeEnd(string battery, int percent) => new(false, "No verified upstream battery control");
    public void Dispose() => provider.Dispose();
}
