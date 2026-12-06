using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using IPTray.Proxy;
using IPTray.UI.Controls;

namespace IPTray.UI
{
    public static class ConnectionText
    {
        public static string Count(int connections)
        {
            long n = Math.Abs((long)connections);
            long mod100 = n % 100;
            long mod10 = n % 10;
            string word;
            if (mod100 >= 11 && mod100 <= 14)
                word = "соединений";
            else if (mod10 == 1)
                word = "соединение";
            else if (mod10 >= 2 && mod10 <= 4)
                word = "соединения";
            else
                word = "соединений";
            return connections + " " + word;
        }

        public static bool Matches(string text, string query)
        {
            string value = (query ?? "").Trim();
            if (value.Length == 0)
                return true;
            return (text ?? "").IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    public sealed class ConnectionRow : Control
    {
        private readonly Action<string, ProxyRoute> _routeChanged;
        private readonly Action<string> _ruleReset;
        private readonly SegmentedControl _route;
        private readonly IconButton _reset;
        private readonly AnimatedFloat _hover;
        private readonly Font _hostFont;
        private readonly Font _countFont;
        private ProxyConnectionGroup _group;
        private bool _updating;

        public ConnectionRow(
            ProxyConnectionGroup group,
            Action<string, ProxyRoute> routeChanged,
            Action<string> ruleReset)
        {
            _routeChanged = routeChanged;
            _ruleReset = ruleReset;

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 60;
            BackColor = Tokens.Surface;
            ForeColor = Tokens.Ink;
            _hostFont = Theme.Px(15f, FontWeight.Semibold);
            _countFont = Theme.Px(12f, FontWeight.Regular);
            _hover = new AnimatedFloat(this, 0f);

            _route = new SegmentedControl();
            _route.Options = new string[] { "Прокси", "ВПН" };
            _route.SelectedIndexChanged += delegate { RouteChanged(); };
            _route.MouseEnter += ChildMouseEnter;
            _route.MouseLeave += ChildMouseLeave;
            Controls.Add(_route);

            _reset = new IconButton();
            _reset.Icon = LucideIcon.RotateCcw;
            _reset.ToolTip = "Сбросить правило";
            _reset.Click += delegate { ResetClicked(); };
            _reset.MouseEnter += ChildMouseEnter;
            _reset.MouseLeave += ChildMouseLeave;
            Controls.Add(_reset);

            UpdateGroup(group);
        }

        public void UpdateGroup(ProxyConnectionGroup group)
        {
            if (group == null)
                return;

            bool changed = _group == null ||
                !string.Equals(_group.Host, group.Host, StringComparison.OrdinalIgnoreCase) ||
                _group.Connections != group.Connections ||
                _group.Route != group.Route ||
                _group.HasRule != group.HasRule ||
                _group.Mixed != group.Mixed ||
                _group.Inactive != group.Inactive;
            _group = group;
            if (!changed)
                return;

            _updating = true;
            _route.SelectedIndex = group.Route == ProxyRoute.Vpn ? 1 : 0;
            _updating = false;
            if (_reset.Visible != group.HasRule)
                _reset.Visible = group.HasRule;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PositionChildren();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            SetHover(true);
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            RefreshHover();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = DeviceDpi / 96f;
            Color fill = Theme.Mix(Tokens.Surface, Tokens.Surface2, _hover.Value);
            g.Clear(fill);

            if (_group != null)
            {
                // Keep both text lines clear of the reset button and the route
                // selector. The 8 px gap is measured from the reset button at
                // Width - 180.
                int textWidth = Math.Max(0, ClientSize.Width - Theme.S(204, k));
                TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                                        TextFormatFlags.SingleLine | TextFormatFlags.NoPadding |
                                        TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
                TextRenderer.DrawText(g, _group.Host ?? "", _hostFont,
                    new Rectangle(Theme.S(16, k), Theme.S(10, k), textWidth, Theme.S(20, k)),
                    Tokens.Ink, flags);

                string count;
                Color countColor = Tokens.Ink2;
                if (_group.Inactive)
                {
                    count = "правило · нет активных соединений";
                }
                else
                {
                    count = ConnectionText.Count(_group.Connections);
                    if (_group.Mixed)
                    {
                        count += " · часть на другом маршруте";
                        countColor = Tokens.Warning;
                    }
                }
                TextRenderer.DrawText(g, count, _countFont,
                    new Rectangle(Theme.S(16, k), Theme.S(31, k), textWidth, Theme.S(18, k)),
                    countColor, flags);
            }

            using (Pen pen = new Pen(Tokens.Line, Math.Max(1f, k)))
                g.DrawLine(pen, Theme.S(16, k), Height - 1, Width - Theme.S(16, k), Height - 1);
        }

        private void PositionChildren()
        {
            if (_route == null)
                return;
            float k = DeviceDpi / 96f;
            int width = ClientSize.Width;
            _route.SetBounds(width - Theme.S(148, k), Theme.S(16, k), Theme.S(132, k), Theme.S(28, k));
            _reset.SetBounds(width - Theme.S(180, k), Theme.S(18, k), Theme.S(24, k), Theme.S(24, k));
        }

        private void RouteChanged()
        {
            if (_updating || _group == null)
                return;
            Action<string, ProxyRoute> handler = _routeChanged;
            if (handler != null)
                handler(_group.Host, _route.SelectedIndex == 1 ? ProxyRoute.Vpn : ProxyRoute.Proxy);
        }

        private void ResetClicked()
        {
            if (_group == null)
                return;
            Action<string> handler = _ruleReset;
            if (handler != null)
                handler(_group.Host);
        }

        private void ChildMouseEnter(object sender, EventArgs e)
        {
            SetHover(true);
        }

        private void ChildMouseLeave(object sender, EventArgs e)
        {
            RefreshHover();
        }

        private void RefreshHover()
        {
            Point point = PointToClient(Cursor.Position);
            SetHover(ClientRectangle.Contains(point));
        }

        private void SetHover(bool hovered)
        {
            _hover.To(hovered ? 1f : 0f, Tokens.DurationHover);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _hover.Dispose();
                _hostFont.Dispose();
                _countFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
