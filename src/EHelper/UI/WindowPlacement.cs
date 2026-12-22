using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace EHelper.UI
{
    /// <summary>
    /// Açılır pencereleri sahibine (ana menüye) göre yerleştirir ve içerik büyüdükçe ekranın içinde tutar.
    /// Açılışta alt kenarlar hizalanır, çünkü ana menü ekranın altında durur.
    /// </summary>
    public static class WindowPlacement
    {
        private const double Gap = 12, ScreenMargin = 8;

        /// <summary>Pencereyi sahibinin yanına açar. <c>ShowDialog</c>'dan önce, sahibi atanmışken çağrılır.</summary>
        public static void AttachBeside(Window window) => Attach(window, Beside);

        /// <summary>Pencereyi sahibinin üstüne, yatayda ortalayarak açar.</summary>
        public static void AttachOver(Window window) => Attach(window, Over);

        private static void Attach(Window window, Func<Rect, Size, Rect, Point> place)
        {
            if (window.Owner is not { } owner) return;

            window.WindowStartupLocation = WindowStartupLocation.Manual;
            var area = WorkAreaOf(owner);
            window.MaxHeight = Math.Min(window.MaxHeight, area.Height - 2 * ScreenMargin);

            // İlk açılışta sahibine göre yerleşir. Sonra yerinde kalır (sekmeler imlecin altından kaymasın, kullanıcının
            // sürüklediği yer bozulmasın); içerik uzayıp taşarsa yalnızca gerektiği kadar kaydırılır.
            void Update(bool first)
            {
                if (window.ActualHeight <= 0) return;
                var size = new Size(window.ActualWidth, window.ActualHeight);
                var target = first
                    ? place(new Rect(owner.Left, owner.Top, owner.ActualWidth, owner.ActualHeight), size, area)
                    : Clamp(new Point(window.Left, window.Top), size, WorkAreaOf(window));
                window.Left = target.X;
                window.Top = target.Y;
            }

            // İlk konum tahmini; gerçek boyut belli olunca (ilk çizimden önce) düzeltilir.
            var guess = place(new Rect(owner.Left, owner.Top, owner.ActualWidth, owner.ActualHeight),
                new Size(double.IsNaN(window.Width) ? 400 : window.Width, 400), area);
            window.Left = guess.X;
            window.Top = guess.Y;

            window.Loaded += (_, _) => Update(first: true);
            window.SizeChanged += (_, _) => { if (window.IsLoaded) Update(first: false); };
        }

        /// <summary>Önce sola, sığmazsa sağa; ikisi de sığmazsa ekran içinde kalacak kadar sahibinin üstüne biner.</summary>
        public static Point Beside(Rect owner, Size size, Rect area)
        {
            double left = owner.Left - Gap - size.Width;
            double right = owner.Right + Gap;
            if (left < area.Left + ScreenMargin && right + size.Width <= area.Right - ScreenMargin) left = right;
            return Clamp(new Point(left, owner.Bottom - size.Height), size, area);
        }

        public static Point Over(Rect owner, Size size, Rect area) =>
            Clamp(new Point(owner.Left + (owner.Width - size.Width) / 2, owner.Bottom - size.Height), size, area);

        public static Point Clamp(Point point, Size size, Rect area) => new(
            Math.Max(area.Left + ScreenMargin, Math.Min(point.X, area.Right - ScreenMargin - size.Width)),
            Math.Max(area.Top + ScreenMargin, Math.Min(point.Y, area.Bottom - ScreenMargin - size.Height)));

        /// <summary>Pencerenin bulunduğu ekranın görev çubuğu dışındaki alanı.</summary>
        private static Rect WorkAreaOf(Window window)
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return SystemParameters.WorkArea;
            var screen = System.Windows.Forms.Screen.FromHandle(handle);
            if (screen.Primary || PresentationSource.FromVisual(window)?.CompositionTarget is not { } target)
                return SystemParameters.WorkArea;

            var work = screen.WorkingArea;
            Matrix toDip = target.TransformFromDevice;
            return new Rect(toDip.Transform(new Point(work.Left, work.Top)), toDip.Transform(new Point(work.Right, work.Bottom)));
        }
    }
}
