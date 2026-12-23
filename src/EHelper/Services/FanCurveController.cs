using System;
using EHelper.Core;

namespace EHelper.Services
{
    /// <summary>
    /// Aktif güç moduna ait fan eğrisini telemetri her güncellendiğinde uygular.
    /// Fanlar manuel moda alınır; <see cref="Stop"/> çağrıldığında otomatik moda dönülür.
    /// </summary>
    public sealed class FanCurveController
    {
        // Sıcaklık düşerken fan daha yavaş iner: gürültüyü ve titreşimi azaltır.
        private const int RampUpPerTick = 10;
        private const int RampDownPerTick = 3;

        // Bu farkın altındaki değişiklikler donanıma yazılmaz.
        private const int MinChangeToWrite = 2;

        // Sensör okunamadığında (0 °C) güvenli tarafta kalmak için kullanılan değer.
        private const int UnknownTempFallback = 100;

        // Sıcaklık bu kadar tur üst üste okunamazsa fanlar EC'nin otomatiğine bırakılır (varsayılan 3 sn ile ~9 sn).
        private const int UnavailableTicksToRelease = 3;

        private readonly IHardwareProvider _hardware;
        private readonly object _lock = new();

        private bool _enabled;
        private int _unavailableTicks;
        private bool _manualFailLogged;
        private FanCurve _curve;
        private bool _manualEnabled;
        private bool _paused;
        private int _lastCpu = -1;
        private int _lastGpu = -1;
        private int _writtenCpu = -1;
        private int _writtenGpu = -1;
        private HardwareTelemetry? _lastTelemetry;

        /// <param name="enabled">
        /// false ise denetleyici hiçbir şey yapmaz: fanlar EC'nin kendi kontrolünde kalır.
        /// </param>
        public FanCurveController(IHardwareProvider hardware, PowerMode initialMode, bool enabled)
        {
            _hardware = hardware ?? throw new ArgumentNullException(nameof(hardware));
            _curve = FanCurve.ForMode(initialMode);
            _enabled = enabled;
        }

        /// <summary>Güç modu değiştiğinde (veya yeniden uygulanırken) çağrılır.</summary>
        public void SetMode(PowerMode mode)
        {
            if (!_enabled) return;

            lock (_lock)
            {
                _curve = FanCurve.ForMode(mode);
                FanLog.Write($"SetMode {mode}");
                ResetAndApplyNow();
            }
        }

        /// <summary>Kullanılacak eğriyi doğrudan değiştirir (profil seçimi, özel eğri).</summary>
        public void SetCurve(FanCurve curve)
        {
            if (!_enabled || curve is null) return;

            lock (_lock)
            {
                _curve = curve;
                FanLog.Write("SetCurve");
                ResetAndApplyNow();
            }
        }

        /// <summary>
        /// Eğri değişince rampa sıfırlanır ve son telemetriyle hemen yazılır; bir sonraki telemetri turunu
        /// (varsayılan 3 sn) beklemez. Telemetri henüz yoksa ilk turda uygulanır.
        /// </summary>
        private void ResetAndApplyNow()
        {
            // Sıcaklık okunamıyorken mod değişirse fanlar EC'de kalır.
            if (_unavailableTicks < UnavailableTicksToRelease) EnsureManualMode();
            _lastCpu = -1;
            _lastGpu = -1;
            if (_manualEnabled && _lastTelemetry is { IsAvailable: true } t)
            {
                ApplyLocked(t);
            }
        }

        /// <summary>Fan eğrisi denetimini açar veya kapatır. Kapatılınca fanlar otomatiğe döner.</summary>
        public void SetEnabled(bool enabled)
        {
            if (_enabled == enabled) return;
            if (!enabled) Stop();
            _enabled = enabled;
            FanLog.Write($"Fan curve control {(enabled ? "enabled" : "disabled")}");
        }

        /// <summary>Her telemetri güncellemesinde eğriyi uygular.</summary>
        public void OnTelemetry(HardwareTelemetry telemetry)
        {
            if (!_enabled) return;

            if (!telemetry.IsAvailable)
            {
                lock (_lock)
                {
                    // Sıcaklık bilinmeden fan son hızında bırakılmaz; ölçüm dönünce eğri yeniden devralır.
                    if (++_unavailableTicks == 1) FanLog.Write("Telemetry unavailable, fan curve skipped");
                    if (_unavailableTicks == UnavailableTicksToRelease) Stop("telemetry lost");
                    _lastTelemetry = null;
                }
                return;
            }

            lock (_lock)
            {
                _unavailableTicks = 0;
                EnsureManualMode();
                if (!_manualEnabled) return;
                _lastTelemetry = telemetry;
                ApplyLocked(telemetry);
            }
        }

        /// <summary>Eğriyi telemetriye göre hesaplar, rampalar ve gerekirse donanıma yazar. Kilit altında çağrılmalı.</summary>
        private void ApplyLocked(HardwareTelemetry telemetry)
        {
            int cpuTemp = telemetry.CpuTemperature;
            int gpuTemp = telemetry.GpuTemperature;

            int cpuTarget;
            int gpuTarget;
            if (_curve.SharedTemp)
            {
                // Ortak mod: iki fan da en sıcak bileşenin eğrisini izler. GPU uyuyorsa 0 okunur ve sayılmaz; CPU okunamazsa tam hız.
                int hottest = Math.Max(cpuTemp, gpuTemp);
                int shared = cpuTemp == 0
                    ? UnknownTempFallback
                    : FanCurve.Evaluate(_curve.Cpu, hottest);
                cpuTarget = shared;
                gpuTarget = shared;
            }
            else
            {
                // Özel eğri: her fan kendi sensörüne göre. CPU sensörü okunamazsa tam hız; GPU sensörü yoksa CPU'ya göre.
                cpuTarget = cpuTemp == 0
                    ? UnknownTempFallback
                    : FanCurve.Evaluate(_curve.Cpu, cpuTemp);

                gpuTarget = gpuTemp == 0
                    ? cpuTarget
                    : FanCurve.Evaluate(_curve.Gpu, gpuTemp);
            }

            _lastCpu = Ramp(_lastCpu, cpuTarget);
            _lastGpu = Ramp(_lastGpu, gpuTarget);

            if (Math.Abs(_lastCpu - _writtenCpu) < MinChangeToWrite &&
                Math.Abs(_lastGpu - _writtenGpu) < MinChangeToWrite &&
                _writtenCpu >= 0)
            {
                return;
            }

            bool ok = _hardware.SetFanSpeed((byte)_lastCpu, (byte)_lastGpu);
            Diagnostics.Mark("fan_write", ok, ok ? null : "SetFanSpeed başarısız");
            FanLog.Write($"SetFanSpeed cpu={_lastCpu}% gpu={_lastGpu}% (temps cpu={cpuTemp}C gpu={gpuTemp}C, rpm cpu={telemetry.CpuFanRpm} gpu={telemetry.GpuFanRpm}) ->{(ok ? "ok" : "FAILED")}");
            if (ok)
            {
                _writtenCpu = _lastCpu;
                _writtenGpu = _lastGpu;
            }
        }

        /// <summary>
        /// Uykuya girerken fanları EC'nin otomatiğine bırakır: uygulama uyurken sıcaklığı izleyemez, fan son sabit
        /// değerde kalmamalı. <see cref="Resume"/> çağrılana kadar donanıma yazılmaz.
        /// </summary>
        public void Pause()
        {
            lock (_lock)
            {
                _paused = true;
                Stop("sleep");
            }
        }

        /// <summary>
        /// Uyanınca denetimi geri alır. EC hedefleri sıfırlamış olabilir; ilk telemetri turunda eğri yeniden yazılır.
        /// </summary>
        public void Resume()
        {
            lock (_lock)
            {
                _paused = false;
                _lastTelemetry = null; // uyku öncesinin sıcaklığı geçersiz
            }
        }

        /// <summary>Fanları otomatik moda döndürür. Uygulama kapanırken çağrılmalı.</summary>
        public void Stop() => Stop("app exit");

        private void Stop(string reason)
        {
            lock (_lock)
            {
                if (_manualEnabled)
                {
                    _hardware.ResetFansToAuto();
                    FanLog.Write($"ResetFansToAuto ({reason})");
                }
                _manualEnabled = false;
                _writtenCpu = -1;
                _writtenGpu = -1;
                _lastCpu = -1;
                _lastGpu = -1;
            }
        }

        private void EnsureManualMode()
        {
            if (_manualEnabled || _paused) return;
            bool ok = _hardware.SetManualFanControl(true);
            // Başarısızlık her telemetri turunda tekrarlanır; günlüğe yalnızca ilk denemede yaz.
            if (ok || !_manualFailLogged)
            {
                FanLog.Write($"SetManualFanControl(true) -> {(ok ? "ok" : "FAILED")}");
                _manualFailLogged = !ok;
            }
            _manualEnabled = ok;
        }

        private static int Ramp(int current, int target)
        {
            if (current < 0) return target;
            if (target > current) return Math.Min(target, current + RampUpPerTick);
            return Math.Max(target, current - RampDownPerTick);
        }
    }
}
