using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace Gta6Unlocked
{
    // Command line switches, mostly for testing. Output goes to the console that started the exe.
    internal static class Cli
    {
        public static void AttachConsole()
        {
            try
            {
                IntPtr h = Native.GetStdHandle(-11);
                bool redirected = h != IntPtr.Zero && h != new IntPtr(-1) && Native.GetFileType(h) != 0;
                if (redirected)
                {
                    // Output piped or sent to a file: write UTF-8.
                    Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
                }
                else if (Native.AttachConsole(-1))
                {
                    Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), Console.OutputEncoding) { AutoFlush = true });
                    Console.WriteLine();
                }
                // Programs started from here (Veyra) must not write their own logs into this console.
                foreach (int which in new[] { -10, -11, -12 })
                {
                    IntPtr std = Native.GetStdHandle(which);
                    if (std != IntPtr.Zero && std != new IntPtr(-1)) Native.SetHandleInformation(std, 1, 0);
                }
            }
            catch (Exception) { }
        }

        public static void Usage()
        {
            Console.WriteLine("GTA 6 Unlocked " + Program.Version);
            Console.WriteLine("Run without switches for the window. Test switches:");
            Console.WriteLine("  --selftest       show what was found (folders, versions, PS5 name, graphics cards, screen scaling) and exit");
            Console.WriteLine("  --overlay-demo   show the stats overlay for 8 seconds and exit");
            Console.WriteLine("  --veyra-only     start only the DLSS 5 part (Veyra) against an open window titled \"SmoovPlay\",");
            Console.WriteLine("                   let it run 15 seconds, print what Veyra logged, close Veyra and exit");
            Console.WriteLine("     with --veyra-only: --dlss-quality max|balanced  --upscaler ultra|high|medium  --fps 30|60|90|120");
            Console.WriteLine("                        (--framegen on|off still works: on = 60, off = 30)");
            Console.WriteLine("  --probe-ps5      look for the paired PS5 on the local network and print awake, rest mode or no answer");
            Console.WriteLine("  --check-source   open SmoovPlay, print which source it is on and switch it to PS5 Remote Play if needed");
            Console.WriteLine("  --verify-only <file>  check a file against the official SmoovPlay installer and Veyra zip, print match or mismatch");
            Console.WriteLine("  --pretend-missing smoovplay,ps5,veyra   open the window (or --selftest) as if those were missing");
            Console.WriteLine("In PowerShell, add | Out-Host so the console waits for the output.");
        }

        static void Line(string label, string value) => Console.WriteLine(label.PadRight(24) + value);

        public static int SelfTest()
        {
            var s = AppSettings.Load();
            Console.WriteLine("GTA 6 Unlocked " + Program.Version + " self test");
            Console.WriteLine();
            var smoov = Detect.Smoov(s.SmoovDir);
            Line("SmoovPlay folder:", smoov.Dir + (smoov.Found ? "" : "  (SmoovPlay.exe not found)"));
            Line("SmoovPlay version:", smoov.Found ? (smoov.Version ?? "unknown") + (smoov.Tested ? "  (tested)" : $"  (not the tested {Detect.SmoovTested})") : "-");
            string chiaki = Detect.ChiakiExe(smoov.Dir);
            Line("chiaki:", chiaki + (File.Exists(chiaki) ? "" : "  (not found)"));
            var veyra = Detect.Veyra(s.VeyraDir);
            Line("Veyra folder:", veyra.Dir + (veyra.Found ? "" : "  (veyra_qml_ui.exe not found)"));
            Line("Veyra version:", veyra.Found ? (veyra.Version ?? "unknown") + (veyra.Tested ? "  (tested)" : $"  (not the tested {Detect.VeyraTested})") : "-");
            string ps5 = Detect.Ps5Nickname();
            Line("PS5 paired in chiaki:", Detect.Ps5Paired() ? (ps5 ?? "yes") : "none found");
            int? kbps = Detect.ChiakiBitrateKbps();
            Line("chiaki stream bitrate:", kbps.HasValue ? $"{kbps.Value} kbps ({kbps.Value / 1000} Mbps)" : "not set (chiaki uses 15 Mbps)");
            Line("chiaki auto connect:", ChiakiSettings.HasHostMac() ? "possible (the paired PS5's address is stored)" : "not possible, the PS5 row gets clicked instead");
            Line("chiaki on disconnect:", (ChiakiSettings.DisconnectAction() ?? "not set (chiaki asks)") + $"; during a run: {(s.SleepOnStop ? "sleep" : "nothing")}");
            if (ChiakiSettings.HasPendingBackup) Line("", "a chiaki settings backup from an unfinished run is waiting to be put back");
            Line("SmoovPlay settings:", AppPaths.SmoovSettingsFile + (File.Exists(AppPaths.SmoovSettingsFile) ? "" : "  (not there yet)"));
            if (SmoovSettings.HasPendingBackup) Line("", "a SmoovPlay settings backup from an unfinished run is waiting to be put back");
            Console.WriteLine();

            if (Nvml.Available)
            {
                var gpus = Nvml.Read();
                Line("NVIDIA cards (NVML):", gpus.Count.ToString());
                foreach (var g in gpus)
                    Line("", $"GPU {g.Index + 1}: {g.Name}, {g.TotalBytes / 1073741824.0:0.0} GB, {g.UtilPercent}% busy, {(g.PowerWatts >= 0 ? g.PowerWatts.ToString("0") + " W" : "power n/a")}");
                Line("Second card option:", gpus.Count >= 2 ? "available (SmoovPlay gets CUDA_VISIBLE_DEVICES=1)" : "not available, needs two NVIDIA cards");
            }
            else
            {
                Line("NVIDIA cards (NVML):", "nvml.dll not found or not working; GPU lines are left out of the overlay");
            }
            Line("CPU:", Detect.CpuName() ?? "unknown");
            var mem = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX)) };
            if (Native.GlobalMemoryStatusEx(ref mem)) Line("Memory:", $"{mem.ullTotalPhys / 1073741824.0:0.0} GB");

            uint dpi = WinTools.PrimaryDpi();
            var p = Screen.PrimaryScreen.Bounds;
            Line("Main screen:", $"{p.Width}x{p.Height} at {p.X},{p.Y}, {dpi} DPI ({dpi * 100 / 96}%)");
            foreach (var sc in Screen.AllScreens.Where(x => !x.Primary))
                Line("Other screen:", $"{sc.Bounds.Width}x{sc.Bounds.Height} at {sc.Bounds.X},{sc.Bounds.Y}");
            Console.WriteLine();

            var snap = Procs.Snapshot();
            var open = new[] { "SmoovPlay.exe", "chiaki.exe", "veyra_qml_ui.exe" }
                .Where(n => snap.Any(x => string.Equals(x.Exe, n, StringComparison.OrdinalIgnoreCase))).ToList();
            Line("Running now:", open.Count == 0 ? "none of SmoovPlay, chiaki, Veyra" : string.Join(", ", open));
            Line("Stand-in windows:", WinTools.WindowsTitled("SmoovPlay").Count + " window(s) titled \"SmoovPlay\"");
            Line("Overlay hotkey:", s.Hotkey);
            Line("App settings:", AppPaths.SettingsFile + (File.Exists(AppPaths.SettingsFile) ? "" : "  (defaults, not saved yet)"));
            return 0;
        }

        public static int OverlayDemo()
        {
            var s = AppSettings.Load();
            var smoov = Detect.Smoov(s.SmoovDir);
            var veyra = Detect.Veyra(s.VeyraDir);
            var ctx = new StatsContext { Dlss5 = s.Dlss5, DlssMax = s.DlssQuality != "balanced", SmoovDir = smoov.Dir, VeyraDir = veyra.Found ? veyra.Dir : null };
            var sampler = new StatsSampler(() => ctx);
            using (var overlay = new StatsOverlay())
            {
                var timer = new Timer { Interval = 1000 };
                int ticks = 0;
                overlay.Load += (o, e) => { overlay.SetLines(sampler.Sample()); timer.Start(); };
                timer.Tick += (o, e) =>
                {
                    ticks++;
                    var lines = sampler.Sample();
                    overlay.SetLines(lines);
                    if (ticks == 4)
                        foreach (var l in lines) Console.WriteLine(l.Text);
                    if (ticks >= 8) { timer.Stop(); overlay.Close(); }
                };
                Console.WriteLine("Showing the stats overlay for 8 seconds in the bottom right corner of the main screen.");
                Application.Run(overlay);
                timer.Dispose();
            }
            return 0;
        }

        public static int VeyraOnly(string[] args)
        {
            var s = AppSettings.Load();
            var veyra = Detect.Veyra(s.VeyraDir);
            var o = new ChainOptions
            {
                Dlss5 = true,
                DlssMax = s.DlssQuality != "balanced",
                Upscaler = s.Upscaler,
                Fps = s.Fps,
                VeyraDir = veyra.Found ? veyra.Dir : null,
                SmoovDir = Detect.Smoov(s.SmoovDir).Dir,
            };
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                string next = i + 1 < args.Length ? args[i + 1].ToLowerInvariant() : "";
                if (a == "--dlss-quality")
                {
                    if (next != "max" && next != "balanced") return Bad("--dlss-quality takes max or balanced");
                    o.DlssMax = next == "max"; i++;
                }
                else if (a == "--upscaler")
                {
                    if (Array.IndexOf(AppSettings.Upscalers, next) < 0) return Bad("--upscaler takes ultra, high or medium");
                    o.Upscaler = next; i++;
                }
                else if (a == "--fps")
                {
                    if (!int.TryParse(next, out int fps) || Array.IndexOf(AppSettings.FrameRates, fps) < 0) return Bad("--fps takes 30, 60, 90 or 120");
                    o.Fps = fps; i++;
                }
                else if (a == "--framegen")
                {
                    if (next != "on" && next != "off") return Bad("--framegen takes on or off");
                    o.Fps = next == "on" ? 60 : 30; i++;
                }
            }
            if (veyra.Found && !veyra.Tested) Console.WriteLine($"Heads up: Veyra {veyra.Version ?? "(unknown version)"} is not the tested {Detect.VeyraTested}.");

            var runner = new ChainRunner(o);
            runner.Step += (k, t) => Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") + "  " + (k == StepKind.Info ? "" : k.ToString().ToUpperInvariant() + ": ") + t);
            runner.Note += t => Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") + "    " + t);
            int code = runner.RunVeyraOnly();
            if (runner.Findings.Count > 0)
            {
                Console.WriteLine();
                Console.WriteLine("Veyra log findings:");
                foreach (var f in runner.Findings) Console.WriteLine("  " + f);
            }
            Console.WriteLine("Exit code " + code + ". Full log: " + AppPaths.RunLog);
            return code;
        }

        // Sends the PS5 discovery message on the local network and reports what the paired PS5 answered.
        // It does not wake the PS5 or connect to it. Never prints the MAC or host id.
        public static int ProbePs5()
        {
            string name = Detect.Ps5Nickname();
            Console.WriteLine("Looking for " + (name ?? "the paired PS5") + " on the local network (up to 45 seconds)");
            var targets = Ps5Probe.BroadcastAddresses();
            Console.WriteLine("Asking on " + targets.Count + " broadcast address(es): " + string.Join(", ", targets));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var r = Ps5Probe.Find(name, Detect.Ps5ServerMac(), 45000, System.Threading.CancellationToken.None);
            string state = r.State == Ps5Found.Awake ? "awake" : r.State == Ps5Found.Standby ? "rest mode" : "no answer";
            Console.WriteLine($"Result: {state} after {clock.Elapsed.TotalSeconds:0.0} s");
            if (r.State != Ps5Found.NoAnswer) Console.WriteLine($"Matched by name: {(r.ByName ? "yes" : "no")}, by id: {(r.ById ? "yes" : "no")}");
            if (r.OtherReplies > 0) Console.WriteLine("Other PS5 replies ignored: " + r.OtherReplies);
            return r.State == Ps5Found.NoAnswer ? 1 : 0;
        }

        // Opens SmoovPlay (or uses the one already open), prints which source it is on and switches it to
        // PS5 Remote Play if needed. It never presses Play, so the PS5 is not woken.
        public static int CheckSource()
        {
            var st = Detect.Smoov(AppSettings.Load().SmoovDir);
            if (!st.Found) { Console.WriteLine("SmoovPlay was not found."); return 1; }
            bool started = Procs.Named("SmoovPlay.exe").Count == 0;
            if (started)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(st.Dir, "SmoovPlay.exe")) { WorkingDirectory = st.Dir, UseShellExecute = false });
            else Console.WriteLine("SmoovPlay is already open, using that window");

            int pid = -1;
            var end = DateTime.Now.AddSeconds(25);
            while (pid < 0 && DateTime.Now < end)
            {
                var open = Procs.Named("SmoovPlay.exe");
                if (open.Count > 0 && SmoovSource.Ready(open[0].Pid)) pid = open[0].Pid;
                else System.Threading.Thread.Sleep(600);
            }
            if (pid < 0) { Console.WriteLine("Could not read SmoovPlay's source buttons."); return 1; }

            string now = SmoovSource.Current(pid);
            Console.WriteLine("SmoovPlay source: " + SmoovSource.Label(now));
            int rc = 0;
            if (now != SmoovSource.Ps5)
            {
                if (Uia.Name(pid, "PlayButton") == "Stop") { Console.WriteLine("SmoovPlay is playing, so it was left alone."); rc = 1; }
                else
                {
                    Uia.Invoke(pid, SmoovSource.Ps5);
                    System.Threading.Thread.Sleep(1200);
                    bool ok = SmoovSource.Current(pid) == SmoovSource.Ps5;
                    Console.WriteLine(ok ? "Switched it to PS5 Remote Play" : "It would not switch to PS5 Remote Play");
                    rc = ok ? 0 : 1;
                }
            }
            if (started)
            {
                try
                {
                    var p = System.Diagnostics.Process.GetProcessById(pid);
                    p.CloseMainWindow();
                    p.WaitForExit(8000);
                }
                catch (Exception) { }
            }
            return rc;
        }

        // Checks a file against the two official downloads without running or unzipping anything.
        public static int VerifyOnly(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return Bad("--verify-only needs the path of an existing file");
            var fi = new FileInfo(path);
            Console.WriteLine("File: " + fi.FullName + " (" + fi.Length.ToString("N0") + " bytes)");
            string hash = Installer.Sha256(path, null);
            Console.WriteLine("SHA-256: " + hash);
            foreach (var f in new[] { Installer.SmoovSetup, Installer.VeyraZip })
            {
                if (fi.Length == f.Size && hash == f.Sha256)
                {
                    Console.WriteLine("match: this is the official " + f.Name);
                    return 0;
                }
            }
            Console.WriteLine("mismatch: this is not the official " + Installer.SmoovSetup.Name + " or " + Installer.VeyraZip.Name);
            return 1;
        }

        static int Bad(string message)
        {
            Console.WriteLine(message);
            return 64;
        }
    }
}
