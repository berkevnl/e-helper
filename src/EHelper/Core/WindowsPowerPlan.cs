namespace EHelper.Core
{
    /// <summary>
    /// Windows güç planı. Performans modundan (Sessiz / Dengeli / Turbo) bağımsızdır; yalnızca
    /// Ek Özellikler penceresinden ya da bir uygulama profilinden değiştirilir.
    /// <see cref="Unchanged"/>: profil bu planı değiştirmez.
    /// </summary>
    public enum WindowsPowerPlan
    {
        Unchanged = 0,
        PowerSaver = 1,
        Balanced = 2,
        HighPerformance = 3,
    }
}
