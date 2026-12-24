using System.Globalization;
using System.Text.RegularExpressions;

namespace EHelper.Linux;

public sealed record LinuxResourceTelemetry(string? CpuName = null, string? GpuName = null,
    double? CpuUsage = null, double? RamUsedGb = null, double? RamTotalGb = null,
    double? DiskUsedGb = null, double? DiskTotalGb = null);

// Read-only replacements for upstream GlobalMemoryStatusEx / GetSystemTimes / registry.
public sealed class LinuxResourceMonitor
{
    private ulong? lastTotal, lastIdle;
    private string? cpuName, gpuName;
    public LinuxResourceTelemetry Read()
    {
        cpuName ??= ReadText("/proc/cpuinfo")?.Split('\n').FirstOrDefault(l => l.StartsWith("model name", StringComparison.Ordinal))?.Split(':', 2).Last().Trim();
        gpuName ??= ReadGpuName();
        double? usage = null;
        var first = ReadText("/proc/stat")?.Split('\n').FirstOrDefault();
        if (first?.StartsWith("cpu ", StringComparison.Ordinal) == true)
        {
            var parts = first.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8).ToArray();
            if (parts.Length >= 4 && parts.All(x => ulong.TryParse(x, out _)))
            {
                var times = parts.Select(ulong.Parse).ToArray();
                ulong total = 0; foreach (var t in times) total += t;
                var idle = times[3] + (times.Length > 4 ? times[4] : 0);
                if (lastTotal is { } pt && lastIdle is { } pi && total > pt && idle >= pi && total - pt >= idle - pi)
                    usage = 100d * (total - pt - (idle - pi)) / (total - pt);
                lastTotal = total; lastIdle = idle;
            }
        }
        var memory = ReadText("/proc/meminfo")?.Split('\n').Select(l => l.Split(':', 2)).Where(l => l.Length == 2)
            .ToDictionary(l => l[0], l => Parse.Number(l[1].Trim().Split(' ')[0]), StringComparer.Ordinal);
        double? used = null, ram = null, diskUsed = null, diskTotal = null;
        if (memory?.GetValueOrDefault("MemTotal") is { } totalKb && memory.GetValueOrDefault("MemAvailable") is { } available && totalKb >= available && available >= 0)
        { ram = totalKb / (1024 * 1024); used = (totalKb - available) / (1024 * 1024); }
        try { var disk = new DriveInfo("/"); if (disk.IsReady && disk.TotalSize > 0) { diskTotal = disk.TotalSize / Math.Pow(1024, 3); diskUsed = (disk.TotalSize - disk.TotalFreeSpace) / Math.Pow(1024, 3); } }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new(cpuName, gpuName, usage, used, ram, diskUsed, diskTotal);
    }
    private static string? ReadText(string path)
    {
        try { return File.ReadAllText(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
    private static string? ReadGpuName()
    {
        try
        {
            if (Directory.Exists("/proc/driver/nvidia/gpus"))
                foreach (var device in Directory.GetDirectories("/proc/driver/nvidia/gpus"))
                    if (ReadText(device + "/information")?.Split('\n').FirstOrDefault(l => l.StartsWith("Model:", StringComparison.Ordinal)) is { } model) return model.Split(':', 2)[1].Trim();
            foreach (var device in Directory.GetDirectories("/sys/bus/pci/devices"))
            {
                if (ReadText(device + "/vendor")?.Trim() != "0x10de" || ReadText(device + "/class")?.StartsWith("0x03", StringComparison.Ordinal) != true) continue;
                var id = ReadText(device + "/device")?.Trim().Replace("0x", "", StringComparison.Ordinal);
                var ids = ReadText("/usr/share/hwdata/pci.ids") ?? ReadText("/usr/share/misc/pci.ids");
                bool nvidia = false;
                foreach (var line in ids?.Split('\n') ?? [])
                {
                    if (!line.StartsWith('\t') && Regex.IsMatch(line, "^[0-9a-fA-F]{4}  ")) nvidia = line.StartsWith("10de ", StringComparison.OrdinalIgnoreCase);
                    if (nvidia && line.StartsWith("\t" + id + "  ", StringComparison.OrdinalIgnoreCase))
                    {
                        var name = line.Trim()[4..].Trim();
                        var match = Regex.Match(name, @"\[([^\]]+)\]");
                        return match.Success ? match.Groups[1].Value : name;
                    }
                }
                return "NVIDIA";
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }
}
