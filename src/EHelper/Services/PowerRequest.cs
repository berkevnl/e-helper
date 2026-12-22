using System;
using System.Runtime.InteropServices;

namespace EHelper.Services
{
    /// <summary>
    /// Windows'tan boşta kalma süresi dolunca bilgisayarı uyutmamasını ister; Dispose edilince istek kalkar.
    /// Etkin istekler <c>powercfg /requests</c> ile görülebilir.
    /// </summary>
    public sealed class PowerRequest : IDisposable
    {
        private const int SystemRequired = 1;
        private static readonly IntPtr InvalidHandle = new(-1);
        private IntPtr _handle;

        private PowerRequest(IntPtr handle) => _handle = handle;

        /// <summary>İstek kurulamazsa null.</summary>
        public static PowerRequest? Create(string reason)
        {
            IntPtr text = Marshal.StringToHGlobalUni(reason);
            try
            {
                var context = new ReasonContext { Version = 0, Flags = 1 /* düz metin */, Text = text };
                IntPtr handle = PowerCreateRequest(ref context);
                if (handle == InvalidHandle || handle == IntPtr.Zero) return null;
                if (PowerSetRequest(handle, SystemRequired)) return new PowerRequest(handle);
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
            PowerClearRequest(_handle, SystemRequired);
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
