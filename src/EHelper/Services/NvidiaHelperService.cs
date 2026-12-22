using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Threading;
using EHelper.Hardware.Common;

namespace EHelper.Services
{
    /// <summary>Eko geçişine yardımcı işler: NVIDIA servisleri ve ekran kartını kullanan uygulamalar.</summary>
    public static class NvidiaHelperService
    {
        /// <summary>Çalışan NVIDIA servislerini durdurur ve durdurulanların adlarını döndürür.</summary>
        public static List<string> StopServices()
        {
            var stopped = new List<string>();
            ForEachService("PathName LIKE '%NVIDIA%' AND State = 'Running'", service =>
            {
                if (Invoke(service, "StopService")) stopped.Add((string)service["Name"]);
            });
            return stopped;
        }

        /// <summary>Daha önce durdurulan servisleri yeniden başlatır.</summary>
        public static void StartServices(IReadOnlyCollection<string> names)
        {
            if (names.Count == 0) return;
            // Adlar sorguya konmaz; taranan listeyle eşleştirilir.
            ForEachService("PathName LIKE '%NVIDIA%' AND State = 'Stopped'", service =>
            {
                if (names.Contains((string)service["Name"])) Invoke(service, "StartService");
            });
        }

        internal static void ForEachService(string filter, Action<ManagementObject> action, string logKey = "nvidia_services")
        {
            try
            {
                using var searcher = new ManagementObjectSearcher($"SELECT * FROM Win32_Service WHERE {filter}");
                foreach (ManagementObject service in searcher.Get())
                {
                    using (service) action(service);
                }
            }
            catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
            {
                Diagnostics.Mark(logKey, false, ex.Message);
            }
        }

        internal static bool Invoke(ManagementObject service, string method, string logKey = "nvidia_services")
        {
            bool ok = Convert.ToUInt32(service.InvokeMethod(method, null)) == 0;
            Diagnostics.Mark(logKey, ok, $"{method} başarısız: {service["Name"]}");
            return ok;
        }

        /// <summary>
        /// NVIDIA kartını kullanan, penceresi olan uygulamalardan kapanmalarını ister ve kısa süre bekler. Zorla
        /// kapatmaz: kaydedilmemiş işi olan uygulama kendi sorusunu gösterebilir. Windows bileşenlerine dokunulmaz.
        /// </summary>
        public static void CloseGpuApps()
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var closing = new List<Process>();
            foreach (int pid in NvmlHelper.GetGraphicsProcessIds())
            {
                if (pid == Environment.ProcessId) continue;
                Process? process = null;
                try
                {
                    process = Process.GetProcessById(pid);
                    string? path = process.MainModule?.FileName;
                    if (path is not null && !path.StartsWith(windows, StringComparison.OrdinalIgnoreCase) && process.CloseMainWindow())
                    {
                        closing.Add(process);
                        continue;
                    }
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
                process?.Dispose();
            }

            var deadline = DateTime.UtcNow.AddSeconds(8);
            while (closing.Any(p => !p.HasExited) && DateTime.UtcNow < deadline) Thread.Sleep(200);
            Diagnostics.Record("gpu_apps_closed", new Dictionary<string, object?>
            {
                ["asked"] = closing.Count,
                ["closed"] = closing.Count(p => p.HasExited)
            });
            foreach (var process in closing) process.Dispose();
        }
    }
}
