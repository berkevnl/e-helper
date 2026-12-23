using System;
using System.Runtime.InteropServices;
using System.Text;

namespace EHelper.Hardware.Common
{
    public static class NvmlHelper
    {
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")]
        private static extern int nvmlInit();

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
        private static extern int nvmlDeviceGetHandleByIndex(uint index, out IntPtr device);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")]
        private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temp);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetFanSpeed")]
        private static extern int nvmlDeviceGetFanSpeed(IntPtr device, out uint fanSpeed);

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlUtilization
        {
            public uint Gpu;
            public uint Memory;
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetUtilizationRates")]
        private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, ref NvmlUtilization utilization);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetName")]
        private static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

        private static bool _initialized;
        private static IntPtr _deviceHandle = IntPtr.Zero;
        private static bool _dllMissing;
        private static int _initRetryCount;
        private static string _cachedGpuName = "";
        private static bool _suspended;
        private static readonly object _gate = new();

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll", EntryPoint = "nvmlShutdown")]
        private static extern int nvmlShutdown();

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlProcessInfo
        {
            public uint Pid;
            public ulong UsedGpuMemory;
            public uint GpuInstanceId;
            public uint ComputeInstanceId;
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetGraphicsRunningProcesses_v3")]
        private static extern int nvmlDeviceGetGraphicsRunningProcesses(IntPtr device, ref uint count, [Out] NvmlProcessInfo[] infos);

        /// <summary>NVIDIA kartında grafik bağlamı olan süreçler; okunamazsa boş.</summary>
        public static int[] GetGraphicsProcessIds()
        {
            lock (_gate)
            {
                ReadGpuMetrics(); // gerekirse NVML'i açar
                if (!_initialized || _deviceHandle == IntPtr.Zero) return Array.Empty<int>();
                try
                {
                    var infos = new NvmlProcessInfo[256];
                    uint count = (uint)infos.Length;
                    if (nvmlDeviceGetGraphicsRunningProcesses(_deviceHandle, ref count, infos) != 0) return Array.Empty<int>();
                    return infos.Take((int)count).Select(i => (int)i.Pid).Distinct().ToArray();
                }
                catch (EntryPointNotFoundException)
                {
                    return Array.Empty<int>(); // eski sürücü
                }
            }
        }

        /// <summary>NVIDIA kartı kapatılmadan önce NVML'i bırakır; <see cref="Resume"/> çağrılana kadar açılmaz.</summary>
        public static void Suspend()
        {
            lock (_gate)
            {
                _suspended = true;
                if (_initialized)
                {
                    try { nvmlShutdown(); }
                    catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
                }
                _initialized = false;
                _deviceHandle = IntPtr.Zero;
            }
        }

        public static void Resume()
        {
            lock (_gate)
            {
                _suspended = false;
                _initRetryCount = 0;
            }
        }

        public static (uint Temp, uint FanPercent, uint GpuUsagePercent, string GpuName) GetGpuMetrics()
        {
            lock (_gate)
            {
                return ReadGpuMetrics();
            }
        }

        private static (uint Temp, uint FanPercent, uint GpuUsagePercent, string GpuName) ReadGpuMetrics()
        {
            if (_dllMissing || _suspended) return (0, 0, 0, _cachedGpuName);

            try
            {
                if (!_initialized)
                {
                    if (_initRetryCount > 10 && (_initRetryCount % 5 != 0))
                    {
                        _initRetryCount++;
                        return (0, 0, 0, _cachedGpuName);
                    }

                    if (nvmlInit() == 0 && nvmlDeviceGetHandleByIndex(0, out _deviceHandle) == 0 && _deviceHandle != IntPtr.Zero)
                    {
                        _initialized = true;
                        _initRetryCount = 0;
                    }
                    else
                    {
                        _initRetryCount++;
                        return (0, 0, 0, _cachedGpuName);
                    }
                }

                if (_initialized && _deviceHandle != IntPtr.Zero)
                {
                    uint temp = 0;
                    uint fan = 0;
                    uint gpuUsage = 0;

                    int tempRes = nvmlDeviceGetTemperature(_deviceHandle, 0, out uint t);
                    if (tempRes == 0)
                    {
                        temp = t;
                    }
                    else if (tempRes is 15 or 999) // NVML_ERROR_GPU_IS_LOST / GPU asleep
                    {
                        // Re-initialise on a later poll; skip the remaining queries on the stale handle
                        _initialized = false;
                        _deviceHandle = IntPtr.Zero;
                        return (0, 0, 0, _cachedGpuName);
                    }

                    if (nvmlDeviceGetFanSpeed(_deviceHandle, out uint f) == 0)
                        fan = f;

                    var util = new NvmlUtilization();
                    if (nvmlDeviceGetUtilizationRates(_deviceHandle, ref util) == 0)
                    {
                        gpuUsage = Math.Min(util.Gpu, 100);
                    }

                    // Acquire GPU name once
                    if (string.IsNullOrEmpty(_cachedGpuName))
                    {
                        var sb = new StringBuilder(128);
                        if (nvmlDeviceGetName(_deviceHandle, sb, (uint)sb.Capacity) == 0)
                        {
                            _cachedGpuName = FormatGpuName(sb.ToString());
                        }
                    }

                    return (temp, fan, gpuUsage, _cachedGpuName);
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                _dllMissing = true; // no NVIDIA driver: stop trying
            }
            catch
            {
                _initialized = false;
                _deviceHandle = IntPtr.Zero;
            }

            return (0, 0, 0, _cachedGpuName);
        }

        private static string FormatGpuName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "RTX 4070";

            string s = raw.Replace("NVIDIA ", "").Replace("GeForce ", "").Replace(" Laptop GPU", "").Replace(" Graphics", "").Trim();
            if (s.Length > 16) s = s.Substring(0, 16);
            return s;
        }
    }
}
