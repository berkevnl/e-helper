using System.Runtime.InteropServices;
using EHelper.Platform;
namespace EHelper.Linux;

// NVML nvmlUtilization_t: two unsigned 32-bit percentages, not VRAM allocation.
[StructLayout(LayoutKind.Sequential)]
internal struct NvmlUtilization { public uint Gpu; public uint Memory; }
// nvmlValue_t is an 8-byte union; utilization samples use unsigned int.
[StructLayout(LayoutKind.Explicit, Size = 8)]
internal struct NvmlSampleValue { [FieldOffset(0)] public uint UnsignedInt; }
[StructLayout(LayoutKind.Sequential)]
internal struct NvmlSample { public ulong Timestamp; public NvmlSampleValue Value; }
internal interface INvmlApi
{
    int Initialize();
    int DeviceCount(out uint count);
    int DeviceHandle(uint index, out IntPtr handle);
    int Temperature(IntPtr handle, out uint temperature);
    int Utilization(IntPtr handle, out NvmlUtilization utilization);
    int Samples(IntPtr handle, ulong since, out NvmlSample[] samples);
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
    [DllImport("libnvidia-ml.so.1", EntryPoint = "nvmlDeviceGetSamples")]
    private static extern int GetSamples(IntPtr handle, uint type, ulong since, out uint valueType,
        ref uint count, [Out] NvmlSample[]? samples);
    public int Samples(IntPtr handle, ulong since, out NvmlSample[] samples)
    {
        samples = [];
        uint count = 0;
        var status = GetSamples(handle, 1, since, out var type, ref count, null);
        // Bound native allocations; a size race is handled by instant fallback.
        if (status != 0) return status;
        if (count == 0 || count > 4096 || type != 1) return 2;
        var buffer = new NvmlSample[count];
        status = GetSamples(handle, 1, since, out type, ref count, buffer);
        if (status != 0) return status;
        if (type != 1 || count > buffer.Length) return 2;
        samples = buffer[..(int)count];
        return 0;
    }
    public int Initialize() => Init();
    public int DeviceCount(out uint count) => Count(out count);
    public int DeviceHandle(uint index, out IntPtr handle) => Handle(index, out handle);
    public int Temperature(IntPtr handle, out uint temperature) => GetTemperature(handle, 0, out temperature);
    public int Utilization(IntPtr handle, out NvmlUtilization utilization) => GetUtilization(handle, out utilization);
    public int Shutdown() => Stop();
}

// NVIDIA's installed native library only. No inferred utilization or fan RPM.
internal sealed class Nvml(INvmlApi? api = null, TimeProvider? time = null) : IDisposable
{
    private readonly INvmlApi api = api ?? new NativeNvmlApi();
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly Dictionary<uint, ulong> lastSample = [];
    private bool initialized, missing, disposed, temperatureMissing, utilizationMissing, samplesMissing;
    private double? SampleUsage(uint index, IntPtr handle)
    {
        if (samplesMissing) return null;
        var now = (ulong)Math.Max(0, clock.GetUtcNow().ToUnixTimeMilliseconds()) * 1000;
        var since = lastSample.GetValueOrDefault(index, now > 3_000_000 ? now - 3_000_000 : 0);
        // Do not replay arbitrarily old readings after a suspended desktop.
        since = Math.Max(since, now > 60_000_000 ? now - 60_000_000 : 0);
        try
        {
            if (api.Samples(handle, since, out var samples) != 0) return null;
            var fresh = samples.Where(s => s.Timestamp > since && s.Timestamp <= now && s.Value.UnsignedInt <= 100)
                .DistinctBy(s => s.Timestamp).ToArray();
            if (fresh.Length == 0) return null;
            lastSample[index] = fresh.Max(s => s.Timestamp);
            return fresh.Average(s => (double)s.Value.UnsignedInt);
        }
        catch (EntryPointNotFoundException) { samplesMissing = true; return null; }
    }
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
                // The driver's buffered samples cover short bursts between UI ticks,
                // without an extra polling thread or waking the GPU more often.
                var average = SampleUsage(i, handle);
                if (average is { } usage)
                    result.Add(new("NVIDIA GPU " + i, usage, "%", "NVML nvmlDeviceGetSamples / GPU " + i + " (sample mean since previous refresh)"));
                else if (!utilizationMissing)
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
