using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;

namespace KeyMacro
{
    /// <summary>The app window the macros are locked to.</summary>
    public sealed class TargetWindow
    {
        public IntPtr Handle { get; }
        public uint ProcessId { get; }
        public string ProcessName { get; }
        public string Title { get; }

        IntPtr focusedChild;

        public TargetWindow(IntPtr handle)
        {
            Handle = handle;
            Native.GetWindowThreadProcessId(handle, out var pid);
            ProcessId = pid;
            Title = Native.Text(handle);
            try { using (var p = Process.GetProcessById((int)pid)) ProcessName = p.ProcessName; }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is Win32Exception) { ProcessName = "?"; }
        }

        public override string ToString() => $"{ProcessName}  -  {Title}";

        /// <summary>False once the window closes, even if Windows reuses its handle for another app.</summary>
        public bool IsAlive
        {
            get
            {
                if (!Native.IsWindow(Handle)) return false;
                Native.GetWindowThreadProcessId(Handle, out var pid);
                return pid == ProcessId;
            }
        }

        public bool IsForeground => Native.GetForegroundWindow() == Handle;

        /// <summary>
        /// Remembers which control inside the app has the keyboard focus. Windows forgets this for
        /// other processes once the app is in the background, so call it while the app is in front.
        /// </summary>
        public void RememberFocus()
        {
            if (!IsForeground) return;
            var info = new Native.GuiThreadInfo();
            info.Size = System.Runtime.InteropServices.Marshal.SizeOf(info);
            if (Native.GetGUIThreadInfo(Native.GetWindowThreadProcessId(Handle, out _), ref info) && info.Focus != IntPtr.Zero
                && (info.Focus == Handle || Native.IsChild(Handle, info.Focus)))
                focusedChild = info.Focus;
        }

        /// <summary>The control that key messages should be posted to.</summary>
        public IntPtr KeyReceiver()
        {
            if (focusedChild == Handle || (focusedChild != IntPtr.Zero && Native.IsChild(Handle, focusedChild))) return focusedChild;
            focusedChild = GuessReceiver();
            return focusedChild;
        }

        // Never seen in front: pick the text area or browser surface if there is one, else the window itself.
        IntPtr GuessReceiver()
        {
            var found = IntPtr.Zero;
            Native.EnumChildWindows(Handle, (h, _) =>
            {
                var c = Native.Class(h);
                // "edit" covers Edit, RichEdit and framework variants such as WindowsForms10.EDIT.
                var takesKeys = c.IndexOf("edit", StringComparison.OrdinalIgnoreCase) >= 0 || c == "Scintilla"
                    || c == "Chrome_RenderWidgetHostHWND" || c == "Windows.UI.Core.CoreWindow";
                if (!takesKeys || !Native.IsWindowVisible(h)) return true;
                found = h;
                return false;
            }, IntPtr.Zero);
            return found == IntPtr.Zero ? Handle : found;
        }

        public static List<TargetWindow> ListOpen()
        {
            const uint GW_OWNER = 4;
            const int DWMWA_CLOAKED = 14;
            var self = Process.GetCurrentProcess().Id;
            var list = new List<TargetWindow>();
            Native.EnumWindows((h, _) =>
            {
                if (!Native.IsWindowVisible(h) || Native.GetWindow(h, GW_OWNER) != IntPtr.Zero || Native.Text(h) == "") return true;
                if (Native.DwmGetWindowAttribute(h, DWMWA_CLOAKED, out var cloaked, 4) == 0 && cloaked != 0) return true;
                var w = new TargetWindow(h);
                if (w.ProcessId != self && Native.Class(h) != "Progman") list.Add(w);
                return true;
            }, IntPtr.Zero);
            return list.OrderBy(w => w.ToString(), StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }
}
