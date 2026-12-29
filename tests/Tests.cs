using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AccentHold
{
    internal static class Tests
    {
        private static int checks;
        private static Picker picker;
        private static char result;

        private static void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
            checks++;
        }

        private static bool Down(Keys key, char letter = '\0', bool shift = false)
        {
            return picker.Press(key, letter, shift, 100, out result);
        }

        private static void Hold(Keys key, char letter)
        {
            picker = new Picker(380);
            Check(!Down(key, letter), "Pass initial letter");
            picker.Tick(479);
            Check(picker.Options == null, "Too early");
            Check(Down(key, letter), "Suppress repeat");
            picker.Tick(480);
            Check(picker.Options != null && picker.Selection == -1, "Show without selection");
            Check(!picker.Release(key) && picker.Active, "Keep picker after release");
        }

        private static void Logic()
        {
            string[] sets = { "aàáâäæãåā", "eèéêëēėę", "iîïíīįì", "oôöòóœøōõ", "uûüùúū",
                "cçćč", "nñń", "sßśš", "yÿ", "zžźż", "lł" };
            foreach (string set in sets)
            {
                Keys key = (Keys)char.ToUpperInvariant(set[0]);
                Hold(key, set[0]);
                Check(picker.Options == set.Substring(1), "Lowercase order");
                Hold(key, char.ToUpperInvariant(set[0]));
                Check(picker.Options == set.Substring(1).ToUpperInvariant(), "Uppercase order");
            }

            picker.Reset();
            Check(!Down(Keys.E, 'e') && !picker.Release(Keys.E), "Tap");
            picker.Tick(1000);
            Check(!picker.Active, "Tap must not open");
            Down(Keys.A, 'a');
            Check(!Down(Keys.B, 'b') && !picker.Active, "Typing cancels pending");
            Check(Down(Keys.A, 'a'), "No repeat after cancellation");
            picker.Reset();
            Down(Keys.A, 'a');
            picker.Tick(500);
            Check(Down(Keys.D2) && result == 'á' && !picker.Active, "Pick 2");
            Check(Down(Keys.D2) && result == 0 && picker.Release(Keys.D2), "Consume selector repeat and release");
            Check(Down(Keys.A, 'a') && !picker.Release(Keys.A), "No repeat after pick");

            Hold(Keys.E, 'e');
            Check(Down(Keys.D9) && result == 0 && picker.Active, "Out of range");
            Check(Down(Keys.NumPad2) && result == 'é', "Numpad");
            Hold(Keys.N, 'N');
            Check(Down(Keys.Tab, '\0', true) && picker.Selection == 1, "Shift Tab starts at end");
            Check(Down(Keys.Right) && picker.Selection == 0, "Wrap right");
            Check(Down(Keys.Left) && picker.Selection == 1, "Wrap left");
            Check(Down(Keys.Tab) && picker.Selection == 0, "Tab forward");
            Check(Down(Keys.Enter) && result == 'Ñ', "Confirm");
            Hold(Keys.S, 's');
            Check(Down(Keys.Escape) && !picker.Active && result == 0, "Cancel");
            Hold(Keys.A, 'a');
            Check(!Down(Keys.Enter) && !picker.Active, "Unselected Enter passes through");
            Hold(Keys.A, 'a');
            Check(!Down(Keys.I, 'i') && picker.Options == null, "Re-arm on next letter");
            picker.Tick(480);
            Check(picker.Choose(2) == 'í' && !picker.Active, "Click");
            picker.Press(Keys.E, 'e', false, uint.MaxValue - 200, out result);
            picker.Tick(180);
            Check(picker.Options != null, "Tick counter wrap");
        }

        private static void Pump(int milliseconds)
        {
            var elapsed = Stopwatch.StartNew();
            while (elapsed.ElapsedMilliseconds < milliseconds)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(5);
            }
        }

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr handle);

        private static bool Key(Controller controller, Keys key, bool up = false)
        {
            return controller.HandleKey(new Windows.KeyboardEvent {
                Key = key, Flags = up ? 128u : 0u, Time = unchecked((uint)Environment.TickCount)
            });
        }

        // Exercise native focus, timers, drawing, and SendInput in our own edit control.
        // Simulate the hold locally so a failed focus check never sends a test keystroke.
        private static void Integration()
        {
            Windows.SetProcessDpiAwarenessContext((IntPtr)(-4));
            Application.EnableVisualStyles();
            using (var icon = Windows.TrayIcon()) Check(icon.Width > 0, "Tray icon");
            using (var form = new Form { Text = "Accent Hold test", StartPosition = FormStartPosition.CenterScreen })
            using (var editor = new TextBox { Top = 80, Left = 20, Width = 220, Text = "Pok" })
            using (var other = new TextBox { Top = 120, Left = 20, Width = 220, Text = "Untouched" })
            using (var controller = new Controller(150, false, ""))
            {
                form.Controls.AddRange(new Control[] { editor, other });
                form.Show();
                form.Activate();
                editor.Focus();
                editor.Select(3, 0);
                for (int i = 0; i < 40 && (Target.Current().Focus != editor.Handle || Target.Current().Caret.IsEmpty); i++)
                {
                    Pump(50);
                    form.Activate();
                    editor.Focus();
                }
                Pump(100);
                controller.Enable(true);
                IntPtr popup = controller.PopupHandle;
                Check(popup != IntPtr.Zero, "Window created");
                var active = Target.Current();
                Check(active.Focus == editor.Handle && !active.Caret.IsEmpty, String.Format("Test editor needs focus and caret. Foreground {0} expected {1}, focus {2} expected {3}, caret {4}", active.Window, form.Handle, active.Focus, editor.Handle, active.Caret));
                Check(!Key(controller, Keys.LControlKey), "Shortcut modifier passes through");
                Check(!Key(controller, Keys.E), "Pass E");
                editor.SelectedText = "e";
                Pump(350);
                Check(IsWindowVisible(popup), "Bubble displayed");
                Check(Target.Current().Focus == editor.Handle, "Bubble preserves focus");
                Check(Key(controller, Keys.E), "Suppress repeated E");
                Key(controller, Keys.E, true);
                Check(Key(controller, Keys.D2), "Choose second accent");
                Key(controller, Keys.D2, true);
                Pump(150);
                Check(editor.Text == "Poké", "Expected Poké in test editor, got " + editor.Text);
                Check(!IsWindowVisible(popup), "Bubble hidden");
                Key(controller, Keys.N);
                editor.SelectedText = "n";
                Pump(300);
                Key(controller, Keys.N, true);
                Check(IsWindowVisible(popup) && Target.Current().Focus == editor.Handle, "Mouse test ready");
                int px = (int)(32 * GetDpiForWindow(popup) / 96);
                SendMessage(popup, 0x201, (IntPtr)1, (IntPtr)(px | (px << 16)));
                Pump(150);
                Check(editor.Text == "Pokéñ" && !IsWindowVisible(popup), "Click first option");
                Key(controller, Keys.C);
                editor.SelectedText = "c";
                Pump(300);
                Key(controller, Keys.C, true);
                Check(IsWindowVisible(popup), "Caret test ready");
                editor.Select(0, 0);
                Pump(100);
                Check(!IsWindowVisible(popup) && editor.Text == "Pokéñc", "Caret move cancels");
                Key(controller, Keys.A);
                editor.SelectedText = "a";
                Pump(300);
                Key(controller, Keys.A, true);
                Check(IsWindowVisible(popup), "Second hold");
                other.Focus();
                Pump(100);
                Check(!IsWindowVisible(popup) && !Key(controller, Keys.D1) && other.Text == "Untouched", "Focus change cancels");
                controller.Enable(false);
                using (var excluded = new Controller(100, false, "Tests.exe"))
                {
                    excluded.Enable(true);
                    Check(!Key(excluded, Keys.E) && !Key(excluded, Keys.E), "Excluded app keeps repeats");
                    Key(excluded, Keys.E, true);
                }
                using (var layer = new Controller(100, true, ""))
                {
                    layer.Enable(true);
                    other.Select(3, 0);
                    Check(other.Focused && Key(layer, Keys.CapsLock), "Caps layer active");
                    Check(Key(layer, Keys.A), "Remap A to Left");
                    Check(Key(layer, Keys.CapsLock, true) && Key(layer, Keys.A, true), "Release remapped arrow after Caps");
                    Pump(100);
                    Check(other.SelectionStart == 2 && other.Text == "Untouched", "Arrow moved caret");
                }
                using (var fallback = new Bubble())
                {
                    Target location = Target.Current();
                    location.Caret = Rectangle.Empty;
                    fallback.Show(location, "èéêëēėę");
                    fallback.Select(1);
                    Check(IsWindowVisible(fallback.Handle) && other.Focused, "Fallback preserves focus");
                    using (var rendered = fallback.Render())
                        Check(rendered.Width > 200 && rendered.GetPixel(0, 0).A == 0, "Transparent margins");
                    fallback.Hide();
                }
                form.Close();
            }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                Logic();
                if (args.Length != 0 && args[0] == "--integration") Integration();
                Console.WriteLine("Passed {0} checks", checks);
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
