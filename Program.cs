using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace BorderlessForge
{
    static class Program
    {
        private const string MutexName = "BorderlessForge_SingleInstance_Mutex_987216";

        [STAThread]
        static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log"),
                    DateTime.Now.ToString("o") + " [UnhandledException]: " + e.ExceptionObject.ToString() + "\n");
            };
            Application.ThreadException += (s, e) =>
            {
                File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log"),
                    DateTime.Now.ToString("o") + " [ThreadException]: " + e.Exception.ToString() + "\n");
            };

            try
            {
                Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
                Win32.SetProcessDPIAware();
            }
            catch {}

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args != null && args.Length >= 2 && args[0].Equals("-launch", StringComparison.OrdinalIgnoreCase))
            {
                string gamePath = args[1];
                string gameArgs = args.Length > 2 ? string.Join(" ", args, 2, args.Length - 2) : "";

                ConfigManager.Load();
                QuickLauncher.LaunchAndBorderlessAsync(gamePath, gameArgs, -1, null, (success, msg) =>
                {
                    Environment.Exit(success ? 0 : 1);
                });

                Thread.Sleep(50000);
                return;
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show(
                        "BorderlessForge уже запущен в фоновом режиме (проверьте значок в системном трее рядом с часами).\n\nНажмите горячую клавишу в любой игре для полноэкранного режима.",
                        "BorderlessForge уже работает",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    );
                    return;
                }

                ConfigManager.Load();

                bool startMinimized = ConfigManager.Current.StartMinimized;
                if (args != null)
                {
                    foreach (var arg in args)
                    {
                        if (arg.Equals("-minimized", StringComparison.OrdinalIgnoreCase))
                        {
                            startMinimized = true;
                            break;
                        }
                    }
                }

                MainForm form = new MainForm(startMinimized);
                Application.Run(form);
            }
        }
    }
}
