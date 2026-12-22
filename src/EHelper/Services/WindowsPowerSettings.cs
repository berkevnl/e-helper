using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using EHelper.Config;

namespace EHelper.Services
{
    /// <summary>
    /// Etkin Windows güç planındaki tek tek ayarları değiştirir. İlk değişiklikten önceki değer plan bazında
    /// config'de saklanır; özellik kapatılınca kullanıcının eski değeri geri yazılır.
    /// </summary>
    public sealed class WindowsPowerSettings
    {
        public sealed record Setting(string Key, Guid SubGroup, Guid Id, bool Ac, bool Dc);

        /// <summary>PCIe bağlantı durumu güç yönetimi (ASPM), yalnız şarjda. 0 = kapalı.</summary>
        public static readonly Setting PciePowerSaving = new("pcie",
            new Guid("501a4d13-42af-4429-9fd1-a8218c268e20"), new Guid("ee12f906-d277-404b-b6da-e5fa1a576df5"), Ac: true, Dc: false);

        /// <summary>Modern Standby sırasında ağ bağlantısı. 0 = kapalı.</summary>
        public static readonly Setting StandbyNetwork = new("standby_net",
            new Guid("fea3413e-7e05-4911-9a71-700331f1c294"), new Guid("f15576e8-98b7-4186-b944-eafa664402d9"), Ac: true, Dc: true);

        /// <summary>Kapak kapatılınca yapılacak iş, yalnız şarjda. 0 = hiçbir şey.</summary>
        public static readonly Setting LidAction = new("lid",
            new Guid("4f971e89-eebd-4455-a8de-9e59040e7347"), new Guid("5ca83367-6e45-459f-a27b-476b1d01c936"), Ac: true, Dc: false);

        private readonly ConfigManager _config;

        public WindowsPowerSettings(ConfigManager config) => _config = config;

        private Dictionary<string, uint> Backup => _config.CurrentSettings.PowerSettingBackup;

        public static bool IsSupported(Setting setting) =>
            TryGetActiveScheme(out Guid scheme) && TryRead(scheme, setting, setting.Ac, out _);

        /// <summary>Kapak kapandığında kullanıcının kendi ayarı "hiçbir şey yapma" mı?</summary>
        public bool IsOriginallyZero(Setting setting) =>
            TryGetActiveScheme(out Guid scheme) &&
            Backup.TryGetValue(BackupKey(scheme, setting, setting.Ac), out uint value) && value == 0;

        /// <summary>Etkin plana 0 yazar; önceki değeri (yoksa) saklar.</summary>
        public bool Override(Setting setting)
        {
            if (!TryGetActiveScheme(out Guid scheme)) return false;
            bool ok = true, changed = false;
            foreach (bool ac in Sources(setting))
            {
                if (!TryRead(scheme, setting, ac, out uint current)) { ok = false; continue; }
                string key = BackupKey(scheme, setting, ac);
                if (!Backup.ContainsKey(key))
                {
                    // Önce diske: uygulama kapanırsa eski değer kaybolmasın.
                    Backup[key] = current;
                    _config.SaveSettings();
                }
                if (current == 0) continue;
                ok &= Write(scheme, setting, ac, 0);
                changed = true;
            }
            if (changed) ok &= PowerSetActiveScheme(IntPtr.Zero, ref scheme) == 0;
            // Geri oku: grup ilkesi gibi bir engel yazmayı sessizce geçersiz kılabilir.
            foreach (bool ac in Sources(setting)) ok &= TryRead(scheme, setting, ac, out uint written) && written == 0;
            Diagnostics.Mark($"power_{setting.Key}", ok, "güç ayarı yazılamadı");
            return ok;
        }

        /// <summary>Değiştirilen bütün planlarda eski değerleri geri yazar.</summary>
        public void Restore(Setting setting)
        {
            var entries = Backup.Where(kv => kv.Key.StartsWith(setting.Key + "|", StringComparison.Ordinal)).ToList();
            if (entries.Count == 0) return;

            foreach (var (key, value) in entries)
            {
                var parts = key.Split('|');
                if (parts.Length == 3 && Guid.TryParse(parts[1], out Guid scheme))
                    Write(scheme, setting, parts[2] == "ac", value);
                Backup.Remove(key);
            }
            if (TryGetActiveScheme(out Guid active)) PowerSetActiveScheme(IntPtr.Zero, ref active);
            _config.SaveSettings();
        }

        private static IEnumerable<bool> Sources(Setting setting)
        {
            if (setting.Ac) yield return true;
            if (setting.Dc) yield return false;
        }

        private static string BackupKey(Guid scheme, Setting setting, bool ac) => $"{setting.Key}|{scheme}|{(ac ? "ac" : "dc")}";

        private static bool TryRead(Guid scheme, Setting setting, bool ac, out uint value)
        {
            Guid sub = setting.SubGroup, id = setting.Id;
            return (ac
                ? PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref id, out value)
                : PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref id, out value)) == 0;
        }

        private static bool Write(Guid scheme, Setting setting, bool ac, uint value)
        {
            Guid sub = setting.SubGroup, id = setting.Id;
            return (ac
                ? PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref id, value)
                : PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref id, value)) == 0;
        }

        private static bool TryGetActiveScheme(out Guid scheme)
        {
            scheme = Guid.Empty;
            if (PowerGetActiveScheme(IntPtr.Zero, out IntPtr ptr) != 0 || ptr == IntPtr.Zero) return false;
            scheme = Marshal.PtrToStructure<Guid>(ptr);
            LocalFree(ptr);
            return true;
        }

        [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] private static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
        [DllImport("powrprof.dll")] private static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
        [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr mem);
    }
}
