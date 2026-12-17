using System.Text.Json;
using EHelper.Linux;
using EHelper.Platform;

var arguments = args.ToList();
bool mock = arguments.Remove("--mock");
_ = arguments.Remove("--enable-verified-rgb"); // Legacy option, no longer required.
bool noNvml = arguments.Remove("--no-nvml");
using IHardwareBackend backend = mock ? new MockHardwareBackend() : new LinuxHardwareBackend(useNvml: !noNvml);
var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
try
{
    if (arguments.Count == 0 || arguments.SequenceEqual(new[] { "status" }))
    { Console.WriteLine(JsonSerializer.Serialize(backend.Read(), json)); return 0; }
    if (arguments.SequenceEqual(new[] { "watch" }))
    {
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
        while (!cancel.IsCancellationRequested)
        {
            Console.WriteLine(JsonSerializer.Serialize(backend.Read(), json));
            try { await Task.Delay(TimeSpan.FromSeconds(3), cancel.Token); } catch (OperationCanceledException) { break; }
        }
        return 0;
    }
    OperationResult? result = arguments.ToArray() switch
    {
        ["profile", var profile] => backend.SetProfile(profile),
        ["rgb", var device, var color] => backend.SetKeyboardColor(device, color),
        ["mode", var device, var mode] => backend.SetKeyboardMode(device, mode),
        ["brightness", var device, var level] when int.TryParse(level, out var n) => backend.SetKeyboardBrightness(device, n),
        ["charge-limit", var battery, var limit] when int.TryParse(limit, out var n) => backend.SetChargeEnd(battery, n),
        _ => null
    };
    if (result != null) { Console.WriteLine(JsonSerializer.Serialize(result, json)); return result.Success ? 0 : 1; }
    Console.Error.WriteLine("Usage: e-helper-cli [--mock] [--no-nvml] status|watch|profile NAME|rgb DEVICE RRGGBB|mode DEVICE NAME|brightness DEVICE LEVEL|charge-limit BATTERY PERCENT");
    return arguments.Contains("--help") ? 0 : 2;
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
{ Console.Error.WriteLine(e.Message); return 1; }
