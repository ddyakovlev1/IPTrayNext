using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using IPTray.Proxy;
using IPTray.UI.Controls;

namespace IPTray.UI
{
    public sealed class ConnectionsForm : Form
    {
        private const string HintText = "«ВПН» — напрямую из моста, без upstream.";

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

        private readonly float _scale;
        private readonly Func<ProxyConnectionsSnapshot> _snapshotProvider;
        private readonly Action<string, ProxyRoute> _routeChanged;
        private readonly Action<string> _routeReset;
        private readonly Action _resetRoutes;
        private readonly Label _headerTitle;
        private readonly IconButton _closeIcon;
        private readonly TextField _search;
        private readonly Card _list;
        private Region _listRegion;
        private readonly ConnectionEmptyState _empty;
        private readonly Label _hint;
        private readonly Label _rules;
        private readonly ApricotButton _reset;
        private readonly ApricotButton _close;
        private readonly Timer _timer = new Timer();
        private readonly Timer _messageTimer = new Timer();
        private readonly Timer _scrollIdle = new Timer();
        private readonly Dictionary<string, ConnectionRow> _rows =
            new Dictionary<string, ConnectionRow>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _rowOrder = new List<string>();
        private bool _dragging;
        private Point _dragOffset;
        private string _snapshotError = "";
        private bool _snapshotErrorInHint;
        private ProxyConnectionsSnapshot _lastSnapshot;
        private ProxyConnectionsSnapshot _pendingSnapshot;
        private Exception _pendingException;
        private bool _scrolling;
        private bool _applyingSnapshot;

        public ConnectionsForm(
            Func<ProxyConnectionsSnapshot> snapshotProvider,
            Action<string, ProxyRoute> routeChanged,
            Action<string> routeReset,
            Action resetRoutes)
        {
            // Do not create the form handle here; CenterScreen must see the
            // final outer size, like ProxyForm.
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                _scale = g.DpiX / 96f;

            _snapshotProvider = snapshotProvider;
            _routeChanged = routeChanged;
            _routeReset = routeReset;
            _resetRoutes = resetRoutes;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Tokens.Bg;
            ForeColor = Tokens.Ink;
            DoubleBuffered = true;
            KeyPreview = true;
            Font = Theme.Px(15f, FontWeight.Regular);
            ClientSize = new Size(S(480), S(582));
            Text = "IP Tray — Подключения";
            int maxHeight = Screen.FromPoint(Cursor.Position).WorkingArea.Height - S(24);
            AutoScroll = ClientSize.Height > maxHeight;
            if (ClientSize.Height > maxHeight)
                ClientSize = new Size(ClientSize.Width, maxHeight);

            _headerTitle = AddLabel(this, "Подключения", S(16), S(14), S(220), S(26),
                Theme.Px(20f, FontWeight.Semibold), Tokens.Ink);
            AddLabel(this, "Активные соединения и сохранённые правила", S(16), S(40), S(380), S(18),
                Theme.Px(13f, FontWeight.Regular), Tokens.Ink2);

            _closeIcon = new IconButton();
            _closeIcon.Icon = LucideIcon.X;
            _closeIcon.ToolTip = "Закрыть";
            _closeIcon.SetBounds(S(428), S(14), S(36), S(36));
            _closeIcon.Click += delegate { Close(); };
            Controls.Add(_closeIcon);

            _search = new TextField();
            _search.LabelText = "ПОИСК";
            _search.SetBounds(S(16), S(72), S(448), S(72));
            _search.ValueChanged += delegate { ApplyCurrentSnapshot(); };
            Controls.Add(_search);

            AddLabel(this, "ПОДКЛЮЧЕНИЯ И ПРАВИЛА", S(16), S(152), S(260), S(16),
                Theme.Px(12f, FontWeight.Medium), Tokens.Ink2);

            _list = new Card();
            _list.SetBounds(S(16), S(176), S(448), S(320));
            _list.AutoScroll = true;
            _list.HandleCreated += delegate { ApplyListTheme(); };
            _list.ClientSizeChanged += delegate
            {
                LayoutRows();
                ApplyListRegion();
            };
            Controls.Add(_list);
            ApplyListRegion();

            _empty = new ConnectionEmptyState();
            _empty.SetBounds(S(16), S(176), S(448), S(320));
            _empty.SetContent("Нет активных подключений",
                "Подключения появятся, когда приложение начнёт ходить через прокси");
            Controls.Add(_empty);

            _hint = AddLabel(this, HintText, S(16), S(504), S(448), S(18),
                Theme.Px(12f, FontWeight.Regular), Tokens.Ink2);

            _rules = AddLabel(this, "", S(16), S(538), S(180), S(20),
                Theme.Px(12f, FontWeight.Regular), Tokens.Ink2);
            _rules.Visible = false;

            _reset = new ApricotButton();
            _reset.Text = "Сбросить";
            _reset.Plain = true;
            _reset.Icon = LucideIcon.RotateCcw;
            _reset.SetBounds(S(200), S(532), S(100), S(34));
            _reset.Visible = false;
            _reset.Click += delegate { ResetAllClicked(); };
            Controls.Add(_reset);

            _close = new ApricotButton();
            _close.Text = "Закрыть";
            _close.SetBounds(S(364), S(532), S(100), S(34));
            _close.Click += delegate { Close(); };
            Controls.Add(_close);

            _headerTitle.MouseDown += DragDown;
            _headerTitle.MouseMove += DragMove;
            _headerTitle.MouseUp += DragUp;

            _timer.Interval = 500;
            _timer.Tick += delegate { RefreshSnapshot(); };
            _timer.Start();

            _list.ScrollActivity += delegate { OnListScrollActivity(); };
            _scrollIdle.Interval = 180;
            _scrollIdle.Tick += delegate { ApplyPendingSnapshot(); };

            _messageTimer.Interval = 2500;
            _messageTimer.Tick += delegate
            {
                _messageTimer.Stop();
                if (_rows.Count > 0 && !string.IsNullOrEmpty(_snapshotError))
                    ShowSnapshotError(_snapshotError);
                else
                    RestoreHint();
            };
        }

        private void RefreshSnapshot()
        {
            if (_snapshotProvider == null)
                return;
            try
            {
                ProxyConnectionsSnapshot snapshot = _snapshotProvider();
                if (snapshot == null)
                    throw new InvalidOperationException("Нет данных о подключениях");
                if (_scrolling)
                {
                    _pendingSnapshot = snapshot;
                    _pendingException = null;
                    return;
                }
                ApplySnapshot(snapshot);
            }
            catch (Exception ex)
            {
                if (_scrolling)
                {
                    _pendingSnapshot = null;
                    _pendingException = ex;
                    return;
                }
                ApplySnapshotError(ex);
            }
        }

        private void ApplySnapshotError(Exception ex)
        {
            string error = string.IsNullOrEmpty(ex.Message)
                ? "Не удалось получить состояние моста."
                : ex.Message;
            if (_rows.Count > 0)
            {
                _snapshotError = error;
                _list.Visible = true;
                _empty.Visible = false;
                ShowSnapshotError(error);
            }
            else
            {
                _snapshotError = "";
                _snapshotErrorInHint = false;
                ShowEmpty("Ошибка подключений", error);
            }
        }

        private void OnListScrollActivity()
        {
            if (_applyingSnapshot)
                return;
            _scrolling = true;
            _scrollIdle.Stop();
            _scrollIdle.Start();
        }

        private void ApplyPendingSnapshot()
        {
            _scrollIdle.Stop();
            _scrolling = false;
            ProxyConnectionsSnapshot snapshot = _pendingSnapshot;
            Exception error = _pendingException;
            _pendingSnapshot = null;
            _pendingException = null;
            if (snapshot != null)
                ApplySnapshot(snapshot);
            else if (error != null)
                ApplySnapshotError(error);
        }

        private void ApplySnapshot(ProxyConnectionsSnapshot snapshot)
        {
            if (_applyingSnapshot)
            {
                _pendingSnapshot = snapshot;
                return;
            }

            _applyingSnapshot = true;
            try
            {
                ApplySnapshotCore(snapshot);
            }
            finally
            {
                _applyingSnapshot = false;
            }
        }

        private void ApplySnapshotCore(ProxyConnectionsSnapshot snapshot)
        {
            _lastSnapshot = snapshot;
            bool hasRules = snapshot.RuleCount > 0;
            _rules.Text = "Правил: " + snapshot.RuleCount;
            _rules.Visible = hasRules;
            _reset.Visible = hasRules;

            List<ProxyConnectionGroup> groups = snapshot.Groups ?? new List<ProxyConnectionGroup>();
            List<ProxyConnectionGroup> visible = new List<ProxyConnectionGroup>(FilterGroups(groups));
            AddInactiveRules(visible, groups, snapshot.Rules);
            if (visible.Count > 0)
            {
                UpdateRows(visible);
                _list.Visible = true;
                _empty.Visible = false;
                _snapshotError = snapshot.Error ?? "";
                if (_snapshotError.Length > 0)
                {
                    ShowSnapshotError(_snapshotError);
                }
                else if (_snapshotErrorInHint)
                {
                    _snapshotErrorInHint = false;
                    if (!_messageTimer.Enabled)
                        RestoreHint();
                }
                return;
            }

            UpdateRows(visible);
            if (groups.Count > 0)
            {
                _snapshotError = snapshot.Error ?? "";
                if (_snapshotError.Length > 0)
                    ShowSnapshotError(_snapshotError);
                else if (!_messageTimer.Enabled)
                    RestoreHint();
                string query = (_search.Value ?? "").Trim();
                ShowEmpty("Ничего не найдено",
                    "По запросу «" + query + "» нет подключений.");
                return;
            }

            _snapshotError = "";
            _snapshotErrorInHint = false;
            if (!_messageTimer.Enabled)
                RestoreHint();
            if (!string.IsNullOrEmpty(snapshot.Error))
            {
                ShowEmpty("Ошибка моста", snapshot.Error);
                return;
            }
            if (!snapshot.Running)
            {
                ShowEmpty("Мост выключен", "Включите прокси, чтобы увидеть подключения.");
                return;
            }

            ShowEmpty("Нет активных подключений",
                "Подключения появятся, когда приложение начнёт ходить через прокси");
        }

        private void ApplyCurrentSnapshot()
        {
            if (_lastSnapshot == null)
                return;
            if (_scrolling)
            {
                _pendingSnapshot = _lastSnapshot;
                return;
            }
            ApplySnapshot(_lastSnapshot);
        }

        private List<ProxyConnectionGroup> FilterGroups(List<ProxyConnectionGroup> groups)
        {
            string query = (_search.Value ?? "").Trim();
            if (query.Length == 0)
                return groups;

            List<ProxyConnectionGroup> result = new List<ProxyConnectionGroup>();
            foreach (ProxyConnectionGroup group in groups)
            {
                if (ConnectionText.Matches(group.Host, query))
                    result.Add(group);
            }
            return result;
        }

        private void AddInactiveRules(
            List<ProxyConnectionGroup> visible,
            List<ProxyConnectionGroup> activeGroups,
            Dictionary<string, ProxyRoute> rules)
        {
            if (rules == null || rules.Count == 0)
                return;

            HashSet<string> active = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ProxyConnectionGroup group in activeGroups)
                active.Add(group.Host);

            string query = (_search.Value ?? "").Trim();
            foreach (KeyValuePair<string, ProxyRoute> pair in rules)
            {
                if (active.Contains(pair.Key))
                    continue;
                if (!ConnectionText.Matches(pair.Key, query))
                    continue;
                visible.Add(new ProxyConnectionGroup
                {
                    Host = pair.Key,
                    Connections = 0,
                    Route = pair.Value,
                    HasRule = true,
                    Inactive = true
                });
            }
        }

        private void UpdateRows(List<ProxyConnectionGroup> groups)
        {
            List<ProxyConnectionGroup> ordered = new List<ProxyConnectionGroup>(groups);
            ordered.Sort(delegate(ProxyConnectionGroup left, ProxyConnectionGroup right)
            {
                return StringComparer.OrdinalIgnoreCase.Compare(left.Host, right.Host);
            });

            bool layoutChanged = ordered.Count != _rowOrder.Count;
            if (!layoutChanged)
            {
                for (int i = 0; i < ordered.Count; i++)
                {
                    if (!string.Equals(ordered[i].Host, _rowOrder[i], StringComparison.OrdinalIgnoreCase))
                    {
                        layoutChanged = true;
                        break;
                    }
                }
            }

            string anchorHost = null;
            int anchorIndex = -1;
            int anchorOffset = 0;
            if (layoutChanged)
                FindVisibleAnchor(out anchorHost, out anchorIndex, out anchorOffset);

            HashSet<string> current = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ProxyConnectionGroup group in ordered)
                current.Add(group.Host);

            List<string> stale = new List<string>();
            foreach (string host in _rows.Keys)
                if (!current.Contains(host))
                    stale.Add(host);
            foreach (string host in stale)
            {
                ConnectionRow row = _rows[host];
                _rows.Remove(host);
                _list.Controls.Remove(row);
                row.Dispose();
            }

            _rowOrder.Clear();
            foreach (ProxyConnectionGroup group in ordered)
            {
                ConnectionRow row;
                if (!_rows.TryGetValue(group.Host, out row))
                {
                    row = new ConnectionRow(group, RowRouteChanged, RowRuleReset);
                    _rows[group.Host] = row;
                    _list.Controls.Add(row);
                }
                else
                {
                    row.UpdateGroup(group);
                }
                _rowOrder.Add(group.Host);
            }

            if (!layoutChanged)
                return;

            LayoutRows();
            RestoreVisibleAnchor(anchorHost, anchorIndex, anchorOffset);
        }

        private void FindVisibleAnchor(out string host, out int index, out int offset)
        {
            host = null;
            index = -1;
            offset = 0;
            int height = _list.ClientSize.Height;
            for (int i = 0; i < _rowOrder.Count; i++)
            {
                ConnectionRow row;
                if (!_rows.TryGetValue(_rowOrder[i], out row))
                    continue;
                if (row.Top + row.Height <= 0)
                    continue;
                if (row.Top >= height)
                    break;
                host = _rowOrder[i];
                index = i;
                offset = row.Top;
                return;
            }
        }

        private void RestoreVisibleAnchor(string host, int index, int offset)
        {
            if (string.IsNullOrEmpty(host))
                return;

            ConnectionRow row;
            if (!_rows.TryGetValue(host, out row))
            {
                int fallback = Math.Min(index, _rowOrder.Count - 1);
                if (fallback < 0 || !_rows.TryGetValue(_rowOrder[fallback], out row))
                    return;
            }

            int currentScroll = -_list.AutoScrollPosition.Y;
            int layoutTop = row.Top + currentScroll;
            int target = Math.Max(0, layoutTop - offset);
            _list.AutoScrollPosition = new Point(0, target);
        }

        private void LayoutRows()
        {
            int rowHeight = S(60);
            int width = _list.ClientSize.Width;
            for (int i = 0; i < _rowOrder.Count; i++)
            {
                ConnectionRow row;
                if (!_rows.TryGetValue(_rowOrder[i], out row))
                    continue;
                Rectangle bounds = new Rectangle(0, i * rowHeight, width, rowHeight);
                if (row.Bounds != bounds)
                    row.Bounds = bounds;
            }
        }

        private void ShowEmpty(string title, string subtitle)
        {
            _list.Visible = false;
            _empty.SetContent(title, subtitle);
            _empty.Visible = true;
        }

        private void ShowSnapshotError(string error)
        {
            _snapshotErrorInHint = true;
            _messageTimer.Stop();
            _hint.Text = "Ошибка: " + error;
            _hint.ForeColor = Tokens.Warning;
        }

        private void RestoreHint()
        {
            _hint.Text = HintText;
            _hint.ForeColor = Tokens.Ink2;
        }

        private void RowRouteChanged(string host, ProxyRoute route)
        {
            Action<string, ProxyRoute> handler = _routeChanged;
            if (handler == null)
                return;
            handler(host, route);
            ShowMessage("Маршрут сохранён. Соединения переподключаются.");
        }

        private void RowRuleReset(string host)
        {
            Action<string> handler = _routeReset;
            if (handler == null)
                return;
            handler(host);
            ShowMessage("Правила сброшены.");
        }

        private void ResetAllClicked()
        {
            Action handler = _resetRoutes;
            if (handler == null)
                return;
            handler();
            ShowMessage("Правила сброшены.");
        }

        private void ShowMessage(string text)
        {
            _hint.Text = text;
            _messageTimer.Stop();
            _messageTimer.Start();
        }

        private void ApplyListTheme()
        {
            try
            {
                if (_list != null && _list.IsHandleCreated)
                    SetWindowTheme(_list.Handle, "DarkMode_Explorer", null);
            }
            catch
            {
            }
        }

        private void ApplyListRegion()
        {
            if (_listRegion != null)
            {
                _list.Region = null;
                _listRegion.Dispose();
                _listRegion = null;
            }
            if (_list == null || _list.Width <= 0 || _list.Height <= 0)
                return;

            float k = _list.DeviceDpi / 96f;
            using (GraphicsPath path = Theme.RoundRect(
                new RectangleF(0.5f, 0.5f, _list.Width - 1f, _list.Height - 1f),
                Tokens.RadiusLg * k))
            {
                _listRegion = new Region(path);
                _list.Region = _listRegion;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // StartPosition is applied before AutoScroll can add a scrollbar.
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            int x = area.Left + Math.Max(0, (area.Width - Width) / 2);
            int y = area.Top + Math.Max(0, (area.Height - Height) / 2);
            Location = new Point(x, y);
        }

        protected override void OnShown(EventArgs e)
        {
            Theme.NoteMouse();
            base.OnShown(e);
            RefreshSnapshot();
        }

        protected override void WndProc(ref Message m)
        {
            // A click on an inactive topmost window should both activate it and
            // reach the control under the cursor, not be swallowed by activation.
            const int WM_MOUSEACTIVATE = 0x0021;
            const int MA_ACTIVATE = 1;
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)MA_ACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Theme.NoteMouse();
            base.OnMouseDown(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Stop();
            _timer.Dispose();
            _messageTimer.Stop();
            _messageTimer.Dispose();
            _scrollIdle.Stop();
            _scrollIdle.Dispose();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _listRegion != null)
            {
                _list.Region = null;
                _listRegion.Dispose();
                _listRegion = null;
            }
            base.Dispose(disposing);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            Theme.NoteKeyboard();
            Invalidate(true);
            if (e.KeyCode == Keys.Escape)
            {
                Close();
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
                int round = 1;
                DwmSetWindowAttribute(Handle, 33, ref round, 4);
                int noBorder = unchecked((int)0xFFFFFFFE);
                DwmSetWindowAttribute(Handle, 34, ref noBorder, 4);
                int dark = 1;
                DwmSetWindowAttribute(Handle, 20, ref dark, 4);
                DwmSetWindowAttribute(Handle, 19, ref dark, 4);
                SetWindowTheme(Handle, "DarkMode_Explorer", null);
                ApplyListTheme();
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

        // Painted instead of the list card when there is no group to show.
        private sealed class ConnectionEmptyState : Control
        {
            private readonly Font _titleFont;
            private readonly Font _subtitleFont;
            private string _title = "";
            private string _subtitle = "";

            public ConnectionEmptyState()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                         ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Tokens.Bg;
                _titleFont = Theme.Px(15f, FontWeight.Semibold);
                _subtitleFont = Theme.Px(12f, FontWeight.Regular);
            }

            public void SetContent(string title, string subtitle)
            {
                _title = title ?? "";
                _subtitle = subtitle ?? "";
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(BackColor);

                float k = DeviceDpi / 96f;
                float icon = Theme.S(24, k);
                float gap1 = Theme.S(12, k);
                float titleHeight = Theme.S(20, k);
                float gap2 = Theme.S(4, k);
                float subtitleHeight = Theme.S(18, k);
                float total = icon + gap1 + titleHeight + gap2 + subtitleHeight;
                float top = Math.Max(0f, (Height - total) / 2f);
                int textWidth = Math.Max(0, Width - Theme.S(32, k));

                Lucide.Draw(g, new RectangleF((Width - icon) / 2f, top, icon, icon),
                    Tokens.Ink2, LucideIcon.Network);

                TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                        TextFormatFlags.SingleLine | TextFormatFlags.NoPadding |
                                        TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
                TextRenderer.DrawText(g, _title, _titleFont,
                    new Rectangle(Theme.S(16, k), (int)(top + icon + gap1), textWidth, (int)titleHeight),
                    Tokens.Ink, flags);
                TextRenderer.DrawText(g, _subtitle, _subtitleFont,
                    new Rectangle(Theme.S(16, k), (int)(top + icon + gap1 + titleHeight + gap2),
                        textWidth, (int)subtitleHeight),
                    Tokens.Ink2, flags);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _titleFont.Dispose();
                    _subtitleFont.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
