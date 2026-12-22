using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace EHelper.Services
{
    /// <summary>
    /// Copilot tuşunu dinler. Tuş, Windows'a Win+Shift+F23 olarak gelir. Önce kısayol kaydı denenir (boşta hiç CPU
    /// harcamaz); Windows kısayolu vermezse yalnız F23'e bakan bir klavye kancası kullanılır. Kanca kendi iş
    /// parçacığında çalışır, arayüz meşgulken yazmayı geciktirmez. Diğer tuşlar okunup saklanmaz.
    /// </summary>
    public sealed class CopilotKeyService : IDisposable
    {
        private const uint VkF23 = 0x86;
        private const uint ModShift = 0x4, ModWin = 0x8, ModNoRepeat = 0x4000;
        private const uint WmQuit = 0x12, WmHotKey = 0x312;
        private const int WhKeyboardLl = 13, WmKeyDown = 0x100, WmSysKeyDown = 0x104;
        private const int VkShift = 0x10, VkLWin = 0x5B, VkRWin = 0x5C;
        private const byte VkUnassigned = 0xE8;
        private const uint KeyUp = 0x2;

        private Thread? _thread;
        private uint _threadId;
        private HookProc? _hookProc;
        private bool _keyDown;

        /// <summary>Tuşa basıldı. Arka plan iş parçacığında gelir.</summary>
        public event Action? Pressed;

        public bool IsRunning => _thread is not null;

        public void Start()
        {
            if (_thread is not null) return;
            using var ready = new ManualResetEventSlim();
            _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "CopilotKey" };
            _thread.Start();
            ready.Wait(2000);
        }

        public void Stop()
        {
            var thread = _thread;
            if (thread is null) return;
            _thread = null;
            PostThreadMessage(_threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
            thread.Join(1000);
        }

        private void Run(ManualResetEventSlim ready)
        {
            _threadId = GetCurrentThreadId();
            // İleti kuyruğu oluşsun; Stop() hemen gelirse WM_QUIT kaybolmasın.
            PeekMessage(out _, IntPtr.Zero, 0, 0, 0);

            bool hotKey = RegisterHotKey(IntPtr.Zero, 1, ModWin | ModShift | ModNoRepeat, VkF23);
            IntPtr hook = IntPtr.Zero;
            if (!hotKey)
            {
                _hookProc = OnKeyboard;
                hook = SetWindowsHookEx(WhKeyboardLl, _hookProc, GetModuleHandle(null), 0);
            }
            Diagnostics.Mark("copilot_key_listen", hotKey || hook != IntPtr.Zero, "kısayol ve kanca kurulamadı");
            ready.Set();

            while (GetMessage(out Msg msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.message == WmHotKey) Raise();
            }

            if (hotKey) UnregisterHotKey(IntPtr.Zero, 1);
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
        }

        private IntPtr OnKeyboard(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0 && Marshal.ReadInt32(lParam) == VkF23)
            {
                bool down = (int)wParam is WmKeyDown or WmSysKeyDown;
                if (down && !_keyDown && IsDown(VkShift) && (IsDown(VkLWin) || IsDown(VkRWin)))
                {
                    _keyDown = true;
                    // Win tek başına bırakılmış gibi görünüp Başlat menüsünü açmasın.
                    keybd_event(VkUnassigned, 0, 0, UIntPtr.Zero);
                    keybd_event(VkUnassigned, 0, KeyUp, UIntPtr.Zero);
                    Raise();
                    return 1;
                }
                if (_keyDown)
                {
                    if (!down) _keyDown = false;
                    return 1;
                }
            }
            return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        }

        private void Raise() => ThreadPool.QueueUserWorkItem(_ => Pressed?.Invoke());

        private static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

        /// <summary>Tek bir tuşa basıp bırakır (ses, medya).</summary>
        public static void SendKey(byte key)
        {
            keybd_event(key, 0, 0, UIntPtr.Zero);
            keybd_event(key, 0, KeyUp, UIntPtr.Zero);
        }

        public void Dispose() => Stop();

        private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct Msg
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam, lParam;
            public uint time;
            public int x, y;
        }

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] private static extern int GetMessage(out Msg msg, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll")] private static extern bool PeekMessage(out Msg msg, IntPtr hwnd, uint min, uint max, uint remove);
        [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int hook, HookProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    }
}
