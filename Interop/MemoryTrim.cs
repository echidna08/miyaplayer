using System;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace MiyaPlayer.Interop
{
    /// <summary>
    /// Gives back memory the UI no longer needs: startup work (XAML parsing, theme loading, JIT) leaves garbage and
    /// touched pages that are never used again. A compacting GC plus an empty working set returns them to Windows;
    /// pages still in use come back on demand. Only run at quiet moments (after startup, after a file opens, on minimize).
    /// </summary>
    internal static class MemoryTrim
    {
        [DllImport("psapi.dll")] private static extern bool EmptyWorkingSet(IntPtr process);
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();

        private static DispatcherTimer _timer;

        /// <summary>Trim once after <paramref name="delayMs"/> of quiet; a new request restarts the wait.</summary>
        public static void Schedule(int delayMs = 3000)
        {
            _timer ??= new DispatcherTimer(DispatcherPriority.ApplicationIdle);
            _timer.Stop();
            _timer.Interval = TimeSpan.FromMilliseconds(delayMs);
            _timer.Tick -= OnTick;
            _timer.Tick += OnTick;
            _timer.Start();
        }

        private static void OnTick(object sender, EventArgs e)
        {
            _timer.Stop();
            Now();
        }

        public static void Now()
        {
            try
            {
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                EmptyWorkingSet(GetCurrentProcess());
            }
            catch { }
        }
    }
}
