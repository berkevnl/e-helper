namespace EHelper.Core
{
    /// <summary>
    /// Power mode + keyboard lighting state shared by the global settings, app profiles and the live UI state.
    /// </summary>
    public interface ILightingProfile
    {
        PowerMode PowerMode { get; set; }
        /// <summary>Windows güç planı; performans modundan bağımsız.</summary>
        WindowsPowerPlan PowerPlan { get; set; }
        /// <summary>Fan eğrisi seçimi: moda bağlı ya da özel.</summary>
        FanProfile FanProfile { get; set; }
        /// <summary>Özel fan eğrisi (<see cref="FanProfile.Custom"/> iken kullanılır).</summary>
        FanCurveData? CustomFanCurve { get; set; }
        LedMode LedMode { get; set; }
        byte LedBrightness { get; set; }
        int CycleSpeed { get; set; }

        byte Red { get; set; }
        byte Green { get; set; }
        byte Blue { get; set; }

        byte ZoneLeftRed { get; set; }
        byte ZoneLeftGreen { get; set; }
        byte ZoneLeftBlue { get; set; }
        byte ZoneCenterRed { get; set; }
        byte ZoneCenterGreen { get; set; }
        byte ZoneCenterBlue { get; set; }
        byte ZoneRightRed { get; set; }
        byte ZoneRightGreen { get; set; }
        byte ZoneRightBlue { get; set; }
    }

    public static class LightingProfileExtensions
    {
        /// <summary>
        /// Copies LED mode, brightness, single color and 3-zone colors.
        /// Performance mode, Windows power plan, fan curve choice and cycle speed are copied only when
        /// <paramref name="includePowerAndSpeed"/> is true.
        /// </summary>
        public static void CopyLightingTo(this ILightingProfile src, ILightingProfile dst, bool includePowerAndSpeed = true)
        {
            if (includePowerAndSpeed)
            {
                dst.PowerMode = src.PowerMode;
                dst.PowerPlan = src.PowerPlan;
                dst.FanProfile = src.FanProfile;
                dst.CustomFanCurve = src.CustomFanCurve?.Clone();
                dst.CycleSpeed = src.CycleSpeed;
            }

            dst.LedMode = src.LedMode;
            dst.LedBrightness = src.LedBrightness;
            dst.Red = src.Red;
            dst.Green = src.Green;
            dst.Blue = src.Blue;
            dst.ZoneLeftRed = src.ZoneLeftRed;
            dst.ZoneLeftGreen = src.ZoneLeftGreen;
            dst.ZoneLeftBlue = src.ZoneLeftBlue;
            dst.ZoneCenterRed = src.ZoneCenterRed;
            dst.ZoneCenterGreen = src.ZoneCenterGreen;
            dst.ZoneCenterBlue = src.ZoneCenterBlue;
            dst.ZoneRightRed = src.ZoneRightRed;
            dst.ZoneRightGreen = src.ZoneRightGreen;
            dst.ZoneRightBlue = src.ZoneRightBlue;
        }
    }
}
