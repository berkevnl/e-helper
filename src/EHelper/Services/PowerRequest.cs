using System;
using System.Runtime.InteropServices;

namespace EHelper.Services
{
    /// <summary>
    /// Windows'tan bilgisayarı ya da uygulamayı uyanık tutmasını ister; Dispose edilince istek kalkar.
    /// Etkin istekler <c>powercfg /requests</c> ile görülebilir.
    /// </summary>
    public sealed class PowerRequest : IDisposable
    {
        public enum Kind
        {
            /// <summary>Boşta kalma süresi dolunca bilgisayar uyumaz.</summary>
            System = 1,
            /// <summary>Modern Standby'da uygulama kısa süre çalışmayı sürdürür.</summary>
            Execution = 3
        }

        private static readonly IntPtr InvalidHandle = new(-1);
        private readonly Kind _kind;
        private IntPtr _handle;

        private PowerRequest(IntPtr handle, Kind kind) => (_handle, _kind) = (handle, kind);

        /// <summary>İstek kurulamazsa null.</summary>
        public static PowerRequest? Create(Kind kind, string reason)
        {
            IntPtr text = Marshal.StringToHGlobalUni(reason);
            try
            {
                var context = new ReasonContext { Version = 0, Flags = 1 /* düz metin */, Text = text };
                IntPtr handle = PowerCreateRequest(ref context);
                if (handle == InvalidHandle || handle == IntPtr.Zero) return null;
                if (PowerSetRequest(handle, (int)kind)) return new PowerRequest(handle, kind);
                CloseHandle(handle);
                return null;
            }
            finally
            {
                Marshal.FreeHGlobal(text);
            }
        }

        public void Dispose()
        {
            if (_handle == IntPtr.Zero) return;
            PowerClearRequest(_handle, (int)_kind);
            CloseHandle(_handle);
            _handle = IntPtr.Zero;
        }

        // REASON_CONTEXT; birleşimin büyük üyesi kadar yer ayrılır.
        [StructLayout(LayoutKind.Sequential)]
        private struct ReasonContext
        {
            public uint Version, Flags;
            public IntPtr Text, Reserved1, Reserved2;
        }

        [DllImport("kernel32.dll")] private static extern IntPtr PowerCreateRequest(ref ReasonContext context);
        [DllImport("kernel32.dll")] private static extern bool PowerSetRequest(IntPtr handle, int type);
        [DllImport("kernel32.dll")] private static extern bool PowerClearRequest(IntPtr handle, int type);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    }
}
