using Avalonia;
using EHelper.Linux;
using EHelper.Platform;
using System.Runtime.InteropServices;

namespace EHelper.Desktop;
internal static class Program
{
    internal static bool NativeWayland;
    internal static IHardwareBackend Backend = null!;
    [DllImport("libc")] private static extern uint geteuid();
    [STAThread]
    public static int Main(string[] args)
    {
        if (OperatingSystem.IsLinux() && geteuid() == 0) { Console.Error.WriteLine("Run E-Helper as a regular desktop user, not root."); return 1; }
        if (args.Except(new[] { "--mock", "--x11", "--no-nvml", "--enable-verified-rgb" }).Any())
        { Console.Error.WriteLine("Options: --mock --x11 --no-nvml"); return 2; }
        using var backend = args.Contains("--mock") ? (IHardwareBackend)new MockHardwareBackend() : new LinuxHardwareBackend(useNvml: !args.Contains("--no-nvml"));
        Backend = backend;
        var builder = AppBuilder.Configure<App>().UsePlatformDetect();
        if (OperatingSystem.IsLinux() && !args.Contains("--x11") && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))) { NativeWayland = true; builder = builder.UseWayland(); }
        try { return builder.LogToTrace().StartWithClassicDesktopLifetime(args); }
        catch (Exception e)
        {
            Console.Error.WriteLine("E-Helper could not start: " + e.Message + ". Check desktop display access; --x11 selects the alternate backend.");
            return 1;
        }
    }
}
