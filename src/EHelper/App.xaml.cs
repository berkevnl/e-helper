using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using EHelper.Config;
using EHelper.Core;
using EHelper.Services;
using EHelper.UI;

namespace EHelper
{
    public partial class App : System.Windows.Application
    {
        private const string AppMutexName = "EHelper_SingleInstance_Mutex";
        private const string ShowWindowEventName = "EHelper_Show_Window_Event";
        private Mutex? _mutex;
        private EventWaitHandle? _showEvent;
        private RegisteredWaitHandle? _waitHandleRegistration;
        private IHardwareProvider? _bridge;
        private HardwareMonitorService? _monitor;
        private SystemTrayManager? _trayManager;
        private MainWindow? _mainWindow;
        private ProfileWatcherService? _profileWatcher;
        private FanCurveController? _fanCurve;
        private long _lastTrimTicks;
        private const long TrayTrimIntervalMs = 9_000;
        private const long OpenTrimIntervalMs = 15_000;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);


            // Global Exception Handling with file logging
            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                // Süreç kapanıyor: hata penceresi açık beklerken fanlar son sabit hızda kalmasın.
                try { _fanCurve?.Pause(); } catch { }
                if (args.ExceptionObject is Exception ex)
                {
                    LogCrash("AppDomain.UnhandledException", ex);
                    System.Windows.MessageBox.Show(
                        $"Beklenmeyen bir hata oluştu:\n{ex.Message}\n\n{ex.StackTrace}",
                        "E-Helper Hatası",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error
                    );
                }
            };

            DispatcherUnhandledException += (s, args) =>
            {
                args.Handled = true;
                LogCrash("DispatcherUnhandledException", args.Exception);
                System.Windows.MessageBox.Show(
                    $"Arayüz hatası yakalandı:\n{args.Exception.Message}\n\n{args.Exception.StackTrace}",
                    "E-Helper Hatası",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                );
            };

            // Single-instance enforcement
            bool isNewInstance = false;
            try
            {
                _mutex = new Mutex(true, AppMutexName, out isNewInstance);
            }
            catch (AbandonedMutexException)
            {
                // Prior instance terminated abnormally without releasing the mutex
                isNewInstance = true;
            }
            catch
            {
                isNewInstance = true;
            }

            if (!isNewInstance)
            {
                try
                {
                    using var current = Process.GetCurrentProcess();
                    var others = Process.GetProcessesByName(current.ProcessName);
                    bool hasActiveOther = others.Any(p => p.Id != current.Id);
                    foreach (var p in others) p.Dispose();

                    if (!hasActiveOther)
                    {
                        // Stale mutex with no active process, allow this instance to run
                        isNewInstance = true;
                    }
                }
                catch { }
            }

            // Tanılama modu (--fan-test): yalnızca tek örnek olarak çalışır, arayüz açılmaz.
            // Başka bir E-Helper açıksa hiçbir fan komutu göndermeden çıkar.
            var diagArg = e.Args.FirstOrDefault(a => a is "--fan-test" or "--mode-test");
            if (diagArg != null)
            {
                if (!isNewInstance)
                {
                    FanLog.Write($"{diagArg} refused: another E-Helper instance is running");
                    Shutdown();
                    return;
                }

                try
                {
                    var (provider, _) = HardwareDetector.DetectAndCreate();
                    try
                    {
                        if (diagArg == "--fan-test")
                        {
                            FanStepTest.Run(provider);
                        }
                        else
                        {
                            ModeTest.Run(provider, new ConfigManager().CurrentSettings.PowerMode);
                        }
                    }
                    finally
                    {
                        provider.Dispose();
                    }
                }
                finally
                {
                    try { _mutex?.ReleaseMutex(); } catch { }
                    _mutex?.Dispose();
                }

                Shutdown();
                return;
            }

            if (!isNewInstance)
            {
                try
                {
                    if (EventWaitHandle.TryOpenExisting(ShowWindowEventName, out var existingEvent))
                    {
                        existingEvent.Set();
                        existingEvent.Dispose();
                    }
                    else
                    {
                        System.Windows.MessageBox.Show(
                            "E-Helper zaten arka planda çalışıyor. Sistem tepsisindeki (Gizli Simgeler) simgeye tıklayabilirsiniz.",
                            "E-Helper",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information
                        );
                    }
                }
                catch
                {
                    // Fallback if IPC event cannot be reached
                }
                Shutdown();
                return;
            }

            try
            {
                // 1. Initialize Hardware Provider (Auto-detect Casper Excalibur or Mock fallback)
                _bridge = HardwareDetector.DetectAndCreate().Provider;

                // 2. Initialize Configuration Engine
                var config = new ConfigManager();

                // 3. Initialize Hardware Telemetry Service (do not start yet)
                _monitor = new HardwareMonitorService(_bridge, config.CurrentSettings.PollingIntervalSeconds);

                // 3b. Fan curve controller: applies the active power mode's curve on every telemetry update
                _fanCurve = new FanCurveController(_bridge, config.CurrentSettings.PowerMode, true);
                _monitor.TelemetryUpdated += _fanCurve.OnTelemetry;

                // 4. Initialize Main Flyout Window (stays hidden until tray icon clicked or shown)
                _mainWindow = new MainWindow(_bridge, config, _monitor, _fanCurve);

                // 5. Initialize Profile Watcher Service for auto application detection
                _profileWatcher = new ProfileWatcherService(config);
                _profileWatcher.ProfileActivated += profile => Dispatcher.InvokeAsync(() => _mainWindow?.ApplyProfile(profile));
                _profileWatcher.ProfileDeactivated += () => Dispatcher.InvokeAsync(() => _mainWindow?.RestoreDefaultSettings());
                _profileWatcher.Start();

                // 6. Initialize System Tray (Notification Area Icon)
                _trayManager = new SystemTrayManager(_mainWindow, ShutdownApp);
                _mainWindow.NotifyUser = _trayManager.ShowNotification;

                // 7. Wire up Telemetry Tooltip & Periodic Memory Optimizer
                _monitor.TelemetryUpdated += t =>
                {
                    _trayManager?.UpdateTooltip(t.IsAvailable
                        ? $"CPU: {FormatTemp(t.CpuTemperature)} Fan: {t.CpuFanRpm}RPM\nGPU: {FormatTemp(t.GpuTemperature)} Fan: {t.GpuFanRpm}RPM"
                        : "CPU: --°C Fan: --RPM\nGPU: --°C Fan: --RPM");

                    // GC-free working-set trim: every 9s while hidden/minimized (~9 MB target),
                    // and every 15s while open so working set stays compact without blocking GC stalls.
                    bool visible = _mainWindow?.IsEffectivelyVisible == true;
                    long intervalMs = visible ? OpenTrimIntervalMs : TrayTrimIntervalMs;
                    long now = Environment.TickCount64;
                    if (_lastTrimTicks == 0 || (now - _lastTrimTicks) >= intervalMs)
                    {
                        _lastTrimTicks = now;
                        System.Threading.Tasks.Task.Run(MemoryOptimizer.TrimWorkingSet);
                    }
                };

                // 8. Start Telemetry Service after all UI & Tray objects are ready
                _monitor.Start();

                // 9. Register IPC event to allow subsequent launches to activate this window
                try
                {
                    _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);
                    _waitHandleRegistration = ThreadPool.RegisterWaitForSingleObject(_showEvent, (state, timedOut) =>
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            if (_mainWindow == null) return;

                            if (!_mainWindow.IsVisible)
                            {
                                _mainWindow.ToggleFlyout();
                            }
                            else
                            {
                                _mainWindow.Activate();
                                _mainWindow.Focus();
                            }
                        });
                    }, null, -1, false);
                }
                catch
                {
                    // Non-critical IPC event failure
                }

                // 10. If started interactively (not via Windows autostart), show flyout immediately
                bool startMinimized = e.Args?.Any(arg =>
                    arg.Equals("--autostart", StringComparison.OrdinalIgnoreCase) ||
                    arg.Equals("--minimized", StringComparison.OrdinalIgnoreCase)) == true;

                if (!startMinimized)
                {
                    _mainWindow.ToggleFlyout();
                }
                else
                {
                    // If started via Windows logon, refresh tray icon after a brief delay
                    // in case Windows Explorer was still finishing taskbar notification area registration
                    System.Threading.Tasks.Task.Run(async () =>
                    {
                        try
                        {
                            await System.Threading.Tasks.Task.Delay(2500);
                            _trayManager?.EnsureVisible();
                        }
                        catch { }
                    });
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    $"E-Helper başlatılırken bir hata oluştu:\n{ex.Message}\n\nDetay:\n{ex.StackTrace}",
                    "E-Helper Hatası",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
                Shutdown();
            }
        }

        public void ShutdownApp()
        {
            try
            {
                _waitHandleRegistration?.Unregister(null);
                _showEvent?.Dispose();
                _profileWatcher?.Stop();
                _profileWatcher?.Dispose();
                _monitor?.Stop();
                _monitor?.Dispose();
                _fanCurve?.Stop();
                _trayManager?.Dispose();
                _bridge?.Dispose();
                _mutex?.ReleaseMutex();
                _mutex?.Dispose();
            }
            catch
            {
                // Ignore cleanup errors during shutdown
            }
            finally
            {
                Shutdown();
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            ShutdownApp();
            base.OnExit(e);
        }

        private static string FormatTemp(byte celsius) => celsius > 0 ? $"{celsius}°C" : "--°C";

        private static void LogCrash(string context, Exception ex)
        {
            try
            {
                string logDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "E-Helper",
                    "logs"
                );
                Directory.CreateDirectory(logDir);
                string entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{context}] {ex.GetType().FullName}: {ex.Message}\n{ex.StackTrace}\n\n";
                File.AppendAllText(Path.Combine(logDir, "crash.log"), entry);
            }
            catch { }
        }
    }
}
