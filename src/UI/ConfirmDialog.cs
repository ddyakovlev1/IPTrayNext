using System;
using System.Drawing;
using System.Drawing.Drawing2D;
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
        private ConfirmResult _result = ConfirmResult.Cancel;

        private ConfirmDialog(string title, string message)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Tokens.Surface;
            ClientSize = new Size(380, 190);
            DoubleBuffered = true;
            KeyPreview = true;

            Label heading = new Label();
            heading.Text = title;
            heading.Font = Theme.Font(12f, FontStyle.Bold);
            heading.ForeColor = Tokens.Ink;
            heading.BackColor = Tokens.Surface;
            heading.AutoSize = false;
            heading.SetBounds(20, 20, 340, 26);
            Controls.Add(heading);

            Label text = new Label();
            text.Text = message;
            text.Font = Theme.Font(9.5f, FontStyle.Regular);
            text.ForeColor = Tokens.Ink2;
            text.BackColor = Tokens.Surface;
            text.AutoSize = false;
            text.SetBounds(20, 54, 340, 54);
            Controls.Add(text);

            ApricotButton cancel = new ApricotButton();
            cancel.Text = "Отмена";
            cancel.SetBounds(24, 132, 100, 34);
            cancel.Click += delegate { _result = ConfirmResult.Cancel; Close(); };
            Controls.Add(cancel);

            ApricotButton discard = new ApricotButton();
            discard.Text = "Не сохранять";
            discard.SetBounds(134, 132, 110, 34);
            discard.Click += delegate { _result = ConfirmResult.Discard; Close(); };
            Controls.Add(discard);

            ApricotButton save = new ApricotButton();
            save.Text = "Сохранить";
            save.Primary = true;
            save.SetBounds(254, 132, 100, 34);
            save.Click += delegate { _result = ConfirmResult.Save; Close(); };
            Controls.Add(save);

            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    _result = ConfirmResult.Cancel;
                    Close();
                }
            };
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0, 0, Width - 1, Height - 1), Tokens.RadiusXl))
                Region = new Region(path);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(Tokens.Line))
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Tokens.RadiusXl))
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
