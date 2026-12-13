using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace NaiwaDesktop
{
    internal sealed partial class PetWindow
    {
        private bool menuOrderQueued;

        private void QueueMenuOrderCheck()
        {
            if (menuOrderQueued) return;
            menuOrderQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                menuOrderQueued = false;
                CheckMenuOrder();
            }));
        }

        // Each popup has its own HWND. Repair the order from the root out,
        // keeping each submenu above the previous one.
        private void CheckMenuOrder()
        {
            if (!petMenu.IsOpen || disposing || source == null) return;
            IntPtr parent = KeepPopupAbove(petMenu, source.Handle);
            if (parent == IntPtr.Zero) return;
            MatchSubmenu(petMenu, delegate(FrameworkElement child)
            {
                IntPtr popup = KeepPopupAbove(child, parent);
                if (popup != IntPtr.Zero) parent = popup;
                return false;
            });
        }

        private static IntPtr KeepPopupAbove(FrameworkElement visual, IntPtr parent)
        {
            var popup = PresentationSource.FromVisual(visual) as HwndSource;
            if (popup == null || popup.IsDisposed) return IntPtr.Zero;
            IntPtr hwnd = popup.Handle;
            if (hwnd == IntPtr.Zero || hwnd == parent) return IntPtr.Zero;
            // No activation or owner reordering. Leave correct stacks alone.
            if ((ReadStyles(hwnd, -20) & 8) == 0 || WindowAbove(parent, hwnd))
                BringAbovePeers(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0213);
            return hwnd;
        }

        private static bool WindowAbove(IntPtr candidate, IntPtr window)
        {
            for (int n = 0; n < 128; n++)
            {
                window = GetWindow(window, 3); // GW_HWNDPREV
                if (window == IntPtr.Zero) return false;
                if (window == candidate) return true;
            }
            return false;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int ReadStyles(IntPtr window, int index);
    }
}
