using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EHelper.Config;
using EHelper.Hardware.Common;

namespace EHelper.Services
{
    /// <summary>
    /// Tanılama. Olaylar ve özellik durumları yalnızca yerelde tutulur (%LOCALAPPDATA%\E-Helper\diagnostics\).
    /// "Veri Gönder" butonu tam raporu yerelde kaydeder ve tarayıcıda önceden doldurulmuş, kısa bir GitHub Issue
    /// sayfası açar; kullanıcı görüp kendisi gönderir. Otomatik gönderim yoktur. Kullanıcı adı, bilgisayar adı,
    /// seri no ve dosya yolları hiçbir raporda yer almaz.
    /// </summary>
    public static class Diagnostics
    {
        private const long MaxEventBytes = 256 * 1024;
        private const int ReportEventLines = 60;
        private const int IssueBodyMaxChars = 1500;
        private const int IssueErrorLines = 5;
        private const int IssueErrorChars = 120;
        private const string IssueUrl = "https://github.com/berkevnl/e-helper/issues/new";

        private static readonly object _lock = new();
        private static readonly string _folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "E-Helper", "diagnostics");
        private static readonly string _eventsPath = Path.Combine(_folder, "events.jsonl");

        // Özellik adı → (başarılı sayısı, hatalı sayısı, son hata). Yalnızca bu oturumda sayılır.
        private static readonly Dictionary<string, (int Ok, int Fail, string? LastError)> _status = new();

        /// <summary>
        /// Bir özelliğin sonucunu sayar. Hata olursa olayı yerel günlüğe de yazar; başarılı sonuçlar yalnızca sayılır
        /// (günlüğü her 3 saniyede bir dolduracak tekrarlardan kaçınmak için).
        /// </summary>
        public static void Mark(string feature, bool ok, string? error = null)
        {
            error = Scrub(error);
            lock (_lock)
            {
                var (okCount, failCount, lastError) = _status.TryGetValue(feature, out var s) ? s : (0, 0, null);
                _status[feature] = ok
                    ? (okCount + 1, failCount, lastError)
                    : (okCount, failCount + 1, error ?? lastError ?? "hata");
            }

            if (!ok)
            {
                Record("feature_failed", new Dictionary<string, object?> { ["feature"] = feature, ["error"] = error });
            }
        }

        private static readonly Regex PathPattern = new(@"(?:\b[A-Za-z]:\\|\\\\)[^\r\n""<>|]*");
        private static readonly Regex? NamePattern = BuildNamePattern();

        private static Regex? BuildNamePattern()
        {
            var names = new[] { Environment.UserName, Environment.MachineName }
                // Hesap adı marka adıysa cihaz modeli rapordan silinmesin.
                .Where(n => n.Length > 2 && !n.Equals("Casper", StringComparison.OrdinalIgnoreCase) && !n.Equals("Excalibur", StringComparison.OrdinalIgnoreCase))
                .Select(Regex.Escape).ToArray();
            return names.Length == 0 ? null : new Regex($@"(?<!\w)(?:{string.Join("|", names)})(?!\w)", RegexOptions.IgnoreCase);
        }

        /// <summary>
        /// Dosya yollarını, kullanıcı ve bilgisayar adını çıkarır. Hata metinleri herkese açık Issue sayfasına
        /// taşınabilir; Windows'un kendi hata iletileri de yol içerebilir.
        /// </summary>
        internal static string? Scrub(string? text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            text = PathPattern.Replace(text, "<yol>");
            return NamePattern?.Replace(text, "<ad>") ?? text;
        }

        /// <summary>Bir olayı yerel günlüğe ekler.</summary>
        public static void Record(string eventName, IDictionary<string, object?>? fields = null)
        {
            try
            {
                var entry = new Dictionary<string, object?>
                {
                    ["t"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                    ["event"] = eventName,
                };
                if (fields is not null)
                {
                    foreach (var kv in fields) entry[kv.Key] = kv.Value is string text ? Scrub(text) : kv.Value;
                }
                string line = JsonSerializer.Serialize(entry);

                lock (_lock)
                {
                    Directory.CreateDirectory(_folder);
                    if (File.Exists(_eventsPath) && new FileInfo(_eventsPath).Length > MaxEventBytes)
                    {
                        File.Delete(_eventsPath);
                    }
                    File.AppendAllText(_eventsPath, line + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch
            {
                // Tanılama, uygulamanın asıl işini asla engellememeli.
            }
        }

        /// <summary>Tam raporu (sistem, ayarlar, özellik durumları, son olaylar) JSON olarak üretir. Yalnızca okur.</summary>
        public static string BuildReport(AppSettings settings)
        {
            var report = new Dictionary<string, object?>
            {
                ["generatedAt"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                ["app"] = AppInfo(settings),
                ["system"] = SystemInfo(),
                ["settings"] = SettingsSummary(settings),
                ["features"] = FeatureStatus(),
                ["recentEvents"] = ReadRecentEvents(),
            };
            return JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        }

        /// <summary>
        /// Issue gövdesi: kısa sistem özeti, özellik durumları ve en fazla birkaç hata satırı.
        /// Tam rapor yerel dosyada durur; burada yalnızca "çalıştı mı, hata var mı" bilgisi taşınır.
        /// </summary>
        public static string BuildIssueBody(AppSettings settings)
        {
            var sys = SystemInfo();
            var sb = new StringBuilder();
            sb.AppendLine($"E-Helper {AppVersion()} · {sys["os"]} · {sys["cpu"]} · GPU: {sys["gpu"]} · RAM: {sys["ramGb"]} GB · PawnIO: {(sys["pawnIoInstalled"] is true ? "var" : "yok")}");
            sb.AppendLine($"Mod: {settings.PowerMode} · Fan: {settings.FanProfile} · Dil: {settings.Language}");
            sb.AppendLine();
            sb.AppendLine("Özellikler:");

            var errors = new List<string>();
            foreach (var (feature, s) in SnapshotStatus())
            {
                string mark = s.Fail == 0 ? "OK" : "HATA";
                sb.AppendLine($"- {feature}: {mark} ({s.Ok} başarılı, {s.Fail} hatalı)");
                if (s.Fail > 0 && s.LastError is not null)
                {
                    errors.Add($"{feature}: {Truncate(s.LastError, IssueErrorChars)}");
                }
            }

            if (errors.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Son hatalar:");
                foreach (var e in errors.Take(IssueErrorLines)) sb.AppendLine($"- {e}");
            }

            sb.AppendLine();
            sb.AppendLine("Ne oldu / ne bekliyordunuz (lütfen yazın): ");

            return Truncate(sb.ToString(), IssueBodyMaxChars);
        }

        /// <summary>Tam raporu yerel dosyaya yazar ve yolunu döndürür.</summary>
        public static string SaveReport(string json)
        {
            Directory.CreateDirectory(_folder);
            string path = Path.Combine(_folder, $"report-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.WriteAllText(path, json, Encoding.UTF8);
            return path;
        }

        /// <summary>
        /// Önceden doldurulmuş GitHub Issue adresi. Gövde ham metin olarak kısaltılmış geldiği için
        /// URL-encode sonrası uzunluk da makul kalır.
        /// </summary>
        public static string BuildIssueUrl(string body)
        {
            string title = $"Tanılama raporu {AppVersion()}";
            return $"{IssueUrl}?title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(body)}";
        }

        public static void OpenInBrowser(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                FanLog.Write($"Diagnostics: browser open failed: {ex.Message}");
            }
        }

        private static string AppVersion() => typeof(Diagnostics).Assembly.GetName().Version?.ToString(3) ?? "?";

        private static Dictionary<string, object?> AppInfo(AppSettings settings) => new()
        {
            ["version"] = AppVersion(),
            ["language"] = settings.Language,
        };

        private static Dictionary<string, object?> SystemInfo()
        {
            return new Dictionary<string, object?>
            {
                ["os"] = Environment.OSVersion.VersionString,
                ["is64Bit"] = Environment.Is64BitOperatingSystem,
                ["cpu"] = QueryFirst("Win32_Processor", "Name"),
                ["gpu"] = NvmlHelper.GetGpuMetrics().GpuName,
                ["ramGb"] = QueryRamGb(),
                ["pawnIoInstalled"] = File.Exists(@"C:\Program Files\PawnIO\PawnIOLib.dll"),
            };
        }

        private static Dictionary<string, object?> SettingsSummary(AppSettings settings) => new()
        {
            ["powerMode"] = settings.PowerMode.ToString(),
            ["fanProfile"] = settings.FanProfile.ToString(),
            ["windowsPowerPlan"] = settings.PowerPlan.ToString(),
            ["ledMode"] = settings.LedMode.ToString(),
            ["ledBrightness"] = settings.LedBrightness,
            ["cycleSpeed"] = settings.CycleSpeed,
            ["customFanModeCount"] = settings.CustomFanModes.Count,
            ["profileCount"] = settings.Profiles.Count,
            ["pollingIntervalSeconds"] = settings.PollingIntervalSeconds,
        };

        private static Dictionary<string, object?> FeatureStatus()
        {
            var result = new Dictionary<string, object?>();
            foreach (var (feature, s) in SnapshotStatus())
            {
                result[feature] = new Dictionary<string, object?>
                {
                    ["ok"] = s.Ok,
                    ["fail"] = s.Fail,
                    ["lastError"] = s.LastError,
                };
            }
            return result;
        }

        private static List<(string Feature, (int Ok, int Fail, string? LastError) S)> SnapshotStatus()
        {
            lock (_lock)
            {
                return _status.Select(kv => (kv.Key, kv.Value)).OrderBy(x => x.Key).ToList();
            }
        }

        private static List<string> ReadRecentEvents()
        {
            var lines = new List<string>();
            try
            {
                lock (_lock)
                {
                    if (!File.Exists(_eventsPath)) return lines;
                    var all = File.ReadAllLines(_eventsPath, Encoding.UTF8);
                    int start = Math.Max(0, all.Length - ReportEventLines);
                    for (int i = start; i < all.Length; i++) lines.Add(Scrub(all[i])!);
                }
            }
            catch
            {
                // Okunamazsa rapor olaysız devam eder.
            }
            return lines;
        }

        private static string Truncate(string text, int max) =>
            text.Length <= max ? text : text[..max] + "…";

        private static string? QueryFirst(string wmiClass, string property)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher($"SELECT {property} FROM {wmiClass}");
                foreach (ManagementObject obj in searcher.Get())
                {
                    return obj[property]?.ToString()?.Trim();
                }
            }
            catch
            {
                // WMI yoksa alan boş kalır.
            }
            return null;
        }

        private static double? QueryRamGb()
        {
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem");
                foreach (ManagementObject obj in searcher.Get())
                {
                    if (obj["TotalPhysicalMemory"] is ulong bytes)
                        return Math.Round(bytes / 1024d / 1024d / 1024d, 1);
                }
            }
            catch
            {
                // WMI yoksa alan boş kalır.
            }
            return null;
        }
    }
}
