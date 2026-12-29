using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenStalkBridge
{
    /// <summary>
    /// A small box in the corner of the screen the game is on. Windows holds its own notifications back while a game runs.
    /// It never takes the focus and lets clicks through. A game in exclusive full screen may cover it.
    /// </summary>
    internal sealed class NoticeForm : Form
    {
        private static NoticeForm? _now;

        /// <summary>Shows the box (on the UI thread); one that is still up is replaced.</summary>
        public static void Display(string title, string text, bool warn, Image? icon, int ms)
        {
            try
            {
                _now?.Close();
                _now = new NoticeForm(title, text, warn, icon, ms);
                _now.Show();
            }
            catch (Exception ex) { Log.Write("The notice could not be shown: " + ex.Message); }
        }

        private readonly string _title, _text;
        private readonly bool _warn;
        private readonly Image? _icon;
        private readonly Timer _timer = new Timer { Interval = 30 };
        private readonly long _until;
        private Font? _bold, _plain;
        private float _s = 1;

        private NoticeForm(string title, string text, bool warn, Image? icon, int ms)
        {
            _title = title; _text = text; _warn = warn; _icon = icon;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(24, 27, 34);
            Opacity = 0;
            var area = Screen.FromHandle(GetForegroundWindow()).Bounds;
            Location = new Point(area.Right - 60, area.Top + 20);      // on the right screen first: that decides the scale
            _s = DeviceDpi / 96f;                                       // (this creates nothing yet; corrected in OnHandleCreated)
            Place(area);
            _until = Environment.TickCount64 + ms;
            _timer.Tick += (s, e) => Step();
        }

        private void Place(Rectangle area)
        {
            _bold?.Dispose(); _plain?.Dispose();
            _bold = new Font("Segoe UI", 15 * _s, FontStyle.Bold, GraphicsUnit.Pixel);
            _plain = new Font("Segoe UI", 13 * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            int width = Px(350), room = width - Px(66) - Px(16);
            int h = Measure(_title, _bold, room) + Px(3) + Measure(_text, _plain, room) + Px(28);
            var size = new Size(width, Math.Max(h, Px(64)));
            Bounds = new Rectangle(area.Right - size.Width - Px(20), area.Top + Px(20), size.Width, size.Height);
        }
        private int Px(int v) => (int)Math.Round(v * _s);
        private const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        private static int Measure(string t, Font f, int width) => t.Length == 0 ? 0 : TextRenderer.MeasureText(t, f, new Size(width, 10000), Wrap).Height;

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x8 | 0x20 | 0x80 | 0x80000 | 0x8000000;   // topmost, click-through, tool window (not in Alt+Tab), layered, no activation
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            var area = Screen.FromHandle(Handle).Bounds;
            float s = DeviceDpi / 96f;
            if (Math.Abs(s - _s) > 0.01f) { _s = s; Place(area); }
            try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }   // Windows 11: round corners
            _timer.Start();
        }

        private void Step()
        {
            long left = _until - Environment.TickCount64;
            if (left <= 0) { Opacity -= 0.12; if (Opacity <= 0.02) Close(); }
            else if (Opacity < 0.96) Opacity = Math.Min(0.96, Opacity + 0.16);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(_warn ? Color.FromArgb(245, 166, 35) : Color.FromArgb(52, 199, 123))) g.FillRectangle(b, 0, 0, Px(4), Height);
            if (_icon != null)
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(_icon, new Rectangle(Px(18), Px(16), Px(32), Px(32)));
            }
            if (_bold == null || _plain == null) return;
            int x = Px(66), room = Width - x - Px(16), y = Px(13);
            int th = Measure(_title, _bold, room);
            TextRenderer.DrawText(g, _title, _bold, new Rectangle(x, y, room, th), Color.White, Wrap);
            TextRenderer.DrawText(g, _text, _plain, new Rectangle(x, y + th + Px(3), room, Height - y - th - Px(3)), Color.FromArgb(190, 197, 208), Wrap);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _timer.Dispose(); _icon?.Dispose(); _bold?.Dispose(); _plain?.Dispose(); if (ReferenceEquals(_now, this)) _now = null; }
            base.Dispose(disposing);
        }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    }
}
