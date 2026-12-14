using System.Text.Json;
using System.Text.RegularExpressions;
namespace EHelper.Linux;

public sealed record LinuxSettings(int PollSeconds = 3, string LastColor = "22D3EE", string AccentColor = "#22D3EE", bool IsDark = true, string Language = "TR");
public static class XdgSettings
{
    private static string Base(string variable, string fallback) => Environment.GetEnvironmentVariable(variable) is { } p && Path.IsPathRooted(p) ? p : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), fallback);
    public static string ConfigDirectory => Path.Combine(Base("XDG_CONFIG_HOME", ".config"), "e-helper");
    public static string DataDirectory => Path.Combine(Base("XDG_DATA_HOME", ".local/share"), "e-helper");
    public static LinuxSettings Load()
    {
        var path = Path.Combine(ConfigDirectory, "linux.json");
        if (!File.Exists(path)) return new();
        // Malformed configuration is surfaced, never silently overwritten.
        var s = JsonSerializer.Deserialize<LinuxSettings>(File.ReadAllText(path)) ?? throw new InvalidDataException("Empty configuration");
        if (s.LastColor is null || !Regex.IsMatch(s.LastColor, "\\A[0-9a-fA-F]{6}\\z") ||
            s.AccentColor is null || !Regex.IsMatch(s.AccentColor, "\\A#[0-9a-fA-F]{6}\\z") ||
            s.Language is not ("TR" or "EN"))
            throw new JsonException("Invalid Linux preferences; existing file preserved");
        return s with { PollSeconds = Math.Clamp(s.PollSeconds, 1, 60) };
    }
    public static void Save(LinuxSettings settings)
    {
        Directory.CreateDirectory(ConfigDirectory);
        var target = Path.Combine(ConfigDirectory, "linux.json");
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true })); File.Move(temporary, target, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
