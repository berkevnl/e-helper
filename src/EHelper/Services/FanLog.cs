using System;
using System.IO;

namespace EHelper.Services
{
    /// <summary>
    /// Fan denetiminin kararlarını ve donanım yazma sonuçlarını %LOCALAPPDATA%\E-Helper\fan.log dosyasına yazar.
    /// Dosya 512 KB'ı geçince sıfırlanır.
    /// </summary>
    public static class FanLog
    {
        private const long MaxBytes = 512 * 1024;
        private static readonly object _lock = new();
        private static readonly string _folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "E-Helper");
        private static readonly string _path = Path.Combine(_folder, "fan.log");

        public static void Write(string message)
        {
            try
            {
                lock (_lock)
                {
                    Directory.CreateDirectory(_folder);
                    if (File.Exists(_path) && new FileInfo(_path).Length > MaxBytes)
                    {
                        File.Delete(_path);
                    }
                    File.AppendAllText(_path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
                }
            }
            catch
            {
                // Tanılama kaydı asıl işi engellememeli
            }
        }
    }
}
