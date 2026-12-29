using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AccentHold
{
    internal static class Windows
    {
        internal delegate IntPtr Hook(int code, IntPtr message, IntPtr data);

        [StructLayout(LayoutKind.Sequential)]
        internal struct KeyboardEvent
        {
            public Keys Key;
            public uint Scan, Flags, Time;
            public UIntPtr Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct GuiInfo
        {
            public int Size, Flags;
            public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            public ushort Key, Scan;
            public uint Flags, Time;
            public UIntPtr Extra;
        }

        // INPUT has a union sized to the largest member (MOUSEINPUT).
        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            public int X, Y, Data, Flags, Time;
            public UIntPtr Extra;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputData
        {
            [FieldOffset(0)] public KeyboardInput Keyboard;
            [FieldOffset(0)] public MouseInput Mouse;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            public int Type;
            public InputData Data;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int type, Hook hook, IntPtr module, int thread);
        [DllImport("user32.dll")]
        internal static extern bool UnhookWindowsHookEx(IntPtr handle);
        [DllImport("user32.dll")]
        internal static extern IntPtr CallNextHookEx(IntPtr handle, int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll")]
        internal static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
        [DllImport("user32.dll")]
        internal static extern bool ClientToScreen(IntPtr window, ref Point point);
        [DllImport("user32.dll")]
        private static extern IntPtr LoadIcon(IntPtr module, IntPtr resource);
        [DllImport("user32.dll")]
        internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(Keys key);
        [DllImport("user32.dll")]
        private static extern short GetKeyState(Keys key);
        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int ToUnicodeEx(Keys key, uint scan, byte[] state,
            [Out] char[] output, int size, uint flags, IntPtr layout);
        [DllImport("user32.dll")]
        private static extern uint SendInput(int count, Input[] events, int size);
        [DllImport("oleacc.dll")]
        private static extern int AccessibleObjectFromWindow(IntPtr window, int id,
            ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out Accessibility.IAccessible accessible);

        public static Rectangle AccessibleCaret(IntPtr focus)
        {
            var iid = typeof(Accessibility.IAccessible).GUID;
            Accessibility.IAccessible caret;
            if (AccessibleObjectFromWindow(focus, -8, ref iid, out caret) != 0 || caret == null)
                return Rectangle.Empty;
            try
            {
                int x, y, width, height;
                caret.accLocation(out x, out y, out width, out height, 0);
                var location = new Rectangle(x, y, Math.Max(width, 1), height);
                if (height > 0 && height < 500 && Screen.FromHandle(focus).Bounds.IntersectsWith(location))
                    return location;
            }
            catch (COMException) { }
            finally { Marshal.ReleaseComObject(caret); }
            return Rectangle.Empty;
        }

        public static Icon TrayIcon()
        {
            // Read csc's icon resource directly. ExtractAssociatedIcon rejects UNC paths.
            IntPtr icon = LoadIcon(GetModuleHandle(null), (IntPtr)0x7f00);
            if (icon == IntPtr.Zero) throw new Win32Exception();
            return Icon.FromHandle(icon);
        }

        public static IntPtr Install(int type, Hook hook)
        {
            IntPtr handle = SetWindowsHookEx(type, hook, GetModuleHandle(null), 0);
            if (handle == IntPtr.Zero) throw new Win32Exception();
            return handle;
        }

        public static bool Down(Keys key) { return GetAsyncKeyState(key) < 0; }

        public static bool Shortcut()
        {
            return Down(Keys.ControlKey) || Down(Keys.Menu) || Down(Keys.LWin) || Down(Keys.RWin);
        }

        public static char Translate(KeyboardEvent key, uint thread, bool shift)
        {
            if (key.Key < Keys.A || key.Key > Keys.Z) return '\0';
            byte[] state = new byte[256];
            if (shift) state[(int)Keys.ShiftKey] = 128;
            state[(int)Keys.CapsLock] = (byte)(GetKeyState(Keys.CapsLock) & 1);
            char[] text = new char[4];
            // Bit 2 prevents translation from consuming the app's pending dead key.
            int n = ToUnicodeEx(key.Key, key.Scan, state, text, text.Length, 4, GetKeyboardLayout(thread));
            return n == 1 ? text[0] : '\0';
        }

        private static Input Key(Keys key, ushort scan, uint flags)
        {
            var input = new Input { Type = 1 };
            input.Data.Keyboard = new KeyboardInput { Key = (ushort)key, Scan = scan, Flags = flags };
            return input;
        }

        public static bool Replace(char letter)
        {
            const uint up = 2, unicode = 4;
            Input[] events = {
                Key(Keys.Back, 0, 0), Key(Keys.Back, 0, up),
                Key(Keys.None, letter, unicode), Key(Keys.None, letter, unicode | up)
            };
            return SendInput(events.Length, events, Marshal.SizeOf(typeof(Input))) == events.Length;
        }

        public static void Arrow(Keys key, bool up)
        {
            var input = Key(key, 0, up ? 3u : 1u); // extended key
            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(Input)));
        }
    }

    internal struct Target
    {
        public IntPtr Window, Focus;
        public uint Thread, Process;
        public Rectangle Caret;

        public static Target Current()
        {
            Target target = new Target();
            target.Window = Windows.GetForegroundWindow();
            if (target.Window == IntPtr.Zero) return target;
            target.Thread = Windows.GetWindowThreadProcessId(target.Window, out target.Process);
            var info = new Windows.GuiInfo { Size = Marshal.SizeOf(typeof(Windows.GuiInfo)) };
            if (target.Thread == 0 || !Windows.GetGUIThreadInfo(target.Thread, ref info) ||
                info.Focus == IntPtr.Zero || info.MenuOwner != IntPtr.Zero)
                return new Target();

            target.Focus = info.Focus;
            var point = new Point(info.Left, info.Top);
            if (info.Caret != IntPtr.Zero && info.Bottom > info.Top &&
                Windows.ClientToScreen(info.Caret, ref point))
                target.Caret = new Rectangle(point.X, point.Y, 1, info.Bottom - info.Top);
            return target;
        }

        public bool SameField(Target other)
        {
            return Window != IntPtr.Zero && Window == other.Window && Focus == other.Focus &&
                Thread == other.Thread && Process == other.Process;
        }
    }
}
