using System.Globalization;

namespace EHelper.Linux;

public interface ISysfs
{
    string? Read(string path);
    IReadOnlyList<string> Directories(string path);
    IReadOnlyList<string> Files(string path, string pattern);
    bool CanWrite(string path);
    void Write(string path, string value);
}
public sealed class Sysfs : ISysfs
{
    public string? Read(string path)
    {
        try { return File.ReadAllText(path).Trim(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
    public IReadOnlyList<string> Directories(string path)
    {
        try { return Directory.GetDirectories(path).Order(StringComparer.Ordinal).ToArray(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }
    public IReadOnlyList<string> Files(string path, string pattern)
    {
        try { return Directory.GetFiles(path, pattern).Order(StringComparer.Ordinal).ToArray(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }
    public bool CanWrite(string path) => OperatingSystem.IsLinux() && access(path, 2) == 0;
    // Access check does not open an attribute or trigger a hardware command.
    [System.Runtime.InteropServices.DllImport("libc", SetLastError = true)]
    private static extern int access(string path, int mode);
    public void Write(string path, string value)
    {
        // Never create files: only write a discovered, existing kernel attribute.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
        var bytes = System.Text.Encoding.ASCII.GetBytes(value + "\n");
        stream.Write(bytes);
    }
}
internal static class Parse
{
    public static double? Number(string? s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
    public static int? Integer(string? s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;
    public static string[] Words(string? s) => s?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
}
