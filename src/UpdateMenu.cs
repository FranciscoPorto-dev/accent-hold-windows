using System;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AccentHold
{
    internal sealed class UpdateMenu : IDisposable
    {
        private readonly NotifyIcon tray;
        private readonly ToolStripItem item;
        private readonly Timer timer = new Timer { Interval = 10000 };
        private Release available;
        private bool disposed;

        public bool Restart { get; private set; }

        public UpdateMenu(NotifyIcon tray)
        {
            this.tray = tray;
            item = tray.ContextMenuStrip.Items.Add("Check for updates…");
            item.Click += delegate { Check(true); };
            timer.Tick += delegate {
                timer.Interval = 24 * 60 * 60 * 1000;
                Check(false);
            };
            if (Environment.GetEnvironmentVariable("ACCENT_UPDATE_CHECK") != "0") timer.Start();
        }

        private async void Check(bool manual)
        {
            if (!item.Enabled || disposed) return;
            item.Enabled = false;
            item.Text = "Checking for updates…";
            bool installing = false;
            try
            {
                var release = await Task.Run(() => Release.LatestStable());
                if (disposed) return;
                if (release.Version <= Release.Installed)
                {
                    available = null;
                    if (manual) MessageBox.Show("Accent Hold " + Release.Installed.ToString(3) +
                        " is up to date.", "Accent Hold");
                    return;
                }
                available = release;
                if (!manual)
                {
                    tray.ShowBalloonTip(5000, "Accent Hold " + release.Tag + " is available",
                        "Right-click the AH tray icon to install the update.", ToolTipIcon.Info);
                    return;
                }
                if (MessageBox.Show("Download " + release.Tag + " from GitHub, replace this copy of " +
                    "Accent Hold and restart it now?", "Update Accent Hold", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) != DialogResult.Yes || disposed) return;

                installing = true;
                item.Text = "Downloading " + release.Tag + "…";
                var bytes = await Task.Run(() => release.Download());
                if (disposed) return;
                release.Install(bytes, Application.ExecutablePath);
                Restart = true;
                Application.Exit();
            }
            catch (Exception error)
            {
                if (manual && !disposed)
                {
                    string message = installing ? "Could not install this update. You can also download " +
                        "AccentHold.exe from the GitHub Releases page." : "Could not check for updates. Please try again later.";
                    MessageBox.Show(message + "\n\n" + error.Message, "Accent Hold",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            finally
            {
                if (!disposed)
                {
                    item.Text = available == null ? "Check for updates…" : "Install " + available.Tag + "…";
                    item.Enabled = true;
                }
            }
        }

        public void Dispose()
        {
            disposed = true;
            timer.Dispose();
        }
    }
}
