using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using vatsys;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// Finds the vatSys main window and keeps a plugin window in front of the vatSys windows.
    ///
    /// vatSys keeps its main form in <c>MMI.MainForm</c>, which is internal to vatSys and therefore
    /// not reachable from a plugin. It is found here through <see cref="Application.OpenForms"/>
    /// instead, which is also how the other vatSys plugins do it: the form is named "MainForm".
    ///
    /// About the z-order, which is easy to get wrong:
    ///
    /// * An <b>owned</b> window is bound into the owner's window chain, so every time vatSys brings
    ///   its own windows forward the owned window ends up below the main window and its children.
    ///   That is why no owner is set here.
    /// * <c>SetWindowPos(HWND_TOP)</c> only raises a window inside the band it belongs to, so a
    ///   window that is bound by an owner can never be raised above that owner.
    /// * <c>TopMost</c> is not used either: it would float the window above every other application
    ///   on the desktop instead of only above vatSys.
    ///
    /// So the window stays an ordinary top level window, and whenever a window of this process
    /// (vatSys) has got in front of it, it is lifted back to the top of the ordinary band without
    /// being activated.
    /// </summary>
    internal static class MainWindow
    {
        private const uint GwlHwndPrev = 3;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpNoActivate = 0x0010;

        /// <summary>How many windows to walk up the z-order before giving up.</summary>
        private const int ZOrderGuard = 200;

        /// <summary>
        /// The vatSys main form, or null while it is not up yet. Only a form that is actually
        /// visible and top level may be used as an owner, so anything else is reported as "not
        /// ready" instead of being handed to <c>Show(owner)</c>, which would throw.
        /// </summary>
        internal static Form MainFormIfReady()
        {
            try
            {
                foreach (Form form in Application.OpenForms)
                {
                    if (form == null || !string.Equals(form.Name, "MainForm", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (form.IsDisposed || form.Disposing || !form.IsHandleCreated)
                    {
                        return null;
                    }

                    // Show(owner) requires a visible top level window. A hidden or minimised main
                    // form is therefore not usable as an owner; the window is shown unowned then.
                    if (!form.Visible || form.TopLevel == false)
                    {
                        return null;
                    }

                    return form;
                }
            }
            catch
            {
                // No main window found: the window is shown unowned.
            }

            return null;
        }

        /// <summary>
        /// Shows the window the way vatSys shows its own tool windows: <c>Show(owner)</c> plus
        /// <c>MMI.EnsureWindowVisible</c>, which takes care of activation and of keeping it in
        /// place.
        ///
        /// Showing never fails silently: if the main window cannot be used as an owner the window
        /// is shown unowned, and if even that throws the caller is told by the exception, so the
        /// window is never left created but invisible.
        /// </summary>
        internal static void ShowLikeVatSys(Form window)
        {
            if (window == null)
            {
                return;
            }

            var main = MainFormIfReady();
            var owned = false;

            if (main != null)
            {
                try
                {
                    // Show(owner) gives vatSys the window to place; it does not make it owned.
                    window.Show(main);
                    owned = true;
                }
                catch
                {
                    // The main window cannot be used as an owner; fall through to showing unowned.
                }
            }

            if (!owned && !window.Visible)
            {
                window.Show();
            }

            if (window.WindowState == FormWindowState.Minimized)
            {
                window.WindowState = FormWindowState.Normal;
            }

            try
            {
                MMI.EnsureWindowVisible(window);
            }
            catch
            {
                // Not fatal: the window still opens, it is only placed by Windows instead.
            }
        }

        /// <summary>Puts the window at the top of the ordinary z-order band, without activating it.</summary>
        internal static void Raise(Form window)
        {
            if (window == null || !window.IsHandleCreated)
            {
                return;
            }

            SetWindowPos(window.Handle, IntPtr.Zero, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
        }

        /// <summary>True when a window of this process sits above the given window in the z-order.</summary>
        internal static bool IsVatSysWindowAbove(Form window)
        {
            if (window == null || !window.IsHandleCreated)
            {
                return false;
            }

            var mine = Process.GetCurrentProcess().Id;

            try
            {
                var above = GetWindow(window.Handle, GwlHwndPrev);
                for (var guard = 0; above != IntPtr.Zero && guard < ZOrderGuard; guard++)
                {
                    uint processId;
                    GetWindowThreadProcessId(above, out processId);
                    if (processId == (uint)mine)
                    {
                        return true;
                    }

                    above = GetWindow(above, GwlHwndPrev);
                }
            }
            catch
            {
                // A z-order that cannot be read is treated as "nothing above".
            }

            return false;
        }

        // ------------------------------------------------------------ interop

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y,
            int width, int height, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr handle, uint command);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
    }
}
