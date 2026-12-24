using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace KeyMacro
{
    /// <summary>One or more keys pressed together, written like "Ctrl+Shift+A" or "W+D".</summary>
    public sealed class Chord
    {
        static readonly Dictionary<string, Keys> ByName = new Dictionary<string, Keys>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<Keys, string> ByKey = new Dictionary<Keys, string>();

        static Chord()
        {
            for (var k = Keys.A; k <= Keys.Z; k++) Add(k.ToString(), k);
            for (var i = 0; i <= 9; i++) Add(i.ToString(), Keys.D0 + i);
            for (var i = 0; i <= 9; i++) Add("Num" + i, Keys.NumPad0 + i);
            for (var i = 1; i <= 24; i++) Add("F" + i, Keys.F1 + (i - 1));
            Add("Ctrl", Keys.ControlKey); Add("Shift", Keys.ShiftKey); Add("Alt", Keys.Menu);
            Add("Space", Keys.Space); Add("Enter", Keys.Enter); Add("Tab", Keys.Tab); Add("Esc", Keys.Escape);
            Add("Backspace", Keys.Back); Add("Delete", Keys.Delete); Add("Insert", Keys.Insert);
            Add("Home", Keys.Home); Add("End", Keys.End); Add("PageUp", Keys.PageUp); Add("PageDown", Keys.PageDown);
            Add("Up", Keys.Up); Add("Down", Keys.Down); Add("Left", Keys.Left); Add("Right", Keys.Right);
            Add("CapsLock", Keys.CapsLock); Add("NumLock", Keys.NumLock); Add("ScrollLock", Keys.Scroll); Add("Pause", Keys.Pause);
            Add("NumPlus", Keys.Add); Add("NumMinus", Keys.Subtract); Add("NumMultiply", Keys.Multiply);
            Add("NumDivide", Keys.Divide); Add("NumDot", Keys.Decimal);
            Add("-", Keys.OemMinus); Add("=", Keys.Oemplus); Add(",", Keys.Oemcomma); Add(".", Keys.OemPeriod);
            Add(";", Keys.OemSemicolon); Add("/", Keys.OemQuestion); Add("`", Keys.Oemtilde); Add("'", Keys.OemQuotes);
            Add("[", Keys.OemOpenBrackets); Add("]", Keys.OemCloseBrackets); Add("\\", Keys.OemPipe);
        }

        static void Add(string name, Keys key) { ByName[name] = key; ByKey[key] = name; }

        public IReadOnlyList<Keys> Items { get; }

        /// <summary>Modifiers first, so they are already down when the main key arrives.</summary>
        public Chord(IEnumerable<Keys> keys) =>
            Items = keys.Distinct().OrderBy(k => IsModifier(k) ? 0 : 1).ToList();

        public static bool IsSupported(Keys key) => ByKey.ContainsKey(key);

        public static bool IsModifier(Keys k) => k == Keys.ControlKey || k == Keys.ShiftKey || k == Keys.Menu;

        public bool HasModifier => Items.Any(IsModifier);

        public override string ToString() => string.Join("+", Items.Select(k => ByKey[k]));

        public static bool TryParse(string text, out Chord chord)
        {
            chord = null;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var keys = new List<Keys>();
            foreach (var part in text.Split('+'))
            {
                if (!ByName.TryGetValue(part.Trim(), out var key)) return false;
                keys.Add(key);
            }
            chord = new Chord(keys);
            return true;
        }
    }
}
