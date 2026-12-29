using System;
using System.ComponentModel;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Accent Hold")]
[assembly: System.Reflection.AssemblyProduct("Accent Hold")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace AccentHold
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool first;
            using (var instance = new Mutex(true, @"Local\AccentHold.Windows", out first))
            {
                if (!first) return;
                Windows.SetProcessDpiAwarenessContext((IntPtr)(-4)); // per-monitor v2
                Application.EnableVisualStyles();
                try { Run(); }
                catch (Win32Exception error)
                {
                    MessageBox.Show(error.Message, "Accent Hold", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private static void Run()
        {
            uint delay;
            if (!uint.TryParse(Environment.GetEnvironmentVariable("ACCENT_HOLD_MS"), out delay)
                || delay < 100 || delay > 5000) delay = 380;
            bool layer = Environment.GetEnvironmentVariable("ACCENT_CAPS_LAYER") == "1";
            string exclusions = Environment.GetEnvironmentVariable("ACCENT_EXCLUDE")
                ?? "cs2.exe;dota2.exe;osu!.exe;Minecraft.Windows.exe;hl2.exe";

            using (var controller = new Controller(delay, layer, exclusions))
            using (var menu = new ContextMenuStrip())
            using (var icon = Windows.TrayIcon())
            using (var tray = new NotifyIcon { Icon = icon, Text = "Accent Hold", ContextMenuStrip = menu })
            {
                controller.Enable(true);
                var toggle = menu.Items.Add("Pause");
                EventHandler switchMode = delegate {
                    controller.Enable(!controller.Enabled);
                    toggle.Text = controller.Enabled ? "Pause" : "Resume";
                    tray.Text = controller.Enabled ? "Accent Hold" : "Accent Hold (paused)";
                };
                toggle.Click += switchMode;
                tray.DoubleClick += switchMode;
                menu.Items.Add("Exit", null, delegate { Application.Exit(); });
                controller.InputFailed += delegate {
                    tray.ShowBalloonTip(3000, "Accent Hold", "Windows blocked text replacement in this app.", ToolTipIcon.Warning);
                };
                tray.Visible = true;
                Application.Run();
            }
        }
    }
}
