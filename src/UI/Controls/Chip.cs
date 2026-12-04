using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IPTray.UI.Controls
{
    public class Chip : Control
    {
        private bool _changed;

        public bool Changed
        {
            get { return _changed; }
            set { _changed = value; Invalidate(); }
        }

        public Chip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 22;
            Font = Theme.Px(12f, FontWeight.Medium);
            BackColor = Tokens.Bg;
            ForeColor = Tokens.Ink2;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Tokens.Bg);

            float k = DeviceDpi / 96f;
            Color fill = _changed ? Tokens.AccentSoft : Tokens.Surface2;
            Color ink = _changed ? Tokens.AccentText : Tokens.Ink2;
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), Tokens.RadiusSm * k))
            using (SolidBrush brush = new SolidBrush(fill))
                g.FillPath(brush, path);

            TextRenderer.DrawText(g, Text ?? "", Font,
                new Rectangle(0, 0, Width, Height), ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding |
                TextFormatFlags.NoPrefix);
        }
    }
}
