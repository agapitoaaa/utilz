using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace KeyMacro.Tests
{
    /// <summary>
    /// End-to-end checks against real windows, so they need Windows with a desktop. The program starts
    /// copies of itself as the "target" and "other" apps, which log every key message they receive.
    /// </summary>
    static class TestProgram
    {
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        static int failures;
        static string outDir;

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            if (args.Length == 3 && args[0] == "--window") { Application.Run(new LogWindow(args[1], args[2])); return 0; }
            outDir = Path.GetFullPath(args.Length > 0 ? args[0] : "test-output");
            Directory.CreateDirectory(outDir);

            Check("chord parsing", ChordParsing);
            Check("settings survive a save and load", SettingsRoundTrip);
            Check("background spam reaches only the target", BackgroundSpam);
            Check("background sequence keeps order and count", BackgroundSequence);
            Check("background hold repeats, then releases on stop", BackgroundHold);
            Check("background Shift and Ctrl combinations work", BackgroundModifiers);
            Check("macros run at the same time", Parallel);
            Check("closing the target stops with a message", TargetCloses);
            Check("focused mode pauses when another app is in front", FocusedMode);
            Check("main window edits, runs and saves macros", MainWindow);

            Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            return failures;
        }

        static void Check(string name, Action test)
        {
            try { test(); Console.WriteLine("PASS  " + name); }
            catch (Exception e) { failures++; Console.WriteLine("FAIL  " + name + "\n      " + e); }
        }

        static void Assert(bool ok, string message) { if (!ok) throw new Exception(message); }

        static void ChordParsing()
        {
            Assert(Chord.TryParse("a+ctrl + SHIFT", out var c) && c.ToString() == "Ctrl+Shift+A", "modifiers first");
            Assert(Chord.TryParse("W+D", out c) && c.Items.Count == 2, "two keys");
            foreach (var bad in new[] { "", "+", "A+", "Banana", null }) Assert(!Chord.TryParse(bad, out _), "rejects " + bad);
        }

        static void SettingsRoundTrip()
        {
            var path = Path.Combine(outDir, "roundtrip.json");
            new Settings { Hotkey = "F6", Macros = { new Macro { Mode = MacroMode.Sequence, Steps = { new Step { Keys = "Q", HoldMs = 5, WaitMs = 6 } } } } }.Save(path);
            var s = Settings.Load(path);
            Assert(s.Hotkey == "F6" && s.Macros.Single().Mode == MacroMode.Sequence && s.Macros[0].Steps.Single().WaitMs == 6, "values kept");
            File.WriteAllText(path, "{broken");
            Assert(Settings.Load(path).Macros.Count == 0 && File.Exists(path + ".bad"), "broken file is set aside");
        }

        static void BackgroundSpam() => WithWindows((target, other) =>
        {
            Run(new BackgroundSink(target.Window), 1000, new Macro { Keys = "A", EveryMs = 50 });
            Assert(other.Window.IsForeground, "other app stayed in front");
            Console.WriteLine($"      {target.Count("DOWN A")} presses in 1 s at 50 ms");
            Assert(target.Count("DOWN A") >= 14 && target.Count("DOWN A") <= 21, "about 20 presses, got " + target.Count("DOWN A"));
            Assert(target.Count("UP A") == target.Count("DOWN A"), "every press released");
            Assert(target.Count("CHAR a") == target.Count("DOWN A"), "text typed");
            Assert(other.Lines().Length == 0, "other app got: " + string.Join(",", other.Lines()));
        });

        static void BackgroundSequence() => WithWindows((target, other) =>
        {
            var m = new Macro { Mode = MacroMode.Sequence, Times = 2, Steps = {
                new Step { Keys = "1", HoldMs = 10, WaitMs = 10 }, new Step { Keys = "Q", HoldMs = 10, WaitMs = 10 }, new Step { Keys = "Left", HoldMs = 10, WaitMs = 10 } } };
            Run(new BackgroundSink(target.Window), 3000, m);
            var downs = target.Lines().Where(l => l.StartsWith("DOWN")).ToArray();
            Assert(downs.SequenceEqual(new[] { "DOWN D1", "DOWN Q", "DOWN Left", "DOWN D1", "DOWN Q", "DOWN Left" }), string.Join(",", downs));
            Assert(other.Lines().Length == 0, "other app untouched");
        });

        static void BackgroundHold() => WithWindows((target, other) =>
        {
            Run(new BackgroundSink(target.Window), 600, new Macro { Mode = MacroMode.Hold, Keys = "W", HoldRepeatMs = 50 });
            Assert(target.Count("DOWN W") >= 6, "repeats, got " + target.Count("DOWN W"));
            Assert(target.Count("UP W") == 1 && target.Lines().Last() == "UP W", "released once at the end");
            target.Clear();
            Run(new BackgroundSink(target.Window), 300, new Macro { Mode = MacroMode.Hold, Keys = "W", HoldRepeatMs = 0 });
            Assert(target.Count("DOWN W") == 1 && target.Count("UP W") == 1, "single press when repeat is off");
            Assert(other.Lines().Length == 0, "other app untouched");
        });

        static void BackgroundModifiers() => WithWindows((target, other) =>
        {
            Run(new BackgroundSink(target.Window), 5000, new Macro { Keys = "Shift+A", EveryMs = 100, Times = 15 });
            Assert(target.Count("CHAR A") == 15, "capital A x15, got " + string.Join(",", target.Lines()));
            target.Clear();
            Run(new BackgroundSink(target.Window), 5000, new Macro { Keys = "Ctrl+B", EveryMs = 100, Times = 15 });
            Assert(target.Count("CHAR \u0002") == 15, "Ctrl+B x15, got " + string.Join(",", target.Lines()));
            target.Clear();
            Run(new BackgroundSink(target.Window), 2000, new Macro { Keys = "C", EveryMs = 100, Times = 1 });
            Assert(target.Count("CHAR c") == 1, "modifiers do not stick");
            Assert(other.Lines().Length == 0, "other app untouched");
        });

        static void Parallel() => WithWindows((target, other) =>
        {
            Run(new BackgroundSink(target.Window), 600, new Macro { Mode = MacroMode.Hold, Keys = "W" }, new Macro { Keys = "E", EveryMs = 50 });
            Assert(target.Count("DOWN W") > 3 && target.Count("DOWN E") > 3, "both ran");
        });

        static void TargetCloses() => WithWindows((target, other) =>
        {
            string error = null;
            var done = new ManualResetEvent(false);
            var runner = new MacroRunner(new BackgroundSink(target.Window));
            runner.Finished += e => { error = e; done.Set(); };
            runner.Start(new[] { new Macro { Keys = "A", EveryMs = 50 } });
            target.Process.Kill();
            Assert(done.WaitOne(3000), "stopped by itself");
            Assert(error == "The app was closed." || error == "The app stopped accepting keys.", "message: " + error);
        });

        static void FocusedMode() => WithWindows((target, other) =>
        {
            var runner = new MacroRunner(new FocusedSink(target.Window));
            runner.Start(new[] { new Macro { Mode = MacroMode.Hold, Keys = "W" }, new Macro { Keys = "E", EveryMs = 50 } });
            Thread.Sleep(400);
            Assert(target.Lines().Length == 0 && other.Lines().Length == 0, "nothing sent while the target is behind");
            BringToFront(target);
            Thread.Sleep(600);
            Assert(target.Count("DOWN E") > 3 && target.Count("DOWN W") > 3, "sent while in front: " + string.Join(",", target.Lines()));
            BringToFront(other);
            Thread.Sleep(300);
            var before = target.Lines().Length;
            Thread.Sleep(400);
            Assert(target.Lines().Length == before, "paused again");
            // A key-up may land in the other app because that is how a held key is let go.
            Assert(other.Lines().All(l => l.StartsWith("UP")), "other app got: " + string.Join(",", other.Lines()));
            runner.StopAndWait();
        });

        static void MainWindow() => WithWindows((target, other) =>
        {
            var path = Path.Combine(outDir, "ui-settings.json");
            File.Delete(path);
            new Settings { TargetProcess = target.Window.ProcessName, TargetTitle = target.Window.Title, Hotkey = "F9", Macros = {
                new Macro { Keys = "R", EveryMs = 50 },
                new Macro { Mode = MacroMode.Hold, Keys = "W", Enabled = false },
                new Macro { Mode = MacroMode.Sequence, Steps = { new Step { Keys = "1" }, new Step { Keys = "Ctrl+Q", WaitMs = 500 }, new Step { Keys = "Space", HoldMs = 1000 } } } } }.Save(path);
            using (var form = new MainForm(path))
            {
                T Get<T>(string name) => (T)typeof(MainForm).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                form.Show();
                Pump(300);
                Assert(Get<ComboBox>("targetBox").SelectedItem is TargetWindow t && t.Handle == target.Window.Handle, "remembered app is reselected");
                var list = Get<CheckedListBox>("macroList");
                Assert(list.GetItemChecked(0) && !list.GetItemChecked(1), "ticks loaded");
                Shot(form, "ui-spam.png");

                Get<NumericUpDown>("everyBox").Value = 40;
                Get<KeyBox>("keyBox").Text = "T";
                Assert((string)list.Items[0] == "Spam: T" && list.GetItemChecked(0) && list.SelectedIndex == 0, "list follows edits: " + list.Items[0]);
                list.SelectedIndex = 1; Pump(100); Shot(form, "ui-hold.png");
                list.SelectedIndex = 2; Pump(100);

                var grid = Get<DataGridView>("stepGrid");
                Assert(grid.Rows.Count == 3, "steps listed");
                grid.CurrentCell = grid.Rows[0].Cells[2];
                grid.BeginEdit(true);
                grid.EditingControl.Text = "750";
                Assert(grid.EndEdit(), "edit accepted");
                Assert(grid.Rows.Count == 3, "steps still listed after edit");
                grid.CurrentCell = grid.Rows[0].Cells[0];
                grid.BeginEdit(true);
                grid.EditingControl.Text = "f2";
                Assert(grid.EndEdit(), "key edit accepted");

                // Capture a combination by pressing keys in the "add step" box.
                var box = Get<KeyBox>("addStepBox");
                box.Focus();
                foreach (var m in new[] { (0x100, Keys.ShiftKey), (0x100, Keys.X), (0x101, Keys.X), (0x101, Keys.ShiftKey) })
                    Native.PostMessage(box.Handle, m.Item1, (IntPtr)(int)m.Item2, IntPtr.Zero);
                Pump(200);
                Assert(grid.Rows.Count == 4 && (string)grid.Rows[3].Cells[0].Value == "Shift+X", "step captured: " + box.Text);
                Get<Button>("stepUpButton").PerformClick();
                Assert((string)grid.Rows[2].Cells[0].Value == "Shift+X", "step moved up");
                Shot(form, "ui-sequence.png");

                list.SetItemChecked(2, false);
                Get<Button>("startButton").PerformClick();
                Pump(100); BringToFront(other); Pump(800);
                Shot(form, "ui-running.png");
                Assert(target.Count("DOWN T") > 8, "runs in the target, got " + target.Count("DOWN T") + ", status: " + Get<Label>("status").Text);
                Assert(target.Count("DOWN D1") + target.Count("DOWN W") == 0, "unticked macros stay off");
                Assert(other.Lines().Length == 0, "other app untouched");
                SendHotkey(form);
                Pump(300);
                var before = target.Lines().Length;
                Pump(300);
                Assert(target.Lines().Length == before && Get<Control>("editor").Enabled, "hotkey stops it");
                form.Close();
            }
            var saved = Settings.Load(path);
            Assert(saved.Macros[0].Keys == "T" && saved.Macros[0].EveryMs == 40, "spam saved");
            Assert(string.Join(",", saved.Macros[2].Steps.Select(s => s.Keys + s.WaitMs)) == "F2750,Ctrl+Q500,Shift+X200,Space200", "steps saved: " + string.Join(",", saved.Macros[2].Steps.Select(s => s.Keys + s.WaitMs)));
        });

        // A real F9 press, with another app in front, so this covers the system-wide hotkey itself.
        static void SendHotkey(Form form)
        {
            var size = Marshal.SizeOf(typeof(Native.Input));
            var down = new Native.Input { Type = 1 }; down.U.Key.Vk = (ushort)Keys.F9;
            var up = down; up.U.Key.Flags = Native.KEYEVENTF_KEYUP;
            Assert(Native.SendInput(2, new[] { down, up }, size) == 2, "hotkey sent");
        }

        static void Shot(Form form, string name)
        {
            using (var bmp = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size)); bmp.Save(Path.Combine(outDir, name)); }
        }

        static void Pump(int ms)
        {
            var w = Stopwatch.StartNew();
            while (w.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(5); }
        }

        /// <summary>Runs until the macros end or the time is up, then lets the target drain its messages.</summary>
        static void Run(IKeySink sink, int ms, params Macro[] macros)
        {
            var done = new ManualResetEvent(false);
            string error = null;
            var runner = new MacroRunner(sink);
            runner.Finished += e => { error = e; done.Set(); };
            runner.Start(macros);
            done.WaitOne(ms);
            runner.StopAndWait();
            Assert(done.WaitOne(1000), "runner finished");
            Assert(error == null, "runner error: " + error);
            Thread.Sleep(200);
        }

        static void WithWindows(Action<App, App> test)
        {
            using (var target = new App("target"))
            using (var other = new App("other"))
            {
                BringToFront(target);
                target.Window.RememberFocus();
                BringToFront(other);
                target.Clear(); other.Clear();
                test(target, other);
            }
        }

        static void BringToFront(App app)
        {
            for (var i = 0; i < 40 && !app.Window.IsForeground; i++)
            {
                var me = Native.GetCurrentThreadId();
                var front = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _);
                var attached = front != 0 && front != me && Native.AttachThreadInput(me, front, true);
                SetForegroundWindow(app.Window.Handle);
                if (attached) Native.AttachThreadInput(me, front, false);
                Thread.Sleep(50);
            }
            Assert(app.Window.IsForeground, "could not bring the test window to the front");
            Thread.Sleep(100);
        }

        sealed class App : IDisposable
        {
            readonly string log = Path.Combine(outDir, Guid.NewGuid().ToString("N") + ".log");
            int cleared;
            public Process Process { get; }
            public TargetWindow Window { get; }

            public App(string name)
            {
                File.WriteAllText(log, "");
                var title = "KeyMacro test " + name;
                Process = Process.Start(new ProcessStartInfo(Application.ExecutablePath, $"--window \"{title}\" \"{log}\"") { UseShellExecute = false });
                for (var i = 0; i < 100 && Window == null; i++)
                {
                    Thread.Sleep(100);
                    // Found the same way the real app list finds windows.
                    Window = TargetWindow.ListOpen().FirstOrDefault(w => w.ProcessId == Process.Id && w.Title == title);
                }
                Assert(Window != null, name + " window did not open");
            }

            public string[] Lines()
            {
                using (var r = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)))
                    return r.ReadToEnd().Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).Skip(cleared).ToArray();
            }

            public int Count(string line) => Lines().Count(l => l == line);

public void Clear() => cleared += Lines().Length;

            public void Dispose()
            {
                if (!Process.HasExited) { Process.Kill(); Process.WaitForExit(); }
                File.Delete(log);
            }
        }

        sealed class LogWindow : Form
        {
            public LogWindow(string title, string log) { Text = title; Controls.Add(new LogBox(log) { Dock = DockStyle.Fill, Multiline = true }); }
        }

        sealed class LogBox : TextBox
        {
            readonly StreamWriter log;

            public LogBox(string path) =>
                log = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };

            protected override void WndProc(ref Message m)
            {
                var kind = m.Msg == 0x100 || m.Msg == 0x104 ? "DOWN " : m.Msg == 0x101 || m.Msg == 0x105 ? "UP " : m.Msg == 0x102 ? "CHAR " : null;
                if (kind != null) log.WriteLine(kind + (m.Msg == 0x102 ? ((char)(int)m.WParam).ToString() : ((Keys)(int)m.WParam).ToString()));
                base.WndProc(ref m);
            }
        }
    }
}
