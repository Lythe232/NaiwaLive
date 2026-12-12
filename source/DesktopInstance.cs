using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace NaiwaDesktop
{
    internal static class DesktopInstance
    {
        private const int ShutdownLimit = 5000;

        // Keep the pre-0.1.7 profile mutex and reveal event for old shortcuts.
        internal static bool Acquire(Mutex gate, EventWaitHandle reveal, EventWaitHandle closing)
        {
            try
            {
                if (gate.WaitOne(0)) return true;
                int previous = OlderOwner(gate);
                if (previous != 0)
                {
                    var elapsed = Stopwatch.StartNew();
                    bool sent = false;
                    do
                    {
                        // A newly launched owner may still be constructing its window.
                        if (!sent && !closing.WaitOne(0)) sent = RequestClose(gate, previous);
                        if (gate.WaitOne(100)) return true;
                        if (OlderOwner(gate) != previous) break;
                    } while (elapsed.ElapsedMilliseconds < ShutdownLimit + 2500);
                    if (gate.WaitOne(0)) return true;
                    if (OlderOwner(gate) == previous)
                        throw new InvalidOperationException("旧版奶娃仍在运行，请从托盘退出旧版后再试。");
                }

                reveal.Set();
                int result = WaitHandle.WaitAny(new WaitHandle[] { gate, closing }, 250);
                if (result == 0) return true;
                if (result == 1 && gate.WaitOne(ShutdownLimit + 2000)) return true;
                return false;
            }
            catch (AbandonedMutexException) { return true; }
        }

        // A legacy instance has no version handshake. Resolve the exact mutex
        // owner rather than guessing from process names or visible windows.
        [StructLayout(LayoutKind.Sequential)]
        private struct Owner { internal IntPtr ProcessId, ThreadId; }

        private static Owner Query(Mutex gate)
        {
            Owner owner;
            int size;
            try
            {
                if (NtQueryMutant(gate.SafeWaitHandle, 1, out owner, IntPtr.Size * 2, out size) == 0)
                    return owner;
            }
            catch (EntryPointNotFoundException) { }
            return new Owner();
        }

        private static int OlderOwner(Mutex gate)
        {
            int id = Query(gate).ProcessId.ToInt32();
            if (id == 0) return 0;
            try
            {
                using (var process = Process.GetProcessById(id))
                {
                    var info = process.MainModule.FileVersionInfo;
                    Version version;
                    if (info.ProductName == DesktopApp.ProductName &&
                        Version.TryParse(info.ProductVersion, out version) &&
                        version < new Version(DesktopApp.ProductVersion)) return id;
                }
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
            catch (System.IO.IOException) { }
            return 0; // Cannot confirm a downgrade: only send the reveal signal.
        }

        private static bool RequestClose(Mutex gate, int previous)
        {
            Owner owner = Query(gate);
            if (owner.ProcessId.ToInt32() != previous) return false;
            bool sent = false;
            EnumThreadWindows(owner.ThreadId.ToInt32(), delegate(IntPtr hwnd, IntPtr unused)
            {
                var text = new StringBuilder(256);
                int pid;
                if (GetWindowThreadProcessId(hwnd, out pid) != owner.ThreadId.ToInt32() || pid != previous ||
                    GetWindowText(hwnd, text, text.Capacity) == 0 || text.ToString() != DesktopApp.ProductName ||
                    GetClassName(hwnd, text, text.Capacity) == 0 ||
                    !text.ToString().StartsWith("HwndWrapper[", StringComparison.Ordinal)) return true;

                if (Query(gate).ProcessId == owner.ProcessId)
                    sent = PostMessage(hwnd, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE, including hidden pets
                return false;
            }, IntPtr.Zero);
            return sent;
        }

        // Called only after the last settings write. Normal WPF shutdown does
        // not wait for this background thread. Never terminate a different PID.
        internal static void GuardShutdown()
        {
            var guard = new Thread(() =>
            {
                Thread.Sleep(ShutdownLimit);
                using (var self = Process.GetCurrentProcess()) self.Kill();
            }) { IsBackground = true, Name = "Naiwa shutdown timeout" };
            guard.Start();
        }

        private delegate bool WindowVisitor(IntPtr hwnd, IntPtr state);
        [DllImport("ntdll.dll")]
        private static extern int NtQueryMutant(SafeWaitHandle handle, int kind, out Owner owner, int bytes, out int size);
        [DllImport("user32.dll")]
        private static extern bool EnumThreadWindows(int thread, WindowVisitor visitor, IntPtr state);
        [DllImport("user32.dll")]
        private static extern int GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int capacity);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int capacity);
        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    }
}
