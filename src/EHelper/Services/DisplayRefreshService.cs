using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;

namespace EHelper.Services
{
    /// <summary>Laptopun kendi ekranı: geçerli yenileme hızı ve mevcut çözünürlükte desteklenen hızlar.</summary>
    public sealed record InternalPanel(string DeviceName, int CurrentHz, IReadOnlyList<int> SupportedHz)
    {
        public int MaxHz => SupportedHz.Count > 0 ? SupportedHz.Max() : CurrentHz;
        /// <summary>Düşük seçenek: 60 Hz varsa 60, yoksa en düşük hız.</summary>
        public int LowHz => SupportedHz.Contains(60) ? 60 : (SupportedHz.Count > 0 ? SupportedHz.Min() : CurrentHz);
        public bool CanSwitch => LowHz < MaxHz;
    }

    /// <summary>
    /// Dahili ekranın yenileme hızını okur ve değiştirir (Windows ayarlarındaki ile aynı). Dahili ekran WMI ile
    /// bulunur; harici monitörlere dokunulmaz.
    /// </summary>
    public static class DisplayRefreshService
    {
        private const int EnumCurrentSettings = -1;
        private const int DispChangeSuccessful = 0;
        private const uint AttachedToDesktop = 0x1;
        private const uint CdsUpdateRegistry = 0x1;
        private const uint DmPelsWidth = 0x80000, DmPelsHeight = 0x100000, DmDisplayFrequency = 0x400000;

        public static InternalPanel? GetInternalPanel()
        {
            var internalCodes = InternalMonitorCodes();
            if (internalCodes.Count == 0) return null;

            for (uint i = 0; ; i++)
            {
                var adapter = new DisplayDevice { cb = Marshal.SizeOf<DisplayDevice>() };
                if (!EnumDisplayDevices(null, i, ref adapter, 0)) return null;
                if ((adapter.StateFlags & AttachedToDesktop) == 0) continue;

                var monitor = new DisplayDevice { cb = Marshal.SizeOf<DisplayDevice>() };
                if (!EnumDisplayDevices(adapter.DeviceName, 0, ref monitor, 0)) continue;

                // Win32 "MONITOR\ABC1234\..." ile WMI "DISPLAY\ABC1234\..." aynı ekran kodunu taşır.
                var parts = monitor.DeviceID.Split('\\');
                if (parts.Length < 2 || !internalCodes.Contains(parts[1])) continue;

                var current = NewMode();
                if (!EnumDisplaySettings(adapter.DeviceName, EnumCurrentSettings, ref current)) continue;

                var rates = new SortedSet<int>();
                var mode = NewMode();
                for (int m = 0; EnumDisplaySettings(adapter.DeviceName, m, ref mode); m++)
                {
                    if (mode.dmPelsWidth == current.dmPelsWidth && mode.dmPelsHeight == current.dmPelsHeight &&
                        mode.dmBitsPerPel == current.dmBitsPerPel && mode.dmDisplayFrequency > 1)
                    {
                        rates.Add((int)mode.dmDisplayFrequency);
                    }
                }

                return new InternalPanel(adapter.DeviceName, (int)current.dmDisplayFrequency, rates.ToList());
            }
        }

        public static bool TrySetRefreshRate(InternalPanel panel, int hz)
        {
            if (!panel.SupportedHz.Contains(hz)) return false;

            var mode = NewMode();
            if (!EnumDisplaySettings(panel.DeviceName, EnumCurrentSettings, ref mode)) return false;
            if (mode.dmDisplayFrequency == hz) return true;

            mode.dmDisplayFrequency = (uint)hz;
            mode.dmFields = DmPelsWidth | DmPelsHeight | DmDisplayFrequency;
            int result = ChangeDisplaySettingsEx(panel.DeviceName, ref mode, IntPtr.Zero, CdsUpdateRegistry, IntPtr.Zero);
            Diagnostics.Mark("refresh_rate", result == DispChangeSuccessful, $"{hz} Hz, sonuç {result}");
            return result == DispChangeSuccessful;
        }

        private static HashSet<string> InternalMonitorCodes()
        {
            var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\wmi",
                    "SELECT InstanceName, VideoOutputTechnology FROM WmiMonitorConnectionParams");
                foreach (ManagementObject obj in searcher.Get())
                {
                    using (obj)
                    {
                        // Dahili (0x80000000), gömülü DisplayPort (11), gömülü UDI (13)
                        long technology = Convert.ToInt64(obj["VideoOutputTechnology"]);
                        if (technology is not (0x80000000L or -2147483648L or 11 or 13)) continue;

                        var parts = (obj["InstanceName"] as string ?? "").Split('\\');
                        if (parts.Length >= 2) codes.Add(parts[1]);
                    }
                }
            }
            catch (Exception ex) when (ex is ManagementException or COMException or InvalidCastException or OverflowException)
            {
                Diagnostics.Mark("internal_panel", false, ex.Message);
            }
            return codes;
        }

        private static DevMode NewMode() => new() { dmSize = (ushort)Marshal.SizeOf<DevMode>() };

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DisplayDevice
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public uint StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public uint dmFields;
            public int dmPositionX, dmPositionY;
            public uint dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplayDevices(string? device, uint index, ref DisplayDevice displayDevice, uint flags);

        [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettings(string? device, int modeNum, ref DevMode mode);

        [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsExW", CharSet = CharSet.Unicode)]
        private static extern int ChangeDisplaySettingsEx(string? device, ref DevMode mode, IntPtr hwnd, uint flags, IntPtr param);
    }
}
