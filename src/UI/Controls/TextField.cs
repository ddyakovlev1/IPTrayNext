using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IPTray.UI.Controls
{
    public class TextField : Control
    {
        private readonly TextBox _box;
        private readonly Label _placeholderLabel;
        private readonly AnimatedFloat _focus;
        private string _labelText;
        private string _placeholder;
        private string _errorText;
        private bool _password;
        private bool _readOnly;
        private bool _mono;
        private bool _setting;

        public event EventHandler ValueChanged;

        public TextField()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 72;
            BackColor = Tokens.Bg;
            ForeColor = Tokens.Ink;
            Font = Theme.Px(15f, FontWeight.Regular);
            _focus = new AnimatedFloat(this, 0f);

            _box = new TextBox();
            _box.BorderStyle = BorderStyle.None;
            _box.BackColor = Tokens.Surface2;
            _box.ForeColor = Tokens.Ink;
            _box.Font = Theme.Px(15f, FontWeight.Regular);
            _box.TextChanged += BoxTextChanged;
            _box.GotFocus += delegate { _focus.To(1f, Tokens.DurationCheck); UpdatePlaceholder(); Invalidate(); };
            _box.LostFocus += delegate { _focus.To(0f, Tokens.DurationCheck); UpdatePlaceholder(); Invalidate(); };
            _box.KeyDown += delegate { Theme.NoteKeyboard(); };
            _box.MouseDown += delegate { Theme.NoteMouse(); };
            Controls.Add(_box);

            _placeholderLabel = new Label();
            _placeholderLabel.AutoSize = false;
            _placeholderLabel.BackColor = Tokens.Surface2;
            _placeholderLabel.ForeColor = Tokens.Ink3;
            _placeholderLabel.Font = Theme.Px(15f, FontWeight.Regular);
            _placeholderLabel.TextAlign = ContentAlignment.MiddleLeft;
            _placeholderLabel.Cursor = Cursors.IBeam;
            _placeholderLabel.MouseDown += delegate { Theme.NoteMouse(); _box.Focus(); };
            Controls.Add(_placeholderLabel);
            _placeholderLabel.BringToFront();

            LayoutBox();
            UpdatePlaceholder();
        }

        public string Value
        {
            get { return _box.Text; }
            set
            {
                _setting = true;
                _box.Text = value ?? "";
                _setting = false;
                UpdatePlaceholder();
                Invalidate();
            }
        }

        public string LabelText
        {
            get { return _labelText; }
            set { _labelText = value; Invalidate(); }
        }

        public string Placeholder
        {
            get { return _placeholder; }
            set { _placeholder = value; _placeholderLabel.Text = value ?? ""; UpdatePlaceholder(); }
        }

        public string ErrorText
        {
            get { return _errorText; }
            set { _errorText = value; Invalidate(); }
        }

        public bool Password
        {
            get { return _password; }
            set
            {
                _password = value;
                _box.UseSystemPasswordChar = false;
                _box.PasswordChar = value ? '\u25CF' : '\0';
                Invalidate();
            }
        }

        public bool ReadOnly
        {
            get { return _readOnly; }
            set
            {
                _readOnly = value;
                _box.ReadOnly = value;
                _box.ForeColor = value ? Tokens.Ink2 : Tokens.Ink;
                Invalidate();
            }
        }

        public bool Mono
        {
            get { return _mono; }
            set
            {
                _mono = value;
                _box.Font = value ? Theme.MonoPx(13f, FontWeight.Regular) : Theme.Px(15f, FontWeight.Regular);
                _placeholderLabel.Font = _box.Font;
                LayoutBox();
                Invalidate();
            }
        }

        public char PasswordCharForTest
        {
            get { return _box.PasswordChar; }
        }

        private void BoxTextChanged(object sender, EventArgs e)
        {
            UpdatePlaceholder();
            if (_setting)
                return;
            EventHandler handler = ValueChanged;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }

        private void UpdatePlaceholder()
        {
            _placeholderLabel.Visible = string.IsNullOrEmpty(_box.Text) && !_box.Focused && !string.IsNullOrEmpty(_placeholder);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            _box.Enabled = Enabled;
            _placeholderLabel.Enabled = Enabled;
            _box.BackColor = Enabled ? Tokens.Surface2 : Theme.Disabled(Tokens.Surface2, Parent != null ? Parent.BackColor : Tokens.Bg);
            _box.ForeColor = Enabled ? (_readOnly ? Tokens.Ink2 : Tokens.Ink) : Tokens.Ink3;
            _placeholderLabel.BackColor = _box.BackColor;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Theme.NoteMouse();
            base.OnMouseDown(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            Theme.NoteKeyboard();
            base.OnKeyDown(e);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutBox();
        }

        private void LayoutBox()
        {
            if (_box == null)
                return;
            float k = DeviceDpi / 96f;
            int top = (int)Math.Round(22f * k + (34f * k - _box.PreferredHeight) / 2f);
            _box.SetBounds((int)Math.Round(18f * k), top,
                Math.Max(10, Width - (int)Math.Round(36f * k)), _box.PreferredHeight);
            // Keep the opaque placeholder background inside the rounded field.
            // Starting at 22px covered the top and bottom border lines and left
            // bracket-like stubs at the rounded sides. The 30px height keeps the
            // text vertically centered in the 34px field.
            _placeholderLabel.SetBounds((int)Math.Round(18f * k), (int)Math.Round(24f * k),
                Math.Max(10, Width - (int)Math.Round(36f * k)), (int)Math.Round(30f * k));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = DeviceDpi / 96f;
            Color parent = Parent != null ? Parent.BackColor : Tokens.Bg;
            g.Clear(parent);

            if (!string.IsNullOrEmpty(_labelText))
            {
                TextRenderer.DrawText(g, _labelText, Theme.Px(13f, FontWeight.Regular),
                    new Rectangle(0, 0, Width, (int)Math.Round(18f * k)), Enabled ? Tokens.Ink2 : Tokens.Ink3,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            RectangleF field = new RectangleF(0.5f, 22.5f * k, Width - 1f, 33f * k);
            Color fieldFill = Enabled ? Tokens.Surface2 : Theme.Disabled(Tokens.Surface2, parent);
            using (GraphicsPath path = Theme.RoundRect(field, Tokens.RadiusMd * k))
            using (SolidBrush brush = new SolidBrush(fieldFill))
                g.FillPath(brush, path);

            bool error = !string.IsNullOrEmpty(_errorText);
            Color border = error
                ? Tokens.Danger
                : Theme.Mix(Tokens.ControlBorder, Tokens.Accent, _focus.Value);
            using (GraphicsPath path = Theme.RoundRect(field, Tokens.RadiusMd * k))
            using (Pen pen = new Pen(border, Math.Max(1f, k)))
                g.DrawPath(pen, path);

            if (error || _focus.Value > 0.02f)
            {
                using (GraphicsPath path = Theme.RoundRect(
                    new RectangleF(1.5f * k, 23.5f * k, Width - 3f * k, 31f * k), Tokens.RadiusMd * k - k))
                using (Pen pen = new Pen(border, error ? Math.Max(1f, k) : Math.Max(0.1f, _focus.Value * k)))
                    g.DrawPath(pen, path);
            }

            if (error)
            {
                TextRenderer.DrawText(g, _errorText, Theme.Px(12f, FontWeight.Regular),
                    new Rectangle(0, (int)Math.Round(57f * k), Width, (int)Math.Round(15f * k)), Tokens.Danger,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding |
                    TextFormatFlags.NoPrefix);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _focus.Dispose();
            base.Dispose(disposing);
        }
    }
}
