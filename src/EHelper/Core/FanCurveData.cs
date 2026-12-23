using System;
using System.Linq;

namespace EHelper.Core
{
    /// <summary>
    /// Kullanıcının çizdiği özel fan eğrisi: CPU ve GPU için sıcaklık–yüzde noktaları.
    /// Hem ayarlarda hem uygulama profilinde saklanır; JSON olarak yazılabilir.
    /// </summary>
    public sealed class FanCurveData
    {
        public const int MinTempC = 20;
        public const int MaxTempC = 100;

        /// <summary>
        /// Özel eğride izin verilen en düşük fan yüzdesi. %0 fanları tamamen durdurur; %20, G770'te fanların
        /// sorunsuz döndüğü ölçülen en düşük değer ve Sessiz modun tabanıdır.
        /// </summary>
        public const int MinPercent = 20;

        // Başlangıç değerleri doğrudan Dengeli hazır eğrisinden alınır. Default()'u çağırmamalı:
        // Default() yeni bir FanCurveData üretir, o da başlangıç değerleri için Default()'u çağırırdı
        // (sonsuz özyineleme, yığın taşması).
        public FanCurvePoint[] Cpu { get; set; } = (FanCurvePoint[])FanCurve.Balanced.Cpu.Clone();
        public FanCurvePoint[] Gpu { get; set; } = (FanCurvePoint[])FanCurve.Balanced.Gpu.Clone();

        /// <summary>
        /// Bu özel fan profilinin temel performans modu (EC güç limiti). Özel profil, fan eğrisiyle birlikte bu modu
        /// uygular; böylece "Özel" tam bir performans modu gibi davranır.
        /// </summary>
        public PowerMode BasePowerMode { get; set; } = PowerMode.Balanced;

        /// <summary>Başlangıç eğrisi: Dengeli hazır eğrisi.</summary>
        public static FanCurveData Default() => new();

        /// <summary>Her iki eğri de 8 nokta, sıcaklıklar aralık içinde ve artan, yüzdeler 0–100 ise geçerlidir.</summary>
        public bool IsValid() => ValidCurve(Cpu) && ValidCurve(Gpu);

        /// <summary>Çalıştırılacak eğri. Alt sınırdan önce kaydedilmiş düşük değerler <see cref="MinPercent"/>'e yükseltilir.</summary>
        public FanCurve ToCurve() => new(WithMinPercent(Cpu), WithMinPercent(Gpu));

        /// <summary>Noktaların, yüzdesi en az <see cref="MinPercent"/> olan bir kopyasını verir.</summary>
        public static FanCurvePoint[] WithMinPercent(FanCurvePoint[] points) =>
            points.Select(p => p with { Percent = Math.Max(p.Percent, (byte)MinPercent) }).ToArray();

        public FanCurveData Clone() => new()
        {
            Cpu = (FanCurvePoint[])Cpu.Clone(),
            Gpu = (FanCurvePoint[])Gpu.Clone(),
            BasePowerMode = BasePowerMode,
        };

        private static bool ValidCurve(FanCurvePoint[]? points)
        {
            if (points is null || points.Length != FanCurve.PointCount) return false;
            for (int i = 0; i < points.Length; i++)
            {
                if (points[i].TempC is < MinTempC or > MaxTempC) return false;
                if (points[i].Percent > 100) return false;
                if (i > 0 && points[i].TempC <= points[i - 1].TempC) return false;
            }
            return true;
        }
    }
}
