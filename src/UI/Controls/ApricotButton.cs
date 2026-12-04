using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IPTray.UI.Controls
{
    public class ApricotButton : Control
    {
        private bool _hover;
        private bool _down;

        public bool Primary { get; set; }
        public LucideIcon? Icon { get; set; }

        public ApricotButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            Height = 34;
            TabStop = true;
            Cursor = Cursors.Hand;
            Font = Theme.Font(9.5f, FontStyle.Regular);
            BackColor = Tokens.Bg;
            ForeColor = Tokens.Ink;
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

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Space || keyData == Keys.Enter)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                OnClick(EventArgs.Empty);
            }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Tokens.Bg);

            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            if (_down)
                r.Inflate(-1.0f, -1.0f);

            Color fill = Primary
                ? (_hover ? Tokens.AccentFillHover : Tokens.AccentFill)
                : (_hover ? Tokens.Surface3 : Tokens.Surface2);
            Color ink = Primary ? Tokens.OnAccent : Tokens.Ink;

            using (GraphicsPath path = Theme.RoundRect(r, Tokens.RadiusMd))
            using (SolidBrush brush = new SolidBrush(fill))
                g.FillPath(brush, path);

            if (Focused)
            {
                using (Pen pen = new Pen(Tokens.FocusRing, 1.5f))
                using (GraphicsPath ring = Theme.RoundRect(r, Tokens.RadiusMd))
                    g.DrawPath(pen, ring);
            }

            float iconW = Icon.HasValue ? 16f : 0f;
            float gap = Icon.HasValue ? Tokens.Space2 : 0f;
            TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
            Size textSize = TextRenderer.MeasureText(Text ?? "", Font, Size.Empty, flags);
            float total = iconW + gap + textSize.Width;
            float start = r.X + (r.Width - total) / 2f;

            if (Icon.HasValue)
            {
                RectangleF iconRect = new RectangleF(start, r.Y + (r.Height - 16f) / 2f, 16f, 16f);
                Lucide.Draw(g, iconRect, ink, Icon.Value);
                start += iconW + gap;
            }

            Rectangle textRect = new Rectangle((int)start, (int)r.Y, textSize.Width + 2, (int)r.Height);
            TextRenderer.DrawText(g, Text ?? "", Font, textRect, ink, flags);
        }
    }
}
