using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using IPTray.UI.Controls;

namespace IPTray.UI
{
    public enum ConfirmResult
    {
        Cancel,
        Discard,
        Save
    }

    public class ConfirmDialog : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private ConfirmResult _result = ConfirmResult.Cancel;

        private float _scale = 1f;

        private int S(int px)
        {
            return Theme.S(px, _scale);
        }

        private ConfirmDialog(string title, string message)
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                _scale = g.DpiX / 96f;
            Text = title;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Tokens.Surface;
            ClientSize = new Size(S(400), S(190));
            DoubleBuffered = true;
            KeyPreview = true;
            Font = Theme.Px(15f, FontWeight.Regular);

            Label heading = new Label();
            heading.Text = title;
            heading.Font = Theme.Px(20f, FontWeight.Semibold);
            heading.ForeColor = Tokens.Ink;
            heading.BackColor = Tokens.Surface;
            heading.AutoSize = false;
            heading.SetBounds(S(20), S(18), S(360), S(30));
            Controls.Add(heading);

            Label text = new Label();
            text.Text = message;
            text.Font = Theme.Px(13f, FontWeight.Regular);
            text.ForeColor = Tokens.Ink2;
            text.BackColor = Tokens.Surface;
            text.AutoSize = false;
            text.SetBounds(S(20), S(56), S(360), S(50));
            Controls.Add(text);

            ApricotButton cancel = new ApricotButton();
            cancel.Text = "Отмена";
            cancel.SetBounds(S(20), S(132), S(90), S(34));
            cancel.Click += delegate { _result = ConfirmResult.Cancel; Close(); };
            Controls.Add(cancel);

            ApricotButton discard = new ApricotButton();
            discard.Text = "Не сохранять";
            discard.SetBounds(S(118), S(132), S(130), S(34));
            discard.Click += delegate { _result = ConfirmResult.Discard; Close(); };
            Controls.Add(discard);

            ApricotButton save = new ApricotButton();
            save.Text = "Сохранить";
            save.Primary = true;
            save.SetBounds(S(256), S(132), S(124), S(34));
            save.Click += delegate { _result = ConfirmResult.Save; Close(); };
            Controls.Add(save);

            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                Theme.NoteKeyboard();
                Invalidate(true);
                if (e.KeyCode == Keys.Escape)
                {
                    _result = ConfirmResult.Cancel;
                    Close();
                }
            };
        }

        protected override void OnShown(EventArgs e)
        {
            Theme.NoteMouse();
            base.OnShown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Theme.NoteMouse();
            base.OnMouseDown(e);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int round = 1;
                DwmSetWindowAttribute(Handle, 33, ref round, 4);
                int noBorder = unchecked((int)0xFFFFFFFE);
                DwmSetWindowAttribute(Handle, 34, ref noBorder, 4);
            }
            catch
            {
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0, 0, Width - 1, Height - 1), S(Tokens.RadiusXl)))
                Region = new Region(path);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(Tokens.Line, Math.Max(1f, _scale)))
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), S(Tokens.RadiusXl)))
                e.Graphics.DrawPath(pen, path);
        }

        public static ConfirmResult Ask(IWin32Window owner, string title, string message)
        {
            using (ConfirmDialog dialog = new ConfirmDialog(title, message))
            {
                dialog.ShowDialog(owner);
                return dialog._result;
            }
        }
    }
}
