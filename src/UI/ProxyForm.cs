using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using IPTray.Proxy;
using IPTray.UI.Controls;

namespace IPTray.UI
{
    public class ProxyForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly float _scale;
        private readonly ProxyFormModel _model;
        private readonly Func<ProxyStatus> _statusProvider;
        private readonly Label _headerTitle;
        private readonly Label _headerSub;
        private readonly Switch _master;
        private readonly IconButton _close;
        private readonly Label _serverCaption;
        private readonly Card _serverCard;
        private readonly SegmentedControl _type;
        private readonly ApricotButton _paste;
        private readonly TextField _host;
        private readonly TextField _port;
        private readonly TextField _login;
        private readonly TextField _password;
        private readonly Label _passwordToggle;
        private readonly Label _routingCaption;
        private readonly Card _routingCard;
        private readonly Label _ignoreTitle;
        private readonly Switch _ignoreSwitch;
        private readonly Label _ignoreSub;
        private readonly Label _geoNote;
        private readonly Panel _divider;
        private readonly Label _timezoneTitle;
        private readonly Switch _timezoneSwitch;
        private readonly Label _timezoneSub;
        private readonly Label _localCaption;
        private readonly Card _localCard;
        private readonly Label _localUrl;
        private readonly IconButton _copy;
        private readonly TextField _localPort;
        private readonly Label _localHint;
        private readonly ApricotButton _test;
        private readonly Label _testStatus;
        private readonly Label _status;
        private readonly ApricotButton _save;
        private readonly ApricotButton _closeButton;
        private readonly Timer _timer = new Timer();
        private bool _updating;
        private bool _dragging;
        private bool _closing;
        private Point _dragOffset;

        public event Func<ProxyConfig, bool, bool> SaveRequested;
        public event Action<ProxyConfig> TestRequested;
        public event Action<bool> TimezoneChanged;
        public event Action ClosedEvent;

        public ProxyForm(ProxyConfig config, Func<ProxyStatus> statusProvider, bool timezoneEnabled)
        {
            using (Graphics g = CreateGraphics())
                _scale = g.DpiX / 96f;

            _statusProvider = statusProvider;
            _model = new ProxyFormModel(config, timezoneEnabled);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Tokens.Bg;
            ForeColor = Tokens.Ink;
            DoubleBuffered = true;
            KeyPreview = true;
            Font = Theme.Font(9.5f, FontStyle.Regular);
            ClientSize = new Size(S(480), S(756));
            Text = "IP Tray — Прокси";
            // 150–200% DPI makes the fixed height taller than a 1080p screen;
            // cap to the work area and let the form scroll instead of hiding
            // the footer.
            AutoScroll = true;
            int maxHeight = Screen.FromPoint(Cursor.Position).WorkingArea.Height - S(24);
            if (ClientSize.Height > maxHeight)
                ClientSize = new Size(ClientSize.Width, maxHeight);

            _headerTitle = AddLabel(this, "Прокси", S(16), S(14), S(220), S(26),
                Theme.Font(15f, FontStyle.Bold), Tokens.Ink);
            _headerSub = AddLabel(this, "Приложения ходят через прокси даже при kill switch",
                S(16), S(40), S(350), S(18), Theme.Font(9.2f, FontStyle.Regular), Tokens.Ink2);

            _master = new Switch();
            _master.SetBounds(S(374), S(16), S(44), S(26));
            _master.SetOn(config.Enabled, false);
            _master.Toggled += delegate { MasterToggled(); };
            Controls.Add(_master);

            _close = new IconButton();
            _close.Icon = LucideIcon.X;
            _close.SetBounds(S(428), S(14), S(36), S(36));
            _close.Click += delegate { CloseRequested(); };
            Controls.Add(_close);

            _serverCaption = AddLabel(this, "СЕРВЕР", S(16), S(72), S(200), S(14),
                Theme.Font(8.5f, FontStyle.Bold), Tokens.Ink2);
            _serverCard = new Card();
            _serverCard.SetBounds(S(16), S(88), S(448), S(272));
            Controls.Add(_serverCard);

            _type = new SegmentedControl();
            _type.Options = new string[] { "SOCKS5", "HTTP" };
            _type.SelectedIndex = config.Type == "http" ? 1 : 0;
            _type.SetBounds(S(16), S(12), S(160), S(30));
            _serverCard.Controls.Add(_type);

            _paste = new ApricotButton();
            _paste.Text = "Вставить из буфера";
            _paste.SetBounds(S(240), S(10), S(192), S(34));
            _paste.Click += delegate { PasteFromClipboard(); };
            _serverCard.Controls.Add(_paste);

            _host = new TextField();
            _host.LabelText = "Адрес";
            _host.Placeholder = "proxy.example.com";
            _host.Value = config.Host;
            _host.SetBounds(S(16), S(50), S(416), S(66));
            _host.ValueChanged += delegate { SyncModel(); UpdateSaveState(); };
            _serverCard.Controls.Add(_host);

            _port = new TextField();
            _port.LabelText = "Порт";
            _port.Placeholder = "1080";
            _port.Value = config.Port > 0 ? config.Port.ToString() : "";
            _port.SetBounds(S(16), S(120), S(120), S(66));
            _port.ValueChanged += delegate { SyncModel(); UpdateSaveState(); };
            _serverCard.Controls.Add(_port);

            _login = new TextField();
            _login.LabelText = "Логин";
            _login.Value = config.Username;
            _login.SetBounds(S(148), S(120), S(284), S(66));
            _login.ValueChanged += delegate { SyncModel(); UpdateSaveState(); };
            _serverCard.Controls.Add(_login);

            _password = new TextField();
            _password.LabelText = "Пароль";
            _password.Password = true;
            _password.Value = config.Password;
            _password.SetBounds(S(16), S(190), S(348), S(66));
            _password.ValueChanged += delegate { SyncModel(); UpdateSaveState(); };
            _serverCard.Controls.Add(_password);

            _passwordToggle = AddLabel(_serverCard, "Показать", S(372), S(192), S(76), S(20),
                Theme.Font(8.5f, FontStyle.Regular), Tokens.AccentText);
            _passwordToggle.Cursor = Cursors.Hand;
            _passwordToggle.Click += delegate { TogglePassword(); };

            _routingCaption = AddLabel(this, "МАРШРУТИЗАЦИЯ", S(16), S(376), S(240), S(14),
                Theme.Font(8.5f, FontStyle.Bold), Tokens.Ink2);
            _routingCard = new Card();
            _routingCard.SetBounds(S(16), S(392), S(448), S(124));
            Controls.Add(_routingCard);

            _ignoreTitle = AddLabel(_routingCard, "Игнорировать российские IP", S(16), S(12), S(300), S(18),
                Theme.Font(10.5f, FontStyle.Regular), Tokens.Ink);
            _ignoreSwitch = new Switch();
            _ignoreSwitch.SetBounds(S(400), S(10), S(44), S(26));
            _ignoreSwitch.SetOn(config.IgnoreRu, false);
            _ignoreSwitch.Toggled += delegate { RoutingToggled(); };
            _routingCard.Controls.Add(_ignoreSwitch);
            _ignoreSub = AddLabel(_routingCard, "Российские сайты идут через VPN, остальные — через прокси.",
                S(16), S(30), S(380), S(14), Theme.Font(8.5f, FontStyle.Regular), Tokens.Ink2);
            _geoNote = AddLabel(_routingCard, "Список RU-сетей не загружен", S(16), S(46), S(380), S(14),
                Theme.Font(8.5f, FontStyle.Regular), Tokens.Ink2);

            _divider = new Panel();
            _divider.BackColor = Tokens.Line;
            _divider.SetBounds(S(16), S(62), S(416), 1);
            _routingCard.Controls.Add(_divider);

            _timezoneTitle = AddLabel(_routingCard, "Часовой пояс по IP", S(16), S(72), S(300), S(18),
                Theme.Font(10.5f, FontStyle.Regular), Tokens.Ink);
            _timezoneSwitch = new Switch();
            _timezoneSwitch.SetBounds(S(400), S(70), S(44), S(26));
            _timezoneSwitch.SetOn(timezoneEnabled, false);
            _timezoneSwitch.Toggled += delegate { TimezoneToggled(); };
            _routingCard.Controls.Add(_timezoneSwitch);
            _timezoneSub = AddLabel(_routingCard, "Системный пояс следует за выходным IP.",
                S(16), S(90), S(380), S(14), Theme.Font(8.5f, FontStyle.Regular), Tokens.Ink2);

            _localCaption = AddLabel(this, "ЛОКАЛЬНЫЙ ВХОД", S(16), S(532), S(240), S(14),
                Theme.Font(8.5f, FontStyle.Bold), Tokens.Ink2);
            _localCard = new Card();
            _localCard.SetBounds(S(16), S(548), S(448), S(110));
            Controls.Add(_localCard);

            _localUrl = AddLabel(_localCard, "http://127.0.0.1:18080", S(16), S(12), S(360), S(18),
                Theme.Mono(9.5f, FontStyle.Regular), Tokens.Ink);
            _copy = new IconButton();
            _copy.Icon = LucideIcon.Copy;
            _copy.SetBounds(S(412), S(8), S(36), S(36));
            _copy.Click += delegate { CopyLocal(); };
            _localCard.Controls.Add(_copy);

            _localPort = new TextField();
            _localPort.LabelText = "Порт";
            _localPort.Value = _model.LocalPortText;
            _localPort.SetBounds(S(16), S(38), S(120), S(66));
            _localPort.ValueChanged += delegate { SyncModel(); UpdateLocalUrl(); UpdateSaveState(); };
            _localCard.Controls.Add(_localPort);

            _localHint = AddLabel(_localCard, "Только локально. Вход без пароля — так задумано.",
                S(148), S(42), S(290), S(30), Theme.Font(8.5f, FontStyle.Regular), Tokens.Ink2);

            _test = new ApricotButton();
            _test.Text = "Проверить";
            _test.SetBounds(S(16), S(674), S(120), S(34));
            _test.Click += delegate { TestClicked(); };
            Controls.Add(_test);

            _testStatus = AddLabel(this, "", S(148), S(674), S(316), S(34),
                Theme.Font(9f, FontStyle.Regular), Tokens.Ink2);
            _testStatus.AutoEllipsis = true;
            _testStatus.TextAlign = ContentAlignment.MiddleLeft;

            _status = AddLabel(this, "Мост выключен", S(16), S(716), S(230), S(20),
                Theme.Font(8.5f, FontStyle.Regular), Tokens.Ink2);
            _closeButton = new ApricotButton();
            _closeButton.Text = "Закрыть";
            _closeButton.SetBounds(S(252), S(708), S(100), S(34));
            _closeButton.Click += delegate { CloseRequested(); };
            Controls.Add(_closeButton);

            _save = new ApricotButton();
            _save.Text = "Сохранить";
            _save.Primary = true;
            _save.SetBounds(S(364), S(708), S(100), S(34));
            _save.Click += delegate { SaveClicked(); };
            Controls.Add(_save);

            _headerTitle.MouseDown += DragDown;
            _headerTitle.MouseMove += DragMove;
            _headerTitle.MouseUp += DragUp;
            _headerSub.MouseDown += DragDown;
            _headerSub.MouseMove += DragMove;
            _headerSub.MouseUp += DragUp;

            _type.SelectedIndexChanged += delegate { SyncModel(); UpdateSaveState(); };

            _timer.Interval = 500;
            _timer.Tick += delegate { RefreshStatus(); };
            _timer.Start();

            UpdateLocalUrl();
            UpdateSaveState();
        }

        public void ShowStatus(ProxyStatus status)
        {
            if (status == null)
                return;
            if (!string.IsNullOrEmpty(status.Error))
            {
                _status.Text = "Ошибка: " + status.Error;
                _status.ForeColor = Tokens.Danger;
            }
            else if (status.Blocked)
            {
                _status.Text = "Прокси остановлен: нет туннеля Happ";
                _status.ForeColor = Tokens.Warning;
            }
            else if (status.Running)
            {
                _status.Text = "Мост запущен · 127.0.0.1:" + status.LocalPort +
                    (status.Connections > 0 ? " · соединений: " + status.Connections : "");
                _status.ForeColor = Tokens.Success;
            }
            else
            {
                _status.Text = "Мост выключен";
                _status.ForeColor = Tokens.Ink2;
            }

            _geoNote.Text = status.GeoNote;
            _geoNote.ForeColor = status.GeoLoaded ? Tokens.Success : Tokens.Ink2;
        }

        public void ShowTestResult(bool ok, string text)
        {
            _test.Enabled = true;
            _test.Text = "Проверить";
            _testStatus.Text = text ?? "";
            _testStatus.ForeColor = ok ? Tokens.Success : Tokens.Danger;
        }

        public void SetEnabledState(bool enabled)
        {
            _updating = true;
            _master.SetOn(enabled, false);
            _model.SetField("enabled", enabled ? "true" : "false");
            _updating = false;
        }

        public void SetTimezoneState(bool enabled)
        {
            _updating = true;
            _timezoneSwitch.SetOn(enabled, false);
            _model.SetField("timezone", enabled ? "true" : "false");
            _updating = false;
        }

        private void RefreshStatus()
        {
            if (_statusProvider == null)
                return;
            try { ShowStatus(_statusProvider()); }
            catch { }
        }

        private void MasterToggled()
        {
            if (_updating)
                return;
            SyncModel();
            _model.SetField("enabled", _master.IsOn ? "true" : "false");
            ProxyConfig config;
            string error;
            if (_master.IsOn && !_model.TryBuild(out config, out error))
            {
                _updating = true;
                _master.SetOn(false, false);
                _updating = false;
                _model.SetField("enabled", "false");
                ShowError(error);
                return;
            }
            if (_model.TryBuild(out config, out error))
            {
                Func<ProxyConfig, bool, bool> handler = SaveRequested;
                if (handler == null || handler(config, _master.IsOn))
                {
                    _model.MarkSaved();
                    UpdateSaveState();
                }
                else
                {
                    ShowError(_model.Errors.Length > 0 ? _model.Errors[0] : "Не удалось включить прокси");
                }
            }
        }

        private void RoutingToggled()
        {
            if (_updating)
                return;
            SyncModel();
            _model.SetField("ignoreRu", _ignoreSwitch.IsOn ? "true" : "false");
            ProxyConfig config;
            string error;
            if (_model.TryBuild(out config, out error))
            {
                Func<ProxyConfig, bool, bool> handler = SaveRequested;
                if (handler == null || handler(config, _model.Enabled))
                {
                    _model.MarkSaved();
                    UpdateSaveState();
                }
            }
            else
            {
                _updating = true;
                _ignoreSwitch.SetOn(!_ignoreSwitch.IsOn, false);
                _updating = false;
                ShowError(error);
            }
        }

        private void TimezoneToggled()
        {
            if (_updating)
                return;
            _model.SetField("timezone", _timezoneSwitch.IsOn ? "true" : "false");
            Action<bool> handler = TimezoneChanged;
            if (handler != null)
                handler(_timezoneSwitch.IsOn);
            UpdateSaveState();
        }

        private void SaveClicked()
        {
            SyncModel();
            ProxyConfig config;
            string error;
            if (!_model.TryBuild(out config, out error))
            {
                ShowError(error);
                return;
            }
            Func<ProxyConfig, bool, bool> handler = SaveRequested;
            if (handler != null && !handler(config, _model.Enabled))
            {
                ShowError("Не удалось сохранить настройки");
                return;
            }
            _model.MarkSaved();
            UpdateSaveState();
            _testStatus.Text = "Сохранено";
            _testStatus.ForeColor = Tokens.Success;
        }

        private void TestClicked()
        {
            SyncModel();
            ProxyConfig config;
            string error;
            if (!_model.TryBuild(out config, out error))
            {
                ShowError(error);
                return;
            }
            _test.Enabled = false;
            _test.Text = "Проверяю…";
            _testStatus.Text = "Проверяю…";
            _testStatus.ForeColor = Tokens.Ink2;
            Action<ProxyConfig> handler = TestRequested;
            if (handler != null)
                handler(config);
        }

        private void PasteFromClipboard()
        {
            try
            {
                string text = Clipboard.GetText();
                ProxyConfig config = ProxyConfig.Parse(text);
                _updating = true;
                _type.SelectedIndex = config.Type == "http" ? 1 : 0;
                _host.Value = config.Host;
                _port.Value = config.Port > 0 ? config.Port.ToString() : "";
                _login.Value = config.Username;
                _password.Value = config.Password;
                _updating = false;
                SyncModel();
                UpdateSaveState();
                _testStatus.Text = "Данные вставлены";
                _testStatus.ForeColor = Tokens.Success;
            }
            catch (Exception ex)
            {
                ShowError(ex.Message);
            }
        }

        private void CopyLocal()
        {
            try
            {
                Clipboard.SetText(_localUrl.Text);
                _testStatus.Text = "Адрес скопирован";
                _testStatus.ForeColor = Tokens.Success;
            }
            catch (Exception ex)
            {
                ShowError(ex.Message);
            }
        }

        private void TogglePassword()
        {
            _password.Password = !_password.Password;
            _passwordToggle.Text = _password.Password ? "Показать" : "Скрыть";
        }

        private void SyncModel()
        {
            _model.SetField("type", _type.SelectedIndex == 1 ? "http" : "socks5");
            _model.SetField("host", _host.Value);
            _model.SetField("port", _port.Value);
            _model.SetField("username", _login.Value);
            _model.SetField("password", _password.Value);
            _model.SetField("localPort", _localPort.Value);
            _model.SetField("ignoreRu", _ignoreSwitch.IsOn ? "true" : "false");
            _model.SetField("timezone", _timezoneSwitch.IsOn ? "true" : "false");
        }

        private void UpdateSaveState()
        {
            SyncModel();
            _save.Enabled = _model.Dirty && _model.Errors.Length == 0;
        }

        private void UpdateLocalUrl()
        {
            int port;
            if (!int.TryParse((_localPort.Value ?? "").Trim(), out port) || port < 1 || port > 65535)
                port = 18080;
            _localUrl.Text = "http://127.0.0.1:" + port;
        }

        private void ShowError(string error)
        {
            _testStatus.Text = error ?? "";
            _testStatus.ForeColor = Tokens.Danger;
        }

        private void CloseRequested()
        {
            TryClose();
        }

        // Route every close (Esc, x, Alt+F4, exit from tray) through the dirty
        // check so edited fields are never lost silently.
        public bool TryClose()
        {
            if (_closing)
                return true;
            SyncModel();
            if (_model.Dirty)
            {
                ConfirmResult result = ConfirmDialog.Ask(this, "Сохранить изменения?", "Поля прокси изменены.");
                if (result == ConfirmResult.Cancel)
                    return false;
                if (result == ConfirmResult.Save)
                {
                    ProxyConfig config;
                    string error;
                    if (!_model.TryBuild(out config, out error))
                    {
                        ShowError(error);
                        return false;
                    }
                    Func<ProxyConfig, bool, bool> handler = SaveRequested;
                    if (handler != null && !handler(config, _model.Enabled))
                    {
                        ShowError("Не удалось сохранить настройки");
                        return false;
                    }
                    _model.MarkSaved();
                }
            }
            _closing = true;
            Close();
            return true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_closing && !TryClose())
                e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Stop();
            _timer.Dispose();
            Action handler = ClosedEvent;
            if (handler != null)
                handler();
            base.OnFormClosed(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                CloseRequested();
                e.Handled = true;
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000;
                cp.ExStyle |= 0x00000080;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int round = 2;
                DwmSetWindowAttribute(Handle, 33, ref round, 4);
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
            using (Pen pen = new Pen(Tokens.Line))
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), S(Tokens.RadiusXl)))
                e.Graphics.DrawPath(pen, path);
        }

        private void DragDown(object sender, MouseEventArgs e)
        {
            _dragging = true;
            _dragOffset = new Point(e.X, e.Y);
        }

        private void DragMove(object sender, MouseEventArgs e)
        {
            if (!_dragging)
                return;
            Point screen = ((Control)sender).PointToScreen(new Point(e.X, e.Y));
            Location = new Point(screen.X - _dragOffset.X, screen.Y - _dragOffset.Y);
        }

        private void DragUp(object sender, MouseEventArgs e)
        {
            _dragging = false;
        }

        private Label AddLabel(Control parent, string text, int x, int y, int w, int h, Font font, Color color)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = font;
            label.ForeColor = color;
            label.BackColor = parent is Card ? Tokens.Surface : Tokens.Bg;
            label.AutoSize = false;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.SetBounds(x, y, w, h);
            parent.Controls.Add(label);
            return label;
        }

        private int S(int px)
        {
            return Theme.S(px, _scale);
        }
    }
}
