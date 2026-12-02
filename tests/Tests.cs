using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AutoTyper.Tests
{
    /// <summary>
    /// The test program. test.ps1 compiles this file together with everything in src into
    /// one executable, with this class as the entry point in place of Program, so the tests
    /// reach the internals directly and need no test framework.
    ///
    ///   AutoTyper.Tests.exe                     the checks that touch nothing outside the process
    ///   AutoTyper.Tests.exe --live              also type into a real window (see Live below)
    ///   AutoTyper.Tests.exe --screenshot x.png  also save a picture of the settings dialog
    /// </summary>
    internal static class TestProgram
    {
        static int _passed;
        static int _failed;
        static int _skipped;

        [STAThread]
        static int Main(string[] args)
        {
            bool live = false;
            string screenshot = null;
            string appExe = null;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--live") live = true;
                else if (args[i] == "--screenshot" && i + 1 < args.Length) screenshot = args[++i];
                else if (args[i] == "--app" && i + 1 < args.Length) appExe = args[++i];
            }

            Application.EnableVisualStyles();

            // Before anything else. Left alone, the settings would resolve to
            // autotyper.ini beside this exe, which in dist\ is the developer's own.
            string scratch = Path.Combine(Path.GetTempPath(), "autotyper-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            PointSettingsAt(Path.Combine(scratch, "autotyper.ini"));

            try
            {
                Run("pauses fall before the next word, by kind of break", PausePlacement);
                Run("control characters are never mapped to a key", ControlCharacters);
                Run("new settings have the documented defaults", Defaults);
                Run("every setting survives Clone and CopyFrom", CloneAndCopy);
                Run("every setting survives a save and a load", SaveAndLoad);
                Run("a 1.0 settings file loads, with defaults for what it lacks", OldFile);
                Run("out-of-range settings are pulled back into range", Clamping);
                Run("hotkeys round-trip, and Shift-only ones are repaired", Hotkeys);
                Run("the settings dialog fits a small screen", DialogFits);
                Run("the settings dialog reads and writes every setting", DialogRoundTrip);
                Run("the settings dialog greys out what does not apply", DialogDependencies);
                Run("exe, AssemblyInfo and manifest agree on the version", Version);

                if (screenshot != null) Run("screenshot of the settings dialog", delegate { Screenshot(screenshot); });

                if (live)
                {
                    Console.WriteLine();
                    Console.WriteLine("Live tests: a window will open and be typed into. Hands off the");
                    Console.WriteLine("keyboard and mouse until it closes, or the run is counted as interrupted.");
                    Console.WriteLine();
                    Live.RunAll(appExe);
                }
            }
            finally
            {
                try { Directory.Delete(scratch, true); }
                catch (Exception) { }
            }

            Console.WriteLine();
            Console.WriteLine("{0} passed, {1} failed, {2} skipped", _passed, _failed, _skipped);
            return _failed == 0 ? 0 : 1;
        }

        // ---- plumbing ----------------------------------------------------------

        internal sealed class SkipException : Exception
        {
            public SkipException(string why) : base(why) { }
        }

        internal static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("  ok    " + name);
            }
            catch (SkipException ex)
            {
                _skipped++;
                Console.WriteLine("  SKIP  " + name);
                Console.WriteLine("        " + ex.Message);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("  FAIL  " + name);
                Console.WriteLine("        " + ex.Message.Replace("\n", "\n        "));
                if (!(ex is CheckException)) Console.WriteLine("        " + ex.GetType().Name + " at" + ex.StackTrace);
            }
        }

        sealed class CheckException : Exception
        {
            public CheckException(string message) : base(message) { }
        }

        internal static void Check(bool condition, string what)
        {
            if (!condition) throw new CheckException(what);
        }

        internal static void Same(object expected, object actual, string what)
        {
            if (!object.Equals(expected, actual))
            {
                throw new CheckException(what + ": expected " + Show(expected) + " but got " + Show(actual));
            }
        }

        static string Show(object o)
        {
            if (o == null) return "null";
            string s = o as string;
            if (s == null) return o.ToString();
            return "\"" + s.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";
        }

        static void PointSettingsAt(string path)
        {
            FieldInfo f = typeof(AppSettings).GetField("_resolvedPath", BindingFlags.Static | BindingFlags.NonPublic);
            if (f == null) throw new InvalidOperationException("AppSettings._resolvedPath has gone; the tests would write to the real settings file.");
            f.SetValue(null, path);
        }

        /// <summary>The plain bool and int settings, which is nearly all of them.</summary>
        static List<FieldInfo> ValueFields()
        {
            List<FieldInfo> list = new List<FieldInfo>();
            foreach (FieldInfo f in typeof(AppSettings).GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                if (f.FieldType == typeof(bool) || f.FieldType == typeof(int)) list.Add(f);
            }
            return list;
        }

        /// <summary>Settings in which every value differs from its default and is still valid.</summary>
        static AppSettings Unusual()
        {
            AppSettings s = new AppSettings();
            foreach (FieldInfo f in ValueFields())
            {
                if (f.FieldType == typeof(bool)) f.SetValue(s, !(bool)f.GetValue(s));
                else f.SetValue(s, (int)f.GetValue(s) + 1);
            }

            s.TypeHotkey = new Hotkey(Keys.F5, true, false, true, false);
            s.AbortHotkey = new Hotkey(Keys.F6, true, true, false, false);
            s.SettingsHotkey = new Hotkey(Keys.F7, false, true, false, true);
            s.QuitHotkey = new Hotkey(Keys.F8, true, true, true, false);
            return s;
        }

        static void SameSettings(AppSettings expected, AppSettings actual, string where)
        {
            foreach (FieldInfo f in ValueFields())
            {
                Same(f.GetValue(expected), f.GetValue(actual), where + ": " + f.Name);
            }

            Same(expected.TypeHotkey.ToString(), actual.TypeHotkey.ToString(), where + ": TypeHotkey");
            Same(expected.AbortHotkey.ToString(), actual.AbortHotkey.ToString(), where + ": AbortHotkey");
            Same(expected.SettingsHotkey.ToString(), actual.SettingsHotkey.ToString(), where + ": SettingsHotkey");
            Same(expected.QuitHotkey.ToString(), actual.QuitHotkey.ToString(), where + ": QuitHotkey");
        }

        // ---- the engine --------------------------------------------------------

        static void Pause(PauseKind expected, string text, int at, bool lineBreaksTyped)
        {
            Same(expected, TypingEngine.PauseKindAt(text, at, lineBreaksTyped),
                 "before index " + at + " of " + Show(text));
        }

        static void PausePlacement()
        {
            // After the comma and its space, not between them.
            Pause(PauseKind.None, "one, two", 4, true);
            Pause(PauseKind.Clause, "one, two", 5, true);
            Pause(PauseKind.Clause, "one;  two", 6, true);
            Pause(PauseKind.Clause, "key: value", 5, true);

            Pause(PauseKind.Sentence, "End. Next", 5, true);
            Pause(PauseKind.Sentence, "What? Next", 6, true);
            Pause(PauseKind.Sentence, "Stop! Next", 6, true);

            // The start of a line, once, however many breaks and however much indentation.
            Pause(PauseKind.LineBreak, "one\ntwo", 4, true);
            Pause(PauseKind.LineBreak, "one\r\ntwo", 5, true);
            Pause(PauseKind.None, "one\r\ntwo", 4, true);
            Pause(PauseKind.LineBreak, "one\r\n\r\n    two", 11, true);
            Pause(PauseKind.None, "one\r\n\r\n    two", 7, true);
            Pause(PauseKind.LineBreak, "one.\ntwo", 5, true);

            // Punctuation with nothing after it is not a break.
            Pause(PauseKind.None, "3.14", 2, true);
            Pause(PauseKind.None, "example.com", 8, true);
            Pause(PauseKind.None, "C:\\temp", 2, true);
            Pause(PauseKind.None, "1,000", 2, true);

            // A closing quote or bracket does not hide the punctuation before it.
            Pause(PauseKind.Clause, "\"Like this,\" she", 13, true);
            Pause(PauseKind.Sentence, "(done.) Next", 8, true);

            // Ordinary words, and the two ends of the text.
            Pause(PauseKind.None, "one two", 4, true);
            Pause(PauseKind.None, "one, two", 0, true);
            Pause(PauseKind.None, "one, two", 8, true);
            Pause(PauseKind.None, "", 0, true);

            // A line break that is being skipped is not a new line in the target, though
            // the full stop before it is still the end of a sentence.
            Pause(PauseKind.None, "one\ntwo", 4, false);
            Pause(PauseKind.Sentence, "one.\ntwo", 5, false);
        }

        static void ControlCharacters()
        {
            IntPtr layout = NativeMethods.GetKeyboardLayout(0);
            ushort vk;
            bool shift;

            // Windows itself maps these to Tab, Enter, Backspace and Esc.
            foreach (char c in new char[] { '\t', '\r', '\n', '\b', (char)27, (char)0, (char)127 })
            {
                Check(!TypingEngine.TryMapToKey(c, layout, out vk, out shift),
                      "character " + (int)c + " was mapped to virtual key " + vk);
            }

            // Only meaningful on a layout that has these letters, which is most of them.
            if (TypingEngine.TryMapToKey('a', layout, out vk, out shift))
            {
                Check(!shift, "'a' should not need Shift");
                ushort upper;
                Check(TypingEngine.TryMapToKey('A', layout, out upper, out shift), "'A' should map to a key");
                Check(shift, "'A' should need Shift");
                Same(vk, upper, "'a' and 'A' are the same key");
            }
        }

        // ---- settings ----------------------------------------------------------

        static void Defaults()
        {
            AppSettings s = new AppSettings();
            Check(s.ThinkPauses, "ThinkPauses should default to on");
            Same(1000, s.ThinkPauseMinMs, "ThinkPauseMinMs");
            Same(3000, s.ThinkPauseMaxMs, "ThinkPauseMaxMs");
            Check(s.ClearClipboardWhenDone, "ClearClipboardWhenDone should default to on");
            Check(s.HumanRhythm, "HumanRhythm should default to on");
            Check(!s.MakeMistakes, "MakeMistakes should default to off");
            Same(80, s.MinKeyDelayMs, "MinKeyDelayMs");
            Same(120, s.MaxKeyDelayMs, "MaxKeyDelayMs");

            // Normalising the defaults must change nothing.
            AppSettings n = new AppSettings();
            n.Normalize();
            SameSettings(s, n, "Normalize on defaults");
            Check(n.HotkeyWarning == null, "defaults should need no hotkey repair");
        }

        static void CloneAndCopy()
        {
            AppSettings s = Unusual();

            SameSettings(s, s.Clone(), "Clone");

            AppSettings copy = new AppSettings();
            copy.CopyFrom(s);
            SameSettings(s, copy, "CopyFrom");
        }

        static void SaveAndLoad()
        {
            AppSettings s = Unusual();
            s.Normalize();
            SameSettings(Unusual(), s, "Normalize on valid settings");

            Check(s.Save(), "Save failed for " + AppSettings.SettingsPath);
            SameSettings(s, AppSettings.Load(), "Save then Load");

            // And back again, so a value that only survives in one direction shows up.
            AppSettings d = new AppSettings();
            d.FirstRun = false;     // a file that exists is by definition not a first run
            Check(d.Save(), "Save failed for " + AppSettings.SettingsPath);
            SameSettings(d, AppSettings.Load(), "Save then Load, defaults");
        }

        static void OldFile()
        {
            // Exactly what 1.0 wrote, with a hotkey changed from the default.
            string[] lines =
            {
                "# Auto Typer settings",
                "TypeHotkey = Alt+V",
                "AbortHotkey = Ctrl+Alt+X",
                "SettingsHotkey = Ctrl+Alt+S",
                "QuitHotkey = Ctrl+Alt+Q",
                "StartDelayMs = 900",
                "MinKeyDelayMs = 80",
                "MaxKeyDelayMs = 120",
                "KeyHoldMinMs = 30",
                "KeyHoldMaxMs = 75",
                "UseRealKeys = true",
                "HumanRhythm = true",
                "MakeMistakes = false",
                "NewlineAsEnter = true",
                "TabAsTab = true",
                "StripTrailingNewline = true",
                "StopOnFocusChange = true",
                "StopOnMouseClick = false",
                "ShowTrayIcon = true",
                "ShowNotifications = true",
                "FirstRun = false"
            };
            File.WriteAllLines(AppSettings.SettingsPath, lines, new UTF8Encoding(false));

            AppSettings s = AppSettings.Load();
            Same("Alt+V", s.TypeHotkey.ToString(), "TypeHotkey");
            Same(900, s.StartDelayMs, "StartDelayMs");
            Check(!s.StopOnMouseClick, "StopOnMouseClick should have been read as off");
            Check(!s.FirstRun, "FirstRun should have been read as off");

            Check(s.ThinkPauses, "ThinkPauses should fall back to on");
            Same(1000, s.ThinkPauseMinMs, "ThinkPauseMinMs");
            Same(3000, s.ThinkPauseMaxMs, "ThinkPauseMaxMs");
            Check(s.ClearClipboardWhenDone, "ClearClipboardWhenDone should fall back to on");

            // The key from before movement stopped counting is still honoured.
            File.WriteAllLines(AppSettings.SettingsPath, new string[] { "StopOnMouse = false" }, new UTF8Encoding(false));
            Check(!AppSettings.Load().StopOnMouseClick, "the old StopOnMouse key should still be read");
        }

        static void Clamping()
        {
            AppSettings s = new AppSettings();
            s.ThinkPauseMinMs = -5;
            s.ThinkPauseMaxMs = 999999;
            s.Normalize();
            Same(0, s.ThinkPauseMinMs, "ThinkPauseMinMs below range");
            Same(60000, s.ThinkPauseMaxMs, "ThinkPauseMaxMs above range");

            s.ThinkPauseMinMs = 4000;
            s.ThinkPauseMaxMs = 2000;
            s.Normalize();
            Same(4000, s.ThinkPauseMaxMs, "ThinkPauseMaxMs below the minimum");

            s.MinKeyDelayMs = 300;
            s.MaxKeyDelayMs = 100;
            s.KeyHoldMinMs = 0;
            s.KeyHoldMaxMs = 9999;
            s.Normalize();
            Same(300, s.MaxKeyDelayMs, "MaxKeyDelayMs below the minimum");
            Same(1, s.KeyHoldMinMs, "KeyHoldMinMs below range");
            Same(500, s.KeyHoldMaxMs, "KeyHoldMaxMs above range");
        }

        static void Hotkeys()
        {
            Hotkey fallback = new Hotkey(Keys.V, true, true, false, false);

            foreach (string text in new string[] { "Ctrl+Alt+V", "Alt+V", "Ctrl+Shift+T", "Alt+Win+F7", "Ctrl+Alt+/", "Ctrl+5", "Ctrl+Alt+Enter" })
            {
                Same(text, Hotkey.Parse(text, null).ToString(), "round trip");
            }

            Check(object.ReferenceEquals(fallback, Hotkey.Parse("Ctrl+NoSuchKey", fallback)), "an unknown key should give the fallback");
            Check(object.ReferenceEquals(fallback, Hotkey.Parse("V", fallback)), "a bare key should give the fallback");

            Check(Hotkey.Parse("Shift+T", null).TriggeredByTyping, "Shift+T is typed by the engine itself");
            Check(!Hotkey.Parse("Ctrl+Shift+T", null).TriggeredByTyping, "Ctrl+Shift+T is safe");

            AppSettings s = new AppSettings();
            s.AbortHotkey = Hotkey.Parse("Shift+T", null);
            s.Normalize();
            Same("Ctrl+Alt+X", s.AbortHotkey.ToString(), "a Shift-only stop hotkey");
            Check(s.HotkeyWarning != null, "the repair should be reported");
        }

        // ---- the settings dialog -------------------------------------------------

        static T Field<T>(object owner, string name) where T : class
        {
            FieldInfo f = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (f == null) throw new CheckException("no field " + name + " on " + owner.GetType().Name);
            T value = f.GetValue(owner) as T;
            if (value == null) throw new CheckException(name + " is not a " + typeof(T).Name);
            return value;
        }

        static void DialogFits()
        {
            using (SettingsForm form = new SettingsForm(new AppSettings()))
            {
                // 1366 x 768 less a taskbar is the smallest desktop still in real use, and
                // a VM console or remote session is often no bigger.
                Check(form.Height <= 720, "the dialog is " + form.Height + " px tall");
                Check(form.Width <= 1024, "the dialog is " + form.Width + " px wide");

                // Nothing may hang out of the group that holds it, or out of the form.
                foreach (Control group in form.Controls)
                {
                    Check(group.Right <= form.ClientSize.Width && group.Bottom <= form.ClientSize.Height,
                          group.GetType().Name + " \"" + group.Text + "\" runs outside the dialog");

                    foreach (Control c in group.Controls)
                    {
                        Check(c.Right <= group.ClientSize.Width && c.Bottom <= group.ClientSize.Height,
                              "\"" + c.Text + "\" runs outside the " + group.Text + " group");
                    }
                }
            }
        }

        static void DialogRoundTrip()
        {
            AppSettings s = Unusual();

            using (SettingsForm form = new SettingsForm(s))
            {
                MethodInfo save = typeof(SettingsForm).GetMethod("OnSave", BindingFlags.Instance | BindingFlags.NonPublic);
                save.Invoke(form, new object[] { null, EventArgs.Empty });

                Same(DialogResult.OK, form.DialogResult, "the dialog should have accepted these settings");
                SameSettings(s, form.Result, "through the dialog");
            }
        }

        static void DialogDependencies()
        {
            using (SettingsForm form = new SettingsForm(new AppSettings()))
            {
                CheckBox rhythm = Field<CheckBox>(form, "_humanRhythm");
                CheckBox think = Field<CheckBox>(form, "_thinkPauses");
                NumericUpDown minHold = Field<NumericUpDown>(form, "_minHold");
                NumericUpDown maxHold = Field<NumericUpDown>(form, "_maxHold");
                NumericUpDown minThink = Field<NumericUpDown>(form, "_minThink");
                NumericUpDown maxThink = Field<NumericUpDown>(form, "_maxThink");

                // Defaults: rhythm on, pauses on.
                Check(!minHold.Enabled && !maxHold.Enabled, "hold range should be greyed out while the rhythm is on");
                Check(think.Enabled && minThink.Enabled && maxThink.Enabled, "pause settings should be live while the rhythm is on");

                think.Checked = false;
                Check(think.Enabled && !minThink.Enabled && !maxThink.Enabled, "pause range should grey out with pauses off");

                think.Checked = true;
                rhythm.Checked = false;
                Check(minHold.Enabled && maxHold.Enabled, "hold range should be live while the rhythm is off");
                Check(!think.Enabled && !minThink.Enabled && !maxThink.Enabled, "pause settings should grey out while the rhythm is off");

                // Either end of a range drags the other with it.
                minThink.Value = 5000;
                Same(5000m, maxThink.Value, "raising the shortest pause past the longest");
                maxThink.Value = 700;
                Same(700m, minThink.Value, "lowering the longest pause past the shortest");
            }
        }

        static void Screenshot(string path)
        {
            using (SettingsForm form = new SettingsForm(new AppSettings()))
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-4000, -4000);
                form.Show();
                Application.DoEvents();

                using (Bitmap bmp = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                    bmp.Save(path, ImageFormat.Png);
                }

                form.Close();
            }
        }

        // ---- version -------------------------------------------------------------

        static void Version()
        {
            Assembly asm = typeof(AppSettings).Assembly;
            string assemblyVersion = asm.GetName().Version.ToString();

            object[] file = asm.GetCustomAttributes(typeof(AssemblyFileVersionAttribute), false);
            Check(file.Length == 1, "no AssemblyFileVersion");
            Same(assemblyVersion, ((AssemblyFileVersionAttribute)file[0]).Version, "AssemblyFileVersion");

            object[] info = asm.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);
            Check(info.Length == 1, "no AssemblyInformationalVersion");
            string informational = ((AssemblyInformationalVersionAttribute)info[0]).InformationalVersion;
            Check(assemblyVersion.StartsWith(informational + ".", StringComparison.Ordinal) || assemblyVersion == informational,
                  "AssemblyInformationalVersion " + informational + " does not match " + assemblyVersion);
        }
    }

    /// <summary>
    /// Tests that inject real keystrokes, so they need the desktop to themselves for about
    /// half a minute and are only run on request. They open their own window, check it is
    /// in front before every run, and rely on the engine's own stop-on-focus-change and
    /// stop-on-click to keep stray input out of anything else.
    /// </summary>
    internal static class Live
    {
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

        static Form _form;
        static TextBox _first;
        static TextBox _second;
        static readonly Stopwatch _clock = new Stopwatch();
        static readonly List<double> _times = new List<double>();
        static readonly List<int> _lengths = new List<int>();

        sealed class Outcome
        {
            public volatile bool Done;
            public StopReason Reason;
        }

        public static void RunAll(string appExe)
        {
            string savedText = null;
            bool clipboardIsOurs = false;

            try
            {
                Open();

                TestProgram.Run("live: text arrives exactly as given", Exact);
                TestProgram.Run("live: pauses happen, and only at the start of a line", PausesAtLineStarts);
                TestProgram.Run("live: no pauses with the option off", NoPausesWhenOff);
                TestProgram.Run("live: no pauses with the measured rhythm off", NoPausesWithoutRhythm);
                TestProgram.Run("live: a pause ends at once when the run is stopped", PauseIsInterruptible);
                TestProgram.Run("live: Tab off types a tab and leaves the focus where it is", TabOff);
                TestProgram.Run("live: Tab on moves to the next field", TabOn);
                TestProgram.Run("live: Enter off leaves line breaks out", EnterOff);

                // From here on the clipboard is written to, so keep what is on it. Only
                // plain text can be put back faithfully; anything else is left well alone.
                IDataObject data = Clipboard.GetDataObject();
                bool empty = data == null || data.GetFormats().Length == 0;
                if (empty || Clipboard.ContainsText())
                {
                    savedText = Clipboard.ContainsText() ? Clipboard.GetText(TextDataFormat.UnicodeText) : null;
                    clipboardIsOurs = true;
                }

                TestProgram.Run("live: the clipboard is cleared only while it still holds the typed text",
                    delegate { Need(clipboardIsOurs); ClearIfUnchanged(); });
                TestProgram.Run("live: the real app types the clipboard, then clears it",
                    delegate { Need(clipboardIsOurs); AppClearsWhenDone(appExe); });
                TestProgram.Run("live: the real app keeps the clipboard when the run is stopped",
                    delegate { Need(clipboardIsOurs); AppKeepsWhenStopped(appExe); });
            }
            finally
            {
                StopApp();

                if (clipboardIsOurs)
                {
                    try
                    {
                        if (string.IsNullOrEmpty(savedText)) Clipboard.Clear();
                        else Clipboard.SetText(savedText, TextDataFormat.UnicodeText);
                    }
                    catch (Exception) { }
                }

                if (_form != null) _form.Dispose();
            }
        }

        static void Need(bool clipboardIsOurs)
        {
            if (!clipboardIsOurs)
            {
                throw new TestProgram.SkipException("the clipboard holds something that is not plain text, and this test would destroy it");
            }
        }

        // ---- the target window ---------------------------------------------------

        static void Open()
        {
            _form = new Form();
            _form.Text = "Auto Typer live test - please do not touch";
            _form.StartPosition = FormStartPosition.CenterScreen;
            _form.ClientSize = new Size(560, 300);
            _form.TopMost = true;

            _first = new TextBox();
            _first.Multiline = true;
            _first.AcceptsReturn = true;
            _first.AcceptsTab = false;          // so that a real Tab key moves on
            _first.ScrollBars = ScrollBars.Vertical;
            _first.Location = new Point(10, 10);
            _first.Size = new Size(540, 240);
            _first.TabIndex = 0;
            _first.TextChanged += delegate
            {
                _times.Add(_clock.Elapsed.TotalMilliseconds);
                _lengths.Add(_first.TextLength);
            };

            _second = new TextBox();
            _second.Location = new Point(10, 262);
            _second.Size = new Size(540, 24);
            _second.TabIndex = 1;

            _form.Controls.Add(_first);
            _form.Controls.Add(_second);
            _form.Show();
            Pump(200);
        }

        static void Pump(int ms)
        {
            Stopwatch sw = Stopwatch.StartNew();
            do
            {
                Application.DoEvents();
                Thread.Sleep(2);
            }
            while (sw.ElapsedMilliseconds < ms);
        }

        static bool InFront()
        {
            return NativeMethods.GetForegroundWindow() == _form.Handle && _first.Focused;
        }

        /// <summary>
        /// Puts the test window in front with the first box focused, or skips the test.
        /// Windows only lets the foreground process hand the foreground on, so this
        /// borrows the input queue of whichever thread has it.
        /// </summary>
        static void Reset()
        {
            _first.Clear();
            _second.Clear();

            for (int attempt = 0; attempt < 25 && !InFront(); attempt++)
            {
                IntPtr front = NativeMethods.GetForegroundWindow();
                uint pid;
                uint other = NativeMethods.GetWindowThreadProcessId(front, out pid);
                uint me = GetCurrentThreadId();

                bool attached = other != 0 && other != me && AttachThreadInput(me, other, true);
                BringWindowToTop(_form.Handle);
                SetForegroundWindow(_form.Handle);
                if (attached) AttachThreadInput(me, other, false);

                _form.Activate();
                _first.Focus();
                Pump(80);
            }

            if (!InFront())
            {
                throw new TestProgram.SkipException("could not bring the test window to the front; nothing was typed");
            }

            Pump(120);
            _times.Clear();
            _lengths.Clear();
            _clock.Restart();
        }

        /// <summary>Fast, and with every safety net on, so a stray click ends the run.</summary>
        static AppSettings Quick()
        {
            AppSettings s = new AppSettings();
            s.StartDelayMs = 0;
            s.MinKeyDelayMs = 30;
            s.MaxKeyDelayMs = 40;
            s.ThinkPauses = false;
            s.MakeMistakes = false;
            s.StopOnFocusChange = true;
            s.StopOnMouseClick = true;
            return s;
        }

        static StopReason Type(string text, AppSettings s, int timeoutMs)
        {
            return Type(text, s, timeoutMs, null);
        }

        /// <summary>
        /// Runs the engine against the test window. <paramref name="whileRunning"/> is
        /// called on every turn of the message loop and may stop the run.
        /// </summary>
        static StopReason Type(string text, AppSettings s, int timeoutMs, Action<TypingEngine> whileRunning)
        {
            Reset();

            Outcome outcome = new Outcome();
            TypingEngine engine = new TypingEngine();
            engine.Stopped += delegate(StopReason reason, int typed, int total)
            {
                outcome.Reason = reason;
                outcome.Done = true;
            };

            TestProgram.Check(engine.Start(text, s), "the engine refused to start");

            Stopwatch sw = Stopwatch.StartNew();
            while (!outcome.Done)
            {
                Application.DoEvents();
                Thread.Sleep(1);
                if (whileRunning != null) whileRunning(engine);

                if (sw.ElapsedMilliseconds > timeoutMs)
                {
                    engine.Abort();
                    while (!outcome.Done) Thread.Sleep(5);
                    throw new InvalidOperationException("the run did not finish within " + timeoutMs + " ms");
                }
            }

            Pump(250);      // let the last keystrokes be delivered
            return outcome.Reason;
        }

        static void Completed(StopReason reason)
        {
            if (reason == StopReason.Completed) return;

            if (reason == StopReason.MouseClicked || reason == StopReason.FocusLost)
            {
                throw new InvalidOperationException("interrupted (" + reason + "): the mouse or another window got in the way. Run it again, hands off.");
            }
            throw new InvalidOperationException("the run ended with " + reason);
        }

        /// <summary>Gaps between changes to the first box at least this long, as "length before" values.</summary>
        static List<int> LongGaps(double atLeastMs, out double longest)
        {
            List<int> where = new List<int>();
            longest = 0;

            for (int i = 1; i < _times.Count; i++)
            {
                double gap = _times[i] - _times[i - 1];
                if (gap > longest) longest = gap;
                if (gap >= atLeastMs) where.Add(_lengths[i - 1]);
            }

            return where;
        }

        // ---- engine scenarios ------------------------------------------------------

        static void Exact()
        {
            string text = "Hello, World. It types (really)!\r\nSecond line: 42 % done?\r\n\r\nLast.";
            Completed(Type(text, Quick(), 30000));
            TestProgram.Same(text, _first.Text, "the first box");
            TestProgram.Same("", _second.Text, "the second box");
        }

        const string Line = "abcd";
        const int Lines = 14;

        static string ManyLines()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Lines; i++)
            {
                if (i > 0) sb.Append("\r\n");
                sb.Append(Line);
            }
            return sb.ToString();
        }

        static void PausesAtLineStarts()
        {
            AppSettings s = Quick();
            s.ThinkPauses = true;
            s.ThinkPauseMinMs = 600;
            s.ThinkPauseMaxMs = 800;

            string text = ManyLines();
            Completed(Type(text, s, 60000));
            TestProgram.Same(text, _first.Text, "the first box");

            // At this speed no ordinary gap comes near 450 ms, so anything that long is a
            // pause. Thirteen line starts at 60% each: the chance of none is 7 in a million.
            double longest;
            List<int> gaps = LongGaps(450, out longest);
            TestProgram.Check(gaps.Count >= 1, "no pause was taken at any of " + (Lines - 1) + " line starts (longest gap " + longest.ToString("0") + " ms)");
            TestProgram.Check(gaps.Count <= Lines - 1, gaps.Count + " pauses for " + (Lines - 1) + " line starts");

            int perLine = Line.Length + 2;
            foreach (int before in gaps)
            {
                TestProgram.Check(before % perLine == 0, "a pause fell mid-line, after " + before + " characters");
            }

            TestProgram.Check(longest < 800 + 400, "a pause lasted " + longest.ToString("0") + " ms against a limit of 800");
            Console.WriteLine("        ({0} pauses in {1} line starts, longest {2:0} ms)", gaps.Count, Lines - 1, longest);
        }

        static void NoPausesWhenOff()
        {
            AppSettings s = Quick();
            s.ThinkPauses = false;
            s.ThinkPauseMinMs = 600;
            s.ThinkPauseMaxMs = 800;

            Completed(Type(ManyLines(), s, 30000));

            double longest;
            TestProgram.Check(LongGaps(450, out longest).Count == 0, "a gap of " + longest.ToString("0") + " ms with pauses off");
        }

        static void NoPausesWithoutRhythm()
        {
            AppSettings s = Quick();
            s.HumanRhythm = false;
            s.ThinkPauses = true;
            s.ThinkPauseMinMs = 600;
            s.ThinkPauseMaxMs = 800;

            Completed(Type(ManyLines(), s, 30000));

            double longest;
            TestProgram.Check(LongGaps(450, out longest).Count == 0, "a gap of " + longest.ToString("0") + " ms with the measured rhythm off");
        }

        static void PauseIsInterruptible()
        {
            AppSettings s = Quick();
            s.ThinkPauses = true;
            s.ThinkPauseMinMs = 20000;      // long enough that only a stop can end it
            s.ThinkPauseMaxMs = 20000;

            double stoppedAt = -1;
            Stopwatch quiet = new Stopwatch();
            int seen = 0;

            StopReason reason = Type(ManyLines(), s, 60000, delegate(TypingEngine engine)
            {
                if (stoppedAt >= 0) return;

                if (_first.TextLength != seen)
                {
                    seen = _first.TextLength;
                    quiet.Restart();
                }
                else if (seen > 0 && quiet.ElapsedMilliseconds > 1200)
                {
                    // Nothing typed for over a second: the engine is in a pause.
                    stoppedAt = _clock.Elapsed.TotalMilliseconds;
                    engine.Abort();
                }
            });

            TestProgram.Check(stoppedAt >= 0, "no pause was ever taken, so there was nothing to interrupt");
            TestProgram.Same(StopReason.Aborted, reason, "how the run ended");

            // Type() waits 250 ms after the engine reports back before returning.
            double took = _clock.Elapsed.TotalMilliseconds - stoppedAt - 250;
            TestProgram.Check(took < 300, "the run took " + took.ToString("0") + " ms to stop out of a pause");
            TestProgram.Check(_first.TextLength < ManyLines().Length, "the whole text was typed in spite of the stop");
        }

        static void TabOff()
        {
            AppSettings s = Quick();
            s.TabAsTab = false;

            Completed(Type("ab\tcd", s, 15000));
            TestProgram.Check(_first.Focused, "the focus left the first box");
            TestProgram.Same("ab\tcd", _first.Text, "the first box");
            TestProgram.Same("", _second.Text, "the second box");
        }

        static void TabOn()
        {
            AppSettings s = Quick();
            s.TabAsTab = true;

            Completed(Type("ab\tcd", s, 15000));
            TestProgram.Same("ab", _first.Text, "the first box");
            TestProgram.Same("cd", _second.Text, "the second box");
        }

        static void EnterOff()
        {
            AppSettings s = Quick();
            s.NewlineAsEnter = false;

            Completed(Type("one\r\ntwo\nthree", s, 15000));
            TestProgram.Same("onetwothree", _first.Text, "the first box");
        }

        // ---- the clipboard ---------------------------------------------------------

        static void ClearIfUnchanged()
        {
            Clipboard.SetText("auto typer test A", TextDataFormat.UnicodeText);
            TestProgram.Check(TrayApp.ClearClipboardIfUnchanged("auto typer test A"), "the clipboard still held the text but was not cleared");
            TestProgram.Check(!Clipboard.ContainsText(), "the clipboard still has text after being cleared");

            Clipboard.SetText("auto typer test B", TextDataFormat.UnicodeText);
            TestProgram.Check(!TrayApp.ClearClipboardIfUnchanged("auto typer test A"), "the clipboard held something else and was cleared anyway");
            TestProgram.Same("auto typer test B", Clipboard.GetText(TextDataFormat.UnicodeText), "the clipboard");

            TestProgram.Check(!TrayApp.ClearClipboardIfUnchanged(null), "nothing was typed, so nothing should be cleared");
            TestProgram.Same("auto typer test B", Clipboard.GetText(TextDataFormat.UnicodeText), "the clipboard");
        }

        // ---- the real application ----------------------------------------------------

        static Process _app;
        static string _appDir;

        const ushort VK_F9 = 0x78, VK_F10 = 0x79, VK_F12 = 0x7B;

        /// <summary>
        /// Starts a private copy of the built exe with its own settings file beside it,
        /// hidden from the tray and bound to hotkeys nothing else is likely to own.
        /// </summary>
        static void StartApp(string appExe)
        {
            if (_app != null && !_app.HasExited) return;

            if (appExe == null || !File.Exists(appExe))
            {
                throw new TestProgram.SkipException("no built AutoTyper.exe was given (--app <path>)");
            }
            if (Process.GetProcessesByName("AutoTyper").Length > 0)
            {
                throw new TestProgram.SkipException("Auto Typer is already running on this desktop, and it allows only one instance");
            }

            _appDir = Path.Combine(Path.GetTempPath(), "autotyper-live-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_appDir);
            string exe = Path.Combine(_appDir, "AutoTyper.exe");
            File.Copy(appExe, exe);

            File.WriteAllLines(Path.Combine(_appDir, "autotyper.ini"), new string[]
            {
                "TypeHotkey = Ctrl+Alt+Shift+F9",
                "AbortHotkey = Ctrl+Alt+Shift+F10",
                "SettingsHotkey = Ctrl+Alt+Shift+F11",
                "QuitHotkey = Ctrl+Alt+Shift+F12",
                "StartDelayMs = 300",
                "MinKeyDelayMs = 30",
                "MaxKeyDelayMs = 40",
                "ThinkPauses = false",
                "ClearClipboardWhenDone = true",
                "ShowTrayIcon = false",
                "ShowNotifications = false",
                "FirstRun = false"
            }, new UTF8Encoding(false));

            _app = Process.Start(exe);
            Pump(1500);

            if (_app.HasExited) throw new InvalidOperationException("the app exited straight away with code " + _app.ExitCode);
        }

        static void StopApp()
        {
            try
            {
                if (_app != null && !_app.HasExited)
                {
                    Chord(VK_F12);
                    if (!_app.WaitForExit(3000)) _app.Kill();
                }
            }
            catch (Exception) { }

            try
            {
                if (_appDir != null) Directory.Delete(_appDir, true);
            }
            catch (Exception) { }

            _app = null;
        }

        static NativeMethods.INPUT Key(ushort vk, bool up)
        {
            NativeMethods.INPUT input = new NativeMethods.INPUT();
            input.type = NativeMethods.INPUT_KEYBOARD;
            input.U.ki.wVk = vk;
            input.U.ki.wScan = (ushort)NativeMethods.MapVirtualKey(vk, 0);
            input.U.ki.dwFlags = up ? NativeMethods.KEYEVENTF_KEYUP : 0;
            return input;
        }

        /// <summary>Presses Ctrl+Alt+Shift+key, the way the hotkeys above are bound.</summary>
        static void Chord(ushort vk)
        {
            const ushort ctrl = NativeMethods.VK_LCONTROL, alt = 0xA4, shift = NativeMethods.VK_LSHIFT;

            NativeMethods.INPUT[] inputs =
            {
                Key(ctrl, false), Key(alt, false), Key(shift, false),
                Key(vk, false), Key(vk, true),
                Key(shift, true), Key(alt, true), Key(ctrl, true)
            };
            NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
        }

        static bool WaitFor(Func<bool> condition, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (condition()) return true;
                Pump(20);
            }
            return condition();
        }

        static string ClipboardText()
        {
            try { return Clipboard.ContainsText() ? Clipboard.GetText(TextDataFormat.UnicodeText) : null; }
            catch (ExternalException) { return "<clipboard busy>"; }
        }

        static void AppClearsWhenDone(string appExe)
        {
            StartApp(appExe);
            Reset();

            // The trailing break is stripped before typing, so what is typed and what
            // was copied differ. The clipboard must be recognised all the same.
            string typed = "Clipboard run: 12 words, one line.";
            Clipboard.SetText(typed + "\r\n", TextDataFormat.UnicodeText);

            Chord(VK_F9);

            TestProgram.Check(WaitFor(delegate { return _first.Text == typed; }, 20000),
                              "the app typed \"" + _first.Text + "\"");
            TestProgram.Check(WaitFor(delegate { return ClipboardText() == null; }, 3000),
                              "the clipboard still holds \"" + ClipboardText() + "\" after a completed run");
        }

        static void AppKeepsWhenStopped(string appExe)
        {
            StartApp(appExe);
            Reset();

            string text = new string('x', 40) + " " + new string('y', 40) + " " + new string('z', 40) + " " + new string('w', 200);
            Clipboard.SetText(text, TextDataFormat.UnicodeText);

            Chord(VK_F9);
            TestProgram.Check(WaitFor(delegate { return _first.TextLength >= 15; }, 20000), "the app never started typing");

            Chord(VK_F10);

            // Stopped means the text has stopped growing.
            int length = -1;
            TestProgram.Check(WaitFor(delegate
            {
                int now = _first.TextLength;
                bool still = now == length;
                length = now;
                Pump(400);
                return still;
            }, 8000), "the app kept typing after the stop hotkey");

            TestProgram.Check(_first.TextLength < text.Length, "the whole text was typed before the stop took effect");
            Pump(500);
            TestProgram.Same(text, ClipboardText(), "the clipboard after a stopped run");
        }
    }
}
