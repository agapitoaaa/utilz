using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace KeyMacro
{
    /// <summary>A box you click and press keys in. Keys held together are captured as one combination.</summary>
    public sealed class KeyBox : TextBox
    {
        readonly HashSet<Keys> held = new HashSet<Keys>();
        readonly List<Keys> captured = new List<Keys>();
        /// <summary>Raised once all the captured keys have been let go.</summary>
        public event Action<string> Completed;

        public KeyBox()
        {
            ReadOnly = true;
            BackColor = SystemColors.Window;
            ShortcutsEnabled = false;
        }

        // Take Tab, Enter, Esc and Alt combinations before the form can use them.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Press(keyData & Keys.KeyCode);
            return true;
        }

        void Press(Keys key)
        {
            if (!Chord.IsSupported(key) || !held.Add(key)) return;
            if (held.Count == 1) captured.Clear();
            captured.Add(key);
            Text = new Chord(captured).ToString();
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (held.Remove(e.KeyCode) && held.Count == 0) Completed?.Invoke(Text);
            e.Handled = true;
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); held.Clear(); BackColor = Color.LightYellow; }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); held.Clear(); BackColor = SystemColors.Window; }
    }
}
