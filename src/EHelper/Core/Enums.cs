using System;

namespace EHelper.Core
{
    /// <summary>
    /// Güç modu. Değerler EC'ye (SUB_POWER_MODE) yazılır; değiştirilirse kayıtlı ayarlar kayabilir.
    /// </summary>
    public enum PowerMode : uint
    {
        Turbo = 0,
        Balanced = 1,
        Silent = 2
    }

    public enum LedMode : byte
    {
        Off = 0,
        Static = 1,
        Cycle = 2,
        Breathing = 3,
        ColorfulCycle = 6,
        Rainbow = 7,
        Ambilight = 7,
        TripleZone = 10
    }

    public enum LedZone : uint
    {
        All = 0,
        KeyboardLeft = 3,
        KeyboardCenter = 4,
        KeyboardRight = 5,
        AllKeyboard = 6,
        Trunk = 7,
        Logo = 8
    }
}
