using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using EHelper.Core;

namespace EHelper.Config
{
    public class ConfigManager
    {
        private static readonly string AppDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "E-Helper"
        );

        private static readonly string ConfigFilePath = Path.Combine(AppDataFolder, "config.json");
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
        private readonly object _fileLock = new();

        public AppSettings CurrentSettings { get; private set; }

        public ConfigManager()
        {
            CurrentSettings = LoadSettings();
        }

        public AppSettings LoadSettings()
        {
            lock (_fileLock)
            {
                try
                {
                    if (File.Exists(ConfigFilePath))
                    {
                        string json = ReadWithRetry(ConfigFilePath);
                        var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                        if (settings != null)
                        {
                            return Normalize(settings);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ConfigManager] Load config failed: {ex.Message}");
                    // Varsayılanlar ilk kayıtta dosyanın üstüne yazılır; profiller kurtarılabilsin diye bozuk hâli saklanır.
                    try { File.Copy(ConfigFilePath, ConfigFilePath + ".bad", overwrite: true); }
                    catch (Exception copyEx) when (copyEx is IOException or UnauthorizedAccessException) { }
                }

                // Yalnızca ilk kurulumda (dosya yokken) dönemsel varsayılan renk kullanılır; mevcut kullanıcıların rengi değişmez.
                return Normalize(new AppSettings { UsesDefaultAccent = !File.Exists(ConfigFilePath) });
            }
        }

        /// <summary>Dosya kısa süre kilitli olabilir (yedekleme, virüs taraması); hemen vazgeçip ayarları sıfırlamaz.</summary>
        private static string ReadWithRetry(string path)
        {
            for (int attempt = 1; ; attempt++)
            {
                try { return File.ReadAllText(path); }
                catch (IOException) when (attempt < 5) { System.Threading.Thread.Sleep(100); }
            }
        }

        /// <summary>Elle düzenlenmiş dosyadaki boş listeleri ve geçersiz fan eğrilerini kullanılabilir değerlere çevirir.</summary>
        internal static AppSettings Normalize(AppSettings s)
        {
            if (s.UsesDefaultAccent) s.ThemeAccentColor = NewYear.DefaultAccentHex;
            s.Profiles ??= new();
            s.CustomFanModes ??= new();
            s.PowerSettingBackup ??= new();
            s.StoppedNvidiaServices ??= new();
            s.Profiles.RemoveAll(p => p is null);
            s.CustomFanModes.RemoveAll(m => m is null);

            if (s.CustomFanCurve?.IsValid() == false) s.CustomFanCurve = FanCurveData.Default();
            foreach (var profile in s.Profiles)
            {
                profile.Name ??= "";
                profile.ProcessName ??= "";
                if (profile.CustomFanCurve?.IsValid() == false) profile.CustomFanCurve = FanCurveData.Default();
            }
            foreach (var mode in s.CustomFanModes)
            {
                if (mode.Curve?.IsValid() != true) mode.Curve = FanCurveData.Default();
            }
            return s;
        }

        public void SaveSettings(AppSettings? settings = null)
        {
            if (settings != null)
            {
                CurrentSettings = settings;
            }

            lock (_fileLock)
            {
                try
                {
                    if (!Directory.Exists(AppDataFolder))
                    {
                        Directory.CreateDirectory(AppDataFolder);
                    }

                    string tempPath = ConfigFilePath + ".tmp";
                    string json = JsonSerializer.Serialize(CurrentSettings, JsonOptions);
                    File.WriteAllText(tempPath, json);
                    File.Move(tempPath, ConfigFilePath, true);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ConfigManager] Save config failed: {ex.Message}");
                }
            }
        }
    }
}
