using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using IPTray.UI.Controls;
using SwitchControl = IPTray.UI.Controls.Switch;

namespace IPTray.UI
{
    public class PanelForm : Form, IPanelSink
    {
        private sealed class FlagBox : Control
        {
            private Image _image;

            public FlagBox()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                         ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Tokens.Bg;
            }

            public void SetImage(Image image)
            {
                if (ReferenceEquals(_image, image))
                    return;
                if (_image != null)
                    _image.Dispose();
                _image = image;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float k = DeviceDpi / 96f;
                g.Clear(Parent != null ? Parent.BackColor : Tokens.Bg);
                RectangleF box = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                using (GraphicsPath path = Theme.RoundRect(box, Tokens.RadiusSm * k))
                {
                    using (SolidBrush back = new SolidBrush(Tokens.Surface2))
                        g.FillPath(back, path);
                    if (_image != null)
                    {
                        GraphicsState state = g.Save();
                        g.SetClip(path);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.CompositingQuality = CompositingQuality.HighQuality;
                        // Fill the tile like object-fit: cover. FlagCDN images
                        // have different aspect ratios; containing them left
                        // visible empty strips for US/UK/etc.
                        float scale = Math.Max((Width - 2f) / _image.Width, (Height - 2f) / _image.Height);
                        int w = Math.Max(1, (int)Math.Round(_image.Width * scale));
                        int h = Math.Max(1, (int)Math.Round(_image.Height * scale));
                        g.DrawImage(_image, (Width - w) / 2f, (Height - h) / 2f, w, h);
                        g.Restore(state);
                    }
                    else
                    {
                        float icon = 20f * k;
                        Lucide.Draw(g, new RectangleF(Width / 2f - icon / 2f, Height / 2f - icon / 2f, icon, icon), Tokens.Ink2, LucideIcon.Globe);
                    }
                    using (Pen border = new Pen(Tokens.Line, Math.Max(1f, k)))
                        g.DrawPath(border, path);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && _image != null)
                    _image.Dispose();
                base.Dispose(disposing);
            }
        }

        private sealed class PingLine : Control
        {
            public string Line = "";
            public Tone Tone;

            public PingLine()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                         ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Tokens.Bg;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float k = DeviceDpi / 96f;
                g.Clear(Parent != null ? Parent.BackColor : Tokens.Bg);
                Color color = PanelForm.ToneColor(Tone);
                float dot = 8f * k;
                using (SolidBrush brush = new SolidBrush(color))
                    g.FillEllipse(brush, 0, (Height - dot) / 2f, dot, dot);
                TextRenderer.DrawText(g, Line, Theme.Px(13f, FontWeight.Regular),
                    new Rectangle((int)Math.Round(12f * k), 0, Width - (int)Math.Round(12f * k), Height), Tokens.Ink2,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding |
                    TextFormatFlags.NoPrefix);
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly float _scale;
        private readonly Label _caption;
        private readonly Label _ip;
        private readonly Label _location;
        private readonly FlagBox _flag;
        private readonly PingLine _ping;
        private readonly Label _accessCaption;
        private readonly Card _accessCard;
        private readonly Label _killTitle;
        private readonly Label _killSub;
        private readonly SwitchControl _killSwitch;
        private readonly Panel _divider;
        private readonly Label _proxyTitle;
        private readonly Label _proxyStatus;
        private readonly ApricotButton _proxyLink;
        private readonly SwitchControl _proxySwitch;
        private readonly Label _timeCaption;
        private readonly Card _timeCard;
        private readonly Label _tzTitle;
        private readonly SwitchControl _tzSwitch;
        private readonly Label _tzIpCaption;
        private readonly Label _tzIpValue;
        private readonly Label _tzRealCaption;
        private readonly Label _tzRealValue;
        private readonly ApricotButton _refresh;
        private readonly Timer _clock = new Timer();
        private readonly Timer _fade = new Timer();
        private readonly Stopwatch _fadeClock = Stopwatch.StartNew();
        private double _fadeStart;
        private int _fadeFromY;
        private int _fadeToY;
        private AppState _state = new AppState();
        private bool _updating;
        private string _flagPath = "";

        public event Action ToggleKillSwitch;
        public event Action ToggleProxy;
        public event Action OpenProxy;
        public event Action ToggleTimezone;
        public event Action RefreshAll;

        public PanelForm()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                _scale = g.DpiX / 96f;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Tokens.Bg;
            ForeColor = Tokens.Ink;
            DoubleBuffered = true;
            KeyPreview = true;
            Font = Theme.Px(15f, FontWeight.Regular);
            Text = "IP Tray";
            Width = S(360);
            Height = S(478);
            Opacity = 0;

            _caption = AddLabel("ВНЕШНИЙ IP", S(16), S(14), S(220), S(16),
                Theme.Px(12f, FontWeight.Medium), Tokens.Ink2, ContentAlignment.MiddleLeft);
            _ip = AddLabel("Получаю IP…", S(16), S(30), S(220), S(30),
                Theme.Px(20f, FontWeight.Semibold), Tokens.Ink, ContentAlignment.MiddleLeft);
            _location = AddLabel("", S(16), S(60), S(220), S(20),
                Theme.Px(13f, FontWeight.Regular), Tokens.Ink2, ContentAlignment.MiddleLeft);
            _location.AutoEllipsis = true;
            _location.Cursor = Cursors.Hand;
            _location.Click += delegate
            {
                if (!string.IsNullOrEmpty(_state.IpError) && RefreshAll != null)
                    RefreshAll();
            };

            _ping = new PingLine();
            _ping.SetBounds(S(16), S(88), S(220), S(18));
            Controls.Add(_ping);

            _flag = new FlagBox();
            _flag.SetBounds(S(248), S(16), S(96), S(68));
            Controls.Add(_flag);

            _accessCaption = AddLabel("ДОСТУП", S(16), S(112), S(160), S(16),
                Theme.Px(12f, FontWeight.Medium), Tokens.Ink2, ContentAlignment.MiddleLeft);

            _accessCard = new Card();
            _accessCard.SetBounds(S(16), S(136), S(328), S(130));
            Controls.Add(_accessCard);

            _killTitle = AddCardLabel(_accessCard, "Kill switch", S(16), S(8), S(220), S(20),
                Theme.Px(15f, FontWeight.Semibold), Tokens.Ink, ContentAlignment.MiddleLeft);
            _killSub = AddCardLabel(_accessCard, "Блокировать трафик мимо VPN", S(16), S(28), S(236), S(18),
                Theme.Px(12f, FontWeight.Regular), Tokens.Ink2, ContentAlignment.MiddleLeft);
            _killSub.AutoEllipsis = true;
            _killSwitch = new SwitchControl();
            _killSwitch.SetBounds(S(268), S(6), S(44), S(26));
            _killSwitch.Toggled += delegate { if (!_updating && ToggleKillSwitch != null) ToggleKillSwitch(); };
            _accessCard.Controls.Add(_killSwitch);

            _divider = new Panel();
            _divider.BackColor = Tokens.Line;
            _divider.SetBounds(S(16), S(54), S(296), 1);
            _accessCard.Controls.Add(_divider);

            _proxyTitle = AddCardLabel(_accessCard, "Прокси", S(16), S(60), S(220), S(20),
                Theme.Px(15f, FontWeight.Semibold), Tokens.Ink, ContentAlignment.MiddleLeft);
            _proxyStatus = AddCardLabel(_accessCard, "", S(16), S(80), S(236), S(18),
                Theme.Px(12f, FontWeight.Regular), Tokens.Ink2, ContentAlignment.MiddleLeft);
            _proxyStatus.AutoEllipsis = true;
            _proxyStatus.Cursor = Cursors.Hand;
            _proxyStatus.Click += delegate { if (OpenProxy != null) OpenProxy(); };
            _proxyLink = new ApricotButton();
            _proxyLink.Plain = true;
            _proxyLink.TextAlign = ContentAlignment.MiddleLeft;
            _proxyLink.Font = Theme.Px(12f, FontWeight.Medium);
            _proxyLink.Text = "Настроить";
            // Labels draw their text with a 3 px inner inset; the button's
            // glyph needs 2 px to land on the same left edge.
            _proxyLink.TextInset = 2;
            _proxyLink.SetBounds(S(16), S(98), S(160), S(20));
            _proxyLink.Click += delegate { if (OpenProxy != null) OpenProxy(); };
            _accessCard.Controls.Add(_proxyLink);
            _proxySwitch = new SwitchControl();
            _proxySwitch.SetBounds(S(268), S(58), S(44), S(26));
            _proxySwitch.Toggled += delegate { if (!_updating && ToggleProxy != null) ToggleProxy(); };
            _accessCard.Controls.Add(_proxySwitch);

            _timeCaption = AddLabel("ВРЕМЯ", S(16), S(290), S(160), S(16),
                Theme.Px(12f, FontWeight.Medium), Tokens.Ink2, ContentAlignment.MiddleLeft);

            _timeCard = new Card();
            _timeCard.SetBounds(S(16), S(314), S(328), S(94));
            Controls.Add(_timeCard);

            _tzTitle = AddCardLabel(_timeCard, "Пояс по IP", S(16), S(10), S(236), S(20),
                Theme.Px(15f, FontWeight.Semibold), Tokens.Ink, ContentAlignment.MiddleLeft);
            _tzSwitch = new SwitchControl();
            _tzSwitch.SetBounds(S(268), S(8), S(44), S(26));
            _tzSwitch.Toggled += delegate { if (!_updating && ToggleTimezone != null) ToggleTimezone(); };
            _timeCard.Controls.Add(_tzSwitch);

            _tzIpCaption = AddCardLabel(_timeCard, "IP", S(16), S(44), S(60), S(18),
                Theme.Px(12f, FontWeight.Regular), Tokens.Ink2, ContentAlignment.MiddleLeft);
            _tzIpValue = AddCardLabel(_timeCard, "—", S(80), S(44), S(232), S(18),
                Theme.MonoPx(12f, FontWeight.Regular), Tokens.Ink, ContentAlignment.MiddleRight);
            _tzIpValue.AutoEllipsis = true;
            _tzRealCaption = AddCardLabel(_timeCard, "Машина", S(16), S(64), S(60), S(18),
                Theme.Px(12f, FontWeight.Regular), Tokens.Ink2, ContentAlignment.MiddleLeft);
            _tzRealValue = AddCardLabel(_timeCard, "—", S(80), S(64), S(232), S(18),
                Theme.MonoPx(12f, FontWeight.Regular), Tokens.Ink, ContentAlignment.MiddleRight);
            _tzRealValue.AutoEllipsis = true;

            _refresh = new ApricotButton();
            _refresh.Text = "Обновить";
            _refresh.Icon = LucideIcon.RefreshCw;
            _refresh.SetBounds(S(16), S(428), S(328), S(34));
            _refresh.Click += delegate { if (RefreshAll != null) RefreshAll(); };
            Controls.Add(_refresh);

            _clock.Interval = 1000;
            _clock.Tick += delegate { if (Visible) UpdateZones(); };

            _fade.Interval = 16;
            _fade.Tick += delegate { FadeTick(); };

            Deactivate += delegate { if (Visible) HidePanel(); };
        }

        public void ShowPanel()
        {
            UpdateZones();
            PlaceNearTray();
            Opacity = 0;
            Theme.NoteMouse();
            Show();
            Activate();
            if (_killSwitch.Enabled)
                _killSwitch.Focus();
            else
                _refresh.Focus();
            _clock.Start();

            if (Motion.AnimationsEnabled)
            {
                _fadeFromY = Top + S(4);
                _fadeToY = Top;
                Top = _fadeFromY;
                _fadeStart = _fadeClock.Elapsed.TotalMilliseconds;
                _fade.Start();
            }
            else
            {
                Opacity = 1;
            }
        }

        public void HidePanel()
        {
            _clock.Stop();
            _fade.Stop();
            Hide();
        }

        private void FadeTick()
        {
            double t = (_fadeClock.Elapsed.TotalMilliseconds - _fadeStart) / Tokens.DurationAppear;
            if (t >= 1.0)
            {
                Opacity = 1;
                Top = _fadeToY;
                _fade.Stop();
                return;
            }
            double e = Motion.EaseOut(t);
            Opacity = e;
            Top = _fadeFromY + (int)Math.Round((_fadeToY - _fadeFromY) * e);
        }

        private void PlaceNearTray()
        {
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            int x = area.Right - Width - S(12);
            int y = area.Bottom - Height - S(12);
            if (x < area.Left + S(8)) x = area.Left + S(8);
            if (y < area.Top + S(8)) y = area.Top + S(8);
            Location = new Point(x, y);
        }

        public void Render(AppState state)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<AppState>(Update), state);
                return;
            }
            Update(state);
        }

        public void Update(AppState state)
        {
            _state = state;
            _updating = true;

            if (state.IpLoading)
            {
                _ip.Text = "Получаю IP…";
                _ip.ForeColor = Tokens.Ink2;
                _location.Text = "";
                _location.ForeColor = Tokens.Ink2;
                _flag.SetImage(null);
                _flagPath = "";
                _ping.Line = "Пинг 1.1.1.1 · …";
                _ping.Tone = Tone.Neutral;
            }
            else if (!string.IsNullOrEmpty(state.IpError))
            {
                _ip.Text = PanelText.ErrorState().Text;
                _ip.ForeColor = Tokens.Danger;
                _location.Text = "Повторить";
                _location.ForeColor = Tokens.AccentText;
                _flag.SetImage(null);
                _flagPath = "";
            }
            else
            {
                _ip.Text = state.Ip != null && !string.IsNullOrEmpty(state.Ip.Ip) ? state.Ip.Ip : "—";
                _ip.ForeColor = Tokens.Ink;
                _location.Text = state.Ip != null ? state.Ip.Location : "";
                _location.ForeColor = Tokens.Ink2;
                if (state.FlagPath != _flagPath)
                {
                    _flagPath = state.FlagPath ?? "";
                    _flag.SetImage(LoadFlag(_flagPath));
                }
            }

            if (!state.IpLoading && !state.PingLoading)
            {
                PanelTextResult ping = PanelText.Ping(state.Ping);
                _ping.Line = "Пинг 1.1.1.1 · " + ping.Text;
                _ping.Tone = ping.Tone;
            }
            else if (state.PingLoading)
            {
                _ping.Line = "Пинг 1.1.1.1 · …";
                _ping.Tone = Tone.Neutral;
            }

            _killSwitch.Enabled = state.KillSwitchAvailable;
            _killSwitch.SetOn(state.KillSwitchOn, false);
            _killTitle.ForeColor = state.KillSwitchAvailable ? Tokens.Ink : Tokens.Ink3;
            if (!state.KillSwitchAvailable)
            {
                _killSub.Text = "Нужны права администратора";
                _killSub.ForeColor = Tokens.Warning;
            }
            else if (!string.IsNullOrEmpty(state.KillSwitchError))
            {
                _killSub.Text = state.KillSwitchError;
                _killSub.ForeColor = Tokens.Warning;
            }
            else
            {
                _killSub.Text = "Блокировать трафик мимо VPN";
                _killSub.ForeColor = Tokens.Ink2;
            }

            ProxyView view = new ProxyView();
            view.Configured = state.ProxyConfigured;
            view.Enabled = state.ProxyEnabled;
            view.Running = state.ProxyRunning;
            view.Blocked = state.ProxyBlocked;
            view.Error = state.ProxyError;
            view.LocalPort = state.LocalPort;
            PanelTextResult proxy = PanelText.Proxy(view);
            _proxySwitch.Enabled = state.ProxyConfigured;
            _proxySwitch.SetOn(state.ProxyEnabled, false);
            if (state.ProxyConfigured)
            {
                _proxyStatus.Text = proxy.Text;
                _proxyStatus.ForeColor = ToneColor(proxy.Tone);
                _proxyLink.Text = "Настроить";
            }
            else
            {
                _proxyStatus.Text = "Прокси не настроен";
                _proxyStatus.ForeColor = Tokens.Ink2;
                _proxyLink.Text = "Настроить прокси…";
            }

            _tzSwitch.Enabled = state.TimezoneAvailable;
            _tzSwitch.SetOn(state.TimezoneOn, false);
            _tzTitle.ForeColor = state.TimezoneAvailable ? Tokens.Ink : Tokens.Ink3;
            UpdateZones();

            bool refreshing = state.IpLoading || state.PingLoading;
            _refresh.Enabled = !refreshing;
            _refresh.Spinning = refreshing;
            _refresh.Text = refreshing ? "Обновляю…" : "Обновить";
            _refresh.Invalidate();

            _updating = false;
        }

        private void UpdateZones()
        {
            if (_state.Ip == null)
            {
                _tzIpValue.Text = "—";
                _tzRealValue.Text = "—";
                return;
            }
            ZoneText text = PanelText.Zone(
                _state.Ip.TimeZone,
                _state.Ip.TimeZoneOffset,
                DateTime.UtcNow,
                _state.ZoneReal);
            _tzIpValue.Text = string.IsNullOrEmpty(_state.ZoneIp) ? text.Ip : _state.ZoneIp;
            _tzRealValue.Text = text.Real;
        }

        private static Image LoadFlag(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return null;
            try
            {
                using (FileStream stream = File.OpenRead(path))
                using (Image source = Image.FromStream(stream))
                    return new Bitmap(source);
            }
            catch
            {
                return null;
            }
        }

        public static Color ToneColor(Tone tone)
        {
            switch (tone)
            {
                case Tone.Success: return Tokens.Success;
                case Tone.Warning: return Tokens.Warning;
                case Tone.Danger: return Tokens.Danger;
                case Tone.Accent: return Tokens.AccentText;
                default: return Tokens.Ink2;
            }
        }

        private Label AddLabel(string text, int x, int y, int w, int h, Font font, Color color, ContentAlignment align)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = font;
            label.ForeColor = color;
            label.BackColor = Tokens.Bg;
            label.AutoSize = false;
            label.TextAlign = align;
            label.SetBounds(x, y, w, h);
            Controls.Add(label);
            return label;
        }

        private Label AddCardLabel(Control parent, string text, int x, int y, int w, int h, Font font, Color color, ContentAlignment align)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = font;
            label.ForeColor = color;
            label.BackColor = Tokens.Surface;
            label.AutoSize = false;
            label.TextAlign = align;
            label.SetBounds(x, y, w, h);
            parent.Controls.Add(label);
            return label;
        }

        private int S(int px)
        {
            return Theme.S(px, _scale);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                cp.ExStyle |= 0x00000080;    // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                // Region draws the 20 px Apricot radius. Letting DWM round and
                // draw its own border would add an 8 px gray halo on top.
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
            float k = DeviceDpi / 96f;
            using (Pen pen = new Pen(Tokens.Line, Math.Max(1f, k)))
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), S(Tokens.RadiusXl)))
                e.Graphics.DrawPath(pen, path);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Theme.NoteMouse();
            base.OnMouseDown(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            Theme.NoteKeyboard();
            Invalidate(true);
            if (e.KeyCode == Keys.Escape)
            {
                HidePanel();
                e.Handled = true;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _clock.Stop();
                _clock.Dispose();
                _fade.Stop();
                _fade.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
