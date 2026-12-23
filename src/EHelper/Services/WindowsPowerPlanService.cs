using System;
using System.Diagnostics;
using System.Text.RegularExpressions;
using EHelper.Core;

namespace EHelper.Services
{
    /// <summary>
    /// Windows'un etkin güç planını <c>powercfg /setactive</c> ile değiştirir. Standart planların GUID'leri
    /// her Windows sürümünde aynıdır. Performans modundan bağımsız çalışır.
    /// </summary>
    public static class WindowsPowerPlanService
    {
        // Tam yol: yalnız ad verilirse Windows önce uygulamanın kendi klasörüne bakar; oraya konmuş sahte bir dosya yönetici olarak çalışırdı.
        private static readonly string PowerCfgPath = System.IO.Path.Combine(Environment.SystemDirectory, "powercfg.exe");

        private const string PowerSaverGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";
        private const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
        private const string HighPerformanceGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

        /// <summary>
        /// Windows'ta şu an etkin olan planı okur (<c>powercfg /getactivescheme</c>). Tanınan standart plan
        /// değilse <see cref="WindowsPowerPlan.Unchanged"/> döner; <paramref name="name"/> yine plan adını taşır.
        /// </summary>
        public static WindowsPowerPlan GetActive(out string? name)
        {
            name = null;
            try
            {
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = PowerCfgPath,
                    Arguments = "/getactivescheme",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                });
                if (process is null) return WindowsPowerPlan.Unchanged;
                string output = process.StandardOutput.ReadToEnd();
                process.WaitForExit(5000);

                // Örnek: "Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Balanced)"
                var match = Regex.Match(output, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\((.*?)\)");
                if (!match.Success) return WindowsPowerPlan.Unchanged;

                name = match.Groups[2].Value.Trim();
                return match.Groups[1].Value.ToLowerInvariant() switch
                {
                    PowerSaverGuid => WindowsPowerPlan.PowerSaver,
                    BalancedGuid => WindowsPowerPlan.Balanced,
                    HighPerformanceGuid => WindowsPowerPlan.HighPerformance,
                    _ => WindowsPowerPlan.Unchanged,
                };
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                FanLog.Write($"Windows power plan query failed: {ex.Message}");
                return WindowsPowerPlan.Unchanged;
            }
        }

        /// <summary>Etkin planın GUID'i (tanınmayan özel planlar dahil); okunamazsa null.</summary>
        public static string? GetActiveGuid()
        {
            string? guid = null;
            try
            {
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = PowerCfgPath,
                    Arguments = "/getactivescheme",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                });
                if (process is null) return null;
                var match = Regex.Match(process.StandardOutput.ReadToEnd(), "[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");
                if (match.Success) guid = match.Value;
                process.WaitForExit(5000);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                FanLog.Write($"Windows power plan query failed: {ex.Message}");
            }
            return guid;
        }

        /// <summary><see cref="GetActiveGuid"/> ile alınmış planı yeniden etkinleştirir.</summary>
        public static bool ActivateGuid(string guid)
        {
            if (!Guid.TryParse(guid, out var parsed)) return false;
            try
            {
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = PowerCfgPath,
                    Arguments = $"/setactive {parsed}",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
                bool ok = process is not null && process.WaitForExit(5000) && process.ExitCode == 0;
                FanLog.Write($"Windows power plan restored -> {(ok ? "ok" : "FAILED")}");
                return ok;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                FanLog.Write($"Windows power plan restore failed: {ex.Message}");
                return false;
            }
        }

        /// <summary>Planı etkinleştirir. <see cref="WindowsPowerPlan.Unchanged"/> ise hiçbir şey yapmaz ve true döner.</summary>
        public static bool Apply(WindowsPowerPlan plan)
        {
            string? guid = plan switch
            {
                WindowsPowerPlan.PowerSaver => PowerSaverGuid,
                WindowsPowerPlan.Balanced => BalancedGuid,
                WindowsPowerPlan.HighPerformance => HighPerformanceGuid,
                _ => null,
            };
            if (guid is null) return true;

            try
            {
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = PowerCfgPath,
                    Arguments = $"/setactive {guid}",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                });
                if (process is null) return false;
                process.WaitForExit(5000);
                bool ok = process.HasExited && process.ExitCode == 0;
                FanLog.Write($"Windows power plan {plan} -> {(ok ? "ok" : "FAILED")}");
                Diagnostics.Mark("windows_power_plan", ok, ok ? null : $"powercfg {plan} başarısız");
                return ok;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                FanLog.Write($"Windows power plan {plan} failed: {ex.Message}");
                return false;
            }
        }
    }
}
