using System;
using System.Runtime.InteropServices;

namespace EHelper.Services
{
    /// <summary>
    /// Uyku, uyanma ve kapak olayları. Windows geri çağırır; yoklama yoktur. SystemEvents.PowerModeChanged
    /// Modern Standby'da uykuyu her zaman bildirmediği için powrprof bildirimleri kullanılır.
    /// Olaylar arka plan iş parçacığında gelir.
    /// </summary>
    public sealed class PowerEventsService : IDisposable
    {
        private const uint DeviceNotifyCallback = 2;
        private const uint PbtApmSuspend = 0x4, PbtApmResumeSuspend = 0x7, PbtApmResumeAutomatic = 0x12, PbtPowerSettingChange = 0x8013;
        private static Guid _lidSwitch = new("ba3e0f4d-b817-4094-a2d1-d56379e6a0f3");
        private static Guid _activeScheme = new("31f9f286-5084-42fe-b720-2b0264993763");

        // Yerel koda verilen temsilci toplanmasın diye alanda tutulur.
        private readonly NotifyCallback _callback;
        private IntPtr _suspendHandle, _lidHandle, _schemeHandle;

        /// <summary>Uykudan hemen önce; Windows'u bekletir, kısa sürmeli.</summary>
        public event Action? Suspending;
        public event Action? Resumed;
        public event Action<bool>? LidChanged;
        /// <summary>Etkin Windows güç planı değişti (uygulama dışından olsa da).</summary>
        public event Action? PowerSchemeChanged;

        private static volatile bool _lidClosed;
        public static bool IsLidClosed => _lidClosed;

        public PowerEventsService() => _callback = OnNotify;

        public void Start()
        {
            var parameters = new SubscribeParameters { Callback = _callback, Context = IntPtr.Zero };
            uint suspend = PowerRegisterSuspendResumeNotification(DeviceNotifyCallback, ref parameters, out _suspendHandle);
            uint lid = PowerSettingRegisterNotification(ref _lidSwitch, DeviceNotifyCallback, ref parameters, out _lidHandle);
            uint scheme = PowerSettingRegisterNotification(ref _activeScheme, DeviceNotifyCallback, ref parameters, out _schemeHandle);
            Diagnostics.Mark("power_events", suspend == 0 && lid == 0 && scheme == 0, $"uyku {suspend}, kapak {lid}, plan {scheme}");
        }

        private uint OnNotify(IntPtr context, uint type, IntPtr setting)
        {
            try
            {
                switch (type)
                {
                    case PbtApmSuspend:
                        Suspending?.Invoke();
                        break;
                    case PbtApmResumeSuspend:
                    case PbtApmResumeAutomatic:
                        Resumed?.Invoke();
                        break;
                    case PbtPowerSettingChange when setting != IntPtr.Zero && Marshal.PtrToStructure<Guid>(setting) == _activeScheme:
                        PowerSchemeChanged?.Invoke();
                        break;
                    case PbtPowerSettingChange when setting != IntPtr.Zero && Marshal.PtrToStructure<Guid>(setting) == _lidSwitch:
                        // POWERBROADCAST_SETTING: Guid (16) + uzunluk (4) + veri; 0 = kapalı
                        _lidClosed = Marshal.ReadInt32(setting, 20) == 0;
                        LidChanged?.Invoke(_lidClosed);
                        break;
                }
            }
            catch (Exception ex)
            {
                // Yerel geri çağrıdan istisna sızarsa süreç kapanır.
                Diagnostics.Mark("power_events", false, ex.Message);
            }
            return 0;
        }

        /// <summary>Cihaz Modern Standby (S0) kullanıyor mu?</summary>
        public static bool IsModernStandby() => HasCapability(20); // SYSTEM_POWER_CAPABILITIES.AoAc

        /// <summary>Cihazın kapağı var mı (laptop)?</summary>
        public static bool HasLid() => HasCapability(2); // SYSTEM_POWER_CAPABILITIES.LidPresent

        private static bool HasCapability(int offset)
        {
            var capabilities = new byte[128];
            return GetPwrCapabilities(capabilities) && capabilities[offset] != 0;
        }

        public void Dispose()
        {
            if (_suspendHandle != IntPtr.Zero) PowerUnregisterSuspendResumeNotification(_suspendHandle);
            if (_lidHandle != IntPtr.Zero) PowerSettingUnregisterNotification(_lidHandle);
            if (_schemeHandle != IntPtr.Zero) PowerSettingUnregisterNotification(_schemeHandle);
            _suspendHandle = _lidHandle = _schemeHandle = IntPtr.Zero;
        }

        private delegate uint NotifyCallback(IntPtr context, uint type, IntPtr setting);

        [StructLayout(LayoutKind.Sequential)]
        private struct SubscribeParameters
        {
            public NotifyCallback Callback;
            public IntPtr Context;
        }

        [DllImport("powrprof.dll")] private static extern uint PowerRegisterSuspendResumeNotification(uint flags, ref SubscribeParameters recipient, out IntPtr handle);
        [DllImport("powrprof.dll")] private static extern uint PowerUnregisterSuspendResumeNotification(IntPtr handle);
        [DllImport("powrprof.dll")] private static extern uint PowerSettingRegisterNotification(ref Guid setting, uint flags, ref SubscribeParameters recipient, out IntPtr handle);
        [DllImport("powrprof.dll")] private static extern uint PowerSettingUnregisterNotification(IntPtr handle);
        [DllImport("powrprof.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool GetPwrCapabilities([Out] byte[] capabilities);
    }
}
