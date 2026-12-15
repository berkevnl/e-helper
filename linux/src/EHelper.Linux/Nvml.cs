using System.Runtime.InteropServices;
using EHelper.Platform;
namespace EHelper.Linux;

// NVML nvmlUtilization_t: two unsigned 32-bit percentages, not VRAM allocation.
[StructLayout(LayoutKind.Sequential)]
internal struct NvmlUtilization { public uint Gpu; public uint Memory; }
internal interface INvmlApi
{
    int Initialize();
    int DeviceCount(out uint count);
    int DeviceHandle(uint index, out IntPtr handle);
    int Temperature(IntPtr handle, out uint temperature);
    int Utilization(IntPtr handle, out NvmlUtilization utilization);
    int Shutdown();
}
internal sealed class NativeNvmlApi : INvmlApi
{
    [DllImport("libnvidia-ml.so.1", EntryPoint = "nvmlInit_v2")] private static extern int Init();
    [DllImport("libnvidia-ml.so.1", EntryPoint = "nvmlDeviceGetCount_v2")] private static extern int Count(out uint count);
    [DllImport("libnvidia-ml.so.1", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")] private static extern int Handle(uint index, out IntPtr handle);
    [DllImport("libnvidia-ml.so.1", EntryPoint = "nvmlDeviceGetTemperature")] private static extern int GetTemperature(IntPtr handle, uint sensor, out uint value);
    [DllImport("libnvidia-ml.so.1", EntryPoint = "nvmlDeviceGetUtilizationRates")] private static extern int GetUtilization(IntPtr handle, out NvmlUtilization value);
    [DllImport("libnvidia-ml.so.1", EntryPoint = "nvmlShutdown")] private static extern int Stop();
    public int Initialize() => Init();
    public int DeviceCount(out uint count) => Count(out count);
    public int DeviceHandle(uint index, out IntPtr handle) => Handle(index, out handle);
    public int Temperature(IntPtr handle, out uint temperature) => GetTemperature(handle, 0, out temperature);
    public int Utilization(IntPtr handle, out NvmlUtilization utilization) => GetUtilization(handle, out utilization);
    public int Shutdown() => Stop();
}

// NVIDIA's installed native library only. No inferred utilization or fan RPM.
internal sealed class Nvml(INvmlApi? api = null) : IDisposable
{
    private readonly INvmlApi api = api ?? new NativeNvmlApi();
    private bool initialized, missing, disposed, temperatureMissing, utilizationMissing;
    public string? LastError { get; private set; }
    public IReadOnlyList<Measurement> ReadSensors()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var result = new List<Measurement>();
        if (missing) return result;
        var errors = new List<string>();
        try
        {
            if (!initialized)
            {
                var status = api.Initialize();
                if (status != 0) { LastError = "NVML initialization unavailable (status " + status + ")"; return result; }
                initialized = true;
            }
            if (api.DeviceCount(out var count) != 0) { LastError = "NVML device enumeration unavailable"; return result; }
            for (uint i = 0; i < Math.Min(count, 32); i++)
            {
                var handleStatus = api.DeviceHandle(i, out var handle);
                if (handleStatus != 0) { errors.Add($"NVIDIA GPU {i} handle unavailable (status {handleStatus})"); continue; }
                if (!temperatureMissing)
                {
                    try
                    {
                        var status = api.Temperature(handle, out var temperature);
                        if (status == 0 && temperature <= 150)
                            result.Add(new("NVIDIA GPU " + i, temperature, "°C", "NVML nvmlDeviceGetTemperature / GPU " + i));
                        else errors.Add($"NVIDIA GPU {i} temperature unavailable (status {status}, invalid or unsupported reading)");
                    }
                    catch (EntryPointNotFoundException) { temperatureMissing = true; }
                }
                if (!utilizationMissing)
                {
                    try
                    {
                        var status = api.Utilization(handle, out var utilization);
                        if (status == 0 && utilization.Gpu <= 100)
                            result.Add(new("NVIDIA GPU " + i, utilization.Gpu, "%", "NVML nvmlDeviceGetUtilizationRates / GPU " + i));
                        else errors.Add($"NVIDIA GPU {i} utilization unavailable (status {status}, invalid or unsupported reading)");
                    }
                    catch (EntryPointNotFoundException) { utilizationMissing = true; }
                }
            }
            if (temperatureMissing) errors.Add("NVML temperature entry point unavailable");
            if (utilizationMissing) errors.Add("NVML utilization entry point unavailable");
            LastError = errors.Count == 0 ? null : string.Join("; ", errors);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { missing = true; LastError = "Native NVML unavailable: " + e.GetType().Name; }
        return result;
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (!initialized) return;
        initialized = false;
        try { api.Shutdown(); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { LastError = "NVML shutdown unavailable: " + e.GetType().Name; }
    }
}
