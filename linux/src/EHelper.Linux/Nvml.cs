using System.Runtime.InteropServices;
using EHelper.Platform;
namespace EHelper.Linux;

// NVIDIA's installed native library only. No fan percentage-to-RPM conversion.
internal sealed class Nvml : IDisposable
{
    [DllImport("libnvidia-ml.so.1", EntryPoint = "nvmlInit_v2")] private static extern int Init();
    [DllImport("libnvidia-ml.so.1", EntryPoint = "nvmlDeviceGetCount_v2")] private static extern int Count(out uint count);
    [DllImport("libnvidia-ml.so.1", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")] private static extern int Handle(uint index, out IntPtr handle);
    [DllImport("libnvidia-ml.so.1", EntryPoint = "nvmlDeviceGetTemperature")] private static extern int Temperature(IntPtr handle, uint sensor, out uint value);
    [DllImport("libnvidia-ml.so.1", EntryPoint = "nvmlShutdown")] private static extern int Shutdown();
    private bool initialized, missing;
    public string? LastError { get; private set; }
    public IReadOnlyList<Measurement> ReadTemperatures()
    {
        var result = new List<Measurement>();
        if (missing) return result;
        try
        {
            if (!initialized)
            {
                var status = Init();
                if (status != 0) { LastError = "NVML initialization unavailable (status " + status + ")"; return result; }
                initialized = true;
            }
            if (Count(out var count) != 0) { LastError = "NVML device enumeration unavailable"; return result; }
            LastError = null;
            for (uint i = 0; i < Math.Min(count, 32); i++)
            {
                if (Handle(i, out var h) != 0) continue;
                var status = Temperature(h, 0, out var t);
                if (status == 0 && t <= 150) result.Add(new("NVIDIA GPU " + i, t, "°C", "NVML nvmlDeviceGetTemperature / GPU " + i));
                else LastError = "NVIDIA GPU " + i + " temperature unavailable (status " + status + "); GPU may be asleep";
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { missing = true; LastError = "Native NVML unavailable: " + e.GetType().Name; }
        return result;
    }
    public void Dispose()
    {
        if (!initialized) return;
        initialized = false;
        try { Shutdown(); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { LastError = "NVML shutdown unavailable: " + e.GetType().Name; }
    }
}
