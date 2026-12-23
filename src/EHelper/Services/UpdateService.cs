using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using MessageBox = System.Windows.MessageBox;
using Application = System.Windows.Application;

namespace EHelper.Services
{
    public class UpdateCheckResult
    {
        public bool HasUpdate { get; set; }
        public string CurrentVersion { get; set; } = "";
        public string LatestVersion { get; set; } = "";
        public string? DownloadUrl { get; set; }
        /// <summary>GitHub'ın yayın dosyası için bildirdiği SHA-256 (küçük harf onaltılık); bildirilmediyse null.</summary>
        public string? Sha256 { get; set; }
        public string? ReleaseNotes { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public static class UpdateService
    {
        private const string GitHubRepo = "berkevnl/E-Helper";
        public static readonly string CurrentVersion =
            typeof(UpdateService).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

        private static readonly HttpClient HttpClient = new();

        static UpdateService()
        {
            HttpClient.DefaultRequestHeaders.UserAgent.Add(
                new ProductInfoHeaderValue("E-Helper-App", CurrentVersion)
            );
            HttpClient.Timeout = TimeSpan.FromSeconds(60);
        }

        /// <summary>
        /// Silently checks for updates in the background without showing any popups.
        /// Returns UpdateCheckResult containing version details and zip/exe download URL.
        /// Strictly prioritizes compressed ZIP archives (~64MB) over full EXEs (~160MB).
        /// </summary>
        public static async Task<UpdateCheckResult> CheckUpdateSilentAsync()
        {
            var result = new UpdateCheckResult
            {
                CurrentVersion = CurrentVersion,
                LatestVersion = CurrentVersion,
                HasUpdate = false
            };

            try
            {
                string url = $"https://api.github.com/repos/{GitHubRepo}/releases/latest";
                using var response = await HttpClient.GetAsync(url);
                if (!response.IsSuccessStatusCode)
                {
                    result.ErrorMessage = $"HTTP {(int)response.StatusCode}";
                    return result;
                }

                string json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                string tagName = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? "" : "";
                string cleanVersion = tagName.TrimStart('v', 'V').Trim();

                result.LatestVersion = string.IsNullOrEmpty(cleanVersion) ? CurrentVersion : cleanVersion;
                result.ReleaseNotes = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() ?? "" : "";
                result.HasUpdate = Version.TryParse(cleanVersion, out var remoteVersion) &&
                                   Version.TryParse(CurrentVersion, out var localVersion) &&
                                   remoteVersion > localVersion;

                string? zipUrl = null;
                string? exeUrl = null;
                string? zipHash = null, exeHash = null;

                if (root.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var asset in assetsProp.EnumerateArray())
                    {
                        if (asset.TryGetProperty("name", out var nameProp) &&
                            asset.TryGetProperty("browser_download_url", out var urlProp))
                        {
                            string name = nameProp.GetString() ?? "";
                            string assetUrl = urlProp.GetString() ?? "";
                            string? hash = asset.TryGetProperty("digest", out var digestProp) ? ParseDigest(digestProp.GetString()) : null;

                            if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                            {
                                // Prefer the x64 standalone package if multiple zips exist
                                if (zipUrl == null || name.Contains("win-x64", StringComparison.OrdinalIgnoreCase))
                                {
                                    zipUrl = assetUrl;
                                    zipHash = hash;
                                }
                            }
                            else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && exeUrl == null)
                            {
                                exeUrl = assetUrl;
                                exeHash = hash;
                            }
                        }
                    }
                }

                // Strictly prioritize zip package (~64 MB) over the uncompressed exe (~160 MB)
                result.DownloadUrl = !string.IsNullOrEmpty(zipUrl) ? zipUrl : exeUrl;
                result.Sha256 = !string.IsNullOrEmpty(zipUrl) ? zipHash : exeHash;
            }
            catch (Exception ex)
            {
                result.ErrorMessage = ex.Message;
            }

            return result;
        }

        /// <summary>
        /// Downloads the release package (prioritizing zip), reports download progress,
        /// extracts the updated executable, triggers a robust self-replacement batch script,
        /// and cleanly exits immediately so the updated application launches seamlessly.
        /// </summary>
        public static async Task<bool> DownloadAndRestartAsync(string downloadUrl, string? sha256, IProgress<(long bytesDownloaded, long? totalBytes, double percentage)>? progress = null)
        {
            if (sha256 is null || !IsTrustedDownload(downloadUrl))
            {
                Diagnostics.Mark("update", false, "indirme adresi ya da SHA-256 bilgisi geçersiz");
                return false;
            }

            string? updateWorkDir = null;
            try
            {
                string currentExePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "";
                if (string.IsNullOrEmpty(currentExePath) || !File.Exists(currentExePath) || Path.GetFileName(currentExePath).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
                {
                    currentExePath = Path.Combine(AppContext.BaseDirectory, "E-Helper.exe");
                }

                updateWorkDir = ProtectedFolder.Create();

                bool isZip = downloadUrl.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || downloadUrl.Contains(".zip?", StringComparison.OrdinalIgnoreCase);
                string downloadedFilePath = Path.Combine(updateWorkDir, "package" + (isZip ? ".zip" : ".exe"));

                // Download the asset with chunked progress reporting
                using (var response = await HttpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead))
                {
                    response.EnsureSuccessStatusCode();

                    long? totalBytes = response.Content.Headers.ContentLength;

                    using var downloadStream = await response.Content.ReadAsStreamAsync();
                    using var fileStream = new FileStream(downloadedFilePath, FileMode.Create, FileAccess.Write, FileShare.None);

                    byte[] buffer = new byte[81920]; // 80 KB
                    long totalRead = 0;
                    int bytesRead;

                    while ((bytesRead = await downloadStream.ReadAsync(buffer)) > 0)
                    {
                        await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead));
                        totalRead += bytesRead;

                        if (totalBytes.HasValue && totalBytes.Value > 0)
                        {
                            double pct = Math.Min(100.0, (double)totalRead / totalBytes.Value * 100.0);
                            progress?.Report((totalRead, totalBytes, pct));
                        }
                        else
                        {
                            progress?.Report((totalRead, null, 0));
                        }
                    }

                    if (totalBytes.HasValue && totalBytes.Value > 0)
                    {
                        progress?.Report((totalBytes.Value, totalBytes, 100.0));
                    }
                }

                if (!MatchesHash(downloadedFilePath, sha256))
                {
                    Diagnostics.Mark("update", false, "indirilen dosyanın SHA-256 değeri yayındakiyle aynı değil");
                    ProtectedFolder.Delete(updateWorkDir);
                    return false;
                }

                string newExePath = "";

                if (isZip)
                {
                    // updateWorkDir is a fresh GUID folder, so the extract dir never pre-exists
                    string extractDir = Path.Combine(updateWorkDir, "extracted");
                    Directory.CreateDirectory(extractDir);

                    ZipFile.ExtractToDirectory(downloadedFilePath, extractDir);

                    // Find the extracted E-Helper.exe (fallback: any .exe in the package)
                    newExePath = Directory.GetFiles(extractDir, "E-Helper.exe", SearchOption.AllDirectories).FirstOrDefault()
                              ?? Directory.GetFiles(extractDir, "*.exe", SearchOption.AllDirectories).FirstOrDefault()
                              ?? "";
                }
                else
                {
                    newExePath = downloadedFilePath;
                }

                if (string.IsNullOrEmpty(newExePath) || !File.Exists(newExePath))
                {
                    ProtectedFolder.Delete(updateWorkDir);
                    return false;
                }

                // Create a robust batch script that waits for current process to exit, replaces the executable, and relaunches it
                int currentPid = Process.GetCurrentProcess().Id;
                string scriptPath = Path.Combine(updateWorkDir, "update.bat");

                File.WriteAllText(scriptPath, BuildUpdateScript(currentPid, currentExePath, newExePath, updateWorkDir));

                var psi = UpdateScriptStartInfo(scriptPath);

                using var updater = Process.Start(psi);

                // Gracefully shut down current application and terminate immediately
                Application.Current.Dispatcher.Invoke(() =>
                {
                    try
                    {
                        if (Application.Current is App app)
                        {
                            app.ShutdownApp();
                        }
                        else
                        {
                            Application.Current.Shutdown();
                        }
                    }
                    catch { }
                    finally
                    {
                        Environment.Exit(0);
                    }
                });

                return true;
            }
            catch (Exception ex)
            {
                Diagnostics.Mark("update", false, ex.Message);
                if (updateWorkDir is not null) ProtectedFolder.Delete(updateWorkDir);
                return false;
            }
        }

        #region Güvenlik

        /// <summary>"sha256:..." biçimindeki değeri çözer; başka bir şeyse null.</summary>
        internal static string? ParseDigest(string? digest)
        {
            const string prefix = "sha256:";
            if (digest is null || !digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
            string hash = digest[prefix.Length..].Trim().ToLowerInvariant();
            return hash.Length == 64 && hash.All(char.IsAsciiHexDigit) ? hash : null;
        }

        /// <summary>Yalnız bu deponun GitHub yayın dosyaları indirilir.</summary>
        internal static bool IsTrustedDownload(string? url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort &&
            uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
            uri.AbsolutePath.StartsWith($"/{GitHubRepo}/releases/download/", StringComparison.OrdinalIgnoreCase);

        internal static bool MatchesHash(string path, string sha256)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
        }

        #endregion

        /// <summary>
        /// Uygulamanın kapanmasını bekleyip dosyayı değiştiren betik. Yeni dosya önce yanına kopyalanır, eskisi
        /// yedeklenir; değiştirme tamamlanmazsa yedek geri konur, böylece uygulama hiçbir durumda silinmiş kalmaz.
        /// </summary>
        internal static string BuildUpdateScript(int pid, string oldExe, string newExe, string workDir)
        {
            static string Escape(string path) => path.Replace("%", "%%");
            return $@"@echo off
chcp 65001 >nul

set ""PID={pid}""
set ""OLD_EXE={Escape(oldExe)}""
set ""APP_DIR={Escape(Path.GetDirectoryName(oldExe) ?? "")}""
set ""NEW_EXE={Escape(newExe)}""
set ""WORK_DIR={Escape(workDir)}""

:: 1. Wait for process to exit; it hands the fans back and restarts paused services first
set /a WAIT_COUNT=0
:wait_proc
tasklist /fi ""PID eq %PID%"" 2>nul | find ""%PID%"" >nul
if errorlevel 1 goto exited
set /a WAIT_COUNT+=1
if %WAIT_COUNT% geq 15 taskkill /f /pid %PID% >nul 2>&1
ping -n 2 127.0.0.1 >nul
if %WAIT_COUNT% leq 20 goto wait_proc

:exited
:: 2. Copy next to the old file, then swap; put the old one back if the swap fails
set /a COPY_COUNT=0
:copy_loop
copy /y ""%NEW_EXE%"" ""%OLD_EXE%.new"" >nul 2>&1
if errorlevel 1 goto retry
if exist ""%OLD_EXE%"" move /y ""%OLD_EXE%"" ""%OLD_EXE%.old"" >nul 2>&1
if exist ""%OLD_EXE%"" goto retry
move /y ""%OLD_EXE%.new"" ""%OLD_EXE%"" >nul 2>&1
if exist ""%OLD_EXE%"" goto launch
move /y ""%OLD_EXE%.old"" ""%OLD_EXE%"" >nul 2>&1

:retry
set /a COPY_COUNT+=1
ping -n 2 127.0.0.1 >nul
if %COPY_COUNT% leq 30 goto copy_loop

:launch
start """" /d ""%APP_DIR%"" ""%OLD_EXE%""
ping -n 4 127.0.0.1 >nul
if exist ""%OLD_EXE%"" del /f /q ""%OLD_EXE%.old"" ""%OLD_EXE%.new"" >nul 2>&1
rmdir /s /q ""%WORK_DIR%"" >nul 2>&1
";
        }

        /// <summary>
        /// cmd.exe tam yoluyla ve System32 içinde başlar: betikteki tasklist, find gibi adlar önce çalışma klasöründe
        /// aranır, uygulamanın klasörüne konmuş sahte bir dosya çalışmamalı.
        /// </summary>
        internal static ProcessStartInfo UpdateScriptStartInfo(string scriptPath) => new()
        {
            FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            Arguments = $"/d /c \"\"{scriptPath}\"\"",
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = Environment.SystemDirectory
        };

        public static async Task CheckForUpdatesAsync(bool isEnglish, Window? owner = null)
        {
            try
            {
                var check = await CheckUpdateSilentAsync();

                if (!string.IsNullOrEmpty(check.ErrorMessage) && !check.HasUpdate && check.DownloadUrl == null)
                {
                    string notFoundMsg = isEnglish
                        ? "Could not check updates from GitHub.\nUpdates will be downloaded here automatically once a release is published."
                        : "GitHub üzerinde güncelleme kontrol edilemedi.\nİlk sürüm yayınlandığında güncellemeler buradan otomatik kontrol edilecektir.";

                    MessageBox.Show(owner ?? Application.Current.MainWindow, notFoundMsg, "E-Helper", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                if (!check.HasUpdate)
                {
                    string upToDateMsg = isEnglish
                        ? $"E-Helper is up to date (v{CurrentVersion}). No new updates found."
                        : $"E-Helper güncel (v{CurrentVersion}). Yeni bir güncelleme bulunmuyor.";

                    MessageBox.Show(owner ?? Application.Current.MainWindow, upToDateMsg, "E-Helper", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // New version found
                string promptMsg = isEnglish
                    ? $"A new version is available: v{check.LatestVersion}\n(Current version: v{CurrentVersion})\n\nRelease notes:\n{check.ReleaseNotes}\n\nDo you want to update to v{check.LatestVersion} now?"
                    : $"Yeni bir sürüm mevcut: v{check.LatestVersion}\n(Mevcut sürüm: v{CurrentVersion})\n\nSürüm notları:\n{check.ReleaseNotes}\n\nv{check.LatestVersion} sürümüne şimdi güncellemek istiyor musunuz?";

                var result = MessageBox.Show(
                    owner ?? Application.Current.MainWindow,
                    promptMsg,
                    isEnglish ? "Update Available" : "Güncelleme Mevcut",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information
                );

                if (result == MessageBoxResult.Yes && !string.IsNullOrEmpty(check.DownloadUrl))
                {
                    bool started = await DownloadAndRestartAsync(check.DownloadUrl, check.Sha256);
                    if (!started)
                    {
                        // Doğrulanamayan dosya doğrudan indirtilmez; yayın sayfası açılır.
                        Process.Start(new ProcessStartInfo($"https://github.com/{GitHubRepo}/releases/latest") { UseShellExecute = true });
                    }
                }
            }
            catch (Exception ex)
            {
                string errMsg = isEnglish
                    ? $"Update check failed: {ex.Message}"
                    : $"Güncelleme kontrolü başarısız oldu: {ex.Message}";

                MessageBox.Show(owner ?? Application.Current.MainWindow, errMsg, "E-Helper", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
