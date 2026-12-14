using System;
using System.Threading;
using EHelper.Core;

namespace EHelper.Services
{
    /// <summary>
    /// Tanılama: fanları sabit yüzdelerde sırayla çalıştırır, her saniye RPM'i ve EC kayıt değerlerini
    /// %LOCALAPPDATA%\E-Helper\fan.log dosyasına yazar. "--fan-test" argümanıyla çalıştırılır.
    /// </summary>
    public static class FanStepTest
    {
        private const int SecondsPerStep = 20;

        private static readonly (byte Cpu, byte Gpu)[] Steps =
        {
            (100, 100),
            (20, 20),
            (60, 60),
            (20, 20),
        };

        public static void Run(IHardwareProvider hardware)
        {
            FanLog.Write($"=== FAN STEP TEST START (pid {Environment.ProcessId}) ===");
            FanLog.Write($"Provider={hardware.GetType().Name} connected={hardware.IsHardwareConnected} model={hardware.DeviceModel}");

            try
            {
                FanLog.Write($"SetManualFanControl(true) -> {(hardware.SetManualFanControl(true) ? "ok" : "FAILED")}");
                FanLog.Write($"Before: {hardware.ReadFanRegisters()}");

                foreach (var (cpu, gpu) in Steps)
                {
                    bool ok = hardware.SetFanSpeed(cpu, gpu);
                    FanLog.Write($"STEP set cpu={cpu}% gpu={gpu}% -> {(ok ? "ok" : "FAILED")}");

                    for (int second = 1; second <= SecondsPerStep; second++)
                    {
                        Thread.Sleep(1000);
                        var t = hardware.GetTelemetry();
                        string regs = second == 1 || second == SecondsPerStep
                            ? $" | regs: {hardware.ReadFanRegisters()}"
                            : string.Empty;

                        FanLog.Write($"  +{second}s cpuRpm={t.CpuFanRpm} gpuRpm={t.GpuFanRpm} cpuTemp={t.CpuTemperature}C gpuTemp={t.GpuTemperature}C{regs}");
                    }
                }
            }
            catch (Exception ex)
            {
                FanLog.Write($"EXCEPTION: {ex}");
            }
            finally
            {
                hardware.ResetFansToAuto();
                FanLog.Write("ResetFansToAuto");
                FanLog.Write("=== FAN STEP TEST END ===");
            }
        }
    }
}
