using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IPTray.UI.Controls
{
    public class IconButton : Control
    {
        private bool _hover;
        private bool _down;
        private string _toolTip;
        private readonly ToolTip _tip = new ToolTip();

        public LucideIcon Icon { get; set; }
        public bool Primary { get; set; }

        public string ToolTip
        {
            get { return _toolTip; }
            set
            {
                _toolTip = value;
                _tip.SetToolTip(this, value ?? "");
            }
        }

        public IconButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(36, 36);
            Cursor = Cursors.Hand;
            BackColor = Tokens.Bg;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            _down = false;
            Invalidate();
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location))
                OnClick(EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Tokens.Bg);

            RectangleF circle = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            if (_down)
                circle.Inflate(-1.0f, -1.0f);

            Color fill = Primary
                ? (_hover ? Tokens.AccentFillHover : Tokens.AccentFill)
                : (_hover ? Tokens.Surface3 : Tokens.Surface2);
            Color ink = Primary ? Tokens.OnAccent : (_hover ? Tokens.Ink : Tokens.Ink2);

            using (SolidBrush brush = new SolidBrush(fill))
                g.FillEllipse(brush, circle);

            float icon = Width * 0.55f;
            float offset = (Width - 1f - icon) / 2f;
            Lucide.Draw(g, new RectangleF(offset, offset, icon, icon), ink, Icon);

            if (Focused)
            {
                using (Pen pen = new Pen(Tokens.FocusRing, 1.5f))
                    g.DrawEllipse(pen, circle);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _tip.Dispose();
            base.Dispose(disposing);
        }
    }
}
