using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FastAudioSwitch
{
    // A small popup near the tray confirming what the sound just switched to.
    // Deliberately not a balloon tip: those queue up in the Windows 11 action
    // centre and arrive too late to be useful.
    internal sealed class Toast : Form
    {
        private const int MarginFromEdge = 12;
        private const int VisibleMilliseconds = 1300;

        private readonly Timer _timer = new Timer();
        private Bitmap _badge;
        private string _text = string.Empty;
        private int _phase;   // 0 = holding, 1 = fading out
        private int _badgeSize = 34;

        // Every measurement below is written in 96 dpi units.
        //
        // Not Control.DeviceDpi: on .NET Framework that returns a flat 96
        // unless an app.config opts the process into the newer DPI handling,
        // and this build ships as a lone .exe with no app.config. Asking the
        // screen directly is what actually works.
        private static readonly float DpiScale = MeasureScreenScale();

        private static float MeasureScreenScale()
        {
            try
            {
                using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
                    return screen.DpiX / 96f;
            }
            catch (Exception)
            {
                return 1f;
            }
        }

        private static int Px(int units)
        {
            return (int)Math.Round(units * DpiScale);
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out RECT rect);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        private static Toast _current;

        public Toast()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(0x1E, 0x1F, 0x22);
            DoubleBuffered = true;
            Font = new Font("Segoe UI", 10f);

            _timer.Interval = VisibleMilliseconds;
            _timer.Tick += OnTick;

            Click += delegate { HideNow(); };
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int WS_EX_NOACTIVATE = 0x08000000;
                const int WS_EX_TOOLWINDOW = 0x00000080;
                CreateParams p = base.CreateParams;
                p.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                return p;
            }
        }

        public static void Show(string name, string badge, Color color)
        {
            try
            {
                if (_current == null || _current.IsDisposed)
                    _current = new Toast();
                _current.Display(name, badge, color);
            }
            catch (Exception)
            {
                // A missing popup must never break the switch itself.
            }
        }

        public static void CloseCurrent()
        {
            if (_current != null && !_current.IsDisposed)
                _current.HideNow();
        }

        private void Display(string name, string badge, Color color)
        {
            _text = name ?? string.Empty;

            if (_badge != null)
                _badge.Dispose();
            _badgeSize = Px(34);
            _badge = IconFactory.BadgeBitmap(badge, color, _badgeSize);

            using (Graphics g = CreateGraphics())
            {
                SizeF measured = g.MeasureString(_text, Font);
                int width = _badgeSize + Px(14 + 28) + (int)Math.Ceiling(measured.Width);
                Size = new Size(
                    Math.Max(Px(150), Math.Min(Px(420), width)),
                    Px(58));
            }

            using (var path = RoundedRect(new Rectangle(0, 0, Width, Height), Px(12)))
                Region = new Region(path);

            Location = NearTray(Size);
            Opacity = 0.97;
            _phase = 0;

            if (!Visible)
                Show();
            else
                Invalidate();

            _timer.Stop();
            _timer.Interval = VisibleMilliseconds;
            _timer.Start();
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (_phase == 0)
            {
                _phase = 1;
                _timer.Interval = 30;
                return;
            }

            Opacity -= 0.12;
            if (Opacity <= 0.05)
                HideNow();
        }

        private void HideNow()
        {
            _timer.Stop();
            _phase = 0;
            Hide();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            using (var border = new Pen(Color.FromArgb(0x3A, 0x3C, 0x42)))
            using (var path = RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), Px(12)))
                g.DrawPath(border, path);

            if (_badge != null)
                g.DrawImage(_badge, Px(12), (Height - _badge.Height) / 2);

            using (var brush = new SolidBrush(Color.FromArgb(0xF2, 0xF3, 0xF5)))
            using (var format = new StringFormat(StringFormatFlags.NoWrap))
            {
                format.LineAlignment = StringAlignment.Center;
                format.Trimming = StringTrimming.EllipsisCharacter;
                int textLeft = Px(12) + _badgeSize + Px(14);
                g.DrawString(_text, Font, brush,
                    new RectangleF(textLeft, 0, Width - textLeft - Px(14), Height), format);
            }
        }

        private Point NearTray(Size size)
        {
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Rectangle screenBounds = Screen.PrimaryScreen.Bounds;
            int edge = Px(MarginFromEdge);

            try
            {
                IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
                RECT r;
                if (taskbar != IntPtr.Zero && GetWindowRect(taskbar, out r))
                {
                    var bar = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                    Screen screen = Screen.FromRectangle(bar);
                    work = screen.WorkingArea;
                    screenBounds = screen.Bounds;

                    bool horizontal = bar.Width >= bar.Height;
                    if (horizontal)
                    {
                        bool atTop = bar.Top <= screenBounds.Top + 2;
                        return new Point(work.Right - size.Width - edge,
                            atTop ? work.Top + edge : work.Bottom - size.Height - edge);
                    }

                    bool atLeft = bar.Left <= screenBounds.Left + 2;
                    return new Point(
                        atLeft ? work.Left + edge : work.Right - size.Width - edge,
                        work.Bottom - size.Height - edge);
                }
            }
            catch (Exception)
            {
            }

            return new Point(work.Right - size.Width - edge,
                work.Bottom - size.Height - edge);
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                if (_badge != null)
                    _badge.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
