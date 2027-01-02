using System;
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

namespace EHelper.Services
{
    public static class MemoryOptimizer
    {
        [DllImport("kernel32.dll", EntryPoint = "SetProcessWorkingSetSize")]
        private static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

        [DllImport("psapi.dll")]
        private static extern int EmptyWorkingSet(IntPtr hwProc);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        private static long _lastTrimTicks;
        private const long MinAutoTrimIntervalMs = 30_000;

        public static void TrimMemory(bool force = false)
        {
            try
            {
                long now = Environment.TickCount64;
                if (!force && _lastTrimTicks > 0 && (now - _lastTrimTicks) < MinAutoTrimIntervalMs)
                    return;

                _lastTrimTicks = now;

                if (force)
                {
                    // Full compaction only on explicit hide/idle transitions (never every few seconds).
                    GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                    GC.WaitForPendingFinalizers();
                }
                else
                {
                    // Lightweight background collect without stalling the runtime or thrashing the working set.
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false, compacting: false);
                }

                // Release physical pages back to Windows memory manager using the kernel pseudo-handle
                IntPtr handle = GetCurrentProcess();
                EmptyWorkingSet(handle);
                SetProcessWorkingSetSize(handle, new IntPtr(-1), new IntPtr(-1));
            }
            catch
            {
                // Silently ignore memory trim exceptions
            }
        }
    }
}
