using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace BorderlessForge
{
    public class NotificationOverlay : Form
    {
        private readonly Timer _displayTimer;
        private string _headerText = "Borderless Fullscreen";
        private string _detailText = "Окно развернуто";
        private bool _isSuccess = true;
        private double _opacityTarget = 0.95;

        public NotificationOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Width = 340;
            Height = 70;
            BackColor = Color.FromArgb(20, 21, 26);
            Opacity = 0;
            DoubleBuffered = true;

            _displayTimer = new Timer();
            _displayTimer.Interval = 2200;
            _displayTimer.Tick += (s, e) =>
            {
                _displayTimer.Stop();
                FadeOutAndClose();
            };
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // WS_EX_TOPMOST (0x8) | WS_EX_TOOLWINDOW (0x80) | WS_EX_NOACTIVATE (0x08000000) | WS_EX_TRANSPARENT (0x20)
                cp.ExStyle |= 0x00000008 | 0x00000080 | 0x08000000 | 0x00000020;
                return cp;
            }
        }

        public static void ShowToast(string header, string detail, bool isSuccess)
        {
            try
            {
                NotificationOverlay toast = new NotificationOverlay();
                toast._headerText = header;
                toast._detailText = detail;
                toast._isSuccess = isSuccess;

                Screen screen = Screen.PrimaryScreen;
                int x = screen.WorkingArea.Right - toast.Width - 24;
                int y = screen.WorkingArea.Top + 24;
                toast.Location = new Point(x, y);

                toast.Show();
                toast.FadeIn();
            }
            catch {}
        }

        private void FadeIn()
        {
            Timer fadeTimer = new Timer();
            fadeTimer.Interval = 15;
            fadeTimer.Tick += (s, e) =>
            {
                if (Opacity < _opacityTarget)
                {
                    Opacity += 0.12;
                }
                else
                {
                    Opacity = _opacityTarget;
                    fadeTimer.Stop();
                    fadeTimer.Dispose();
                    _displayTimer.Start();
                }
            };
            fadeTimer.Start();
        }

        private void FadeOutAndClose()
        {
            Timer fadeTimer = new Timer();
            fadeTimer.Interval = 15;
            fadeTimer.Tick += (s, e) =>
            {
                if (Opacity > 0.05)
                {
                    Opacity -= 0.12;
                }
                else
                {
                    fadeTimer.Stop();
                    fadeTimer.Dispose();
                    Close();
                    Dispose();
                }
            };
            fadeTimer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Background card with rounded corners
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = GetRoundedPath(rect, 10))
            {
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(24, 26, 33)))
                {
                    g.FillPath(brush, path);
                }

                Color borderColor = _isSuccess ? Color.FromArgb(46, 204, 113) : Color.FromArgb(88, 101, 242);
                using (Pen pen = new Pen(borderColor, 1.5f))
                {
                    g.DrawPath(pen, path);
                }
            }

            // Status accent bar on left
            using (SolidBrush barBrush = new SolidBrush(_isSuccess ? Color.FromArgb(46, 204, 113) : Color.FromArgb(88, 101, 242)))
            {
                g.FillRectangle(barBrush, 12, 16, 4, Height - 32);
            }

            // Icon / Indicator
            string icon = _isSuccess ? "⛶" : "↩";
            using (Font iconFont = new Font("Segoe UI Symbol", 16, FontStyle.Bold))
            using (SolidBrush iconBrush = new SolidBrush(_isSuccess ? Color.FromArgb(46, 204, 113) : Color.FromArgb(142, 155, 255)))
            {
                g.DrawString(icon, iconFont, iconBrush, 24, 18);
            }

            // Header text
            using (Font titleFont = new Font("Segoe UI", 9.5f, FontStyle.Bold))
            using (SolidBrush titleBrush = new SolidBrush(Color.White))
            {
                g.DrawString(_headerText, titleFont, titleBrush, 58, 14);
            }

            // Detail text
            using (Font detailFont = new Font("Segoe UI", 8.5f, FontStyle.Regular))
            using (SolidBrush detailBrush = new SolidBrush(Color.FromArgb(180, 185, 200)))
            {
                string text = _detailText;
                if (text.Length > 38) text = text.Substring(0, 35) + "...";
                g.DrawString(text, detailFont, detailBrush, 58, 36);
            }
        }

        private GraphicsPath GetRoundedPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
