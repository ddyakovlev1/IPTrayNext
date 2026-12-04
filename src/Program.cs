using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using IPTray.UI;

namespace IPTray
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main()
        {
            try { SetProcessDPIAware(); }
            catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Form
            {
                Text = "IP Tray Next",
                BackColor = Tokens.Bg,
                Width = 360,
                Height = 200
            });
        }
    }
}
