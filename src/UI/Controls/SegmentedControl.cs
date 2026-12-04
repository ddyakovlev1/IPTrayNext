using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IPTray.UI.Controls
{
    public class SegmentedControl : Control
    {
        private string[] _options = new string[0];
        private int _selected;

        public event EventHandler SelectedIndexChanged;

        public SegmentedControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 30;
            Font = Theme.Font(9.5f, FontStyle.Regular);
            BackColor = Tokens.Bg;
            Cursor = Cursors.Hand;
        }

        public string[] Options
        {
            get { return _options; }
            set
            {
                _options = value ?? new string[0];
                _selected = 0;
                Invalidate();
            }
        }

        public int SelectedIndex
        {
            get { return _selected; }
            set
            {
                if (value < 0) value = 0;
                if (_options.Length > 0 && value >= _options.Length) value = _options.Length - 1;
                if (_selected == value)
                    return;
                _selected = value;
                Invalidate();
                EventHandler handler = SelectedIndexChanged;
                if (handler != null)
                    handler(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_options.Length == 0)
                return;
            int segment = Math.Max(0, Math.Min(_options.Length - 1, e.X * _options.Length / Math.Max(1, Width)));
            SelectedIndex = segment;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Tokens.Bg);

            using (GraphicsPath track = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Tokens.RadiusMd))
            using (SolidBrush brush = new SolidBrush(Tokens.Surface2))
                g.FillPath(brush, track);

            if (_options.Length == 0)
                return;

            float segmentWidth = (Width - 4f) / _options.Length;
            RectangleF selected = new RectangleF(2f + _selected * segmentWidth, 2f, segmentWidth, Height - 4f);
            using (GraphicsPath path = Theme.RoundRect(selected, 8f))
            using (SolidBrush brush = new SolidBrush(Tokens.Surface3))
                g.FillPath(brush, path);

            for (int i = 0; i < _options.Length; i++)
            {
                RectangleF rect = new RectangleF(i * segmentWidth, 0, segmentWidth, Height);
                TextRenderer.DrawText(g, _options[i], Font,
                    new Rectangle((int)rect.X, 0, (int)rect.Width, Height),
                    i == _selected ? Tokens.Ink : Tokens.Ink2,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding |
                    TextFormatFlags.NoPrefix);
            }
        }
    }
}
