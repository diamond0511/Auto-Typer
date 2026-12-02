using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace AutoTyper
{
    internal sealed class SettingsForm : Form
    {
        readonly AppSettings _working;

        HotkeyBox _hkType;
        HotkeyBox _hkAbort;
        HotkeyBox _hkSettings;
        HotkeyBox _hkQuit;

        NumericUpDown _startDelay;
        NumericUpDown _minDelay;
        NumericUpDown _maxDelay;
        NumericUpDown _minHold;
        NumericUpDown _maxHold;
        Label[] _holdLabels;
        Label _speedInfo;

        CheckBox _useRealKeys;
        CheckBox _humanRhythm;
        CheckBox _thinkPauses;
        NumericUpDown _minThink;
        NumericUpDown _maxThink;
        Label[] _thinkLabels;
        Label _thinkHint;
        CheckBox _makeMistakes;

        CheckBox _newlineAsEnter;
        CheckBox _tabAsTab;
        CheckBox _stripTrailing;
        CheckBox _clearClipboard;
        CheckBox _stopOnFocusChange;
        CheckBox _stopOnMouseClick;
        CheckBox _showTray;
        CheckBox _showNotifications;

        /// <summary>Populated when the dialog is accepted.</summary>
        public AppSettings Result
        {
            get { return _working; }
        }

        public SettingsForm(AppSettings current)
        {
            _working = current.Clone();
            BuildUi();
            LoadFrom(_working);
            UpdateSpeedInfo();
            UpdateDependencies();
        }

        // Two columns, so that the dialog stays short enough for the small screens this
        // tool is often used on: a laptop, a VM console, a remote session.
        const int ColumnWidth = 424;
        const int LeftX = 12;
        const int RightX = 448;

        void BuildUi()
        {
            Text = "Auto Typer - Settings";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            ClientSize = new Size(RightX + ColumnWidth + 12, 466);

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch (Exception)
            {
                // Falls back to the default form icon.
            }

            ToolTip tips = new ToolTip();
            tips.AutoPopDelay = 12000;
            tips.InitialDelay = 400;

            // ================= left column =================

            // ---- hotkeys ----
            GroupBox gHotkeys = AddGroup("Hotkeys", LeftX, 10, 150);

            _hkType = AddHotkeyRow(gHotkeys, "Type clipboard", 26);
            _hkAbort = AddHotkeyRow(gHotkeys, "Stop typing", 56);
            _hkSettings = AddHotkeyRow(gHotkeys, "Open settings", 86);
            _hkQuit = AddHotkeyRow(gHotkeys, "Quit Auto Typer", 116);

            tips.SetToolTip(_hkType, "Click the box and press the combination you want. Backspace clears it.");
            tips.SetToolTip(_hkQuit, "Keep this set - it is how you exit when the tray icon is hidden.");

            // ---- speed ----
            GroupBox gSpeed = AddGroup("Speed", LeftX, 170, 154);

            AddLabel(gSpeed, "Wait before typing starts", 14, 30, 190);
            _startDelay = AddNumber(gSpeed, 210, 27, 80, 0, 60000, 100);
            AddLabel(gSpeed, "ms", 296, 30, 30);

            tips.SetToolTip(_startDelay, "Time to click into the target field after pressing the hotkey.");

            AddRange(gSpeed, "Delay between keys", 14, 62, 0, 5000, 1, out _minDelay, out _maxDelay);
            _minDelay.ValueChanged += OnDelayChanged;
            _maxDelay.ValueChanged += OnDelayChanged;

            tips.SetToolTip(_minDelay, "With the measured rhythm on, the middle of this range is the typical gap between keys and the recorded distribution is scaled to match it. The default, 80 to 120 ms, is the speed the recordings were made at.");
            tips.SetToolTip(_maxDelay, "Set both to 0 for maximum speed. Some remote sessions and web fields lose characters when typing too fast.");

            _holdLabels = AddRange(gSpeed, "Key held down", 14, 94, 1, 500, 1, out _minHold, out _maxHold);
            _minHold.ValueChanged += OnRangeChanged;
            _maxHold.ValueChanged += OnRangeChanged;

            string holdTip = "How long each key stays down before it is released. Used only while the measured typing rhythm is off; with it on, the hold times come from the recordings, where a key is down for about 120 ms.";
            tips.SetToolTip(_minHold, holdTip);
            tips.SetToolTip(_maxHold, holdTip);

            _speedInfo = new Label();
            _speedInfo.Location = new Point(16, 126);
            _speedInfo.Size = new Size(396, 20);
            _speedInfo.ForeColor = SystemColors.GrayText;
            gSpeed.Controls.Add(_speedInfo);

            // ---- tray ----
            GroupBox gTray = AddGroup("Tray", LeftX, 334, 80);

            _showTray = AddCheck(gTray, "Show the tray icon", 24);
            _showNotifications = AddCheck(gTray, "Show notifications", 50);

            tips.SetToolTip(_showTray, "Off: Auto Typer runs with no visible trace. Use the quit hotkey to exit and the settings hotkey to get back here.");
            tips.SetToolTip(_showNotifications, "Off: no balloon tips when typing starts or finishes.");

            // ================= right column =================

            // ---- typing ----
            GroupBox gTyping = AddGroup("Typing", RightX, 10, 190);

            _useRealKeys = AddCheck(gTyping, "Type with real keys (press Shift for capitals)", 26);
            _humanRhythm = AddCheck(gTyping, "Use the measured typing rhythm", 52);
            _humanRhythm.CheckedChanged += OnDelayChanged;   // changes the speed estimate
            _humanRhythm.CheckedChanged += OnDependencyChanged;

            _thinkPauses = AddCheck(gTyping, "Pause to think now and then", 78);
            _thinkPauses.CheckedChanged += OnDependencyChanged;

            _thinkLabels = AddRange(gTyping, "Each pause lasts", 32, 106, 0, 60000, 100, out _minThink, out _maxThink);
            _minThink.ValueChanged += OnRangeChanged;
            _maxThink.ValueChanged += OnRangeChanged;

            _thinkHint = new Label();
            _thinkHint.Text = "After a comma, a full stop or a line break, some of the time.";
            _thinkHint.Location = new Point(32, 134);
            _thinkHint.Size = new Size(380, 20);
            _thinkHint.ForeColor = SystemColors.GrayText;
            gTyping.Controls.Add(_thinkHint);

            _makeMistakes = AddCheck(gTyping, "Make and correct occasional mistakes", 158);

            tips.SetToolTip(_useRealKeys, "On: each character is sent as the key that actually types it, with Shift held down for capitals - what a web form expects. Off: characters are sent as Unicode packets, which carry no physical key. Turn off only if a program refuses the real keys.");
            tips.SetToolTip(_humanRhythm, "On: the timing comes from recordings of real typists - keys held about 120 ms and overlapping, a beat on the first letter after a space, longer before a capital and after punctuation. Off: a flat random delay inside the range on the left.");

            string thinkTip = "Stops typing for a moment before the next word, the way someone does while working out what to say: most often at the start of a new line, less often after a full stop, least after a comma. Each pause lasts somewhere in the range below. Needs the measured typing rhythm; a flat-delay run is never held up. The pause ends at once if you stop the run.";
            tips.SetToolTip(_thinkPauses, thinkTip);
            tips.SetToolTip(_minThink, thinkTip);
            tips.SetToolTip(_maxThink, thinkTip);

            tips.SetToolTip(_makeMistakes, "Types a wrong key about once every 46 characters, carries on for a character or two, then backspaces over it, at the rate and speed real typists did. A correction always finishes even if you press the stop hotkey part way through, so no typo is left behind.");

            // ---- behaviour ----
            GroupBox gBehaviour = AddGroup("Behaviour", RightX, 210, 204);

            _newlineAsEnter = AddCheck(gBehaviour, "Press Enter for line breaks", 26);
            _tabAsTab = AddCheck(gBehaviour, "Press Tab for tab characters", 54);
            _stripTrailing = AddCheck(gBehaviour, "Ignore a line break at the very end", 82);
            _clearClipboard = AddCheck(gBehaviour, "Clear the clipboard when everything has been typed", 110);
            _stopOnFocusChange = AddCheck(gBehaviour, "Stop if the target window loses focus", 138);
            _stopOnMouseClick = AddCheck(gBehaviour, "Stop if the mouse is clicked", 166);

            tips.SetToolTip(_newlineAsEnter, "Off: line breaks are skipped instead, which suits single-line fields.");
            tips.SetToolTip(_tabAsTab, "Off: tabs are sent as plain characters rather than moving to the next field.");
            tips.SetToolTip(_stripTrailing, "Copied text often ends in a line break, which would submit the form you are filling in.");
            tips.SetToolTip(_clearClipboard, "Empties the clipboard once a run reaches the end, so what was typed cannot be pasted or typed again by accident. A run that was stopped, lost focus or was refused leaves the clipboard alone so you can try again, and so does one that finds you have copied something else in the meantime. Windows clipboard history (Win+V), if you have it turned on, keeps its own copy that this does not remove.");
            tips.SetToolTip(_stopOnFocusChange, "A safety net: if you click away mid-run, the rest of the text is not typed into the wrong window.");
            tips.SetToolTip(_stopOnMouseClick, "The mouse cannot be used while Auto Typer is typing, so clicking anything stops the run and gives you the machine back. Any of the five buttons counts. Moving the mouse does not, so the pointer can be nudged without losing the run, and clicking into the target field during the wait before typing starts does not count either.");

            // ---- buttons ----
            const int buttonY = 426;
            int right = RightX + ColumnWidth;

            Button reset = new Button();
            reset.Text = "Reset defaults";
            reset.Location = new Point(LeftX, buttonY);
            reset.Size = new Size(110, 28);
            reset.Click += OnReset;
            Controls.Add(reset);

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.Location = new Point(right - 92 - 8 - 88, buttonY);
            cancel.Size = new Size(88, 28);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            Button save = new Button();
            save.Text = "Save";
            save.Location = new Point(right - 92, buttonY);
            save.Size = new Size(92, 28);
            save.Click += OnSave;
            Controls.Add(save);

            AcceptButton = save;
            CancelButton = cancel;
        }

        GroupBox AddGroup(string title, int x, int y, int height)
        {
            GroupBox g = new GroupBox();
            g.Text = title;
            g.Location = new Point(x, y);
            g.Size = new Size(ColumnWidth, height);
            Controls.Add(g);
            return g;
        }

        static Label AddLabel(Control parent, string text, int x, int y, int width)
        {
            Label l = new Label();
            l.Text = text;
            l.Location = new Point(x, y);
            l.Size = new Size(width, 20);
            parent.Controls.Add(l);
            return l;
        }

        static NumericUpDown AddNumber(Control parent, int x, int y, int width, int min, int max, int step)
        {
            NumericUpDown n = new NumericUpDown();
            n.Location = new Point(x, y);
            n.Size = new Size(width, 24);
            n.Minimum = min;
            n.Maximum = max;
            n.Increment = step;
            parent.Controls.Add(n);
            return n;
        }

        /// <summary>
        /// A "caption  [low] to [high] ms" row. Returns its three labels, so that a row
        /// which does not apply can be greyed out as a whole and not just its boxes.
        /// </summary>
        static Label[] AddRange(Control parent, string text, int x, int y, int min, int max, int step,
                                out NumericUpDown low, out NumericUpDown high)
        {
            Label caption = AddLabel(parent, text, x, y, 210 - x - 6);
            low = AddNumber(parent, 210, y - 3, 70, min, max, step);
            Label to = AddLabel(parent, "to", 286, y, 20);
            high = AddNumber(parent, 308, y - 3, 70, min, max, step);
            Label unit = AddLabel(parent, "ms", 384, y, 30);

            // The lower box carries the upper one, so one handler can keep any range in order.
            low.Tag = high;

            return new Label[] { caption, to, unit };
        }

        static HotkeyBox AddHotkeyRow(GroupBox parent, string label, int y)
        {
            Label l = new Label();
            l.Text = label;
            l.Location = new Point(14, y + 4);
            l.Size = new Size(140, 20);
            parent.Controls.Add(l);

            HotkeyBox box = new HotkeyBox();
            box.Location = new Point(160, y);
            box.Size = new Size(190, 24);
            parent.Controls.Add(box);

            return box;
        }

        static CheckBox AddCheck(GroupBox parent, string text, int y)
        {
            CheckBox cb = new CheckBox();
            cb.Text = text;
            cb.Location = new Point(14, y);
            cb.Size = new Size(396, 22);
            parent.Controls.Add(cb);
            return cb;
        }

        void LoadFrom(AppSettings s)
        {
            _hkType.Value = s.TypeHotkey;
            _hkAbort.Value = s.AbortHotkey;
            _hkSettings.Value = s.SettingsHotkey;
            _hkQuit.Value = s.QuitHotkey;

            _startDelay.Value = Clamp(s.StartDelayMs, _startDelay);
            SetRange(_minDelay, _maxDelay, s.MinKeyDelayMs, s.MaxKeyDelayMs);
            SetRange(_minHold, _maxHold, s.KeyHoldMinMs, s.KeyHoldMaxMs);
            SetRange(_minThink, _maxThink, s.ThinkPauseMinMs, s.ThinkPauseMaxMs);

            _useRealKeys.Checked = s.UseRealKeys;
            _humanRhythm.Checked = s.HumanRhythm;
            _thinkPauses.Checked = s.ThinkPauses;
            _makeMistakes.Checked = s.MakeMistakes;
            _newlineAsEnter.Checked = s.NewlineAsEnter;
            _tabAsTab.Checked = s.TabAsTab;
            _stripTrailing.Checked = s.StripTrailingNewline;
            _clearClipboard.Checked = s.ClearClipboardWhenDone;
            _stopOnFocusChange.Checked = s.StopOnFocusChange;
            _stopOnMouseClick.Checked = s.StopOnMouseClick;
            _showTray.Checked = s.ShowTrayIcon;
            _showNotifications.Checked = s.ShowNotifications;

            UpdateDependencies();
        }

        /// <summary>
        /// Loads both ends of a range. The upper end goes in first: setting the lower one
        /// while the old upper value is still below it would drag that value along, and a
        /// range that only shrinks would then load wrong.
        /// </summary>
        static void SetRange(NumericUpDown low, NumericUpDown high, int lowValue, int highValue)
        {
            if (highValue < lowValue) highValue = lowValue;

            low.Value = low.Minimum;
            high.Value = Clamp(highValue, high);
            low.Value = Clamp(lowValue, low);
        }

        static decimal Clamp(int value, NumericUpDown box)
        {
            if (value < box.Minimum) return box.Minimum;
            if (value > box.Maximum) return box.Maximum;
            return value;
        }

        /// <summary>
        /// Keeps a range coherent while either end is being edited: whichever box was
        /// changed wins, and the other follows it.
        /// </summary>
        static void KeepInOrder(object sender)
        {
            NumericUpDown changed = sender as NumericUpDown;
            if (changed == null) return;

            // The lower box carries its partner in Tag; the upper box carries nothing,
            // and finds its partner as the box whose Tag it is.
            NumericUpDown high = changed.Tag as NumericUpDown;
            if (high != null)
            {
                if (high.Value < changed.Value) high.Value = changed.Value;
                return;
            }

            foreach (Control c in changed.Parent.Controls)
            {
                NumericUpDown low = c as NumericUpDown;
                if (low == null || low.Tag != changed) continue;
                if (low.Value > changed.Value) low.Value = changed.Value;
                return;
            }
        }

        void OnRangeChanged(object sender, EventArgs e)
        {
            KeepInOrder(sender);
        }

        void OnDelayChanged(object sender, EventArgs e)
        {
            KeepInOrder(sender);
            UpdateSpeedInfo();
        }

        void OnDependencyChanged(object sender, EventArgs e)
        {
            UpdateDependencies();
        }

        /// <summary>
        /// Greys out the settings that have no effect as things stand. The hold range
        /// belongs to the flat delay and the pauses to the measured rhythm, so exactly one
        /// of the two applies at a time.
        /// </summary>
        void UpdateDependencies()
        {
            // Called while the controls are still being created and loaded.
            if (_humanRhythm == null || _thinkPauses == null || _makeMistakes == null) return;

            bool rhythm = _humanRhythm.Checked;
            bool pauses = rhythm && _thinkPauses.Checked;

            SetRowEnabled(_minHold, _maxHold, _holdLabels, !rhythm);

            _thinkPauses.Enabled = rhythm;
            SetRowEnabled(_minThink, _maxThink, _thinkLabels, pauses);
            _thinkHint.Enabled = pauses;
        }

        static void SetRowEnabled(NumericUpDown low, NumericUpDown high, Label[] labels, bool enabled)
        {
            low.Enabled = enabled;
            high.Enabled = enabled;
            for (int i = 0; i < labels.Length; i++) labels[i].Enabled = enabled;
        }

        void UpdateSpeedInfo()
        {
            // Delay controls are built before the checkboxes, and changing their bounds
            // can raise ValueChanged on the way.
            if (_speedInfo == null || _humanRhythm == null) return;

            double avg = ((double)_minDelay.Value + (double)_maxDelay.Value) / 2.0;

            if (avg <= 0.5)
            {
                _speedInfo.ForeColor = SystemColors.GrayText;
                _speedInfo.Text = "As fast as the target window accepts input.";
                return;
            }

            // With the measured rhythm on, the gaps are not all the midpoint: word
            // boundaries, capitals and punctuation all stretch it, so the average is
            // about a quarter higher and the real throughput correspondingly lower.
            // Pauses for thought come on top and are not counted: how many there are
            // depends on the text, not on anything set here.
            double effective = _humanRhythm.Checked ? avg * RhythmProfile.MeanGapRatio : avg;

            double perSecond = 1000.0 / effective;
            string speed = string.Format(
                CultureInfo.CurrentCulture,
                "About {0:0.0} characters per second, near {1:0} wpm.",
                perSecond,
                perSecond * 60.0 / 5.0);

            if (avg < AppSettings.SafeKeyDelayMs)
            {
                // Measured against Windows 11 Notepad: below ~60 ms it substitutes characters.
                _speedInfo.ForeColor = Color.Firebrick;
                _speedInfo.Text = speed + "  Below " + AppSettings.SafeKeyDelayMs + " ms, some apps garble text.";
            }
            else
            {
                _speedInfo.ForeColor = SystemColors.GrayText;
                _speedInfo.Text = speed;
            }
        }

        void OnReset(object sender, EventArgs e)
        {
            DialogResult confirm = MessageBox.Show(this,
                "Reset every setting to its default?",
                "Auto Typer",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (confirm == DialogResult.Yes) LoadFrom(new AppSettings());
        }

        void OnSave(object sender, EventArgs e)
        {
            if (!_hkType.Value.IsValid)
            {
                Warn("Set a hotkey for \"Type clipboard\" - without it there is no way to start typing.");
                _hkType.Focus();
                return;
            }

            if (!_hkQuit.Value.IsValid && !_showTray.Checked)
            {
                Warn("With the tray icon hidden, the quit hotkey is the only way to exit Auto Typer.\r\n\r\nSet a quit hotkey, or keep the tray icon visible.");
                _hkQuit.Focus();
                return;
            }

            if (!_hkSettings.Value.IsValid && !_showTray.Checked)
            {
                Warn("With the tray icon hidden, the settings hotkey is the only way to reopen this window.\r\n\r\nSet a settings hotkey, or keep the tray icon visible.");
                _hkSettings.Focus();
                return;
            }

            string typable = FindTypable();
            if (typable != null)
            {
                // Shift is the one modifier Auto Typer holds down itself.
                Warn("The hotkey " + typable + " would be fired by Auto Typer's own typing.\r\n\r\n" +
                     "Capitals are typed by genuinely holding Shift, so this combination goes off " +
                     "as soon as that character appears in your text, and the run stops, restarts " +
                     "or quits part way through.\r\n\r\n" +
                     "Add Ctrl, Alt or Win to it, or pick a different key.");
                return;
            }

            string duplicate = FindDuplicate();
            if (duplicate != null)
            {
                Warn("The hotkey " + duplicate + " is assigned to more than one action.");
                return;
            }

            string risky = FindRisky();
            if (risky != null)
            {
                // A global hotkey wins over the foreground app, so binding a common editing
                // shortcut takes it away from every program on the machine.
                DialogResult go = MessageBox.Show(this,
                    risky + " is a standard shortcut in most programs.\r\n\r\n" +
                    "A global hotkey takes priority, so it will stop working everywhere else " +
                    "while Auto Typer is running.\r\n\r\nUse it anyway?",
                    "Auto Typer",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);

                if (go != DialogResult.Yes) return;
            }

            _working.TypeHotkey = _hkType.Value;
            _working.AbortHotkey = _hkAbort.Value;
            _working.SettingsHotkey = _hkSettings.Value;
            _working.QuitHotkey = _hkQuit.Value;

            _working.StartDelayMs = (int)_startDelay.Value;
            _working.MinKeyDelayMs = (int)_minDelay.Value;
            _working.MaxKeyDelayMs = (int)_maxDelay.Value;
            _working.KeyHoldMinMs = (int)_minHold.Value;
            _working.KeyHoldMaxMs = (int)_maxHold.Value;

            _working.UseRealKeys = _useRealKeys.Checked;
            _working.HumanRhythm = _humanRhythm.Checked;
            _working.ThinkPauses = _thinkPauses.Checked;
            _working.ThinkPauseMinMs = (int)_minThink.Value;
            _working.ThinkPauseMaxMs = (int)_maxThink.Value;
            _working.MakeMistakes = _makeMistakes.Checked;
            _working.NewlineAsEnter = _newlineAsEnter.Checked;
            _working.TabAsTab = _tabAsTab.Checked;
            _working.StripTrailingNewline = _stripTrailing.Checked;
            _working.ClearClipboardWhenDone = _clearClipboard.Checked;
            _working.StopOnFocusChange = _stopOnFocusChange.Checked;
            _working.StopOnMouseClick = _stopOnMouseClick.Checked;
            _working.ShowTrayIcon = _showTray.Checked;
            _working.ShowNotifications = _showNotifications.Checked;

            _working.Normalize();

            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>
        /// Flags Ctrl-only bindings that collide with near-universal editing shortcuts.
        /// Returns the first offender, or null.
        /// </summary>
        string FindRisky()
        {
            Keys[] common =
            {
                Keys.C, Keys.V, Keys.X, Keys.Z, Keys.Y, Keys.A, Keys.S, Keys.W,
                Keys.T, Keys.N, Keys.O, Keys.P, Keys.F, Keys.D, Keys.R, Keys.B, Keys.I, Keys.U
            };

            Hotkey[] keys = { _hkType.Value, _hkAbort.Value, _hkSettings.Value, _hkQuit.Value };

            for (int i = 0; i < keys.Length; i++)
            {
                Hotkey hk = keys[i];
                if (!hk.IsValid) continue;

                // Only bare Ctrl+<letter> is risky; adding Alt or Shift makes it unambiguous.
                if (!hk.Ctrl || hk.Alt || hk.Shift || hk.Win) continue;

                for (int j = 0; j < common.Length; j++)
                {
                    if (hk.Key == common[j]) return hk.ToString();
                }
            }

            return null;
        }

        /// <summary>
        /// Finds a hotkey the engine would trigger by typing, which is any whose only
        /// modifier is Shift. Returns the first offender, or null.
        /// </summary>
        string FindTypable()
        {
            Hotkey[] keys = { _hkType.Value, _hkAbort.Value, _hkSettings.Value, _hkQuit.Value };

            for (int i = 0; i < keys.Length; i++)
            {
                if (keys[i].TriggeredByTyping) return keys[i].ToString();
            }

            return null;
        }

        string FindDuplicate()
        {
            Hotkey[] keys = { _hkType.Value, _hkAbort.Value, _hkSettings.Value, _hkQuit.Value };

            for (int i = 0; i < keys.Length; i++)
            {
                if (!keys[i].IsValid) continue;

                for (int j = i + 1; j < keys.Length; j++)
                {
                    if (keys[i].SameAs(keys[j])) return keys[i].ToString();
                }
            }

            return null;
        }

        void Warn(string message)
        {
            MessageBox.Show(this, message, "Auto Typer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
