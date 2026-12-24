using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace KeyMacro
{
    public enum MacroMode { Spam, Hold, Sequence }

    public sealed class Step
    {
        public string Keys { get; set; } = "";
        public int HoldMs { get; set; } = 30;
        public int WaitMs { get; set; } = 200;
    }

    public sealed class Macro
    {
        public bool Enabled { get; set; } = true;
        public MacroMode Mode { get; set; } = MacroMode.Spam;
        /// <summary>Used by Spam and Hold. Sequence uses Steps.</summary>
        public string Keys { get; set; } = "";
        /// <summary>Spam: time between presses.</summary>
        public int EveryMs { get; set; } = 100;
        /// <summary>Hold: how often the key-down is repeated, like a real held key. 0 sends it once.</summary>
        public int HoldRepeatMs { get; set; } = 50;
        /// <summary>Spam and Sequence: how many times to run. 0 runs until stopped.</summary>
        public int Times { get; set; }
        /// <summary>Spam and Sequence: up to this much random extra wait is added.</summary>
        public int RandomMs { get; set; }
        public List<Step> Steps { get; set; } = new List<Step>();

        public override string ToString()
        {
            var keys = Mode == MacroMode.Sequence ? string.Join(", ", Steps.Select(s => s.Keys)) : Keys;
            return Mode + ": " + (keys == "" ? "(no keys yet)" : keys);
        }

        /// <summary>Returns what is wrong with this macro, or null when it can run.</summary>
        public string Problem()
        {
            if (Mode == MacroMode.Sequence)
            {
                if (Steps.Count == 0) return "The sequence has no steps.";
                var bad = Steps.FindIndex(s => !Chord.TryParse(s.Keys, out _));
                return bad < 0 ? null : $"Step {bad + 1} of the sequence has no valid key.";
            }
            return Chord.TryParse(Keys, out _) ? null : $"The {Mode} macro has no key set.";
        }

        public IEnumerable<string> AllKeys() => Mode == MacroMode.Sequence ? Steps.Select(s => s.Keys) : new[] { Keys };
    }

    public sealed class Settings
    {
        public string TargetProcess { get; set; } = "";
        public string TargetTitle { get; set; } = "";
        public bool FocusedOnly { get; set; }
        public string Hotkey { get; set; } = "F8";
        public List<Macro> Macros { get; set; } = new List<Macro>();

        public static string DefaultPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeyMacro", "settings.json");

        public static Settings Load(string path)
        {
            if (!File.Exists(path)) return new Settings();
            try
            {
                return new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(path)) ?? new Settings();
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
            {
                // Keep the unreadable file so nothing is lost when the new settings are saved.
                File.Copy(path, path + ".bad", true);
                return new Settings();
            }
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, new JavaScriptSerializer().Serialize(this));
        }
    }
}
