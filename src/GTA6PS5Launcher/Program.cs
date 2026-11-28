using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Gta6Ps5Launcher
{
    internal static class Program
    {
        public static string Version
        {
            get
            {
                var v = typeof(Program).Assembly.GetName().Version;
                return $"{v.Major}.{v.Minor}.{v.Build}";
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            var flags = args.Select(a => a.ToLowerInvariant()).ToArray();
            bool selfTest = flags.Contains("--selftest");
            bool overlayDemo = flags.Contains("--overlay-demo");
            bool veyraOnly = flags.Contains("--veyra-only");
            bool help = flags.Contains("--help") || flags.Contains("-h") || flags.Contains("/?");
            bool cli = selfTest || overlayDemo || veyraOnly || help || flags.Length > 0;

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (cli)
            {
                Cli.AttachConsole();
                try
                {
                    if (selfTest) return Cli.SelfTest();
                    if (overlayDemo) return Cli.OverlayDemo();
                    if (veyraOnly) return Cli.VeyraOnly(args);
                    Cli.Usage();
                    return help ? 0 : 64;
                }
                catch (Exception e)
                {
                    Console.WriteLine("Error: " + e);
                    return 1;
                }
            }

            using (var single = new Mutex(true, @"Local\voidharbor-gta6-ps5-launcher", out bool first))
            {
                if (!first)
                {
                    IntPtr other = Native.FindWindow(null, "GTA 6 PS5 Launcher");
                    if (other != IntPtr.Zero)
                    {
                        Native.ShowWindow(other, Native.SW_RESTORE);
                        Native.SetForegroundWindow(other);
                    }
                    return 0;
                }
                Application.Run(new MainForm());
            }
            return 0;
        }
    }
}
