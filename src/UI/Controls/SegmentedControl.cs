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
        private int _hoverIndex = -1;
        private readonly AnimatedFloat _hover;

        public event EventHandler SelectedIndexChanged;

        public SegmentedControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            Height = 32;
            TabStop = true;
            Font = Theme.Px(13f, FontWeight.Medium);
            BackColor = Tokens.Bg;
            Cursor = Cursors.Hand;
            _hover = new AnimatedFloat(this, 0f);
        }

        public string[] Options
        {
            get { return _options; }
            set
            {
                _options = value ?? new string[0];
                _selected = 0;
                _hoverIndex = -1;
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

        private int HitTest(int x)
        {
            if (_options.Length == 0)
                return -1;
            int index = x * _options.Length / Math.Max(1, Width);
            return Math.Max(0, Math.Min(_options.Length - 1, index));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = HitTest(e.X);
            if (hit != _hoverIndex)
            {
                _hoverIndex = hit;
                _hover.Set(0f);
                if (hit >= 0)
                    _hover.To(1f, Tokens.DurationHover);
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverIndex = -1;
            _hover.To(0f, Tokens.DurationHover);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Theme.NoteMouse();
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_options.Length == 0)
                return;
            SelectedIndex = HitTest(e.X);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Left || key == Keys.Right || key == Keys.Space || key == Keys.Enter)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            Theme.NoteKeyboard();
            Invalidate();
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
            {
                if (_options.Length > 0)
                    SelectedIndex += e.KeyCode == Keys.Left ? -1 : 1;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = DeviceDpi / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Tokens.Bg);

            using (GraphicsPath track = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Tokens.RadiusMd * k))
            using (SolidBrush brush = new SolidBrush(Tokens.Surface2))
                g.FillPath(brush, track);

            if (_options.Length == 0)
                return;

            float segmentWidth = (Width - 4f * k) / _options.Length;
            RectangleF selected = new RectangleF(2f * k + _selected * segmentWidth, 2f * k, segmentWidth, Height - 4f * k);
            using (GraphicsPath path = Theme.RoundRect(selected, 8f * k))
            using (SolidBrush brush = new SolidBrush(Tokens.Surface3))
                g.FillPath(brush, path);
            using (GraphicsPath path = Theme.RoundRect(selected, 8f * k))
                Theme.DrawHairline(g, path, 22);

            for (int i = 0; i < _options.Length; i++)
            {
                RectangleF rect = new RectangleF(i * segmentWidth, 0, segmentWidth, Height);
                Color color;
                if (i == _selected)
                    color = Tokens.Ink;
                else if (i == _hoverIndex)
                    color = Theme.Mix(Tokens.Ink2, Tokens.Ink, _hover.Value);
                else
                    color = Tokens.Ink2;
                TextRenderer.DrawText(g, _options[i], Font,
                    new Rectangle((int)rect.X, 0, (int)rect.Width, Height),
                    color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding |
                    TextFormatFlags.NoPrefix);
            }

            if (Focused)
            {
                using (GraphicsPath ring = Theme.RoundRect(
                    new RectangleF(1.5f * k, 1.5f * k, Width - 3f * k, Height - 3f * k),
                    Math.Max(0f, Tokens.RadiusMd * k - 1.5f * k)))
                    Theme.DrawFocusRing(g, ring, 2.5f * k);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _hover.Dispose();
            base.Dispose(disposing);
        }
    }
}
