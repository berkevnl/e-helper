using System;

namespace EHelper.Core
{
    /// <summary>
    /// Kullanıcının oluşturduğu adlandırılmış özel fan modu. Eğri ve temel güç modunu (<see cref="FanCurveData.BasePowerMode"/>) taşır.
    /// Hazır profiller "Özel" seçildiğinde bu modlardan birini seçer.
    /// </summary>
    public sealed class CustomFanMode
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = string.Empty;
        public FanCurveData Curve { get; set; } = FanCurveData.Default();
    }
}
