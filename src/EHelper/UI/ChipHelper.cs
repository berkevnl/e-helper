using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using Control = System.Windows.Controls.Control;

namespace EHelper.UI
{
    /// <summary>
    /// Seçim çipleri için ortak görünüm. Seçili çip: vurgu renkli kenarlık ve yazı, koyu zemin.
    /// Seçili değilse: nötr kenarlık ve ikincil yazı. Renkler tema anahtarlarından gelir.
    /// </summary>
    internal static class ChipHelper
    {
        public static void SetSelected(Button button, bool selected)
        {
            button.SetResourceReference(Control.BackgroundProperty, selected ? "CardActiveBg" : "CardBg");
            button.SetResourceReference(Control.BorderBrushProperty, selected ? "AccentColor" : "CardBorder");
            button.SetResourceReference(Control.ForegroundProperty, selected ? "AccentColor" : "TextSecondary");
        }
    }
}
