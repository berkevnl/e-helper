using System;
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
        /// Şarjda ve harici monitör bağlıyken kapak kapatma işini "hiçbir şey" yapar. Koşul kapak kapalıyken biterse
        /// bilgisayarı uyutur: laptop çantada açık kalmasın.
        /// </summary>
        public async void UpdateClamshell()
        {
            int version = ++_clamshellVersion;
            bool enabled = Settings.ClamshellMode && SupportsClamshell;
            bool wanted = false;
            if (enabled)
            {
                // Monitör takıp çıkarırken ara durumlar geçsin.
                await Task.Delay(_clamshellActive ? 3000 : 500);
                bool external = await Task.Run(DisplayRefreshService.HasExternalMonitor);
                if (_disposed || version != _clamshellVersion) return;
                wanted = external && System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus
                    == System.Windows.Forms.PowerLineStatus.Online;
            }

            if (wanted)
            {
                _clamshellActive = _power.Override(WindowsPowerSettings.LidAction);
                return;
            }

            bool sleep = _clamshellActive && enabled && PowerEventsService.IsLidClosed && !_power.IsOriginallyZero(WindowsPowerSettings.LidAction);
            _clamshellActive = false;
            _power.Restore(WindowsPowerSettings.LidAction);
            if (sleep) Sleep();
        }

        private static void Sleep()
        {
            if (PowerEventsService.IsModernStandby())
                PostMessage(new IntPtr(0xFFFF), 0x0112 /* WM_SYSCOMMAND */, new IntPtr(0xF170) /* SC_MONITORPOWER */, new IntPtr(2));
            else
                System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false);
        }

        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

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
            // Uygulama kapalıyken kimse izlemez; kapak ayarı kullanıcının değerine döner.
            _power.Restore(WindowsPowerSettings.LidAction);
        }
    }
}
