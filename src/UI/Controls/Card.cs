using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IPTray.UI.Controls
{
    public class Card : Panel
    {
        public event EventHandler ScrollActivity;

        public Card()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Tokens.Surface;
        }

        protected virtual void OnScrollActivity(EventArgs e)
        {
            EventHandler handler = ScrollActivity;
            if (handler != null)
                handler(this, e);
        }

        protected override void WndProc(ref Message m)
        {
            // A live list must not change rows while the user is dragging its
            // scrollbar; the form defers updates until this activity stops.
            const int WM_VSCROLL = 0x0115;
            const int WM_MOUSEWHEEL = 0x020A;
            if (m.Msg == WM_VSCROLL || m.Msg == WM_MOUSEWHEEL)
                OnScrollActivity(EventArgs.Empty);
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float k = DeviceDpi / 96f;
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Tokens.Bg);
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Tokens.RadiusLg * k))
            {
                using (SolidBrush brush = new SolidBrush(Tokens.Surface))
                    e.Graphics.FillPath(brush, path);
                Theme.DrawHairline(e.Graphics, path, 16);
            }
        }
    }
}
