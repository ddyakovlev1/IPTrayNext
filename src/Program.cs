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
        private static void Main(string[] args)
        {
            try { SetProcessDPIAware(); }
            catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (HasArg(args, "--gallery"))
            {
                Application.Run(new GalleryForm());
                return;
            }

            Application.Run(new Form
            {
                Text = "IP Tray Next",
                BackColor = Tokens.Bg,
                Width = 360,
                Height = 200
            });
        }

        private static bool HasArg(string[] args, string value)
        {
            if (args == null)
                return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], value, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
