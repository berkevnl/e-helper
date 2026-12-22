using System;
using System.Collections.Generic;
using System.Linq;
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
    /// Dahili ekranın yenileme hızını okur ve değiştirir (Windows ayarlarındaki ile aynı). Dahili ekran
    /// Windows'un ekran yapılandırmasından (QueryDisplayConfig) bulunur; harici monitörlere dokunulmaz.
    /// </summary>
    public static class DisplayRefreshService
    {
        private const int EnumCurrentSettings = -1;
        private const int DispChangeSuccessful = 0;
        private const uint CdsUpdateRegistry = 0x1;
        private const uint DmPelsWidth = 0x80000, DmPelsHeight = 0x100000, DmDisplayFrequency = 0x400000;

        private const uint EdsRawMode = 0x2;
        private static string? _lastReport;

        public static InternalPanel? GetInternalPanel()
        {
            var displays = ActiveDisplays();
            var panel = displays.FirstOrDefault(d => IsInternal(d.Technology))
                ?? (IsMisreportedPanel(displays) ? displays[0] : null);
            if (panel is null)
            {
                Report(displays, null, null);
                return null;
            }

            var current = NewMode();
            if (!EnumDisplaySettingsEx(panel.DeviceName, EnumCurrentSettings, ref current, 0)) return null;

            var result = new InternalPanel(panel.DeviceName, (int)current.dmDisplayFrequency, RatesAt(panel.DeviceName, current, 0));
            Report(displays, result, current);
            return result;
        }

        private static List<int> RatesAt(string device, DevMode current, uint flags)
        {
            var rates = new SortedSet<int>();
            var mode = NewMode();
            for (int i = 0; EnumDisplaySettingsEx(device, i, ref mode, flags); i++)
            {
                if (mode.dmPelsWidth == current.dmPelsWidth && mode.dmPelsHeight == current.dmPelsHeight &&
                    mode.dmBitsPerPel == current.dmBitsPerPel && mode.dmDisplayFrequency > 1)
                {
                    rates.Add((int)mode.dmDisplayFrequency);
                }
            }
            return rates.ToList();
        }

        /// <summary>
        /// Bölüm bir cihazda görünmezse nedeni raporda dursun: ekran türü, Windows'un sunduğu hızlar ve sürücünün
        /// süzülmemiş listesi ("raw"; yalnız bilgi, panelin desteklediği anlamına gelmez, uygulanmaz).
        /// </summary>
        private static void Report(List<ActiveDisplay> displays, InternalPanel? panel, DevMode? current)
        {
            string outputs = string.Join(",", displays.Select(d => d.Technology));
            string key = $"{outputs}|{panel?.CurrentHz}|{string.Join(",", panel?.SupportedHz ?? Array.Empty<int>())}";
            if (key == _lastReport) return;
            _lastReport = key;
            Diagnostics.Record("internal_panel", new Dictionary<string, object?>
            {
                ["outputs"] = outputs,
                ["found"] = panel is not null,
                ["mode"] = current is { } m ? $"{m.dmPelsWidth}x{m.dmPelsHeight}@{m.dmDisplayFrequency}" : null,
                ["rates"] = panel?.SupportedHz,
                ["raw"] = panel is not null && current is { } c ? RatesAt(panel.DeviceName, c, EdsRawMode) : null
            });
        }

        public static bool TrySetRefreshRate(InternalPanel panel, int hz)
        {
            if (!panel.SupportedHz.Contains(hz)) return false;

            var mode = NewMode();
            if (!EnumDisplaySettingsEx(panel.DeviceName, EnumCurrentSettings, ref mode, 0)) return false;
            if (mode.dmDisplayFrequency == hz) return true;

            mode.dmDisplayFrequency = (uint)hz;
            mode.dmFields = DmPelsWidth | DmPelsHeight | DmDisplayFrequency;
            int result = ChangeDisplaySettingsEx(panel.DeviceName, ref mode, IntPtr.Zero, CdsUpdateRegistry, IntPtr.Zero);
            Diagnostics.Mark("refresh_rate", result == DispChangeSuccessful, $"{hz} Hz, sonuç {result}");
            return result == DispChangeSuccessful;
        }

        #region Etkin ekranlar

        private sealed record ActiveDisplay(string DeviceName, int Technology);

        // DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY
        private const int TechOther = -1, TechLvds = 6, TechDisplayPort = 10, TechDisplayPortEmbedded = 11, TechUdiEmbedded = 13;
        private const int TechInternal = unchecked((int)0x80000000);

        private static bool IsInternal(int technology) =>
            technology is TechInternal or TechLvds or TechDisplayPortEmbedded or TechUdiEmbedded;

        /// <summary>
        /// Bazı sürücüler laptop panelini sıradan DisplayPort olarak bildirir. Kapak açıkken tek etkin ekran böyleyse
        /// laptopun kendi ekranı sayılır.
        /// </summary>
        private static bool IsMisreportedPanel(List<ActiveDisplay> displays) =>
            displays.Count == 1 && displays[0].Technology is (TechDisplayPort or TechOther) &&
            PowerEventsService.HasLid() && !PowerEventsService.IsLidClosed;

        /// <summary>Laptopun kendi ekranı dışında etkin bir monitör bağlı mı?</summary>
        public static bool HasExternalMonitor()
        {
            var displays = ActiveDisplays();
            return !IsMisreportedPanel(displays) && displays.Any(d => !IsInternal(d.Technology));
        }

        private static List<ActiveDisplay> ActiveDisplays()
        {
            const uint onlyActivePaths = 2;
            const int insufficientBuffer = 122;
            var displays = new List<ActiveDisplay>();

            int result;
            DisplayPath[] paths;
            uint pathCount;
            int attempts = 0;
            do
            {
                // Boyut sorgusu ile okuma arasında ekran takılıp çıkarılabilir.
                result = GetDisplayConfigBufferSizes(onlyActivePaths, out pathCount, out uint modeCount);
                if (result != 0) { paths = Array.Empty<DisplayPath>(); break; }
                paths = new DisplayPath[pathCount];
                var modes = new byte[modeCount * DisplayModeInfoSize];
                result = QueryDisplayConfig(onlyActivePaths, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            } while (result == insufficientBuffer && ++attempts < 3);

            Diagnostics.Mark("display_config", result == 0, $"QueryDisplayConfig sonuç {result}");
            if (result != 0) return displays;

            for (int i = 0; i < pathCount; i++)
            {
                var name = new SourceName
                {
                    Type = 1, // DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME
                    Size = (uint)Marshal.SizeOf<SourceName>(),
                    AdapterId = paths[i].SourceAdapterId,
                    Id = paths[i].SourceId
                };
                if (DisplayConfigGetDeviceInfo(ref name) == 0)
                    displays.Add(new ActiveDisplay(name.ViewGdiDeviceName, paths[i].OutputTechnology));
            }
            return displays;
        }

        private const int DisplayModeInfoSize = 64;

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct DisplayPath
        {
            public long SourceAdapterId;
            public uint SourceId, SourceModeIndex, SourceStatus;
            public long TargetAdapterId;
            public uint TargetId, TargetModeIndex;
            public int OutputTechnology;
            public uint Rotation, Scaling, RefreshNumerator, RefreshDenominator, ScanLineOrdering, TargetAvailable, TargetStatus;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
        private struct SourceName
        {
            public uint Type, Size;
            public long AdapterId;
            public uint Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string ViewGdiDeviceName;
        }

        [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [In, Out] DisplayPath[] paths, ref uint modeCount, [Out] byte[] modes, IntPtr topology);
        [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref SourceName request);

        #endregion

        private static DevMode NewMode() => new() { dmSize = (ushort)Marshal.SizeOf<DevMode>() };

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

        [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsExW", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettingsEx(string? device, int modeNum, ref DevMode mode, uint flags);

        [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsExW", CharSet = CharSet.Unicode)]
        private static extern int ChangeDisplaySettingsEx(string? device, ref DevMode mode, IntPtr hwnd, uint flags, IntPtr param);
    }
}
