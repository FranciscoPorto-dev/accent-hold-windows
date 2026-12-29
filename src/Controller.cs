using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AccentHold
{
    internal sealed class Controller : IDisposable
    {
        private readonly Picker picker;
        private readonly Bubble bubble = new Bubble();
        private readonly Timer timer = new Timer { Interval = 16 };
        private readonly Windows.Hook keyboard, mouse;
        private IntPtr keyboardHook, mouseHook;
        private Target target;
        private Task<Rectangle> caretLookup;
        private bool requestedCaret;
        private readonly bool capsLayer;
        private bool capsHeld;
        private readonly Dictionary<Keys, Keys> arrows = new Dictionary<Keys, Keys>();
        private readonly HashSet<string> excluded;
        private uint lastProcess;
        private bool excludedProcess;
        public bool Enabled { get; private set; }
        internal IntPtr PopupHandle { get { return bubble.Handle; } }
        public event Action InputFailed;

        public Controller(uint delay, bool layer, string exclusions)
        {
            picker = new Picker(delay);
            capsLayer = layer;
            excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in exclusions.Split(';'))
                if (name.Trim().Length != 0) excluded.Add(name.Trim());
            keyboard = Keyboard;
            mouse = Mouse;
            timer.Tick += Tick;
            bubble.Pick += Click;
        }

        public void Enable(bool value)
        {
            if (value == Enabled) return;
            if (value)
            {
                keyboardHook = Windows.Install(13, keyboard); // WH_KEYBOARD_LL
                try { mouseHook = Windows.Install(14, mouse); } // WH_MOUSE_LL
                catch { Windows.UnhookWindowsHookEx(keyboardHook); throw; }
            }
            else
            {
                Windows.UnhookWindowsHookEx(keyboardHook);
                Windows.UnhookWindowsHookEx(mouseHook);
                foreach (Keys arrow in arrows.Values) Windows.Arrow(arrow, true);
                arrows.Clear();
                capsHeld = false;
                picker.Reset();
                timer.Stop();
                bubble.Hide();
            }
            Enabled = value;
        }

        private bool Excluded(uint pid)
        {
            if (pid != lastProcess)
            {
                lastProcess = pid;
                excludedProcess = true;
                try
                {
                    using (var process = Process.GetProcessById((int)pid))
                        excludedProcess = excluded.Contains(process.ProcessName + ".exe");
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
            return excludedProcess;
        }

        private IntPtr Mouse(int code, IntPtr message, IntPtr data)
        {
            if (code >= 0 && picker.Active)
            {
                switch ((int)message)
                {
                    case 0x201: // left button
                        Point point = (Point)Marshal.PtrToStructure(data, typeof(Point));
                        if (bubble.Hit(point) < 0) picker.Cancel();
                        break;
                    case 0x204: case 0x207: case 0x20B: // other buttons
                    case 0x20A: case 0x20E: // scroll
                        picker.Cancel();
                        break;
                }
            }
            return Windows.CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        private IntPtr Keyboard(int code, IntPtr message, IntPtr data)
        {
            if (code >= 0)
            {
                var key = (Windows.KeyboardEvent)Marshal.PtrToStructure(data, typeof(Windows.KeyboardEvent));
                if ((key.Flags & 0x10) == 0 && HandleKey(key)) return (IntPtr)1;
            }
            return Windows.CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        private static Keys ArrowFor(Keys key)
        {
            switch (key)
            {
                case Keys.W: return Keys.Up;
                case Keys.A: return Keys.Left;
                case Keys.S: return Keys.Down;
                case Keys.D: return Keys.Right;
                default: return Keys.None;
            }
        }

        internal bool HandleKey(Windows.KeyboardEvent input)
        {
            Keys key = input.Key;
            bool up = (input.Flags & 0x80) != 0;
            Keys arrow;
            if (arrows.TryGetValue(key, out arrow))
            {
                if (up) arrows.Remove(key);
                Windows.Arrow(arrow, up);
                return true;
            }
            if (up)
            {
                if (key == Keys.CapsLock && capsHeld) { capsHeld = false; return true; }
                return picker.Release(key);
            }
            if (key == Keys.LControlKey || key == Keys.RControlKey || key == Keys.LMenu ||
                key == Keys.RMenu || key == Keys.LWin || key == Keys.RWin || Windows.Shortcut())
            {
                picker.Cancel();
                return false;
            }

            var current = Target.Current();
            if (current.Window == IntPtr.Zero || Excluded(current.Process) ||
                (picker.Active && !StillHere(current)))
            {
                picker.Reset();
                return false;
            }
            if (capsLayer && key == Keys.CapsLock)
            {
                capsHeld = true;
                picker.Cancel();
                return true;
            }
            if (capsHeld && (arrow = ArrowFor(key)) != Keys.None)
            {
                picker.Cancel();
                arrows.Add(key, arrow);
                Windows.Arrow(arrow, false);
                return true;
            }

            bool shift = Windows.Down(Keys.ShiftKey);
            // The async state still describes the previous event in a low-level
            // hook. Don't turn repeats from a released shortcut into a new hold.
            char letter = Windows.Down(key) ? '\0' : Windows.Translate(input, current.Thread, shift);
            char result;
            bool swallow = picker.Press(key, letter, shift, input.Time, out result);
            if (result != '\0') Commit(result);
            if (picker.Active && !swallow && letter != '\0')
            {
                target = current;
                requestedCaret = false;
            }
            if (picker.Active && !timer.Enabled) timer.Start();
            return swallow;
        }

        private bool StillHere(Target current)
        {
            return target.SameField(current) && (picker.Options == null || target.Caret.IsEmpty ||
                current.Caret == target.Caret);
        }

        private void Tick(object sender, EventArgs args)
        {
            var current = Target.Current();
            if (!StillHere(current) || Windows.Shortcut()) picker.Cancel();
            uint now = unchecked((uint)Environment.TickCount);
            // Some browsers expose a caret only through accessibility. Never wait
            // on a foreign application from the thread that handles keyboard input.
            if (current.Caret.IsEmpty && !requestedCaret && picker.Halfway(now) &&
                (caretLookup == null || caretLookup.IsCompleted))
            {
                requestedCaret = true;
                caretLookup = Task.Run(() => Windows.AccessibleCaret(current.Focus));
            }
            picker.Tick(now);
            if (picker.Options == null)
            {
                bubble.Hide();
                if (!picker.Active) timer.Stop();
                return;
            }
            if (!bubble.Visible)
            {
                // Capture after Windows has delivered the base letter to the editor.
                target = current;
                if (current.Caret.IsEmpty && requestedCaret && caretLookup.Status == TaskStatus.RanToCompletion)
                    current.Caret = caretLookup.Result;
                bubble.Show(current, picker.Options);
            }
            bubble.Select(picker.Selection);
            bubble.CheckHover();
        }

        private void Click(int index)
        {
            if (StillHere(Target.Current())) Commit(picker.Choose(index));
            picker.Cancel();
            bubble.Hide();
        }

        private void Commit(char result)
        {
            if (result == '\0' || Windows.Shortcut()) return;
            Target current = Target.Current();
            if (!target.SameField(current) || (!target.Caret.IsEmpty && target.Caret != current.Caret)) return;
            if (!Windows.Replace(result) && InputFailed != null) InputFailed();
        }

        public void Dispose()
        {
            Enable(false);
            timer.Dispose();
            bubble.Dispose();
        }
    }
}
