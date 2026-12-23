using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EHelper.Core;
using DependencyObject = System.Windows.DependencyObject;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Cursors = System.Windows.Input.Cursors;
using VisualTreeHelper = System.Windows.Media.VisualTreeHelper;
using EHelper.Services;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Canvas = System.Windows.Controls.Canvas;
using Ellipse = System.Windows.Shapes.Ellipse;
using Line = System.Windows.Shapes.Line;
using Point = System.Windows.Point;
using Polyline = System.Windows.Shapes.Polyline;

namespace EHelper.UI
{
    /// <summary>
    /// Özel fan eğrisi editörü. CPU ve GPU eğrileri ayrı sekmelerde; noktalar sürüklenerek hem sıcaklık hem yüzde
    /// ayarlanır. Komşu noktaların sırası korunur. Sonuç <see cref="Result"/> olarak döner.
    /// </summary>
    public partial class FanCurveEditorWindow : Window
    {
        // Çizim alanı (Canvas içinde): sol/üst/sağ/alt kenar boşlukları
        private const double PlotLeft = 46, PlotRight = 510, PlotTop = 12, PlotBottom = 270;
        private const double HandleSize = 14;

        private readonly FanCurvePoint[] _cpu;
        private readonly FanCurvePoint[] _gpu;
        private readonly Ellipse[] _handles = new Ellipse[FanCurve.PointCount];
        private readonly Polyline _cpuLine = new();
        private readonly Polyline _gpuLine = new();
        private bool _showCpu = true;
        private int _dragIndex = -1;
        private PowerMode _basePower;

        /// <summary>Kaydedilen eğri (güç limiti dahil); iptalde null.</summary>
        public FanCurveData? Result { get; private set; }

        public FanCurveEditorWindow(FanCurveData data, bool isDark, string? accentHex)
        {
            InitializeComponent();

            var accent = ThemeHelper.ApplyBasePalette(Resources, isDark, accentHex);
            ThemeHelper.Set(Resources, "AccentCyan", accent);
            ThemeHelper.PublishToApplication(Resources);

            _cpu = FanCurveData.WithMinPercent(data.Cpu);
            _gpu = FanCurveData.WithMinPercent(data.Gpu);
            _basePower = data.BasePowerMode;

            BuildPlot();
            ApplyText();
            Refresh();
        }

        private void ApplyText()
        {
            Title = LocalizationManager.CustomEditorTitle;
            TxtEditorTitle.Text = LocalizationManager.CustomEditorTitle;
            TxtEditorDesc.Text = LocalizationManager.CustomEditorDesc;
            TxtHint.Text = LocalizationManager.CurveHint;
            BtnTabCpu.Content = LocalizationManager.CurveTabCpu;
            BtnTabGpu.Content = LocalizationManager.CurveTabGpu;
            BtnReset.Content = LocalizationManager.CurveReset;
            BtnCancel.Content = LocalizationManager.Cancel;
            BtnSave.Content = LocalizationManager.Save;
            TxtBaseLabel.Text = LocalizationManager.CustomBaseLabel;
            BtnBaseSilent.Content = LocalizationManager.PowerSilent;
            BtnBaseBalanced.Content = LocalizationManager.PowerBalanced;
            BtnBaseTurbo.Content = LocalizationManager.PowerTurbo;
        }

        #region Çizim

        private double XOf(double tempC) => PlotLeft + (tempC - FanCurveData.MinTempC) / (FanCurveData.MaxTempC - FanCurveData.MinTempC) * (PlotRight - PlotLeft);
        private double YOf(double percent) => PlotBottom - percent / 100.0 * (PlotBottom - PlotTop);
        private double TempOf(double x) => FanCurveData.MinTempC + (x - PlotLeft) / (PlotRight - PlotLeft) * (FanCurveData.MaxTempC - FanCurveData.MinTempC);
        private double PercentOf(double y) => (PlotBottom - y) / (PlotBottom - PlotTop) * 100.0;

        /// <summary>Izgara ve etiketler bir kez çizilir; eğri ve noktalar her değişimde yenilenir.</summary>
        private void BuildPlot()
        {
            var gridBrush = (Brush)FindResource("CardBorder");
            var textBrush = (Brush)FindResource("TextMuted");

            for (int p = 0; p <= 100; p += 20)
            {
                double y = YOf(p);
                Plot.Children.Add(new Line { X1 = PlotLeft, X2 = PlotRight, Y1 = y, Y2 = y, Stroke = gridBrush, StrokeThickness = 1 });
                AddLabel($"{p}%", 4, y - 8, textBrush);
            }
            for (int t = FanCurveData.MinTempC; t <= FanCurveData.MaxTempC; t += 10)
            {
                double x = XOf(t);
                Plot.Children.Add(new Line { X1 = x, X2 = x, Y1 = PlotTop, Y2 = PlotBottom, Stroke = gridBrush, StrokeThickness = 1 });
                AddLabel($"{t}°C", x - 14, PlotBottom + 4, textBrush);
            }

            Plot.Children.Add(_gpuLine);
            Plot.Children.Add(_cpuLine);

            for (int i = 0; i < FanCurve.PointCount; i++)
            {
                int index = i;
                var handle = new Ellipse
                {
                    Width = HandleSize,
                    Height = HandleSize,
                    Fill = Brushes.White,
                    Stroke = (Brush)FindResource("AccentColor"),
                    StrokeThickness = 2,
                    Cursor = Cursors.SizeAll,
                    Tag = index,
                };
                handle.MouseLeftButtonDown += (_, e) =>
                {
                    _dragIndex = index;
                    Plot.CaptureMouse();
                    e.Handled = true;
                };
                handle.MouseEnter += (_, _) => { if (_dragIndex < 0) HighlightHandle(index, on: true); };
                handle.MouseLeave += (_, _) => { if (_dragIndex < 0) HighlightHandle(index, on: false); };
                _handles[i] = handle;
                Plot.Children.Add(handle);
            }
        }

        private void AddLabel(string text, double x, double y, Brush brush)
        {
            var tb = new TextBlock { Text = text, FontSize = 10, Foreground = brush };
            // En sağdaki etiket (100°C) çizim alanından taşıp kesilmesin.
            tb.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(tb, Math.Min(x, PlotRight + 2 - tb.DesiredSize.Width));
            Canvas.SetTop(tb, y);
            Plot.Children.Add(tb);
        }

        /// <summary>Düzenlenen eğri kalın ve vurgulu; diğer fanınki yalnız karşılaştırma için kesik ve soluk.</summary>
        private void StyleLine(Polyline line, bool active)
        {
            line.Stroke = (Brush)FindResource(active ? "AccentColor" : "TextMuted");
            line.StrokeThickness = active ? 2.5 : 1.5;
            line.StrokeDashArray = active ? null : new DoubleCollection { 4, 3 };
        }

        /// <summary>Üzerine gelinen nokta dolar ve değerini gösterir: tutulabileceği belli olsun.</summary>
        private void HighlightHandle(int index, bool on)
        {
            _handles[index].Fill = on ? (Brush)FindResource("AccentColor") : Brushes.White;
            ShowReadout(on ? LocalizationManager.PointReadout(index, Active[index].TempC, Active[index].Percent) : "");
        }

        private void ShowReadout(string text)
        {
            TxtReadout.Text = text;
            TxtHint.Visibility = text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        }

        private FanCurvePoint[] Active => _showCpu ? _cpu : _gpu;

        private void Refresh()
        {
            var active = Active;
            var inactive = _showCpu ? _gpu : _cpu;
            var (activeLine, inactiveLine) = _showCpu ? (_cpuLine, _gpuLine) : (_gpuLine, _cpuLine);

            activeLine.Points = LinePoints(active);
            StyleLine(activeLine, active: true);
            inactiveLine.Points = LinePoints(inactive);
            StyleLine(inactiveLine, active: false);

            for (int i = 0; i < _handles.Length; i++)
            {
                var h = _handles[i];
                h.Visibility = Visibility.Visible;
                Canvas.SetLeft(h, XOf(active[i].TempC) - HandleSize / 2);
                Canvas.SetTop(h, YOf(active[i].Percent) - HandleSize / 2);
            }

            ChipHelper.SetTabSelected(BtnTabCpu, _showCpu);
            ChipHelper.SetTabSelected(BtnTabGpu, !_showCpu);
            ChipHelper.SetSelected(BtnBaseSilent, _basePower == PowerMode.Silent);
            ChipHelper.SetSelected(BtnBaseBalanced, _basePower == PowerMode.Balanced);
            ChipHelper.SetSelected(BtnBaseTurbo, _basePower == PowerMode.Turbo);
        }

        private void BtnBase_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string tag } || !byte.TryParse(tag, out var value)) return;
            _basePower = (PowerMode)value;
            Refresh();
        }

        /// <summary>Eğriyi çizgi noktaları olarak verir: sol kenardan ve sağ kenara kadar düz uzanır.</summary>
        private PointCollection LinePoints(FanCurvePoint[] points)
        {
            var list = new PointCollection
            {
                new Point(XOf(FanCurveData.MinTempC), YOf(points[0].Percent)),
            };
            foreach (var p in points)
                list.Add(new Point(XOf(p.TempC), YOf(p.Percent)));
            list.Add(new Point(XOf(FanCurveData.MaxTempC), YOf(points[^1].Percent)));
            return list;
        }

        #endregion

        #region Sürükleme

        private void Plot_MouseMove(object sender, MouseEventArgs e)
        {
            if (_dragIndex < 0) return;

            var pos = e.GetPosition(Plot);
            var pts = Active;
            int i = _dragIndex;

            int minTemp = i == 0 ? FanCurveData.MinTempC : pts[i - 1].TempC + 1;
            int maxTemp = i == pts.Length - 1 ? FanCurveData.MaxTempC : pts[i + 1].TempC - 1;

            int temp = (int)Math.Round(TempOf(pos.X));
            temp = Math.Clamp(temp, minTemp, Math.Max(minTemp, maxTemp));
            int percent = (int)Math.Round(Math.Clamp(PercentOf(pos.Y), FanCurveData.MinPercent, 100));

            pts[i] = new FanCurvePoint((byte)temp, (byte)percent);
            ShowReadout(LocalizationManager.PointReadout(i, temp, percent));
            Refresh();
        }

        private void Plot_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_dragIndex < 0) return;
            int released = _dragIndex;
            _dragIndex = -1;
            Plot.ReleaseMouseCapture();
            HighlightHandle(released, on: _handles[released].IsMouseOver);
        }

        #endregion

        #region Düğmeler

        private void BtnTabCpu_Click(object sender, RoutedEventArgs e) { _showCpu = true; Refresh(); }
        private void BtnTabGpu_Click(object sender, RoutedEventArgs e) { _showCpu = false; Refresh(); }

        private void BtnReset_Click(object sender, RoutedEventArgs e)
        {
            var d = FanCurveData.Default();
            Array.Copy(d.Cpu, _cpu, _cpu.Length);
            Array.Copy(d.Gpu, _gpu, _gpu.Length);
            TxtError.Text = "";
            Refresh();
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var data = new FanCurveData
            {
                Cpu = (FanCurvePoint[])_cpu.Clone(),
                Gpu = (FanCurvePoint[])_gpu.Clone(),
                BasePowerMode = _basePower,
            };
            if (!data.IsValid())
            {
                TxtError.Text = LocalizationManager.CustomEditorError("");
                return;
            }
            Result = data;
            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Grafik alanındaki tıklamalar noktaları ilgilendirir; pencere yalnızca dışarıdan sürüklenir.
            if (e.ButtonState == MouseButtonState.Pressed && _dragIndex < 0 && !IsInsidePlot(e.OriginalSource as DependencyObject))
                DragMove();
        }

        private bool IsInsidePlot(DependencyObject? element)
        {
            while (element is not null)
            {
                if (ReferenceEquals(element, Plot)) return true;
                element = VisualTreeHelper.GetParent(element);
            }
            return false;
        }

        #endregion
    }
}
