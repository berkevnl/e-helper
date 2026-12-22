using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using EHelper.Config;
using EHelper.Core;

namespace EHelper.Services
{
    /// <summary>
    /// Ek Özellikler'deki sistem seçenekleri. Tümü varsayılan olarak kapalıdır ve olay tabanlıdır. Genel üyeler
    /// arayüz iş parçacığında çağrılır.
    /// </summary>
    public sealed class ExtraFeatures : IDisposable
    {
        private readonly ConfigManager _config;
        private readonly WindowsPowerSettings _power;
        private readonly SynchronizationContext _ui;
        private bool _clamshellActive;
        private int _clamshellVersion;
        private PowerRequest? _stayAwake;
        private bool _keyLearning;
        private bool _disposed;

        public PowerEventsService PowerEvents { get; } = new();
        private readonly CopilotKeyService _copilotKey = new();

        /// <summary>Atanan iş yapılmalı (arayüz iş parçacığında).</summary>
        public event Action<CopilotKeyAction>? CopilotActionRequested;
        /// <summary>Copilot tuşu ilk kez görüldü (arayüz iş parçacığında).</summary>
        public event Action? CopilotKeyDetected;

        public bool SupportsPcie { get; } = WindowsPowerSettings.IsSupported(WindowsPowerSettings.PciePowerSaving);
        public bool SupportsStandbyNetwork { get; } =
            PowerEventsService.IsModernStandby() && WindowsPowerSettings.IsSupported(WindowsPowerSettings.StandbyNetwork);
        public bool SupportsClamshell { get; } = WindowsPowerSettings.IsSupported(WindowsPowerSettings.LidAction);

        private AppSettings Settings => _config.CurrentSettings;

        public ExtraFeatures(ConfigManager config, SynchronizationContext ui)
        {
            _config = config;
            _ui = ui;
            _power = new WindowsPowerSettings(config);

            _copilotKey.Pressed += () => _ui.Post(_ => OnCopilotKey(), null);
            PowerEvents.LidChanged += _ => _ui.Post(_ => UpdateClamshell(), null);
            PowerEvents.PowerSchemeChanged += () => _ui.Post(_ => { if (!_disposed) ApplyPowerPlanSettings(); }, null);
            PowerEvents.Start();

            ApplyPowerPlanSettings();
            UpdateClamshell();
            ApplyCopilotKey();
        }

        #region Güç planı ayarları

        /// <summary>Ayarlar plan bazında tutulur; plan değişince yeniden çağrılır.</summary>
        public void ApplyPowerPlanSettings()
        {
            Set(WindowsPowerSettings.PciePowerSaving, SupportsPcie && Settings.DisablePciePowerSaving);
            Set(WindowsPowerSettings.StandbyNetwork, SupportsStandbyNetwork && Settings.DisableStandbyNetwork);
            if (_clamshellActive) _power.Override(WindowsPowerSettings.LidAction);
        }

        private void Set(WindowsPowerSettings.Setting setting, bool enabled)
        {
            if (enabled) _power.Override(setting);
            else _power.Restore(setting);
        }

        #endregion

        #region Kapak kapalı çalışma

        /// <summary>
        /// Şarjdayken kapak kapatma işini "hiçbir şey" yapar ve kapak kapalıyken boşta uykuyu engeller. Kapak
        /// kapalıyken şarj kesilirse bilgisayarı uyutur: laptop çantada açık kalıp ısınmasın.
        /// </summary>
        public async void UpdateClamshell()
        {
            int version = ++_clamshellVersion;
            bool enabled = Settings.ClamshellMode && SupportsClamshell;
            if (enabled && _clamshellActive && !IsPluggedIn())
            {
                await Task.Delay(3000); // gevşek fiş, adaptör değişimi
                if (_disposed || version != _clamshellVersion) return;
            }

            bool closed = PowerEventsService.IsLidClosed;
            bool wasActive = _clamshellActive;
            if (enabled && IsPluggedIn())
            {
                _clamshellActive = _power.Override(WindowsPowerSettings.LidAction);
                if (_clamshellActive && closed) _stayAwake ??= PowerRequest.Create("E-Helper: kapak kapalı çalışma");
                else ReleaseStayAwake();
                Record(closed, wasActive);
                return;
            }

            bool sleep = wasActive && enabled && closed && !_power.IsOriginallyZero(WindowsPowerSettings.LidAction);
            _clamshellActive = false;
            ReleaseStayAwake();
            _power.Restore(WindowsPowerSettings.LidAction);
            if (enabled || wasActive) Record(closed, wasActive);
            if (sleep) Sleep();
        }

        private void Record(bool closed, bool wasActive)
        {
            if (!closed && wasActive == _clamshellActive) return;
            Diagnostics.Record("lid_closed_mode", new Dictionary<string, object?>
            {
                ["active"] = _clamshellActive,
                ["lidClosed"] = closed,
                ["pluggedIn"] = IsPluggedIn(),
                ["stayAwake"] = _stayAwake is not null
            });
        }

        private void ReleaseStayAwake()
        {
            _stayAwake?.Dispose();
            _stayAwake = null;
        }

        private static bool IsPluggedIn() => System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus
            == System.Windows.Forms.PowerLineStatus.Online;

        private static void Sleep()
        {
            if (PowerEventsService.IsModernStandby())
                PostMessage(new IntPtr(0xFFFF), 0x0112 /* WM_SYSCOMMAND */, new IntPtr(0xF170) /* SC_MONITORPOWER */, new IntPtr(2));
            else
                System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false);
        }

        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

        #endregion

        #region Arka plan servisleri

        private readonly SemaphoreSlim _servicesGate = new(1, 1);
        private List<string> _pausedServices = new();

        public bool ServicesPaused => _pausedServices.Count > 0;

        /// <summary>Seçim kaydedilmez: uygulama kapanınca ya da bilgisayar yeniden başlayınca servisler geri gelir.</summary>
        public async Task SetServicesPausedAsync(bool pause)
        {
            await _servicesGate.WaitAsync();
            try
            {
                if (_disposed || pause == ServicesPaused) return;
                if (pause)
                {
                    _pausedServices = await Task.Run(QuickMaintenance.PauseBackgroundServices);
                    // Durdurulurken uygulama kapandıysa kimse geri açmaz.
                    if (_disposed) await Task.Run(ResumeServices);
                }
                else await Task.Run(ResumeServices);
            }
            finally
            {
                _servicesGate.Release();
            }
        }

        private void ResumeServices()
        {
            QuickMaintenance.ResumeBackgroundServices(_pausedServices);
            _pausedServices = new();
        }

        #endregion

        #region Copilot tuşu

        /// <summary>Atama yoksa tuş hiç dinlenmez ve Windows'a bırakılır.</summary>
        public void ApplyCopilotKey()
        {
            if (_keyLearning || Settings.CopilotKeyAction != CopilotKeyAction.WindowsDefault) _copilotKey.Start();
            else _copilotKey.Stop();
        }

        /// <summary>Ek Özellikler açıkken, tuş henüz görülmediyse tanımak için dinler.</summary>
        public void SetKeyLearning(bool on)
        {
            _keyLearning = on && !Settings.CopilotKeySeen;
            ApplyCopilotKey();
        }

        private void OnCopilotKey()
        {
            if (_disposed) return;
            if (!Settings.CopilotKeySeen)
            {
                Settings.CopilotKeySeen = true;
                _config.SaveSettings();
                Diagnostics.Record("copilot_key_seen");
                CopilotKeyDetected?.Invoke();
            }
            if (Settings.CopilotKeyAction != CopilotKeyAction.WindowsDefault)
                CopilotActionRequested?.Invoke(Settings.CopilotKeyAction);
        }

        #endregion

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _copilotKey.Dispose();
            PowerEvents.Dispose();
            ReleaseStayAwake();
            // Uygulama kapalıyken kimse izlemez; kapak ayarı kullanıcının değerine döner.
            _power.Restore(WindowsPowerSettings.LidAction);
            if (ServicesPaused) Task.Run(ResumeServices).Wait(TimeSpan.FromSeconds(8));
        }
    }
}
