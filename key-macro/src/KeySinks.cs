using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace KeyMacro
{
    /// <summary>Raised when keys can no longer reach the chosen app. The message is shown to the user.</summary>
    public sealed class TargetException : Exception { public TargetException(string message) : base(message) { } }

    public interface IKeySink
    {
        /// <summary>False while keys must not be sent, so macros wait.</summary>
        bool Ready { get; }
        void Down(Chord chord, bool repeat);
        void Up(Chord chord);
    }

    /// <summary>Posts key messages straight to the app's window. No other app can see them.</summary>
    public sealed class BackgroundSink : IKeySink
    {
        readonly TargetWindow target;
        readonly object gate = new object();

        public BackgroundSink(TargetWindow target) { this.target = target; }

        public bool Ready => true;

        public void Down(Chord chord, bool repeat)
        {
            lock (gate)
            {
                var hwnd = Receiver();
                if (chord.HasModifier) WithModifiers(hwnd, chord, () => Post(hwnd, chord, false, repeat));
                else Post(hwnd, chord, false, repeat);
            }
        }

        public void Up(Chord chord) { lock (gate) Post(Receiver(), chord, true, false); }

        IntPtr Receiver()
        {
            if (!target.IsAlive) throw new TargetException("The app was closed.");
            return target.KeyReceiver();
        }

        static void Post(IntPtr hwnd, Chord chord, bool up, bool repeat)
        {
            var alt = chord.Items.Contains(Keys.Menu) && !chord.Items.Contains(Keys.ControlKey);
            foreach (var key in up ? chord.Items.Reverse() : chord.Items)
            {
                var sys = alt || key == Keys.F10;
                var msg = up ? (sys ? Native.WM_SYSKEYUP : Native.WM_KEYUP) : (sys ? Native.WM_SYSKEYDOWN : Native.WM_KEYDOWN);
                long l = 1 | (long)Scan(key) << 16;
                if (IsExtended(key)) l |= 1L << 24;
                if (alt && !(up && key == Keys.Menu)) l |= 1L << 29;
                if (up || repeat) l |= 1L << 30;
                if (up) l |= 1L << 31;
                if (Native.PostMessage(hwnd, msg, (IntPtr)(int)key, (IntPtr)unchecked((int)l))) continue;
                throw new TargetException(Marshal.GetLastWin32Error() == Native.ERROR_ACCESS_DENIED
                    ? "Windows blocked the keys because that app runs as administrator. Close Key Macro, then right-click it and choose Run as administrator."
                    : "The app stopped accepting keys.");
            }
        }

        // Apps ask Windows whether Ctrl/Shift is down instead of reading our messages, so mark
        // them as down in the app's own keyboard state for the moment it handles the key.
        static void WithModifiers(IntPtr hwnd, Chord chord, Action post)
        {
            var self = Native.GetCurrentThreadId();
            var other = Native.GetWindowThreadProcessId(hwnd, out _);
            if (!Native.AttachThreadInput(self, other, true)) { post(); return; }
            try
            {
                var state = new byte[256];
                Native.GetKeyboardState(state);
                var changed = chord.Items.Where(Chord.IsModifier).Where(k => (state[(int)k] & 0x80) == 0).ToList();
                foreach (var k in changed) state[(int)k] |= 0x80;
                Native.SetKeyboardState(state);
                try { post(); WaitUntilHandled(hwnd, chord.Items.Count); }
                finally
                {
                    Native.GetKeyboardState(state);
                    foreach (var k in changed) state[(int)k] &= 0x7F;
                    Native.SetKeyboardState(state);
                }
            }
            finally { Native.AttachThreadInput(self, other, false); }
        }

        // A busy app may take a while to reach our messages. Each reply proves it went round its message
        // loop once more, so one reply per key, plus one, means it has seen them all.
        static void WaitUntilHandled(IntPtr hwnd, int messages)
        {
            for (var i = 0; i <= messages; i++)
            {
                Native.SendMessageTimeout(hwnd, 0, IntPtr.Zero, IntPtr.Zero, Native.SMTO_ABORTIFHUNG, 200, out _);
                Thread.Sleep(5);
            }
        }

        internal static ushort Scan(Keys key) => (ushort)Native.MapVirtualKey((uint)key, 0);

        internal static bool IsExtended(Keys k) =>
            k == Keys.Up || k == Keys.Down || k == Keys.Left || k == Keys.Right || k == Keys.Home || k == Keys.End ||
            k == Keys.PageUp || k == Keys.PageDown || k == Keys.Insert || k == Keys.Delete || k == Keys.Divide || k == Keys.NumLock;
    }

    /// <summary>
    /// Presses real keys, for apps that ignore posted messages. Real keys always go to the app in
    /// front, so this only sends while the target is in front and waits the rest of the time.
    /// </summary>
    public sealed class FocusedSink : IKeySink
    {
        readonly TargetWindow target;
        readonly HashSet<Keys> down = new HashSet<Keys>();

        public FocusedSink(TargetWindow target) { this.target = target; }

        public bool Ready => target.IsAlive ? target.IsForeground : throw new TargetException("The app was closed.");

        public void Down(Chord chord, bool repeat)
        {
            lock (down)
            {
                foreach (var key in chord.Items)
                {
                    if (!Ready) return;
                    Send(key, false);
                    down.Add(key);
                }
            }
        }

        // Always releases what was pressed, whichever app is in front, so no key gets stuck.
        public void Up(Chord chord)
        {
            lock (down)
                foreach (var key in chord.Items.Reverse())
                    if (down.Remove(key)) Send(key, true);
        }

        static void Send(Keys key, bool up)
        {
            var input = new Native.Input { Type = 1 };
            input.U.Key.Vk = (ushort)key;
            input.U.Key.Scan = BackgroundSink.Scan(key);
            input.U.Key.Flags = (BackgroundSink.IsExtended(key) ? Native.KEYEVENTF_EXTENDEDKEY : 0) | (up ? Native.KEYEVENTF_KEYUP : 0);
            Native.SendInput(1, new[] { input }, Marshal.SizeOf(typeof(Native.Input)));
        }
    }
}
