using System;

namespace EHelper.Core
{
    /// <summary>Sıcaklık (°C) ile fan yüzdesi (0–100) arasındaki bir nokta.</summary>
    public readonly record struct FanCurvePoint(byte TempC, byte Percent);

    /// <summary>
    /// Hangi fan eğrisinin kullanılacağı. <see cref="FollowMode"/>: performans moduna bağlı hazır eğri (varsayılan);
    /// <see cref="Custom"/>: "Özel" kartından çizilen eğri.
    /// </summary>
    public enum FanProfile
    {
        FollowMode = 0,
        Custom = 1,
    }

    /// <summary>
    /// CPU ve GPU fanları için sıcaklık → yüzde eğrisi. Noktalar sıcaklığa göre artan sıradadır.
    /// Ara değerler lineer enterpolasyonla hesaplanır; son noktanın üstü son yüzdeyle sabitlenir.
    /// </summary>
    public sealed class FanCurve
    {
        public const int PointCount = 8;

        public FanCurvePoint[] Cpu { get; }
        public FanCurvePoint[] Gpu { get; }

        /// <summary>
        /// true ise iki fan da en sıcak bileşenin (CPU veya GPU) sıcaklığına göre çalışır ve aynı yüzdeyi alır.
        /// Hazır modlarda kullanılır: GPU genelde CPU'dan daha soğuk kaldığı için fanlar ayrı ayrı sıcaklığa
        /// bağlanınca GPU fanı sürekli daha düşük hızda kalıyordu.
        /// </summary>
        public bool SharedTemp { get; }

        public FanCurve(FanCurvePoint[] cpu, FanCurvePoint[] gpu, bool sharedTemp = false)
        {
            Validate(cpu, nameof(cpu));
            Validate(gpu, nameof(gpu));
            Cpu = cpu;
            Gpu = gpu;
            SharedTemp = sharedTemp;
        }

        /// <summary>Güç moduna karşılık gelen hazır eğri.</summary>
        public static FanCurve ForMode(PowerMode mode) => mode switch
        {
            PowerMode.Silent => Silent,
            PowerMode.Turbo => Turbo,
            _ => Balanced
        };

        // Sessiz: düşük gürültü, sıcaklık yükselince yavaşça hızlanır. Taban %20, 95°C'de %100.
        // Hazır modlar iki fanı ortak (en sıcak bileşen) sıcaklığa bağlar: fanlar birlikte hızlanır.
        public static readonly FanCurve Silent = new(
            Points(20, 25, 30, 35, 45, 60, 80, 100),
            Points(20, 25, 30, 35, 45, 60, 80, 100),
            sharedTemp: true);

        // Dengeli: günlük kullanım için orta seviye.
        public static readonly FanCurve Balanced = new(
            Points(25, 30, 40, 50, 60, 75, 90, 100),
            Points(25, 30, 40, 50, 60, 75, 90, 100),
            sharedTemp: true);

        // Turbo: sıcaklık sınırı için erken ve sert hızlanma.
        public static readonly FanCurve Turbo = new(
            Points(35, 45, 55, 65, 80, 90, 100, 100),
            Points(35, 45, 55, 65, 80, 90, 100, 100),
            sharedTemp: true);

        /// <summary>Seçilen profile göre eğriyi çözer. Özel eğri yoksa modun eğrisine düşer.</summary>
        public static FanCurve Resolve(FanProfile profile, PowerMode mode, FanCurveData? custom) =>
            profile == FanProfile.Custom && custom is not null && custom.IsValid()
                ? custom.ToCurve()
                : ForMode(mode);

        /// <summary>Verilen sıcaklık için hedef fan yüzdesini döndürür.</summary>
        public static byte Evaluate(FanCurvePoint[] points, int tempC)
        {
            if (tempC <= points[0].TempC) return points[0].Percent;

            var last = points[^1];
            if (tempC >= last.TempC) return last.Percent;

            for (int i = 0; i < points.Length - 1; i++)
            {
                var a = points[i];
                var b = points[i + 1];
                if (tempC < b.TempC)
                {
                    int span = b.TempC - a.TempC;
                    int offset = tempC - a.TempC;
                    int value = a.Percent + (b.Percent - a.Percent) * offset / span;
                    return (byte)Math.Clamp(value, 0, 100);
                }
            }

            return last.Percent;
        }

        private static FanCurvePoint[] Points(params byte[] percents)
        {
            // Sıcaklık noktaları sabit: 40, 50, 55, 60, 70, 75, 85, 95 °C
            byte[] temps = { 40, 50, 55, 60, 70, 75, 85, 95 };
            var points = new FanCurvePoint[PointCount];
            for (int i = 0; i < PointCount; i++)
            {
                points[i] = new FanCurvePoint(temps[i], percents[i]);
            }
            return points;
        }

        private static void Validate(FanCurvePoint[] points, string name)
        {
            if (points == null || points.Length != PointCount)
                throw new ArgumentException($"{PointCount} nokta gerekli.", name);

            for (int i = 0; i < points.Length; i++)
            {
                if (points[i].Percent > 100)
                    throw new ArgumentException("Fan yüzdesi 100'ü geçemez.", name);

                if (i > 0 && points[i].TempC <= points[i - 1].TempC)
                    throw new ArgumentException("Sıcaklık noktaları artan sırada olmalı.", name);
            }
        }
    }
}
