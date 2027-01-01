using System;

namespace EHelper.Core
{
    /// <summary>Geçici yılbaşı görünümü: son günden sonra süsler kaybolur, varsayılan tema rengi maviye döner.</summary>
    public static class NewYear
    {
        private static readonly DateTime LastDay = new(2027, 1, 10);

        public static bool IsActive => DateTime.Today <= LastDay;

        /// <summary>Kullanıcı renk seçmediyse kullanılan tema rengi.</summary>
        public static string DefaultAccentHex => IsActive ? "#EF4444" : "#22D3EE";
    }
}
