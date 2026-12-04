using System.Collections.Generic;

namespace IPTray.UI
{
    public enum MenuAction
    {
        Show,
        ToggleKillSwitch,
        ToggleProxy,
        ToggleTimezone,
        OpenProxy,
        ToggleAutostart,
        Exit
    }

    public sealed class MenuItemModel
    {
        public string Text;
        public bool Checked;
        public bool Enabled = true;
        public bool Separator;
        public MenuAction Action;
    }

    public static class MenuModel
    {
        public static IReadOnlyList<MenuItemModel> Build(AppState state)
        {
            List<MenuItemModel> items = new List<MenuItemModel>();
            items.Add(new MenuItemModel { Text = "Показать", Action = MenuAction.Show });
            items.Add(new MenuItemModel { Separator = true });
            items.Add(new MenuItemModel
            {
                Text = "Kill switch",
                Checked = state.KillSwitchOn,
                Enabled = state.KillSwitchAvailable,
                Action = MenuAction.ToggleKillSwitch
            });
            items.Add(new MenuItemModel
            {
                Text = "Прокси",
                Checked = state.ProxyEnabled,
                Enabled = state.ProxyConfigured,
                Action = MenuAction.ToggleProxy
            });
            items.Add(new MenuItemModel
            {
                Text = "Часовой пояс по IP",
                Checked = state.TimezoneOn,
                Enabled = state.TimezoneAvailable,
                Action = MenuAction.ToggleTimezone
            });
            items.Add(new MenuItemModel { Separator = true });
            items.Add(new MenuItemModel { Text = "Настроить прокси…", Action = MenuAction.OpenProxy });
            items.Add(new MenuItemModel
            {
                Text = "Запускать с Windows",
                Checked = state.AutostartOn,
                Enabled = state.AutostartAvailable,
                Action = MenuAction.ToggleAutostart
            });
            items.Add(new MenuItemModel { Separator = true });
            items.Add(new MenuItemModel { Text = "Выход", Action = MenuAction.Exit });
            return items;
        }
    }
}
