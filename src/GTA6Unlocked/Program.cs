using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Gta6Unlocked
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
            var flags = args.Select(a => a.ToLowerInvariant()).ToList();
            int pm = flags.IndexOf("--pretend-missing");
            if (pm >= 0)
            {
                if (pm + 1 < flags.Count)
                    foreach (var item in flags[pm + 1].Split(',')) Detect.PretendMissing.Add(item.Trim());
                flags.RemoveRange(pm, Math.Min(2, flags.Count - pm));
            }
            bool selfTest = flags.Contains("--selftest");
            bool overlayDemo = flags.Contains("--overlay-demo");
            bool veyraOnly = flags.Contains("--veyra-only");
            int vo = flags.IndexOf("--verify-only");
            bool probe = flags.Contains("--probe-ps5");
            bool checkSource = flags.Contains("--check-source");
            bool help = flags.Contains("--help") || flags.Contains("-h") || flags.Contains("/?");
            bool cli = selfTest || overlayDemo || veyraOnly || help || vo >= 0 || probe || flags.Count > 0;

            AppPaths.MoveOldFolder();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (cli)
            {
                Cli.AttachConsole();
                try
                {
                    if (vo >= 0)
                    {
                        int at = Array.FindIndex(args, a => a.Equals("--verify-only", StringComparison.OrdinalIgnoreCase));
                        return Cli.VerifyOnly(at + 1 < args.Length ? args[at + 1] : null);
                    }
                    if (probe) return Cli.ProbePs5();
                    if (checkSource) return Cli.CheckSource();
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

            using (var single = new Mutex(true, @"Local\voidharbor-gta6-unlocked", out bool first))
            {
                if (!first)
                {
                    IntPtr other = Native.FindWindow(null, "GTA 6 Unlocked");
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
