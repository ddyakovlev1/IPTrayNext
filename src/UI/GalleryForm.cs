using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using IPTray.UI.Controls;

namespace IPTray.UI
{
    public class GalleryForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public GalleryForm()
        {
            Text = "Apricot — витрина";
            BackColor = Tokens.Bg;
            ForeColor = Tokens.Ink;
            Font = Theme.Px(15f, FontWeight.Regular);
            ClientSize = new Size(760, 560);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            TopMost = true;

            AddLabel("Apricot", 24, 18, 28f, FontWeight.Bold, Tokens.Ink);
            AddLabel("Только тёмная тема. Оранжевый — включённое состояние и одна главная кнопка.",
                24, 56, 13f, FontWeight.Regular, Tokens.Ink2);

            AddLabel("СВИТЧИ", 24, 104, 12f, FontWeight.Medium, Tokens.Ink2);
            Switch on = new Switch { Location = new Point(150, 97) };
            on.SetOn(true, false);
            Controls.Add(on);
            Switch off = new Switch { Location = new Point(230, 97) };
            Controls.Add(off);

            AddLabel("КНОПКИ", 24, 150, 12f, FontWeight.Medium, Tokens.Ink2);
            ApricotButton refresh = new ApricotButton
            {
                Text = "Обновить",
                Icon = LucideIcon.RefreshCw,
                Location = new Point(150, 143),
                Size = new Size(140, 34)
            };
            Controls.Add(refresh);
            ApricotButton save = new ApricotButton
            {
                Text = "Сохранить",
                Primary = true,
                Location = new Point(300, 143),
                Size = new Size(140, 34)
            };
            Controls.Add(save);
            AddIconButton(LucideIcon.Copy, 470, 142, false);
            AddIconButton(LucideIcon.Eye, 516, 142, false);
            AddIconButton(LucideIcon.Settings, 562, 142, false);
            AddIconButton(LucideIcon.Plus, 608, 142, true);

            AddLabel("ПОЛЯ", 24, 208, 12f, FontWeight.Medium, Tokens.Ink2);
            TextField host = new TextField
            {
                LabelText = "Адрес",
                Placeholder = "proxy.example.com",
                Location = new Point(150, 200),
                Width = 300
            };
            Controls.Add(host);
            TextField password = new TextField
            {
                LabelText = "Пароль",
                Password = true,
                Value = "secret",
                Location = new Point(470, 200),
                Width = 250
            };
            Controls.Add(password);
            TextField port = new TextField
            {
                LabelText = "Порт",
                Value = "70000",
                ErrorText = "Порт должен быть 1–65535",
                Location = new Point(150, 286),
                Width = 300
            };
            Controls.Add(port);
            TextField local = new TextField
            {
                LabelText = "Локальный вход",
                Value = "http://127.0.0.1:18080",
                Mono = true,
                ReadOnly = true,
                Location = new Point(470, 286),
                Width = 250
            };
            Controls.Add(local);

            AddLabel("ПЛАШКИ", 24, 390, 12f, FontWeight.Medium, Tokens.Ink2);
            Chip neutral = new Chip
            {
                Text = "По дате",
                Location = new Point(150, 386),
                Width = 160
            };
            Controls.Add(neutral);
            Chip changed = new Chip
            {
                Text = "Изменено",
                Changed = true,
                Location = new Point(322, 386),
                Width = 160
            };
            Controls.Add(changed);

            AddLabel("ИКОНКИ", 24, 440, 12f, FontWeight.Medium, Tokens.Ink2);
            Panel icons = new Panel { Location = new Point(150, 432), Size = new Size(560, 70), BackColor = Tokens.Bg };
            icons.Paint += PaintIcons;
            Controls.Add(icons);
        }

        private void AddLabel(string text, int x, int y, float px, FontWeight weight, Color color)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = Theme.Px(px, weight);
            label.ForeColor = color;
            label.BackColor = Tokens.Bg;
            label.AutoSize = true;
            label.Location = new Point(x, y);
            Controls.Add(label);
        }

        private void AddIconButton(LucideIcon icon, int x, int y, bool primary)
        {
            IconButton button = new IconButton { Icon = icon, Primary = primary, Location = new Point(x, y) };
            Controls.Add(button);
        }

        private void PaintIcons(object sender, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(Tokens.Bg);
            LucideIcon[] icons = new LucideIcon[]
            {
                LucideIcon.Check, LucideIcon.X, LucideIcon.RefreshCw, LucideIcon.Settings,
                LucideIcon.Copy, LucideIcon.Eye, LucideIcon.EyeOff, LucideIcon.Globe,
                LucideIcon.Plus, LucideIcon.ArrowUp
            };
            for (int i = 0; i < icons.Length; i++)
            {
                Lucide.Draw(e.Graphics, new RectangleF(10 + i * 52, 24, 24, 24), Tokens.Ink2, icons[i]);
            }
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
                int dark = 1;
                DwmSetWindowAttribute(Handle, 20, ref dark, 4);
                DwmSetWindowAttribute(Handle, 19, ref dark, 4);
            }
            catch
            {
            }
        }
    }
}
