using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace IPTray.UI.Controls
{
    public class TextField : Control
    {
        private const int EM_SETCUEBANNER = 0x1501;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private readonly TextBox _box;
        private string _labelText;
        private string _placeholder;
        private string _errorText;
        private bool _password;
        private bool _readOnly;
        private bool _mono;
        private bool _setting;
        private bool _active;

        public event EventHandler ValueChanged;

        public TextField()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 66;
            BackColor = Tokens.Bg;
            ForeColor = Tokens.Ink;
            Font = Theme.Font(9f, FontStyle.Regular);

            _box = new TextBox();
            _box.BorderStyle = BorderStyle.None;
            _box.BackColor = Tokens.Surface2;
            _box.ForeColor = Tokens.Ink;
            _box.Font = Theme.Font(10f, FontStyle.Regular);
            _box.TextChanged += BoxTextChanged;
            _box.GotFocus += delegate { _active = true; Invalidate(); };
            _box.LostFocus += delegate { _active = false; Invalidate(); };
            _box.HandleCreated += delegate { ApplyCue(); };
            Controls.Add(_box);
            LayoutBox();
        }

        public string Value
        {
            get { return _box.Text; }
            set
            {
                _setting = true;
                _box.Text = value ?? "";
                _setting = false;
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
            set { _placeholder = value; ApplyCue(); }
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
                _box.Font = value ? Theme.Mono(10f, FontStyle.Regular) : Theme.Font(10f, FontStyle.Regular);
                Invalidate();
            }
        }

        public char PasswordCharForTest
        {
            get { return _box.PasswordChar; }
        }

        private void BoxTextChanged(object sender, EventArgs e)
        {
            if (_setting)
                return;
            EventHandler handler = ValueChanged;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }

        private void ApplyCue()
        {
            if (_box.IsHandleCreated && !string.IsNullOrEmpty(_placeholder))
                SendMessage(_box.Handle, EM_SETCUEBANNER, (IntPtr)1, _placeholder);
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
            int top = 18 + (34 - _box.PreferredHeight) / 2;
            _box.SetBounds(18, top, Math.Max(10, Width - 36), _box.PreferredHeight);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Tokens.Bg);

            if (!string.IsNullOrEmpty(_labelText))
            {
                TextRenderer.DrawText(g, _labelText, Theme.Font(9f, FontStyle.Regular),
                    new Rectangle(0, 0, Width, 16), Tokens.Ink2,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            RectangleF field = new RectangleF(0.5f, 18.5f, Width - 1f, 33f);
            using (GraphicsPath path = Theme.RoundRect(field, Tokens.RadiusMd))
            using (SolidBrush brush = new SolidBrush(Tokens.Surface2))
                g.FillPath(brush, path);

            Color border = !string.IsNullOrEmpty(_errorText)
                ? Tokens.Danger
                : (_active ? Tokens.Accent : Tokens.ControlBorder);
            float width = (_active || !string.IsNullOrEmpty(_errorText)) ? 2f : 1f;
            using (Pen pen = new Pen(border, width))
            using (GraphicsPath path = Theme.RoundRect(field, Tokens.RadiusMd))
                g.DrawPath(pen, path);

            if (!string.IsNullOrEmpty(_errorText))
            {
                TextRenderer.DrawText(g, _errorText, Theme.Font(8.5f, FontStyle.Regular),
                    new Rectangle(0, 54, Width, 16), Tokens.Danger,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }
    }
}
