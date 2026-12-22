using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace EHelper.Services
{
    /// <summary>
    /// Kullanıcının elle başlattığı kısa bakım işleri. Kendiliğinden çalışmaz; arka plan iş parçacığında çağrılır.
    /// </summary>
    public static class QuickMaintenance
    {
        /// <summary>Bundan yeni dosyalar açık bir programa ya da süren bir kuruluma ait olabilir.</summary>
        private static readonly TimeSpan MinTempAge = TimeSpan.FromDays(3);

        #region Geçici dosyalar

        /// <summary>Kullanıcının ve Windows'un geçici klasörlerini temizler; açılan alanı bayt olarak döndürür.</summary>
        public static long CleanTempFiles()
        {
            // TEMP ortam değişkeni kullanılmaz: başka bir klasöre ayarlanmışsa kişisel dosyalar silinebilirdi.
            long freed = CleanFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"), MinTempAge)
                + CleanFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"), MinTempAge);
            Diagnostics.Record("clean_temp", new Dictionary<string, object?> { ["freedMb"] = freed / (1024 * 1024) });
            return freed;
        }

        /// <summary>Klasörün eski içeriğini siler, klasörün kendisini bırakır. Bağlantılar (junction, symlink) izlenmez ve silinmez.</summary>
        public static long CleanFolder(string root, TimeSpan minAge)
        {
            var directory = new DirectoryInfo(root);
            if (!directory.Exists || IsLink(directory)) return 0;
            return Clean(directory, DateTime.UtcNow - minAge, isRoot: true);
        }

        private static long Clean(DirectoryInfo directory, DateTime cutoff, bool isRoot)
        {
            long freed = 0;
            FileSystemInfo[] entries;
            try { entries = directory.GetFileSystemInfos(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }

            foreach (var entry in entries)
            {
                if (IsLink(entry)) continue;
                if (entry is DirectoryInfo child)
                {
                    // Tek dosyalık .NET uygulamalarının (E-Helper dahil) kullandığı kitaplıklar burada durur.
                    if (isRoot && child.Name.Equals(".net", StringComparison.OrdinalIgnoreCase)) continue;
                    freed += Clean(child, cutoff, isRoot: false);
                }
                else if (entry is FileInfo file && IsOld(file, cutoff))
                {
                    try
                    {
                        long size = file.Length;
                        file.Delete();
                        freed += size;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // kullanımda
                }
            }

            // Zaman, GetFileSystemInfos'tan önce okunan değerdir; içi yeni boşaltılan eski klasör de silinir.
            if (!isRoot && directory.CreationTimeUtc < cutoff)
            {
                try { directory.Delete(recursive: false); } // yalnız boşsa silinir
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            return freed;
        }

        private static bool IsOld(FileInfo file, DateTime cutoff) => file.CreationTimeUtc < cutoff && file.LastWriteTimeUtc < cutoff;

        private static bool IsLink(FileSystemInfo entry) => (entry.Attributes & FileAttributes.ReparsePoint) != 0;

        #endregion

        #region Bellek önbelleği

        /// <summary>
        /// Windows'un bekleyen (standby) bellek listesini boşaltır. Açık uygulamaların belleğine dokunmaz. Açılan
        /// alanı bayt olarak döndürür; yapılamazsa null.
        /// </summary>
        public static long? PurgeStandbyMemory()
        {
            const int profileSingleProcessPrivilege = 13;
            const int memoryListInformation = 80;
            RtlAdjustPrivilege(profileSingleProcessPrivilege, true, false, out _);

            long before = FreePages();
            int purgeStandbyList = 4;
            int status = NtSetSystemInformation(memoryListInformation, ref purgeStandbyList, sizeof(int));
            Diagnostics.Mark("purge_standby", status == 0, $"0x{status:X8}");
            if (status != 0) return null;

            long after = FreePages();
            long freed = before < 0 || after < 0 ? 0 : Math.Max(0, after - before) * Environment.SystemPageSize;
            Diagnostics.Record("purge_standby", new Dictionary<string, object?> { ["freedMb"] = freed / (1024 * 1024) });
            return freed;

            static long FreePages()
            {
                // SYSTEM_MEMORY_LIST_INFORMATION: [0] sıfırlanmış, [1] boş sayfa sayısı
                var info = new nint[22];
                return NtQuerySystemInformation(memoryListInformation, info, info.Length * IntPtr.Size, out _) == 0 ? info[0] + info[1] : -1;
            }
        }

        [DllImport("ntdll.dll")] private static extern int RtlAdjustPrivilege(int privilege, bool enable, bool currentThread, out bool previous);
        [DllImport("ntdll.dll")] private static extern int NtSetSystemInformation(int infoClass, ref int command, int length);
        [DllImport("ntdll.dll")] private static extern int NtQuerySystemInformation(int infoClass, [Out] nint[] info, int length, out int returned);

        #endregion

        #region Arka plan servisleri

        // Yalnız durması günlük kullanımı etkilemeyen, başka servisin bağlı olmadığı servisler: telemetri, program
        // uyumluluk yardımcısı, uyumluluk envanteri, çevrimdışı haritalar. WSearch ve SysMain bilerek yok: durunca
        // arama ve uygulama açılışı yavaşlar. Başlangıç türü değişmez; yeniden başlatınca hepsi geri gelir.
        private static readonly string[] BackgroundServices = { "DiagTrack", "PcaSvc", "InventorySvc", "MapsBroker" };

        /// <summary>Çalışanları durdurur ve durdurulanların adlarını döndürür.</summary>
        public static List<string> PauseBackgroundServices()
        {
            var stopped = new List<string>();
            NvidiaHelperService.ForEachService($"({NameFilter(BackgroundServices)}) AND State = 'Running'", service =>
            {
                if (NvidiaHelperService.Invoke(service, "StopService", "background_services")) stopped.Add((string)service["Name"]);
            }, "background_services");
            return stopped;
        }

        public static void ResumeBackgroundServices(IReadOnlyCollection<string> names)
        {
            var known = BackgroundServices.Intersect(names).ToArray();
            if (known.Length == 0) return;
            NvidiaHelperService.ForEachService($"({NameFilter(known)}) AND State <> 'Running'",
                service => NvidiaHelperService.Invoke(service, "StartService", "background_services"), "background_services");
        }

        private static string NameFilter(IEnumerable<string> names) => string.Join(" OR ", names.Select(n => $"Name = '{n}'"));

        #endregion
    }
}
