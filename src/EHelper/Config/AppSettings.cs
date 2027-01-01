using System.Collections.Generic;
using EHelper.Core;

namespace EHelper.Config
{
    public class AppSettings : ILightingProfile
    {
        public PowerMode PowerMode { get; set; } = PowerMode.Balanced;

        // Varsayılan kapalı: fanlar EC'nin kendi kontrolünde kalır. Açmak için config.json'da true yapın.
        // Fan eğrisi EC sürücüsü (PawnIO) yoksa hiçbir şey yapmaz; bu yüzden varsayılan açık.
        public FanProfile FanProfile { get; set; } = FanProfile.FollowMode;
        public FanCurveData? CustomFanCurve { get; set; } = FanCurveData.Default();
        public List<CustomFanMode> CustomFanModes { get; set; } = new();
        public string? ActiveCustomModeId { get; set; }
        // Windows güç planı: Unchanged = uygulama başlarken Windows planına dokunulmaz.
        public WindowsPowerPlan PowerPlan { get; set; } = WindowsPowerPlan.Unchanged;
        public LedMode LedMode { get; set; } = LedMode.Static;
        public byte LedBrightness { get; set; } = 2;
        public byte Red { get; set; } = 0;
        public byte Green { get; set; } = 180;
        public byte Blue { get; set; } = 255;

        // 3-Zone RGB Lighting colors
        public byte ZoneLeftRed { get; set; } = 0;
        public byte ZoneLeftGreen { get; set; } = 229;
        public byte ZoneLeftBlue { get; set; } = 255;

        public byte ZoneCenterRed { get; set; } = 34;
        public byte ZoneCenterGreen { get; set; } = 197;
        public byte ZoneCenterBlue { get; set; } = 94;

        public byte ZoneRightRed { get; set; } = 239;
        public byte ZoneRightGreen { get; set; } = 68;
        public byte ZoneRightBlue { get; set; } = 68;
        public int CycleSpeed { get; set; } = 0; // 0: Slow, 1: Medium, 2: Fast
        public bool StartWithWindows { get; set; } = true;
        public int PollingIntervalSeconds { get; set; } = 3;
        public int KeyboardIdleTimeoutSeconds { get; set; } = 0; // 0: Off/Disabled, 15, 30, 45, 60, 300
        public bool IsDarkTheme { get; set; } = true;
        /// <summary>Ekran Hz "Otomatik": şarjda en yüksek, pilde 60 Hz.</summary>
        public bool AutoRefreshRate { get; set; }

        // Ek Özellikler: sistem seçenekleri (hepsi varsayılan kapalı; pencere eskisi gibi üstte kalır)
        public bool DisablePciePowerSaving { get; set; }
        public bool DisableStandbyNetwork { get; set; }
        public bool ClamshellMode { get; set; }
        public bool StopNvidiaServicesInEco { get; set; }
        public bool CloseGpuAppsForEco { get; set; }
        public bool KeepWindowOnTop { get; set; } = true;
        /// <summary>Değiştirilen Windows güç ayarlarının önceki değerleri ("ayar|plan|ac/dc").</summary>
        public Dictionary<string, uint> PowerSettingBackup { get; set; } = new();
        /// <summary>Eko'da durdurulan ve Standart'a dönünce yeniden başlatılacak NVIDIA servisleri.</summary>
        public List<string> StoppedNvidiaServices { get; set; } = new();

        public CopilotKeyAction CopilotKeyAction { get; set; } = CopilotKeyAction.WindowsDefault;
        public string? CopilotKeyAppPath { get; set; }
        /// <summary>Bu cihazda Copilot tuşuna en az bir kez basıldı.</summary>
        public bool CopilotKeySeen { get; set; }
        public string Language { get; set; } = "TR";
        public string ThemeAccentColor { get; set; } = "#22D3EE";
        /// <summary>İlk kurulumda true: renk seçilene kadar <see cref="Core.NewYear.DefaultAccentHex"/> izlenir.</summary>
        public bool UsesDefaultAccent { get; set; }
        public List<AppProfile> Profiles { get; set; } = new();
    }
}
