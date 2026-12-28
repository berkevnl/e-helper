using System;
using System.Linq;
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

        // --- Non-waking Windows kernel PCI power state (CfgMgr32) ---
        [StructLayout(LayoutKind.Sequential)]
        private struct DEVPROPKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        private const uint CR_SUCCESS = 0;
        private const uint CM_GETIDLIST_FILTER_PRESENT = 0x00000100;
        private const uint CM_GETIDLIST_FILTER_CLASS = 0x00000200;
        private const uint CM_LOCATE_DEVNODE_NORMAL = 0x00000000;
        private const int PowerDeviceD0 = 1;
        private const string DisplayClassGuid = "{4d36e968-e325-11ce-bfc1-08002be10318}";

        private static DEVPROPKEY DEVPKEY_Device_DeviceDesc = new()
        {
            fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
            pid = 2
        };

        private static DEVPROPKEY DEVPKEY_Device_PowerData = new()
        {
            fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
            pid = 32
        };

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Get_Device_ID_List_SizeW(out uint pulLen, string pszFilter, uint ulFlags);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Get_Device_ID_ListW(string pszFilter, char[] Buffer, uint BufferLen, uint ulFlags);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Get_DevNode_PropertyW(
            uint dnDevInst,
            ref DEVPROPKEY PropertyKey,
            out uint PropertyType,
            byte[]? PropertyBuffer,
            ref uint PropertyBufferSize,
            uint ulFlags);

        // --- Non-waking Windows DxgKrnl dedicated VRAM usage check (pdh.dll) ---
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQuery(string? szDataSource, IntPtr dwUserData, out IntPtr phQuery);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounterW(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr hQuery);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhGetFormattedCounterArrayW(IntPtr hCounter, uint dwFormat, ref uint lpdwBufferSize, ref uint lpdwItemCount, IntPtr ItemBuffer);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr hQuery);

        [StructLayout(LayoutKind.Sequential)]
        private struct PDH_FMT_COUNTERVALUE_ITEM_W
        {
            public IntPtr szName;
            public uint CStatus;
            public uint Pad;
            public long LongValue;
        }

        private const uint PDH_FMT_LARGE = 0x00000400;
        // Boşta adanmış VRAM ~0-4 MB kalır; dGPU'da oyun, 3D uygulama, HDMI çıkışı veya MUX modu açıkken >> 16 MB olur.
        private const long ActiveDedicatedVramThresholdBytes = 16L * 1024L * 1024L;
        private const long SampleCacheMs = 1_500;

        private static bool _initialized;
        private static IntPtr _deviceHandle = IntPtr.Zero;
        private static bool _dllMissing;
        private static int _initRetryCount;
        private static string _cachedGpuName = "";
        private static bool _suspended;
        private static readonly object _gate = new();

        private static bool _devNodeSearched;
        private static uint _nvDevInst;
        private static bool _pdhInitAttempted;
        private static IntPtr _pdhQuery = IntPtr.Zero;
        private static IntPtr _pdhCounter = IntPtr.Zero;
        private static volatile bool _isSleeping;
        private static long _lastSampleTicks;
        private static (uint Temp, uint FanPercent, uint GpuUsagePercent, string GpuName) _lastSample;

        static NvmlHelper()
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                lock (_gate)
                {
                    ShutdownNvmlLocked();
                    ClosePdhLocked();
                }
            };
        }

        /// <summary>NVIDIA ekran kartı D3 uykusundayken veya boşta (aktif adanmış VRAM yükü yokken) true döner.</summary>
        public static bool IsGpuSleeping => _isSleeping;

        private static void EnsureNvidiaDevNode()
        {
            if (_devNodeSearched) return;
            _devNodeSearched = true;

            try
            {
                uint flags = CM_GETIDLIST_FILTER_CLASS | CM_GETIDLIST_FILTER_PRESENT;
                if (CM_Get_Device_ID_List_SizeW(out uint len, DisplayClassGuid, flags) != CR_SUCCESS || len == 0)
                    return;

                var buf = new char[len];
                if (CM_Get_Device_ID_ListW(DisplayClassGuid, buf, len, flags) != CR_SUCCESS)
                    return;

                string all = new string(buf);
                foreach (string id in all.Split('\0', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (id.StartsWith("PCI\\VEN_10DE", StringComparison.OrdinalIgnoreCase))
                    {
                        if (CM_Locate_DevNodeW(out uint devInst, id, CM_LOCATE_DEVNODE_NORMAL) == CR_SUCCESS)
                        {
                            _nvDevInst = devInst;
                            ReadGpuNameWithoutWaking(devInst);
                            return;
                        }
                    }
                }
            }
            catch { }
        }

        private static void ReadGpuNameWithoutWaking(uint devInst)
        {
            try
            {
                uint size = 512;
                var buf = new byte[size];
                if (CM_Get_DevNode_PropertyW(devInst, ref DEVPKEY_Device_DeviceDesc, out _, buf, ref size, 0) == CR_SUCCESS && size >= 2)
                {
                    string desc = Encoding.Unicode.GetString(buf, 0, (int)size).TrimEnd('\0');
                    if (!string.IsNullOrWhiteSpace(desc))
                    {
                        _cachedGpuName = FormatGpuName(desc);
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// Kartı uyandırmadan Windows çekirdeğinden PCI güç durumunu okur.
        /// D0 (uyanık) ya da okunamazsa true, D1/D2/D3 (uykuda) ise false döner.
        /// </summary>
        private static bool IsNvidiaDeviceAwake()
        {
            EnsureNvidiaDevNode();
            if (_nvDevInst == 0) return true;

            try
            {
                uint size = 128;
                var buf = new byte[size];
                if (CM_Get_DevNode_PropertyW(_nvDevInst, ref DEVPKEY_Device_PowerData, out _, buf, ref size, 0) == CR_SUCCESS && size >= 8)
                {
                    int powerState = BitConverter.ToInt32(buf, 4);
                    if (powerState > 0) return powerState == PowerDeviceD0;
                }
            }
            catch { }

            return true;
        }

        /// <summary>
        /// NVML'i çağırmadan ve kartı uyandırmadan DxgKrnl adanmış VRAM kullanımını PDH üzerinden okur.
        /// En az 16 MB adanmış VRAM ayrılmışsa (oyun/3D/HDMI/MUX) ya da PDH erişilemiyorsa true döner.
        /// </summary>
        private static bool HasActiveDedicatedVramWorkload()
        {
            try
            {
                if (!_pdhInitAttempted)
                {
                    _pdhInitAttempted = true;
                    if (PdhOpenQuery(null, IntPtr.Zero, out IntPtr q) == 0 &&
                        PdhAddEnglishCounterW(q, "\\GPU Adapter Memory(*)\\Dedicated Usage", IntPtr.Zero, out IntPtr c) == 0)
                    {
                        _pdhQuery = q;
                        _pdhCounter = c;
                    }
                    else if (q != IntPtr.Zero)
                    {
                        PdhCloseQuery(q);
                    }
                }

                if (_pdhQuery == IntPtr.Zero || _pdhCounter == IntPtr.Zero)
                    return true;

                if (PdhCollectQueryData(_pdhQuery) != 0)
                    return true;

                uint sz = 0, cnt = 0;
                PdhGetFormattedCounterArrayW(_pdhCounter, PDH_FMT_LARGE, ref sz, ref cnt, IntPtr.Zero);
                if (sz == 0 || cnt == 0)
                    return false;

                IntPtr mem = Marshal.AllocHGlobal((int)sz);
                try
                {
                    if (PdhGetFormattedCounterArrayW(_pdhCounter, PDH_FMT_LARGE, ref sz, ref cnt, mem) != 0)
                        return true;

                    long maxBytes = 0;
                    int stride = Marshal.SizeOf<PDH_FMT_COUNTERVALUE_ITEM_W>();
                    for (int i = 0; i < cnt; i++)
                    {
                        var item = Marshal.PtrToStructure<PDH_FMT_COUNTERVALUE_ITEM_W>(IntPtr.Add(mem, i * stride));
                        if (item.CStatus == 0 && item.LongValue > maxBytes)
                            maxBytes = item.LongValue;
                    }

                    return maxBytes >= ActiveDedicatedVramThresholdBytes;
                }
                finally
                {
                    Marshal.FreeHGlobal(mem);
                }
            }
            catch
            {
                return true;
            }
        }

        private static void ShutdownNvmlLocked()
        {
            if (_initialized)
            {
                try { nvmlShutdown(); }
                catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
                catch { }
            }
            _initialized = false;
            _deviceHandle = IntPtr.Zero;
        }

        private static void ClosePdhLocked()
        {
            if (_pdhQuery != IntPtr.Zero)
            {
                try { PdhCloseQuery(_pdhQuery); } catch { }
                _pdhQuery = IntPtr.Zero;
                _pdhCounter = IntPtr.Zero;
            }
            _pdhInitAttempted = false;
        }

        /// <summary>NVIDIA kartında grafik bağlamı olan süreçler; kart uykudaysa uyandırmadan boş döner.</summary>
        public static int[] GetGraphicsProcessIds()
        {
            lock (_gate)
            {
                if (!IsNvidiaDeviceAwake()) return Array.Empty<int>();
                ReadGpuMetrics(requireActiveWorkload: false);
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
                _isSleeping = true;
                _lastSampleTicks = 0;
                ShutdownNvmlLocked();
                ClosePdhLocked();
            }
        }

        public static void Resume()
        {
            lock (_gate)
            {
                _suspended = false;
                _initRetryCount = 0;
                _lastSampleTicks = 0;
                _devNodeSearched = false;
                _nvDevInst = 0;
            }
        }

        public static (uint Temp, uint FanPercent, uint GpuUsagePercent, string GpuName) GetGpuMetrics()
        {
            lock (_gate)
            {
                return ReadGpuMetrics(requireActiveWorkload: true);
            }
        }

        private static (uint Temp, uint FanPercent, uint GpuUsagePercent, string GpuName) ReadGpuMetrics(bool requireActiveWorkload)
        {
            EnsureNvidiaDevNode();
            if (_dllMissing || _suspended)
            {
                _isSleeping = true;
                return (0, 0, 0, _cachedGpuName);
            }

            long now = Environment.TickCount64;

            // Aynı yoklama turunda (ExcaliburBridge + SystemResourceMonitor) NVML'i iki kez çağırmayı önle.
            if (requireActiveWorkload && _lastSampleTicks > 0 && (now - _lastSampleTicks) < SampleCacheMs)
            {
                return _lastSample;
            }

            // Kart D3 uykusundayken ya da dGPU'da aktif bir iş yükü yokken NVML'i kapalı tut (Optimus uykusunu bozma).
            if (!IsNvidiaDeviceAwake() || (requireActiveWorkload && !HasActiveDedicatedVramWorkload()))
            {
                ShutdownNvmlLocked();
                _isSleeping = true;
                _lastSample = (0, 0, 0, _cachedGpuName);
                _lastSampleTicks = now;
                return _lastSample;
            }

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
                        ShutdownNvmlLocked();
                        _isSleeping = true;
                        return (0, 0, 0, _cachedGpuName);
                    }

                    if (nvmlDeviceGetFanSpeed(_deviceHandle, out uint f) == 0)
                        fan = f;

                    var util = new NvmlUtilization();
                    if (nvmlDeviceGetUtilizationRates(_deviceHandle, ref util) == 0)
                    {
                        gpuUsage = Math.Min(util.Gpu, 100);
                    }

                    // Acquire GPU name once if PnP didn't already provide it
                    if (string.IsNullOrEmpty(_cachedGpuName))
                    {
                        var sb = new StringBuilder(128);
                        if (nvmlDeviceGetName(_deviceHandle, sb, (uint)sb.Capacity) == 0)
                        {
                            _cachedGpuName = FormatGpuName(sb.ToString());
                        }
                    }

                    _isSleeping = false;
                    _lastSample = (temp, fan, gpuUsage, _cachedGpuName);
                    _lastSampleTicks = now;
                    return _lastSample;
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                _dllMissing = true; // no NVIDIA driver: stop trying
            }
            catch
            {
                ShutdownNvmlLocked();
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
