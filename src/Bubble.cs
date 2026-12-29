using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AccentHold
{
    // A layered tool window lets the application underneath keep keyboard focus.
    internal sealed class Bubble : NativeWindow, IDisposable
    {
        private const float PickerScale = 0.9f;
        private const int Shadow = 12, Body = 50, Arrow = 10, Pad = 5, Cell = 30;
        private const int Height = Shadow * 2 + Body + Arrow;
        private string options;
        private int selected, hover, tip;
        private Point origin;
        private bool below, anchored;
        private float scale;
        private int Width { get { return 2 * (Pad + Shadow) + options.Length * Cell; } }
        private int Top { get { return Shadow + (below ? Arrow : 0); } }
        public bool Visible { get { return options != null; } }
        public event Action<int> Pick;

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr dst, ref Point location,
            ref Size size, IntPtr src, ref Point source, int color, ref uint blend, int flags);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr bitmap);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr bitmap);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(Point point, int flags);
        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

        public Bubble()
        {
            CreateHandle(new CreateParams {
                Caption = "Accent Hold",
                Style = unchecked((int)0x80000000), // WS_POPUP
                ExStyle = 0x08000000 | 0x80000 | 0x80 | 8 // NOACTIVATE, LAYERED, TOOLWINDOW, TOPMOST
            });
        }

        private int Pixels(int value) { return (int)Math.Round(value * scale); }
        private static int Clamp(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(value, max));
        }

        public void Show(Target target, string letters)
        {
            options = letters;
            selected = hover = -1;
            var caret = target.Caret;
            anchored = !caret.IsEmpty;
            var area = (anchored ? Screen.FromRectangle(caret) : Screen.FromHandle(target.Window)).WorkingArea;
            uint dpi, ignored;
            float displayScale = GetDpiForMonitor(MonitorFromPoint(area.Location, 2), 0, out dpi, out ignored) == 0
                ? dpi / 96f : 1f;
            scale = displayScale * PickerScale;

            int x = anchored ? caret.Left - Pixels(4) : area.Left + area.Width / 2;
            origin.X = Clamp(x - Pixels(Width / 2), area.Left, area.Right - Pixels(Width));
            tip = Clamp((int)((x - origin.X) / scale), Shadow + 21, Width - Shadow - 21);
            int above = caret.Top - Pixels(Height - Shadow + 5);
            below = anchored && above < area.Top;
            int y = !anchored ? area.Bottom - (int)Math.Round(140 * displayScale) - Pixels(Body)
                : below ? caret.Bottom + Pixels(5 - Shadow) : above;
            origin.Y = Clamp(y, area.Top, area.Bottom - Pixels(Height));
            Draw();
            ShowWindow(Handle, 4); // SW_SHOWNOACTIVATE
        }

        public void Hide()
        {
            if (Visible) ShowWindow(Handle, 0);
            options = null;
        }

        public void Select(int index)
        {
            if (index == selected) return;
            selected = index;
            hover = -1;
            Draw();
        }

        public void CheckHover()
        {
            if (hover >= 0 && Hit(Cursor.Position) < 0)
            {
                hover = -1;
                Draw();
            }
        }

        public int Hit(Point screen)
        {
            if (!Visible) return -1;
            float x = (screen.X - origin.X) / scale - Shadow - Pad;
            float y = (screen.Y - origin.Y) / scale - Top;
            return x >= 0 && x < options.Length * Cell && y >= 0 && y < Body ? (int)x / Cell : -1;
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x21) // WM_MOUSEACTIVATE
            {
                message.Result = (IntPtr)3; // MA_NOACTIVATE
                return;
            }
            if (Visible && (message.Msg == 0x200 || message.Msg == 0x201))
            {
                int point = (int)message.LParam;
                int index = Hit(new Point(origin.X + (short)point, origin.Y + (short)(point >> 16)));
                if (message.Msg == 0x201)
                {
                    if (Pick != null) Pick(index);
                }
                else if (index != hover)
                {
                    hover = index;
                    Draw();
                }
                return;
            }
            base.WndProc(ref message);
        }

        private static GraphicsPath Rounded(float x, float y, float w, float h, float radius)
        {
            float d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private GraphicsPath Outline()
        {
            var path = new GraphicsPath();
            int left = Shadow, right = Width - Shadow, bottom = Top + Body;
            path.AddArc(left, Top, 22, 22, 180, 90);
            if (anchored && below) AddTip(path, Top, -1);
            path.AddArc(right - 22, Top, 22, 22, 270, 90);
            path.AddArc(right - 22, bottom - 22, 22, 22, 0, 90);
            if (anchored && !below) AddTip(path, bottom, 1);
            path.AddArc(left, bottom - 22, 22, 22, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void AddTip(GraphicsPath path, int y, int direction)
        {
            int end = y + direction * Arrow;
            path.AddBezier(tip + direction * 10, y, tip + direction * 5, y, tip + direction * 3, end, tip, end);
            path.AddBezier(tip, end, tip - direction * 3, end, tip - direction * 5, y, tip - direction * 10, y);
        }

        internal Bitmap Render()
        {
            var image = new Bitmap(Pixels(Width), Pixels(Height), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(image))
            using (var outline = Outline())
            using (var fill = new SolidBrush(Color.FromArgb(55, 55, 57)))
            using (var border = new Pen(Color.FromArgb(50, Color.White), 1 / scale))
            using (var blue = new SolidBrush(Color.FromArgb(10, 132, 255)))
            using (var muted = new SolidBrush(Color.FromArgb(150, Color.White)))
            using (var letter = new Font("Segoe UI", 21, GraphicsUnit.Pixel))
            using (var number = new Font("Segoe UI", 12, GraphicsUnit.Pixel))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.ScaleTransform(scale, scale);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                for (int i = 10; i > 0; --i)
                {
                    using (var shadow = new SolidBrush(Color.FromArgb(12 - i, Color.Black)))
                    using (var shape = Rounded(Shadow - i, Top + 2 - i, Width - 2 * Shadow + 2 * i, Body + 2 * i, 11 + i))
                        g.FillPath(shadow, shape);
                }
                g.FillPath(fill, outline);
                g.DrawPath(border, outline);
                for (int i = 0; i < options.Length; i++)
                {
                    int x = Shadow + Pad + Cell * i;
                    bool highlight = (hover >= 0 ? hover : selected) == i;
                    if (highlight)
                    {
                        using (var rect = Rounded(x, Top + Pad, Cell, Body - 2 * Pad, 7))
                            g.FillPath(blue, rect);
                    }
                    g.DrawString(options[i].ToString(), letter, Brushes.White, x + Cell / 2, Top + 17, center);
                    g.DrawString((i + 1).ToString(), number, highlight ? Brushes.White : muted, x + Cell / 2, Top + 36, center);
                }
            }
            return image;
        }

        private void Draw()
        {
            using (var image = Render())
            {
                IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
                IntPtr bitmap = image.GetHbitmap(Color.FromArgb(0));
                IntPtr previous = SelectObject(dc, bitmap);
                try
                {
                    Point source = Point.Empty;
                    Size size = image.Size;
                    uint blend = 0x01ff0000; // AC_SRC_OVER, opacity 255, AC_SRC_ALPHA
                    if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc,
                        ref source, 0, ref blend, 2)) throw new Win32Exception();
                }
                finally
                {
                    SelectObject(dc, previous);
                    DeleteObject(bitmap);
                    DeleteDC(dc);
                }
            }
        }

        public void Dispose() { DestroyHandle(); }
    }
}
