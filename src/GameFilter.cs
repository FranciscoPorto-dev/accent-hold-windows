using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace AccentHold
{
    internal sealed class GameFilter
    {
        private readonly HashSet<string> excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly string[] GameFolders = {
            @"\steamapps\common\", @"\XboxGames\", @"\GOG Games\", @"\GOG Galaxy\Games\",
            @"\Epic Games\", @"\Riot Games\", @"\EA Games\", @"\Ubisoft Game Launcher\games\"
        };

        private IntPtr lastWindow;
        private uint lastProcess;
        private bool skipWindow;

        public GameFilter(string exclusions)
        {
            foreach (string name in exclusions.Split(';'))
                if (name.Trim().Length != 0) excluded.Add(name.Trim());
        }

        public bool Skip(Target target)
        {
            if (target.Window == IntPtr.Zero) return true;
            if (lastWindow != target.Window || lastProcess != target.Process)
            {
                var name = new StringBuilder(256);
                GetClassName(target.Window, name, name.Capacity);
                skipWindow = Matches(ImagePath(target.Process), name.ToString());
                lastWindow = target.Window;
                lastProcess = target.Process;
            }

            // Recheck geometry even when the game toggles fullscreen on the same HWND.
            return skipWindow || (target.Caret.IsEmpty && CoversMonitor(target.Window));
        }

        internal bool Matches(string path, string windowClass)
        {
            // Leave input alone when Windows denies access to a protected process.
            if (String.IsNullOrEmpty(path)) return true;
            string executable = path.Substring(path.LastIndexOf('\\') + 1);
            if (excluded.Contains(executable)) return true;
            // Player and Studio share the same versioned Roblox install directory.
            if (executable.Equals("RobloxPlayerBeta.exe", StringComparison.OrdinalIgnoreCase)) return true;
            if (windowClass == "UnityWndClass" || windowClass == "UnrealWindow") return true;
            foreach (string folder in GameFolders)
                if (path.IndexOf(folder, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static string ImagePath(uint pid)
        {
            const int queryLimitedInformation = 0x1000;
            using (var process = OpenProcess(queryLimitedInformation, false, pid))
            {
                if (process.IsInvalid) return null;
                int length = 32768;
                var path = new StringBuilder(length);
                return QueryFullProcessImageName(process, 0, path, ref length) ? path.ToString() : null;
            }
        }

        private static bool CoversMonitor(IntPtr window)
        {
            // Use client bounds so a normal maximized window's frame doesn't count.
            Rect client;
            var origin = Point.Empty;
            if (!GetClientRect(window, out client) || !Windows.ClientToScreen(window, ref origin)) return false;
            var bounds = new Rectangle(origin.X, origin.Y, client.Right, client.Bottom);
            return bounds.Contains(Screen.FromHandle(window).Bounds);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }

        [DllImport("kernel32.dll")]
        private static extern SafeProcessHandle OpenProcess(int access, bool inherit, uint process);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags,
            StringBuilder path, ref int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);
        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr window, out Rect rect);
    }
}
