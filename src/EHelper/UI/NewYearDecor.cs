using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EHelper.Core;
using EHelper.Services;

namespace EHelper.UI
{
    /// <summary>
    /// Geçici yılbaşı süsleri (piksel çizim). Son günden sonra hiçbir öğe yer kaplamaz ve zamanlayıcı çalışmaz.
    /// </summary>
    public abstract class NewYearDecor : FrameworkElement
    {
        protected static readonly uint[] Bulbs = { 0xFFFF4D5E, 0xFFFFC83D, 0xFF3DDC84, 0xFF4CC9FF, 0xFFD77BFF };

        private readonly int _fixedCols;
        private readonly int _fixedRows;
        private readonly bool _fine;
        private long _lastTick;
        private readonly DispatcherTimer? _timer;
        private Window? _window;
        private WriteableBitmap? _bitmap;
        private uint[] _pixels = Array.Empty<uint>();

        protected int Cols { get; private set; }
        protected int Rows { get; private set; }
        /// <summary>Oynatılan süre (sn). Pencere arkadayken ilerlemez, dönünce kaldığı yerden sürer.</summary>
        protected double Time { get; private set; } = 2;
        /// <summary>Son kareden bu yana geçen süre (sn).</summary>
        protected double Step { get; private set; }
        /// <summary>Bir çizim pikseli başına bitmap pikseli: 1'den büyükse hareketler ekran pikseli hassasiyetindedir.</summary>
        protected int Fine { get; private set; } = 1;

        /// <param name="fixedCols">0 ise (satırla birlikte) verilen alanı doldurur ve yerleşime boyut eklemez.</param>
        /// <param name="fixedRows">0 ise verilen alanı doldurur.</param>
        /// <param name="frameMs">0 ise sabit resimdir.</param>
        protected NewYearDecor(int fixedCols, int fixedRows, int frameMs, bool fine = false)
        {
            _fixedCols = fixedCols;
            _fixedRows = fixedRows;
            _fine = fine;
            IsHitTestVisible = false;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            if (!NewYear.IsActive)
            {
                Visibility = Visibility.Collapsed;
                return;
            }

            // Windows'ta animasyonlar kapalıysa tek kare çizilir.
            if (frameMs == 0 || !SystemParameters.ClientAreaAnimation) return;
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(frameMs) };
            _timer.Tick += (_, _) =>
            {
                long now = Environment.TickCount64;
                Step = Math.Min((now - _lastTick) / 1000.0, 0.1);
                _lastTick = now;
                Time += Step;
                Paint();
            };
            // Yalnızca pencere açık ve öndeyken çalışır: tepside ya da oyun sırasında işlemci harcamaz.
            Loaded += (_, _) =>
            {
                if (Window.GetWindow(this) is not { } window || _window is not null) return;
                _window = window;
                window.Activated += (_, _) => UpdateTimer();
                window.Deactivated += (_, _) => UpdateTimer();
                IsVisibleChanged += (_, _) => UpdateTimer();
                UpdateTimer();
            };
        }

        private void UpdateTimer()
        {
            if (IsVisible && _window is { IsActive: true }) _timer?.Start();
            else _timer?.Stop();
        }

        /// <summary>Bir çizim pikselinin DIP boyutu: her ölçekte tam sayıda ekran pikseline denk gelir.</summary>
        protected double Cell
        {
            get
            {
                double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
                return Math.Max(1, Math.Round(2 * dpi)) / dpi;
            }
        }

        protected override System.Windows.Size MeasureOverride(System.Windows.Size available) =>
            new(_fixedCols * Cell, _fixedRows * Cell);

        protected override void OnRender(DrawingContext dc)
        {
            int fine = _fine ? (int)Math.Round(Cell * VisualTreeHelper.GetDpi(this).DpiScaleX) : 1;
            double cell = Cell / fine;
            int cols = _fixedCols > 0 ? _fixedCols * fine : (int)Math.Ceiling(ActualWidth / cell);
            int rows = _fixedRows > 0 ? _fixedRows * fine : (int)Math.Ceiling(ActualHeight / cell);
            Fine = fine;
            if (cols <= 0 || rows <= 0) return;
            if (_bitmap is null || cols != Cols || rows != Rows)
            {
                Cols = cols;
                Rows = rows;
                _pixels = new uint[cols * rows];
                _bitmap = new WriteableBitmap(cols, rows, 96, 96, PixelFormats.Bgra32, null);
                Resized();
            }
            Paint();
            dc.DrawImage(_bitmap, new Rect(0, 0, cols * cell, rows * cell));
        }

        /// <summary>Çizim alanı ilk kez ya da yeniden boyutlandı.</summary>
        protected virtual void Resized() { }

        protected void Paint()
        {
            if (_bitmap is null) return;
            Array.Clear(_pixels);
            Draw();
            _bitmap.WritePixels(new Int32Rect(0, 0, Cols, Rows), _pixels, Cols * 4, 0);
        }

        protected abstract void Draw();

        protected void Dot(int x, int y, uint color)
        {
            if (x >= 0 && y >= 0 && x < Cols && y < Rows) _pixels[y * Cols + x] = color;
        }

        protected void Box(int x, int y, int w, int h, uint color)
        {
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    Dot(x + i, y + j, color);
        }

        /// <summary>Kesirli konuma bir çizim pikseli koyar.</summary>
        protected void Block(double x, double y, uint color) =>
            Box((int)Math.Round(x * Fine), (int)Math.Round(y * Fine), Fine, Fine, color);

        protected void Sprite(string[] rows, double x, double y)
        {
            for (int j = 0; j < rows.Length; j++)
                for (int i = 0; i < rows[j].Length; i++)
                    if (Ink(rows[j][i]) is var color and not 0) Block(x + i, y + j, color);
        }

        protected static uint Lerp(uint a, uint b, double k)
        {
            uint result = 0;
            for (int shift = 0; shift < 32; shift += 8)
            {
                double from = a >> shift & 0xFF, to = b >> shift & 0xFF;
                result |= (uint)Math.Round(from + (to - from) * k) << shift;
            }
            return result;
        }

        protected static uint Dim(uint c) => Lerp(0xFF000000, c, 0.4);

        protected static double Smooth(double from, double to, double x)
        {
            double t = Math.Clamp((x - from) / (to - from), 0, 1);
            return t * t * (3 - 2 * t);
        }

        private static uint Ink(char c) => c switch
        {
            'W' => 0xFFFFFFFF, // kar
            'S' => 0xFFC4D6F2, // kar gölgesi
            'R' => 0xFFE5384B,
            'D' => 0xFFA81F35,
            'G' => 0xFF2F9E62,
            'F' => 0xFF1E7049,
            'Y' => 0xFFFFD34E,
            'O' => 0xFFFF9838,
            'B' => 0xFF6B4630,
            'K' => 0xFF1B1D2A,
            'U' => 0xFF4F6BD8,
            'E' => 0xFF8FA4D0, // dış çizgi: açık temada beyaz kaybolmasın
            _ => 0
        };
    }

    /// <summary>Başlıktaki Noel Baba şapkası.</summary>
    public sealed class NewYearHat : NewYearDecor
    {
        private static readonly string[] Hat =
        {
            "...RRR...",
            "..RRRRR..",
            ".RRRRRDR.",
            ".RRRRD.WW",
            "WWWWWW.WW",
            "SWWWWS..."
        };

        public NewYearHat() : base(9, 6, 0) { }

        protected override void Draw() => Sprite(Hat, 0, 0);
    }

    /// <summary>
    /// Pencereyi çerçeve gibi saran, elle asılmış gibi düzensiz ışık dizisi. Bazı kesimleri kartın arkasına geçer:
    /// orada yalnızca kartın dışına taşan kısım ve sızan ışık görünür.
    /// </summary>
    public sealed class NewYearLights : NewYearDecor
    {
        // MainWindow.xaml'daki RootCard ile aynı (DIP).
        private const double CardMargin = 8, CardRadius = 12;

        private readonly record struct Bulb(int X, int Y, uint Color, double Period, double Phase, bool Behind);

        private readonly List<(int X, int Y, bool Behind)> _wire = new();
        private readonly List<Bulb> _bulbs = new();
        private double _pad, _radius, _width, _height;

        public NewYearLights() : base(0, 0, 100) { }

        protected override void Resized()
        {
            _pad = CardMargin / Cell;
            _radius = CardRadius / Cell;
            _width = ActualWidth / Cell - 2 * _pad;
            _height = ActualHeight / Cell - 2 * _pad;
            _wire.Clear();
            _bulbs.Clear();
            if (_width < 40 || _height < 40) return;

            var random = new Random(27); // sabit tohum: pencere her açıldığında aynı dizi
            double length = 2 * (_width + _height) - 8 * _radius + 2 * Math.PI * _radius;

            double spanStart = 0, span = 24, sag = 2, nextBulb = 4;
            int spansLeft = 3, lastColor = -1;
            bool behind = false;
            for (double s = 0; s < length; s += 0.5)
            {
                if (s >= spanStart + span)
                {
                    if (--spansLeft <= 0)
                    {
                        behind = !behind;
                        spansLeft = behind ? random.Next(1, 4) : random.Next(2, 5);
                    }
                    spanStart = s;
                    span = Math.Min(random.Next(13, 36), Math.Max(1, length - s));
                    sag = behind ? -(1 + random.NextDouble() * 2) : 0.6 + random.NextDouble() * 2;
                }
                double t = (s - spanStart) / span;
                double depth = 4 * t * (1 - t) * sag;
                var wire = Inside(s, depth);
                _wire.Add((wire.X, wire.Y, behind));

                if (s < nextBulb || s > length - 4) continue;
                nextBulb = s + random.Next(5, 15);
                int color = random.Next(Bulbs.Length);
                if (color == lastColor) color = (color + 1) % Bulbs.Length;
                lastColor = color;
                // Arkadaki ampul kenarın hemen dışında: yarısı kartın ardında kalır.
                var (x, y) = Inside(s, behind ? -0.4 - random.NextDouble() * 1.4 : depth + 1.6 + random.NextDouble());
                _bulbs.Add(new Bulb(x, y, Bulbs[color], 2.2 + random.NextDouble() * 3.5, random.NextDouble(), behind));
            }
        }

        /// <summary>Kartın kenarında s uzaklığındaki noktanın depth kadar içerisi (saat yönünde; eksi değer dışarısı).</summary>
        private (int X, int Y) Inside(double s, double depth)
        {
            double r = _radius, w = _width - 1, h = _height - 1, arc = Math.PI * r / 2;
            double[] sides = { w - 2 * r, h - 2 * r, w - 2 * r, h - 2 * r };
            (double X, double Y)[] centers = { (w - r, r), (w - r, h - r), (r, h - r), (r, r) };
            (double X, double Y)[] starts = { (r, 0), (w, r), (w - r, h), (0, h - r) };
            (double X, double Y)[] along = { (1, 0), (0, 1), (-1, 0), (0, -1) };
            for (int i = 0; i < 4; i++)
            {
                var (dx, dy) = along[i];
                if (s < sides[i])
                    return Round(starts[i].X + dx * s - dy * depth, starts[i].Y + dy * s + dx * depth);
                s -= sides[i];
                if (s < arc)
                {
                    double a = -Math.PI / 2 + i * Math.PI / 2 + s / r;
                    return Round(centers[i].X + Math.Cos(a) * (r - depth), centers[i].Y + Math.Sin(a) * (r - depth));
                }
                s -= arc;
            }
            return Round(r, depth);
        }

        private (int, int) Round(double x, double y) => ((int)Math.Round(x + _pad), (int)Math.Round(y + _pad));

        private bool OnCard(int px, int py)
        {
            double x = px + 0.5 - _pad, y = py + 0.5 - _pad;
            if (x < 0 || y < 0 || x > _width || y > _height) return false;
            double dx = Math.Max(0, Math.Max(_radius - x, x - (_width - _radius)));
            double dy = Math.Max(0, Math.Max(_radius - y, y - (_height - _radius)));
            return dx * dx + dy * dy <= _radius * _radius;
        }

        protected override void Draw()
        {
            foreach (var b in _bulbs)
                if (b.Behind) DrawBehind(b, Glow(b));
            foreach (var (x, y, behind) in _wire)
                if (!behind || !OnCard(x, y)) Dot(x, y, 0xFF3B6B4C);

            foreach (var b in _bulbs)
            {
                double glow = Glow(b);
                uint color = Lerp(Dim(b.Color), b.Color, glow);
                if (b.Behind)
                {
                    for (int i = 0; i < 4; i++)
                        if (!OnCard(b.X + i % 2, b.Y + i / 2)) Dot(b.X + i % 2, b.Y + i / 2, color);
                    continue;
                }

                uint halo = b.Color & 0x00FFFFFF | (uint)(0x48 * glow) << 24;
                Box(b.X, b.Y - 1, 2, 1, halo);
                Box(b.X, b.Y + 2, 2, 1, halo);
                Box(b.X - 1, b.Y, 1, 2, halo);
                Box(b.X + 2, b.Y, 1, 2, halo);
                Box(b.X, b.Y, 2, 2, color);
                Dot(b.X, b.Y, Lerp(color, 0xFFFFFFFF, glow));
            }
        }

        /// <summary>0 sönük, 1 parlak. Her ampulün kendi ritmi var; çoğu an çoğu yanık, geçişler yumuşak.</summary>
        private double Glow(Bulb b) =>
            Smooth(0.08, 0.4, 0.5 + 0.5 * Math.Sin(2 * Math.PI * (Time / b.Period + b.Phase)));

        /// <summary>Kartın ardından dışarı sızan ışık.</summary>
        private void DrawBehind(Bulb b, double glow)
        {
            for (int y = -4; y <= 5; y++)
            {
                for (int x = -4; x <= 5; x++)
                {
                    double d = Math.Sqrt((x - 0.5) * (x - 0.5) + (y - 0.5) * (y - 0.5));
                    if (d > 4.6 || OnCard(b.X + x, b.Y + y)) continue;
                    double alpha = d < 2 ? 0xA0 : d < 3.2 ? 0x60 : 0x2C;
                    Dot(b.X + x, b.Y + y, b.Color & 0x00FFFFFF | (uint)(alpha * glow) << 24);
                }
            }
        }
    }

    /// <summary>Başlığın boş alanında çam, zıplayan "2027", "Mutlu yıllar" ve el sallayan kardan adam. Tıklanınca konfeti atar.</summary>
    public sealed class NewYearMini : NewYearDecor
    {
        private static readonly string[] Pine =
        {
            "....Y....",
            "....G....",
            "...WGF...",
            "..WGGGF..",
            "...GGF...",
            "..WGGGF..",
            ".WGGGGFF.",
            "...GGF...",
            ".WGGGGGF.",
            "WGGGGGGFF",
            "....B...."
        };

        private static readonly string[] Snowman =
        {
            "..UUUUU..",
            "..URRRU..",
            ".UUUUUUU.",
            "..EWWWE..",
            "..EKWKE..",
            "..EWOOE..",
            "..RRRRR..",
            ".EWWWRWE.",
            ".EWWKWWE.",
            ".EWWKWWE.",
            "..EEEEE.."
        };

        private static readonly string[] Two = { ".###.", "#...#", "....#", "..##.", ".#...", "#....", "#####" };
        private static readonly string[] Zero = { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." };
        private static readonly string[] Seven = { "#####", "....#", "...#.", "...#.", "..#..", "..#..", "..#.." };
        private static readonly string[][] Year = { Two, Zero, Two, Seven };

        private static readonly (int X, int Y)[] PineBulbs = { (4, 3), (3, 6), (6, 6), (5, 8), (2, 9), (7, 9) };

        // 5 satırlık küçük harfler; yalnızca iki dilin dileğinde geçenler.
        private static readonly Dictionary<char, string[]> Letters = new()
        {
            ['A'] = new[] { ".#.", "#.#", "###", "#.#", "#.#" },
            ['E'] = new[] { "###", "#..", "##.", "#..", "###" },
            ['H'] = new[] { "#.#", "#.#", "###", "#.#", "#.#" },
            ['I'] = new[] { "#", "#", "#", "#", "#" },
            ['L'] = new[] { "#..", "#..", "#..", "#..", "###" },
            ['M'] = new[] { "#...#", "##.##", "#.#.#", "#...#", "#...#" },
            ['N'] = new[] { "#..#", "##.#", "#.##", "#..#", "#..#" },
            ['P'] = new[] { "##.", "#.#", "##.", "#..", "#.." },
            ['R'] = new[] { "##.", "#.#", "##.", "#.#", "#.#" },
            ['T'] = new[] { "###", ".#.", ".#.", ".#.", ".#." },
            ['U'] = new[] { "#.#", "#.#", "#.#", "#.#", "###" },
            ['W'] = new[] { "#...#", "#...#", "#.#.#", "##.##", "#...#" },
            ['Y'] = new[] { "#.#", "#.#", ".#.", ".#.", ".#." },
            [' '] = new[] { "..", "..", "..", "..", ".." }
        };

        private const int SceneWidth = 88, SceneHeight = 20, Floor = 19;
        private const uint Arm = 0xFF9C6644;

        private readonly Random _random = new();
        private readonly List<(double X, double Y, double Vx, double Vy, uint Color)> _confetti = new();
        private double _partyUntil;

        public NewYearMini() : base(SceneWidth, SceneHeight, 33, fine: true)
        {
            IsHitTestVisible = true;
            MouseLeftButtonDown += (_, e) =>
            {
                if (!SystemParameters.ClientAreaAnimation) return;
                e.Handled = true; // pencere sürüklenmesin
                _partyUntil = Time + 2.4;
                for (int i = 0; i < 30 && _confetti.Count < 90; i++)
                    _confetti.Add((SceneWidth - 42, 9, _random.NextDouble() * 50 - 25, -6 - _random.NextDouble() * 16, Bulbs[_random.Next(Bulbs.Length)]));
            };
        }

        /// <summary>Boş alan da tıklanabilsin.</summary>
        protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

        protected override void Draw()
        {
            bool party = Time < _partyUntil;
            string wish = LocalizationManager.IsTurkish ? "MUTLU YILLAR" : "HAPPY NEW YEAR";
            int textWidth = -1;
            foreach (char c in wish) textWidth += Letters[c][0].Length + 1;

            // Sağa yaslı: [çam] [2027 / dilek] [kardan adam]
            int snowmanX = SceneWidth - 13, textX = snowmanX - 5 - textWidth;
            // Çamın yazıya uzaklığı, kardan adamın inik kolunun yazıya uzaklığıyla aynı.
            double pineX = textX - 9 - (6 - 3 * Math.Cos(0.7));

            DrawSnow(pineX, textX - 1, textX + textWidth);
            DrawPine(pineX, Floor - Pine.Length);

            double yearX = textX + (textWidth - 23) / 2.0;
            for (int d = 0; d < Year.Length; d++)
            {
                double lift = Jump((party ? Time % 0.9 : Time % 5) - d * 0.11);
                Digit(Year[d], yearX + d * 6, 4 - lift, _ => 0xFFB4571E); // gölge: açık temada da okunur
                Digit(Year[d], yearX + d * 6, 3 - lift, y => y < 3 ? 0xFFFFD34E : 0xFFFFB03A);
            }

            // Harflerin üstünden yavaşça geçen parıltı.
            double shine = Time * 22 % 130 - 20, x = textX;
            foreach (char c in wish)
            {
                string[] glyph = Letters[c];
                Digit(glyph, x, 14, (gx, _) => Lerp(0xFFF0485A, 0xFFFFC2A0, 1 - Math.Min(1, Math.Abs(gx - textX - shine) / 7)));
                x += glyph[0].Length + 1;
            }

            DrawSnowman(snowmanX, party);
            DrawConfetti();
        }

        /// <summary>Tek zıplama ve ardından küçük bir sekme (t: başlangıçtan beri geçen sn).</summary>
        private static double Jump(double t) =>
            t is > 0 and < 0.42 ? 2 * Math.Sin(Math.PI * t / 0.42)
            : t is >= 0.42 and < 0.64 ? 0.6 * Math.Sin(Math.PI * (t - 0.42) / 0.22)
            : 0;

        private void DrawSnow(double left, int textLeft, int textRight)
        {
            for (int i = 0; i < 9; i++)
            {
                double y = (i * 5.3 + Time * (2 + i % 3 * 0.7)) % (SceneHeight + 1) - 1;
                double x = left - 3 + (i * 31 + 5) % (SceneWidth - left) + Math.Sin(Time * 1.1 + i * 2);
                if (x < textLeft - 1 || x > textRight || y < 1) Block(x, y, 0xFFB4C8EA); // yazının üstüne yağmasın
            }
        }

        private void DrawPine(double x, int y)
        {
            uint ray = 0x00FFE27A | (uint)(0xC0 * (0.5 + 0.5 * Math.Sin(Time * 2.6))) << 24;
            Block(x + 3, y, ray);
            Block(x + 5, y, ray);
            Block(x + 4, y - 1, ray);
            Sprite(Pine, x, y);
            for (int i = 0; i < PineBulbs.Length; i++)
            {
                double k = Smooth(-0.5, 0.5, Math.Sin(Time * 2.2 + i * 2.1));
                Block(x + PineBulbs[i].X, y + PineBulbs[i].Y, Lerp(0xFF2F9E62, Bulbs[i % Bulbs.Length], k));
            }
        }

        private void DrawSnowman(int left, bool party)
        {
            double cycle = Time % 8;
            double x = left + 1, y = Floor - Snowman.Length - Jump(party ? Time % 0.7 : cycle - 5.2) * 0.75;

            // Kol kalkar, sallar, iner.
            double raised = party ? 1 : Smooth(0.2, 0.7, cycle) * (1 - Smooth(3.6, 4.2, cycle));
            double wave = Math.Sin(Time * 9) * 0.42 * raised;
            DrawArm(x + 8, y + 7.5, -0.7 + 1.65 * raised + wave, 1);
            DrawArm(x, y + 7.5, party ? 0.95 - wave : -0.7, -1);

            Sprite(Snowman, x, y);
            if (cycle % 3.1 is > 2.9 and < 3.05) // göz kırpma
            {
                Block(x + 3, y + 4, 0xFFC4D6F2);
                Block(x + 5, y + 4, 0xFFC4D6F2);
            }
        }

        /// <param name="angle">Yataydan yukarı doğru açı (radyan).</param>
        private void DrawArm(double x, double y, double angle, int side)
        {
            for (double r = 0; r <= 3; r += 0.5)
                Block(x + side * Math.Cos(angle) * r, y - Math.Sin(angle) * r, Arm);
        }

        private void DrawConfetti()
        {
            for (int i = _confetti.Count - 1; i >= 0; i--)
            {
                var c = _confetti[i];
                Block(c.X, c.Y, c.Color);
                if (c.Y > SceneHeight) _confetti.RemoveAt(i);
                else _confetti[i] = (c.X + c.Vx * Step, c.Y + c.Vy * Step, c.Vx * (1 - 1.2 * Step), c.Vy + 26 * Step, c.Color);
            }
        }

        private void Digit(string[] glyph, double x, double y, Func<int, uint> color) => Digit(glyph, x, y, (_, row) => color(row));

        private void Digit(string[] glyph, double x, double y, Func<double, int, uint> color)
        {
            for (int j = 0; j < glyph.Length; j++)
                for (int i = 0; i < glyph[j].Length; i++)
                    if (glyph[j][i] == '#') Block(x + i, y + j, color(x + i, j));
        }
    }
}
