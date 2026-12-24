using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace KeyMacro
{
    public sealed class MainForm : Form
    {
        const int HotkeyId = 1;

        readonly string settingsPath;
        readonly Settings settings;
        readonly Timer focusTimer = new Timer { Interval = 200 };

        readonly ComboBox targetBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        readonly Button refreshButton = new Button { Text = "Refresh", AutoSize = true };
        readonly RadioButton backgroundRadio = new RadioButton { Text = "Background: keep sending while I use other apps", AutoSize = true };
        readonly RadioButton focusedRadio = new RadioButton { Text = "Focused only: real key presses, pauses when I switch away (for games that ignore Background)", AutoSize = true };

        readonly CheckedListBox macroList = new CheckedListBox { Dock = DockStyle.Fill, IntegralHeight = false };
        readonly Button addButton = new Button { Text = "Add", AutoSize = true };
        readonly Button copyButton = new Button { Text = "Duplicate", AutoSize = true };
        readonly Button removeButton = new Button { Text = "Remove", AutoSize = true };

        readonly GroupBox editor = new GroupBox { Text = "Selected macro", Dock = DockStyle.Fill };
        readonly RadioButton spamRadio = new RadioButton { Text = "Spam", AutoSize = true };
        readonly RadioButton holdRadio = new RadioButton { Text = "Hold", AutoSize = true };
        readonly RadioButton sequenceRadio = new RadioButton { Text = "Sequence", AutoSize = true };
        readonly KeyBox keyBox = new KeyBox { Width = 200 };
        readonly NumericUpDown everyBox = Number(10, 3600000);
        readonly NumericUpDown holdRepeatBox = Number(0, 60000);
        readonly NumericUpDown timesBox = Number(0, 1000000);
        readonly NumericUpDown randomBox = Number(0, 3600000);
        readonly DataGridView stepGrid = new DataGridView
        {
            Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false,
            BackgroundColor = SystemColors.Window, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
        };
        readonly KeyBox addStepBox = new KeyBox { Width = 200 };
        readonly Button stepUpButton = new Button { Text = "Move up", AutoSize = true };
        readonly Button stepDownButton = new Button { Text = "Move down", AutoSize = true };
        readonly Button stepRemoveButton = new Button { Text = "Remove step", AutoSize = true };
        readonly TableLayoutPanel fields = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        readonly TableLayoutPanel sequencePanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };

        readonly Button startButton = new Button { Dock = DockStyle.Fill, Height = 44 };
        readonly ComboBox hotkeyBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70 };
        readonly Label status = new Label { AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0, 4, 0, 4) };
        readonly List<Control> lockedWhileRunning;
        readonly Dictionary<MacroMode, Control[]> rowsByMode = new Dictionary<MacroMode, Control[]>();

        MacroRunner runner;
        TargetWindow runningTarget;
        bool loading;
        bool hotkeyOk;

        public MainForm(string settingsPath)
        {
            this.settingsPath = settingsPath;
            settings = Settings.Load(settingsPath);
            if (settings.Macros.Count == 0) settings.Macros.Add(new Macro());

            Text = "Key Macro";
            Font = new Font("Segoe UI", 9F);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(820, 600);
            MinimumSize = new Size(700, 540);
            StartPosition = FormStartPosition.CenterScreen;
            lockedWhileRunning = new List<Control> { targetBox, refreshButton, backgroundRadio, focusedRadio, macroList, addButton, copyButton, removeButton, editor, hotkeyBox };

            BuildLayout();
            LoadIntoControls();
            WireEvents();
            ShowIdle("Pick an app, set up a macro, then press Start.");
        }

        static NumericUpDown Number(int min, int max) =>
            new NumericUpDown { Minimum = min, Maximum = max, Width = 90, ThousandsSeparator = true };

        void BuildLayout()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(10) };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            var target = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3 };
            target.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            target.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            target.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            target.Controls.Add(Caption("Send keys to"), 0, 0);
            target.Controls.Add(targetBox, 1, 0);
            target.Controls.Add(refreshButton, 2, 0);
            target.Controls.Add(backgroundRadio, 1, 1);
            target.Controls.Add(focusedRadio, 1, 2);
            root.Controls.Add(target, 0, 0);

            var middle = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
            middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
            var left = new GroupBox { Text = "Macros (ticked ones run together)", Dock = DockStyle.Fill };
            left.Controls.Add(macroList);
            var listButtons = Row(addButton, copyButton, removeButton);
            listButtons.Dock = DockStyle.Bottom;
            left.Controls.Add(listButtons);
            middle.Controls.Add(left, 0, 0);
            middle.Controls.Add(editor, 1, 0);
            root.Controls.Add(middle, 0, 1);

            BuildEditor();

            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.Controls.Add(startButton, 0, 0);
            bottom.Controls.Add(Row(Caption("Start/stop hotkey"), hotkeyBox), 1, 0);
            bottom.Controls.Add(status, 0, 1);
            bottom.SetColumnSpan(status, 2);
            root.Controls.Add(bottom, 0, 2);
        }

        void BuildEditor()
        {
            fields.Controls.Add(Caption("Mode"), 0, 0);
            fields.Controls.Add(Row(spamRadio, holdRadio, sequenceRadio), 1, 0);
            var key = Field(1, "Key (click, then press)", keyBox);
            var every = Field(2, "Press every (ms)", everyBox);
            var repeat = Field(3, "Repeat while held (ms, 0 = off)", holdRepeatBox);
            var times = Field(4, "Times to run (0 = until stopped)", timesBox);
            var random = Field(5, "Random extra delay up to (ms)", randomBox);

            stepGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Key", SortMode = DataGridViewColumnSortMode.NotSortable });
            stepGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Hold for (ms)", SortMode = DataGridViewColumnSortMode.NotSortable });
            stepGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Then wait (ms)", SortMode = DataGridViewColumnSortMode.NotSortable });
            sequencePanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            sequencePanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            sequencePanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            sequencePanel.Controls.Add(Row(Caption("Add steps (click, then press keys)"), addStepBox), 0, 0);
            sequencePanel.Controls.Add(stepGrid, 0, 1);
            sequencePanel.Controls.Add(Row(stepUpButton, stepDownButton, stepRemoveButton), 0, 2);

            editor.Controls.Add(sequencePanel);
            editor.Controls.Add(fields);

            rowsByMode[MacroMode.Spam] = new[] { key, every, times, random }.SelectMany(r => r).ToArray();
            rowsByMode[MacroMode.Hold] = new[] { key, repeat }.SelectMany(r => r).ToArray();
            rowsByMode[MacroMode.Sequence] = new[] { times, random }.SelectMany(r => r).Concat(new[] { sequencePanel }).ToArray();
        }

        Control[] Field(int row, string caption, Control box)
        {
            var label = Caption(caption);
            fields.Controls.Add(label, 0, row);
            fields.Controls.Add(box, 1, row);
            return new Control[] { label, box };
        }

        static Label Caption(string text) => new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 6) };

        static FlowLayoutPanel Row(params Control[] items)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            row.Controls.AddRange(items);
            return row;
        }

        void WireEvents()
        {
            refreshButton.Click += (s, e) => RefreshTargets();
            targetBox.DropDown += (s, e) => RefreshTargets();
            targetBox.SelectedIndexChanged += (s, e) =>
            {
                if (loading || !(targetBox.SelectedItem is TargetWindow t)) return;
                settings.TargetProcess = t.ProcessName;
                settings.TargetTitle = t.Title;
            };
            backgroundRadio.CheckedChanged += (s, e) => settings.FocusedOnly = focusedRadio.Checked;

            macroList.SelectedIndexChanged += (s, e) => { if (!loading) ShowMacro(); };
            macroList.ItemCheck += (s, e) => { if (!loading) settings.Macros[e.Index].Enabled = e.NewValue == CheckState.Checked; };
            addButton.Click += (s, e) => AddMacro(new Macro());
            copyButton.Click += (s, e) => { if (Current != null) AddMacro(Clone(Current)); };
            removeButton.Click += (s, e) => RemoveMacro();

            foreach (var radio in new[] { spamRadio, holdRadio, sequenceRadio })
                radio.CheckedChanged += (s, e) => { if (((RadioButton)s).Checked) Edit(m => m.Mode = SelectedMode()); ShowModeRows(); };
            keyBox.TextChanged += (s, e) => Edit(m => m.Keys = keyBox.Text);
            everyBox.ValueChanged += (s, e) => Edit(m => m.EveryMs = (int)everyBox.Value);
            holdRepeatBox.ValueChanged += (s, e) => Edit(m => m.HoldRepeatMs = (int)holdRepeatBox.Value);
            timesBox.ValueChanged += (s, e) => Edit(m => m.Times = (int)timesBox.Value);
            randomBox.ValueChanged += (s, e) => Edit(m => m.RandomMs = (int)randomBox.Value);

            addStepBox.Completed += keys => EditSteps(steps => { steps.Add(new Step { Keys = keys }); return steps.Count - 1; });
            stepRemoveButton.Click += (s, e) => EditSteps(steps =>
            {
                var i = SelectedStep;
                if (i >= 0) steps.RemoveAt(i);
                return Math.Min(i, steps.Count - 1);
            });
            stepUpButton.Click += (s, e) => MoveStep(-1);
            stepDownButton.Click += (s, e) => MoveStep(1);
            stepGrid.CellValidating += ValidateStepCell;
            stepGrid.CellEndEdit += (s, e) => { stepGrid.Rows[e.RowIndex].ErrorText = ""; SaveStepCell(e.RowIndex, e.ColumnIndex); };

            startButton.Click += (s, e) => Toggle();
            hotkeyBox.SelectedIndexChanged += (s, e) => { settings.Hotkey = (string)hotkeyBox.SelectedItem; BindHotkey(); };
            focusTimer.Tick += (s, e) => (runningTarget ?? targetBox.SelectedItem as TargetWindow)?.RememberFocus();
            focusTimer.Start();
        }

        void LoadIntoControls()
        {
            loading = true;
            focusedRadio.Checked = settings.FocusedOnly;
            backgroundRadio.Checked = !settings.FocusedOnly;
            for (var i = 1; i <= 11; i++) hotkeyBox.Items.Add("F" + i); // Windows reserves F12 for debuggers.
            hotkeyBox.Items.Add("Pause");
            hotkeyBox.SelectedItem = settings.Hotkey;
            if (hotkeyBox.SelectedIndex < 0) hotkeyBox.SelectedItem = settings.Hotkey = "F8";
            foreach (var m in settings.Macros) macroList.Items.Add(m.ToString(), m.Enabled);
            loading = false;
            RefreshTargets();
            macroList.SelectedIndex = 0;
            ShowMacro();
        }

        // ---- Target app ----

        void RefreshTargets()
        {
            var windows = TargetWindow.ListOpen();
            var current = targetBox.SelectedItem as TargetWindow;
            // Keep the same object for a window that is still open: it remembers the focused control.
            if (current != null)
            {
                var i = windows.FindIndex(w => w.Handle == current.Handle && w.ProcessId == current.ProcessId);
                if (i >= 0) windows[i] = current;
            }
            loading = true;
            targetBox.Items.Clear();
            targetBox.Items.AddRange(windows.ToArray<object>());
            targetBox.SelectedItem = (current != null && windows.Contains(current) ? current : null)
                ?? windows.FirstOrDefault(w => w.ProcessName == settings.TargetProcess && w.Title == settings.TargetTitle)
                ?? OnlyOne(windows.Where(w => w.ProcessName == settings.TargetProcess).ToList());
            loading = false;
        }

        // Two windows of the same app and neither title matches: let the user choose rather than guess.
        static TargetWindow OnlyOne(List<TargetWindow> list) => list.Count == 1 ? list[0] : null;

        // ---- Macro list and editor ----

        Macro Current => macroList.SelectedIndex >= 0 ? settings.Macros[macroList.SelectedIndex] : null;

        static Macro Clone(Macro m) => new Macro
        {
            Enabled = m.Enabled, Mode = m.Mode, Keys = m.Keys, EveryMs = m.EveryMs, HoldRepeatMs = m.HoldRepeatMs, Times = m.Times, RandomMs = m.RandomMs,
            Steps = m.Steps.Select(s => new Step { Keys = s.Keys, HoldMs = s.HoldMs, WaitMs = s.WaitMs }).ToList(),
        };

        void AddMacro(Macro m)
        {
            settings.Macros.Add(m);
            macroList.Items.Add(m.ToString(), m.Enabled);
            macroList.SelectedIndex = macroList.Items.Count - 1;
        }

        void RemoveMacro()
        {
            var i = macroList.SelectedIndex;
            if (i < 0) return;
            settings.Macros.RemoveAt(i);
            macroList.Items.RemoveAt(i);
            if (macroList.Items.Count > 0) macroList.SelectedIndex = Math.Min(i, macroList.Items.Count - 1);
            ShowMacro();
        }

        MacroMode SelectedMode() => holdRadio.Checked ? MacroMode.Hold : sequenceRadio.Checked ? MacroMode.Sequence : MacroMode.Spam;

        void ShowMacro()
        {
            var m = Current;
            editor.Enabled = m != null;
            if (m == null) return;
            loading = true;
            spamRadio.Checked = m.Mode == MacroMode.Spam;
            holdRadio.Checked = m.Mode == MacroMode.Hold;
            sequenceRadio.Checked = m.Mode == MacroMode.Sequence;
            keyBox.Text = m.Keys;
            Set(everyBox, m.EveryMs);
            Set(holdRepeatBox, m.HoldRepeatMs);
            Set(timesBox, m.Times);
            Set(randomBox, m.RandomMs);
            addStepBox.Text = "";
            FillSteps(m, 0);
            loading = false;
            ShowModeRows();
        }

        static void Set(NumericUpDown box, int value) => box.Value = Math.Max(box.Minimum, Math.Min(box.Maximum, value));

        void ShowModeRows()
        {
            var visible = rowsByMode[SelectedMode()];
            foreach (var c in rowsByMode.Values.SelectMany(r => r).Distinct()) c.Visible = visible.Contains(c);
        }

        void Edit(Action<Macro> change)
        {
            if (loading || Current == null) return;
            change(Current);
            var i = macroList.SelectedIndex;
            var text = Current.ToString();
            if (text.Equals(macroList.Items[i])) return;
            // Replacing the item reselects it, which must not reload the editor mid-edit.
            loading = true;
            macroList.Items[i] = text;
            loading = false;
        }

        int SelectedStep => stepGrid.CurrentRow?.Index ?? -1;

        void FillSteps(Macro m, int select)
        {
            stepGrid.Rows.Clear();
            foreach (var s in m.Steps) stepGrid.Rows.Add(s.Keys, s.HoldMs, s.WaitMs);
            if (select >= 0 && select < m.Steps.Count) stepGrid.CurrentCell = stepGrid.Rows[select].Cells[0];
        }

        /// <summary>The change returns the index of the step to select afterwards.</summary>
        void EditSteps(Func<List<Step>, int> change)
        {
            if (Current == null) return;
            var select = 0;
            Edit(m => select = change(m.Steps));
            FillSteps(Current, select);
        }

        void MoveStep(int by) => EditSteps(steps =>
        {
            int from = SelectedStep, to = from + by;
            if (from < 0 || to < 0 || to >= steps.Count) return from;
            var s = steps[from];
            steps.RemoveAt(from);
            steps.Insert(to, s);
            return to;
        });

        void ValidateStepCell(object sender, DataGridViewCellValidatingEventArgs e)
        {
            if (!stepGrid.IsCurrentCellInEditMode) return;
            var text = Convert.ToString(e.FormattedValue);
            var ok = e.ColumnIndex == 0 ? Chord.TryParse(text, out _) : int.TryParse(text, out var n) && n >= 0;
            if (ok) return;
            stepGrid.Rows[e.RowIndex].ErrorText = e.ColumnIndex == 0 ? "Use names like A, F1, Space or Ctrl+S." : "Enter a whole number of milliseconds.";
            stepGrid.CancelEdit();
        }

        void SaveStepCell(int row, int column) => Edit(m =>
        {
            var cell = stepGrid.Rows[row].Cells[column];
            var text = Convert.ToString(cell.Value);
            var step = m.Steps[row];
            if (column == 0) { if (Chord.TryParse(text, out var c)) cell.Value = step.Keys = c.ToString(); }
            else if (int.TryParse(text, out var n) && n >= 0) { if (column == 1) step.HoldMs = n; else step.WaitMs = n; }
        });

        // ---- Start and stop ----

        void Toggle()
        {
            if (runner != null) { runner.Stop(); return; }
            Start();
        }

        void Start()
        {
            stepGrid.EndEdit();
            var target = targetBox.SelectedItem as TargetWindow;
            if (target == null || !target.IsAlive) { RefreshTargets(); target = targetBox.SelectedItem as TargetWindow; }
            if (target == null) { ShowIdle("Choose the app to send keys to first.", true); return; }

            var macros = settings.Macros.Where(m => m.Enabled).Select(Clone).ToList();
            var problem = macros.Count == 0 ? "Tick at least one macro to run." : macros.Select(m => m.Problem()).FirstOrDefault(p => p != null);
            // In focused mode the tool presses real keys, so it would trigger its own hotkey.
            if (problem == null && settings.FocusedOnly && macros.SelectMany(m => m.AllKeys()).Any(k => k.Split('+').Contains(settings.Hotkey)))
                problem = $"A macro uses {settings.Hotkey}, which is also the start/stop hotkey. Change one of them.";
            if (problem != null) { ShowIdle(problem, true); return; }

            SaveSettings();
            target.RememberFocus();
            runningTarget = target;
            runner = new MacroRunner(settings.FocusedOnly ? (IKeySink)new FocusedSink(target) : new BackgroundSink(target));
            runner.Finished += error => { if (IsHandleCreated) BeginInvoke((Action)(() => Ended(error))); };
            lockedWhileRunning.ForEach(c => c.Enabled = false);
            startButton.Text = "Stop" + HotkeyHint;
            startButton.BackColor = Color.MistyRose;
            status.ForeColor = Color.DarkGreen;
            status.Text = $"Running in {target.ProcessName}. " + (settings.FocusedOnly ? "Pauses whenever that app is not in front." : "You can switch to other apps.");
            runner.Start(macros);
        }

        void Ended(string error)
        {
            runner = null;
            runningTarget = null;
            lockedWhileRunning.ForEach(c => c.Enabled = true);
            ShowIdle(error ?? "Stopped.", error != null);
        }

        void ShowIdle(string message, bool problem = false)
        {
            startButton.Text = "Start" + HotkeyHint;
            startButton.BackColor = Color.Honeydew;
            status.ForeColor = problem ? Color.Firebrick : SystemColors.ControlText;
            status.Text = message;
        }

        string HotkeyHint => hotkeyOk ? $" ({settings.Hotkey})" : "";

        void BindHotkey()
        {
            if (!IsHandleCreated) return;
            Native.UnregisterHotKey(Handle, HotkeyId);
            Chord.TryParse(settings.Hotkey, out var chord);
            hotkeyOk = Native.RegisterHotKey(Handle, HotkeyId, Native.MOD_NOREPEAT, (uint)chord.Items[0]);
            if (runner != null) return;
            if (hotkeyOk) ShowIdle($"{settings.Hotkey} starts and stops from any app.");
            else ShowIdle($"{settings.Hotkey} is already used by another program. Pick a different hotkey.", true);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); BindHotkey(); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY) Toggle();
            base.WndProc(ref m);
        }

        void SaveSettings()
        {
            try { settings.Save(settingsPath); }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                MessageBox.Show(this, "Your macros could not be saved: " + e.Message, Text);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            runner?.StopAndWait();
            stepGrid.EndEdit();
            SaveSettings();
            Native.UnregisterHotKey(Handle, HotkeyId);
            base.OnFormClosing(e);
        }
    }
}
