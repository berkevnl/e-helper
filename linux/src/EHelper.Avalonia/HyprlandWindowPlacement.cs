using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EHelper.Desktop;

// Wayland does not let a client position itself. Hyprland may also tile a fixed-size
// xdg_toplevel. Change only this process's mapped E-Helper window, never config/rules.
internal static class HyprlandWindowPlacement
{
    public static async Task<string?> FloatAsync(string title, int width, int height)
    {
        if (!Program.NativeWayland || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("HYPRLAND_INSTANCE_SIGNATURE"))) return null;
        try
        {
            string? address = null;
            for (var attempt = 0; attempt < 6; attempt++)
            {
                using var clients = JsonDocument.Parse(await RunAsync("-j", "clients"));
                foreach (var client in clients.RootElement.EnumerateArray())
                {
                    if (!client.TryGetProperty("pid", out var pid) || !pid.TryGetInt32(out var number) || number != Environment.ProcessId || !client.TryGetProperty("title", out var caption) || caption.GetString() != title) continue;
                    address = client.GetProperty("address").GetString();
                    break;
                }
                if (address != null) break;
                await Task.Delay(80);
            }
            if (address == null || !Regex.IsMatch(address, "^0x[0-9a-fA-F]+$")) return "Hyprland: own window was not found";
            width = Math.Clamp(width, 200, 1200); height = Math.Clamp(height, 200, 1600);
            using var version = JsonDocument.Parse(await RunAsync("-j", "version"));
            var versionText = version.RootElement.TryGetProperty("version", out var v) ? v.GetString() : version.RootElement.TryGetProperty("tag", out var tag) ? tag.GetString() : null;
            if (!Version.TryParse(versionText?.TrimStart('v').Split('-')[0], out var current)) return "Hyprland: unrecognized IPC version";
            if (current >= new Version(0, 55))
            {
                // Address and dimensions are validated scalars; no user input or shell is evaluated.
                var target = "address:" + address;
                var code = $"hl.dispatch(hl.dsp.window.float({{ window = \"{target}\", action = \"set\" }}))\n" +
                    $"hl.dispatch(hl.dsp.window.resize({{ window = \"{target}\", x = {width}, y = {height}, relative = false }}))\n" +
                    $"hl.dispatch(hl.dsp.window.center({{ window = \"{target}\" }}))";
                await RunAsync("eval", code);
            }
            else
            {
                await RunAsync("dispatch", "setfloating", "address:" + address);
                await RunAsync("dispatch", "resizewindowpixel", $"exact {width} {height},address:{address}");
            }
            using var check = JsonDocument.Parse(await RunAsync("-j", "clients"));
            foreach (var client in check.RootElement.EnumerateArray())
            {
                if (!client.TryGetProperty("address", out var id) || id.GetString() != address) continue;
                if (!client.GetProperty("floating").GetBoolean() || client.GetProperty("size")[0].GetInt32() != width)
                    return "Hyprland did not accept the requested window geometry";
                return null;
            }
            return "Hyprland: window closed during placement";
        }
        catch (Exception e) when (e is IOException or Win32Exception or JsonException or InvalidOperationException or OperationCanceledException or KeyNotFoundException or ArgumentOutOfRangeException)
        { return "Hyprland placement unavailable: " + e.Message; }
    }
    private static async Task<string> RunAsync(params string[] arguments)
    {
        var info = new ProcessStartInfo("hyprctl") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var command = Process.Start(info) ?? throw new IOException("hyprctl did not start");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try
        {
            var output = command.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = command.StandardError.ReadToEndAsync(timeout.Token);
            await command.WaitForExitAsync(timeout.Token);
            var result = await output;
            var diagnostic = await error;
            if (command.ExitCode != 0) throw new IOException(diagnostic.Length > 0 ? diagnostic.Trim() : result.Trim());
            return result;
        }
        catch (OperationCanceledException)
        {
            try { command.Kill(entireProcessTree: true); await command.WaitForExitAsync(); } catch (InvalidOperationException) { }
            throw;
        }
    }
}
