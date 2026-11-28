using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Gta6Unlocked
{
    internal enum StepKind { Info, Good, Warn, Error }
    internal enum RunState { Idle, Running, Ready, Failed, Stopping }

    internal sealed class ChainError : Exception
    {
        public ChainError(string message) : base(message) { }
        public bool StopNow { get; set; }   // close everything right away instead of waiting for the user
    }

    internal sealed class ChainOptions
    {
        public bool Dlss5 = true;
        public bool DlssMax = true;
        public string Upscaler = "ultra";
        public int Fps = 60;                   // on screen: 30 (frame generation off), 60 (2x), 90 (3x) or 120 (4x)
        public bool FrameGen => Fps > 30;
        public int Multiplier => ChainFile.MultiplierValue(Fps);
        public int BitrateMbps = 200;
        public bool SecondCard;
        public bool SleepOnStop = true;
        public string SmoovDir;
        public string VeyraDir;

        public static ChainOptions From(AppSettings s, string smoovDir, string veyraDir, bool secondCard) => new ChainOptions
        {
            Dlss5 = s.Dlss5,
            DlssMax = s.DlssQuality != "balanced",
            Upscaler = s.Upscaler,
            Fps = s.Fps,
            BitrateMbps = s.BitrateMbps,
            SecondCard = secondCard,
            SleepOnStop = s.SleepOnStop,
            SmoovDir = smoovDir,
            VeyraDir = veyraDir,
        };
    }

    internal sealed class VeyraResult
    {
        public bool CaptureStarted;
        public bool Fullscreen;
        public long LogOffset;
        public string UriLine, GraphLine, NrModelLine, AdmissionLine;
    }

    // Runs the launch sequence on a background thread. Every wait can be cut short by RequestStop().
    internal sealed class ChainRunner
    {
        // Measured on Veyra 2.1.9 at 100% scaling. If Veyra changes its layout, these are the numbers to re-measure.
        const int VeyraWinX = 760, VeyraWinY = 200, VeyraWinW = 1920, VeyraWinH = 914;
        const int VeyraStartDX = 471, VeyraStartDY = 266;        // Start button of "Continue last", from the client centre (1431,723 at 1920x914)
        const int ChiakiHostX = 300, ChiakiHostY = 190;          // the PS5 row in chiaki's console list
        const int StreamW = 1920, StreamH = 1080, StreamTop = 120;

        public event Action<StepKind, string> Step;
        public event Action<string> Note;
        public event Action<RunState> StateChanged;

        public readonly List<string> Findings = new List<string>();

        readonly ChainOptions o;
        readonly CancellationTokenSource cts = new CancellationTokenSource();
        readonly object logLock = new object();
        StreamWriter log;
        DateTime started;
        Process smoov, chiaki, video, veyra;
        string chiakiSession;
        string priorSource;      // the source SmoovPlay was on when this run switched it to PS5 Remote Play
        bool settingsBackedUp, chiakiBackedUp, autoConnect;

        public ChainRunner(ChainOptions options) { o = options; }

        public void RequestStop()
        {
            try { cts.Cancel(); } catch (ObjectDisposedException) { }
        }

        string SmoovExe => Path.Combine(o.SmoovDir, "SmoovPlay.exe");
        string SmoovLogDir => Path.Combine(o.SmoovDir, "logs");
        string VeyraExe => Path.Combine(o.VeyraDir ?? "", "veyra_qml_ui.exe");
        string VeyraLog => Path.Combine(o.VeyraDir ?? "", "logs", "veyra-qml.log");

        // ---------- reporting ----------

        void Say(StepKind kind, string text)
        {
            WriteLog((kind == StepKind.Info ? "" : kind.ToString().ToUpperInvariant() + ": ") + text);
            Step?.Invoke(kind, text);
        }

        void Detail(string text)
        {
            WriteLog("  " + text);
            Note?.Invoke(text);
        }

        void SetState(RunState s) => StateChanged?.Invoke(s);

        void OpenLog(string what)
        {
            try
            {
                AppPaths.EnsureRoot();
                log = new StreamWriter(AppPaths.RunLog, false, new UTF8Encoding(false)) { AutoFlush = true };
                WriteLog("GTA 6 Unlocked " + Program.Version + ", " + what);
            }
            catch (Exception) { log = null; }
        }

        void WriteLog(string line)
        {
            lock (logLock)
            {
                try { log?.WriteLine(DateTime.Now.ToString("HH:mm:ss") + "  " + line); } catch (Exception) { }
            }
        }

        void CloseLog()
        {
            lock (logLock) { try { log?.Dispose(); } catch (Exception) { } log = null; }
        }

        void Wait(int ms)
        {
            if (cts.Token.WaitHandle.WaitOne(ms)) throw new OperationCanceledException();
        }

        // ---------- the full chain ----------

        bool Touched => settingsBackedUp || chiakiBackedUp || smoov != null || veyra != null;
        string DisconnectAction => o.SleepOnStop ? "sleep" : "nothing";

        public void RunFull()
        {
            OpenLog("full run");
            SetState(RunState.Running);
            try
            {
                FullSequence();
                SetState(RunState.Ready);
                WaitWhilePlaying();
            }
            catch (OperationCanceledException) { }
            catch (ChainError e) { Say(StepKind.Error, e.Message); if (!e.StopNow) WaitAfterFailure(); }
            catch (Exception e) { Say(StepKind.Error, "Something went wrong: " + e.Message); Detail(e.ToString()); WaitAfterFailure(); }
            finally
            {
                if (Touched)
                {
                    SetState(RunState.Stopping);
                    Cleanup();
                }
                SetState(RunState.Idle);
                CloseLog();
            }
        }

        void FullSequence()
        {
            started = DateTime.Now;
            Detail($"Options: DLSS 5 {(o.Dlss5 ? "on" : "off")}, quality {(o.DlssMax ? "max" : "balanced")}, upscaler {o.Upscaler}, " +
                   $"frame rate {o.Fps}, bitrate {o.BitrateMbps} Mbps, second card {(o.SecondCard ? "on" : "off")}");
            Detail("SmoovPlay folder: " + o.SmoovDir);
            Detail("Veyra folder: " + (o.VeyraDir ?? "(none)"));

            if (!File.Exists(SmoovExe)) throw new ChainError("SmoovPlay is not in " + o.SmoovDir + ". Set its folder under Paths.");
            if (o.Dlss5 && !File.Exists(VeyraExe)) throw new ChainError("Veyra is not in " + (o.VeyraDir ?? "the Veyra folder") + ". Set its folder under Paths.");
            Preflight(true);
            QuickRestartGuard();

            // A run that ended without cleaning up (a crash, a power cut) left its backups behind: put them back first.
            if (SmoovSettings.HasPendingBackup)
            {
                SmoovSettings.Restore();
                Detail("Put back SmoovPlay settings left over from an earlier run");
            }
            if (ChiakiSettings.HasPendingBackup)
            {
                ChiakiSettings.Restore();
                Detail("Put back chiaki settings left over from an earlier run");
            }
            SmoovSettings.Backup();
            settingsBackedUp = true;
            Detail("Backed up " + AppPaths.SmoovSettingsFile);
            ChiakiSettings.Backup();
            chiakiBackedUp = true;
            Detail("Noted chiaki's auto_connect_mac and disconnect_action to put back later");

            // 1. chiaki: stream bitrate, connect to the paired PS5 on start, and no question when it closes
            Say(StepKind.Info, $"Setting the PS5 stream to {o.BitrateMbps} Mbps");
            ChiakiSettings.SetBitrate(o.BitrateMbps * 1000);
            autoConnect = ChiakiSettings.SetAutoConnect();
            Detail(autoConnect ? "chiaki will wake the PS5 and connect by itself" : "No PS5 address stored in chiaki, so the PS5 gets clicked in chiaki's list instead");
            ChiakiSettings.SetDisconnectAction(DisconnectAction);

            // 2. SmoovPlay settings
            Say(StepKind.Info, "Setting up SmoovPlay");
            SmoovSettings.Apply(o.Dlss5);

            // 3 to 6. SmoovPlay, Play, chiaki and the picture. If chiaki goes for the PSN internet route
            // instead of the PS5 on this network, close SmoovPlay and chiaki quietly and start again.
            for (int attempt = 0; ; attempt++)
            {
                PreflightPs5();
                started = DateTime.Now;
                Say(StepKind.Info, o.SecondCard ? "Starting SmoovPlay on the second graphics card" : "Starting SmoovPlay");
                StartSmoov();
                PressPlay();
                ConnectChiaki();
                if (WaitForPicture() == StreamState.Up) break;
                if (attempt >= MaxRetries) throw new ChainError("The PS5 could not be reached on your network. Is it on the same network as this PC?");
                Say(StepKind.Warn, "chiaki tried the internet route, starting again on the local network");
                QuietStop();
            }
            Say(StepKind.Good, "Stream is up");

            // 7. tidy chiaki away
            IntPtr ch = WinTools.MainWindow(chiaki);
            if (ch != IntPtr.Zero) Native.ShowWindow(ch, Native.SW_MINIMIZE);

            IntPtr vh = FindVideoWindow(15000);
            if (!o.Dlss5)
            {
                if (vh != IntPtr.Zero) WinTools.Raise(vh);
                Wait(2000);
                if (CurrentStreamState() != StreamState.Up) throw new ChainError(NoPictureMessage) { StopNow = true };
                Say(StepKind.Good, "Ready. SmoovPlay frame generation, 60 fps");
                return;
            }
            if (vh == IntPtr.Zero) throw new ChainError("Could not find the SmoovPlay video window.");

            // 8. the stream window at exact stream pixels
            SizeVideoWindow(vh);

            // 9 to 11. Veyra
            var res = RunVeyra(vh);

            // Ready only when real frames arrive: Veyra's last three seconds must show at least 15 real frames a second.
            if (FramesCheck(res) == false) throw new ChainError(NoPictureMessage) { StopNow = true };
            Say(res.Fullscreen ? StepKind.Good : StepKind.Warn,
                res.Fullscreen ? $"Ready. 1440p, {o.Fps} fps, DLSS 5" : "Ready, but not fullscreen. Double click the picture.");
        }

        const int MaxRetries = 2;
        const string NoPictureMessage = "No picture is arriving from the stream";
        static DateTime lastSleepSent = DateTime.MinValue;   // when a Stop last told the PS5 to sleep

        public event Action<string> StatusOnly;

        // A PS5 that was just told to sleep cannot be woken for a while; wait out the rest of 30 seconds.
        void QuickRestartGuard()
        {
            double left = 30 - (DateTime.Now - lastSleepSent).TotalSeconds;
            if (left <= 0) return;
            int n = (int)Math.Ceiling(left);
            Say(StepKind.Info, $"The PS5 is going to sleep, starting in {n} s");
            for (; n > 0; n--)
            {
                StatusOnly?.Invoke($"The PS5 is going to sleep, starting in {n} s");
                Wait(1000);
            }
        }

        // Looks for the paired PS5 on this network before SmoovPlay starts. Never logs its MAC or host id.
        void PreflightPs5()
        {
            Say(StepKind.Info, "Looking for the PS5 on your network");
            Ps5ProbeResult r;
            try { r = Ps5Probe.Find(Detect.Ps5Nickname(), Detect.Ps5ServerMac(), 45000, cts.Token); }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { Detail("PS5 search failed: " + e.Message); return; }
            if (r.State == Ps5Found.Awake) Say(StepKind.Info, "PS5 is awake");
            else if (r.State == Ps5Found.Standby) Say(StepKind.Info, "PS5 is in rest mode, chiaki will wake it");
            else Say(StepKind.Warn, "The PS5 did not answer on your network. Trying anyway.");
            if (r.State != Ps5Found.NoAnswer) Detail($"Matched by {(r.ByName ? "name" : "")}{(r.ByName && r.ById ? " and " : "")}{(r.ById ? "id" : "")}");
        }

        // Closes SmoovPlay and chiaki for a retry. Keeps the backups and the PS5 awake.
        void QuietStop()
        {
            try
            {
                if (Procs.Alive(smoov) && Uia.Name(smoov.Id, "PlayButton") == "Stop" && Uia.Invoke(smoov.Id, "PlayButton")) Wait(3000);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { Detail("Could not press Stop in SmoovPlay: " + e.Message); }
            try { ChiakiSettings.SetDisconnectAction("nothing"); } catch (Exception) { }
            for (int round = 1; round <= 2; round++) AskClose(chiaki, "chiaki", 6000);
            AskClose(smoov, "SmoovPlay", 12000);
            try { ChiakiSettings.SetDisconnectAction(DisconnectAction); } catch (Exception) { }
            if (Procs.Alive(smoov) || Procs.Alive(chiaki))
                throw new ChainError("SmoovPlay or chiaki did not close for the retry. Press Stop and try again.");
            smoov = null; chiaki = null; video = null; chiakiSession = null;
            ForgetCurrentLogs();
            Wait(2000);
        }

        StreamState CurrentStreamState()
        {
            long a = 0, b = 0;
            string clog = chiakiSession != null ? ReadFrom(chiakiSession, ref a) : "";
            var slog = NewestSince(SmoovLogDir, "session-*.log");
            return StreamChecks.Decide(clog, slog != null ? ReadFrom(slog.FullName, ref b) : "");
        }

        // null when Veyra has not logged three seconds of frame rates yet (waits up to 5 seconds for them).
        bool? FramesCheck(VeyraResult res)
        {
            for (int i = 0; i < 6; i++)
            {
                long from = res.LogOffset;
                bool? ok = StreamChecks.FramesArriving(ReadFrom(VeyraLog, ref from));
                if (ok != null) { if (ok == false) Detail("Veyra's last three seconds show under 15 real frames a second"); return ok; }
                Wait(1000);
            }
            Detail("Veyra has not logged three seconds of frame rates");
            return null;
        }

        void Preflight(bool full)
        {
            var snap = Procs.Snapshot();
            var open = new List<string>();
            if (full)
            {
                if (snap.Any(p => Eq(p.Exe, "SmoovPlay.exe"))) open.Add("SmoovPlay");
                bool smoovChiaki = snap.Where(p => Eq(p.Exe, "chiaki.exe")).Any(p =>
                {
                    string path = Procs.ImagePath(p.Pid);
                    return path == null || Procs.IsUnder(path, o.SmoovDir);
                });
                if (smoovChiaki) open.Add("SmoovPlay's chiaki");
            }
            if (snap.Any(p => Eq(p.Exe, "veyra_qml_ui.exe"))) open.Add("Veyra");
            if (open.Count > 0)
                throw new ChainError($"{Join(open)} {(open.Count == 1 ? "is" : "are")} already open. Close {(open.Count == 1 ? "it" : "them")} first, then try again.");
        }

        void StartSmoov()
        {
            var psi = new ProcessStartInfo(SmoovExe) { WorkingDirectory = o.SmoovDir, UseShellExecute = false };
            if (o.SecondCard)
            {
                psi.EnvironmentVariables["CUDA_DEVICE_ORDER"] = "PCI_BUS_ID";
                psi.EnvironmentVariables["CUDA_VISIBLE_DEVICES"] = "1";
            }
            smoov = Process.Start(psi);
            Detail("SmoovPlay started, process " + smoov.Id);

            var end = DateTime.Now.AddSeconds(20);
            IntPtr h = IntPtr.Zero;
            while (DateTime.Now < end)
            {
                if (!Procs.Alive(smoov))
                {
                    // SmoovPlay can hand over to a fresh copy of itself (after an update). Follow that copy.
                    var again = Procs.Named("SmoovPlay.exe")
                        .Where(p => Procs.IsUnder(Procs.ImagePath(p.Pid), o.SmoovDir))
                        .Select(p => Procs.Open(p.Pid))
                        .FirstOrDefault(p => p != null && SafeStart(p) >= started.AddSeconds(-1));
                    if (again == null) throw new ChainError("SmoovPlay closed right after it started.");
                    smoov = again;
                    Detail("SmoovPlay restarted itself, now process " + smoov.Id);
                }
                h = WinTools.MainWindow(smoov);
                if (h != IntPtr.Zero) break;
                Wait(400);
            }
            if (h == IntPtr.Zero) throw new ChainError("The SmoovPlay window did not appear.");
            Wait(3000);
        }

        // SmoovPlay only starts chiaki when its source is PS5 Remote Play. If it was left on a capture card,
        // an app window or the frame tap, switch it for this run; Cleanup puts it back.
        void UsePs5Source()
        {
            bool ready = false;
            for (int i = 0; i < 6 && !(ready = SmoovSource.Ready(smoov.Id)); i++) Wait(700);
            if (!ready) { Detail("SmoovPlay shows no source choice, carrying on"); return; }
            string now = SmoovSource.Current(smoov.Id);
            if (now == SmoovSource.Ps5) return;
            Say(StepKind.Info, "SmoovPlay was set to " + SmoovSource.Label(now) + ", switching it to PS5 Remote Play");
            Uia.Invoke(smoov.Id, SmoovSource.Ps5);
            Wait(1200);
            if (SmoovSource.Current(smoov.Id) != SmoovSource.Ps5)
                throw new ChainError("SmoovPlay is set to " + SmoovSource.Label(now) + " and would not switch. Open SmoovPlay, pick PS5 Remote Play on its Play page, then press Play here again.");
            if (now != null && priorSource == null) priorSource = now;
        }

        void PressPlay()
        {
            UsePs5Source();
            Say(StepKind.Info, "Pressing Play in SmoovPlay");
            for (int attempt = 1; attempt <= 4; attempt++)
            {
                string name = Uia.Name(smoov.Id, "PlayButton");
                if (name == null && Uia.Select(smoov.Id, "NavPlay"))
                {
                    Wait(900);
                    name = Uia.Name(smoov.Id, "PlayButton");
                }
                if (name == "Play") Uia.Invoke(smoov.Id, "PlayButton");
                else Detail("SmoovPlay's Play button reads: " + (name ?? "(not found)"));
                Wait(6000);
                var py = Procs.Children(smoov.Id, "python.exe");
                if (py.Count > 0)
                {
                    video = Procs.Open(py[0].Pid);
                    Detail("SmoovPlay video started, process " + py[0].Pid);
                    return;
                }
                if (attempt < 4) Detail($"Play press {attempt} did not hold, pressing again");
            }
            throw new ChainError("SmoovPlay would not start its video. Open SmoovPlay and press Play there, or press Stop here and try again.");
        }

        void ConnectChiaki()
        {
            Say(StepKind.Info, "Waiting for chiaki (PS5 Remote Play)");
            var end = DateTime.Now.AddSeconds(30);
            while (chiaki == null && DateTime.Now < end)
            {
                Wait(700);
                var c = Procs.Children(smoov.Id, "chiaki.exe");
                if (c.Count > 0) chiaki = Procs.Open(c[0].Pid);
            }
            if (chiaki == null)
            {
                long at = 0;
                var slog = NewestSince(SmoovLogDir, "session-*.log");
                string other = slog != null ? StreamChecks.OtherSource(ReadFrom(slog.FullName, ref at)) : null;
                if (other != null)
                    throw new ChainError("SmoovPlay ran with its \"" + other + "\" source instead of PS5 Remote Play, so chiaki never started. Open SmoovPlay, pick PS5 Remote Play on its Play page, then press Play here again.");
                throw new ChainError("chiaki did not start.");
            }
            Detail("chiaki started, process " + chiaki.Id);
            if (WaitWindow(chiaki, 25000) == IntPtr.Zero) throw new ChainError("The chiaki window did not appear.");

            Say(StepKind.Info, "Waking the PS5");
            // chiaki connects by itself (auto_connect_mac). The posted click on the PS5 row is only the fallback.
            var session = NewestSince(AppPaths.ChiakiLogDir, "chiaki_session_*.log");
            int settleMs = autoConnect ? 20000 : 4000;
            for (int waited = 0; waited < settleMs && session == null; waited += 500)
            {
                Wait(500);
                session = NewestSince(AppPaths.ChiakiLogDir, "chiaki_session_*.log");
            }
            if (session == null && autoConnect) Detail("chiaki did not connect by itself within 20 seconds");
            for (int attempt = 1; attempt <= 6 && session == null; attempt++)
            {
                IntPtr h = WinTools.MainWindow(chiaki);
                double s = WinTools.Scale(h);
                Detail($"Clicking the PS5 in chiaki's list (try {attempt})");
                WinTools.PostClick(h, WinTools.Px(ChiakiHostX, s), WinTools.Px(ChiakiHostY, s));
                for (int i = 0; i < 16 && session == null; i++)
                {
                    Wait(500);
                    session = NewestSince(AppPaths.ChiakiLogDir, "chiaki_session_*.log");
                }
            }
            if (session == null)
                throw new ChainError("chiaki never started a session. Is the PS5 plugged in and on the network? Click the PS5 in the chiaki window by hand.");
            chiakiSession = session.FullName;
            Detail("chiaki session log: " + chiakiSession);
        }

        // Up means chiaki has the stream ("received bang") and SmoovPlay shows it, for 3 seconds in a row.
        // Returns Up or RemoteRoute; anything else that ends the wait is a ChainError.
        StreamState WaitForPicture()
        {
            Say(StepKind.Info, "Waiting for the picture from the PS5");
            bool asked = false, pinNoted = false, noPictureNoted = false;
            DateTime? upSince = null;
            var end = DateTime.Now.AddMinutes(4);
            while (DateTime.Now < end)
            {
                Wait(1000);
                if (!Procs.Alive(smoov)) throw new ChainError("SmoovPlay was closed.");
                long from = 0;
                string clog = ReadFrom(chiakiSession, ref from);
                if (!asked && clog.Contains("Login PIN was incorrect"))
                {
                    asked = true;
                    IntPtr h = WinTools.MainWindow(chiaki);
                    if (h != IntPtr.Zero)
                    {
                        if (Native.IsIconic(h)) Native.ShowWindow(h, Native.SW_RESTORE);
                        WinTools.Raise(h);
                    }
                    try { Native.Beep(880, 300); } catch (Exception) { }
                    Say(StepKind.Warn, "Type your PS5 passcode in the chiaki window. Its Update Console Pin button keeps it for next time.");
                }
                if (!pinNoted && clog.Contains("Login message: success")) { pinNoted = true; Detail("chiaki answered the PS5's passcode request by itself"); }

                var slog = NewestSince(SmoovLogDir, "session-*.log");
                long f = 0;
                string smoovLog = slog != null ? ReadFrom(slog.FullName, ref f) : "";
                var st = StreamChecks.Decide(clog, smoovLog);
                switch (st)
                {
                    case StreamState.RemoteRoute:
                        Detail("chiaki's log shows the PSN internet route (holepunch)");
                        return st;
                    case StreamState.Failed:
                        var why = clog.Split('\n').Where(l => Regex.IsMatch(l, "quit|shutting|reason|Failed", RegexOptions.IgnoreCase))
                            .Select(l => l.Trim()).Where(l => l.Length > 0).Reverse().Take(2).Reverse();
                        throw new ChainError("The PS5 ended the session before the picture came up. " + string.Join(" ", why));
                    case StreamState.Up:
                        if (upSince == null) upSince = DateTime.Now;
                        else if ((DateTime.Now - upSince.Value).TotalSeconds >= 3) return st;
                        break;
                    case StreamState.NoPicture:
                        upSince = null;
                        if (!noPictureNoted) { noPictureNoted = true; Detail("The stream started, but SmoovPlay's watchdog says no picture is arriving yet"); }
                        break;
                    default:
                        upSince = null;
                        break;
                }
            }
            throw new ChainError("No picture from the PS5 after 4 minutes.");
        }

        IntPtr FindVideoWindow(int timeoutMs)
        {
            var py = Procs.Children(smoov.Id, "python.exe");
            if (py.Count > 0 && (video == null || !Procs.Alive(video) || video.Id != py[0].Pid)) video = Procs.Open(py[0].Pid);
            if (video == null) return IntPtr.Zero;
            var end = DateTime.Now.AddMilliseconds(timeoutMs);
            while (DateTime.Now < end)
            {
                var list = WinTools.WindowsTitled("SmoovPlay", video.Id);
                if (list.Count > 0) return list[0];
                IntPtr h = WinTools.MainWindow(video);
                if (h != IntPtr.Zero && WinTools.Title(h) == "SmoovPlay") return h;
                Wait(400);
            }
            return IntPtr.Zero;
        }

        void SizeVideoWindow(IntPtr vh)
        {
            Say(StepKind.Info, $"Sizing the stream window to {StreamW}x{StreamH}");
            Native.ShowWindow(vh, Native.SW_SHOWNOACTIVATE);
            Wait(300);
            var pb = WinTools.PrimaryBounds;
            var target = new Rectangle(pb.X + Math.Max(0, (pb.Width - StreamW) / 2), pb.Y + StreamTop, StreamW, StreamH);
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                WinTools.PlaceClient(vh, target);
                Wait(300);
                var c = WinTools.ClientOnScreen(vh);
                if (c == target) return;
                Detail($"Stream window client is {c.Width}x{c.Height} at {c.X},{c.Y} (wanted {StreamW}x{StreamH} at {target.X},{target.Y})");
            }
            var got = WinTools.ClientOnScreen(vh);
            if (got.Width != StreamW || got.Height != StreamH)
                Say(StepKind.Warn, $"The stream window is {got.Width}x{got.Height}, not {StreamW}x{StreamH}, so the picture gets scaled once more.");
        }

        // ---------- Veyra (steps 9 to 11) ----------

        VeyraResult RunVeyra(IntPtr source)
        {
            var res = new VeyraResult();
            Say(StepKind.Info, "Starting DLSS 5");
            if (!WinTools.MeasureCrop(source, out Crop crop)) throw new ChainError("Could not measure the SmoovPlay window.");
            string label = "SmoovPlay · " + crop.ClientWidth + "x" + crop.ClientHeight;
            byte[] chain = ChainFile.Write(Res.VeyraChainMax(), o.Upscaler, o.DlssMax ? "max" : "balanced", o.Fps);
            VeyraData.Prepare(AppPaths.VeyraData, chain, Res.VeyraMigration(), crop, label);
            Detail($"Veyra data folder ready: {AppPaths.VeyraData}");
            Detail($"Capture source \"{label}\", crop {crop.Left}/{crop.Top}/{crop.Right}/{crop.Bottom}, upscaler {o.Upscaler}, " +
                   $"DLSS 5 at {(o.DlssMax ? "1440p" : "1080p")}, frame rate {o.Fps} ({(o.FrameGen ? o.Multiplier + "x frame generation" : "frame generation off")})");

            var psi = new ProcessStartInfo(VeyraExe, "--data-dir \"" + AppPaths.VeyraData + "\"") { WorkingDirectory = o.VeyraDir, UseShellExecute = false };
            veyra = Process.Start(psi);
            Detail("Veyra started, process " + veyra.Id);
            if (WaitWindow(veyra, 30000) == IntPtr.Zero) throw new ChainError("Veyra did not open.");
            Wait(6000);
            IntPtr wh = WinTools.MainWindow(veyra);
            if (wh == IntPtr.Zero) throw new ChainError("Veyra's window went away.");

            double s = WinTools.Scale(wh);
            Native.ShowWindow(wh, Native.SW_SHOWNOACTIVATE);
            SizeVeyra(wh, s);
            Wait(2000);

            // Veyra's window has no accessibility tree, so this is a posted click on the Start button of "Continue last".
            // Veyra only shows its controls fully while it is the active window, so it is raised first.
            Say(StepKind.Info, "Starting the capture in Veyra");
            string fresh = "";
            for (int attempt = 1; attempt <= 2 && !res.CaptureStarted; attempt++)
            {
                long start = FileLength(VeyraLog);
                if (attempt > 1) SizeVeyra(wh, s);
                WinTools.Raise(wh);
                Wait(300);
                var cs = WinTools.ClientSize(wh);
                int cx = cs.Width / 2 + WinTools.Px(VeyraStartDX, s), cy = cs.Height / 2 + WinTools.Px(VeyraStartDY, s);
                Detail($"Clicking Start at {cx},{cy} in a {cs.Width}x{cs.Height} window");
                WinTools.PostClick(wh, cx, cy);
                for (int i = 0; i < 50 && !res.CaptureStarted; i++)
                {
                    Wait(500);
                    long from = start;
                    fresh = ReadFrom(VeyraLog, ref from);
                    if (fresh.Contains("[graph] initialized")) { res.CaptureStarted = true; res.LogOffset = start; }
                }
                if (!res.CaptureStarted && attempt == 1) Detail("No capture after the first click, clicking once more");
            }
            if (!res.CaptureStarted)
            {
                WinTools.Raise(wh);
                throw new ChainError("Veyra did not start its capture. In the Veyra window press Start next to \"Continue last\", then double click the picture for fullscreen.");
            }
            CheckVeyraLog(fresh, res);
            Wait(3000);

            Say(StepKind.Info, "Going fullscreen");
            for (int attempt = 1; attempt <= 2 && !IsFullscreen(wh); attempt++)
            {
                WinTools.Raise(wh);
                Wait(300);
                Native.GetClientRect(wh, out var c);
                WinTools.PostDoubleClick(wh, c.Width / 2, c.Height / 2);
                Wait(3000);
            }
            WinTools.Raise(wh);
            res.Fullscreen = IsFullscreen(wh);
            if (!res.Fullscreen) Say(StepKind.Warn, "DLSS 5 is running but not fullscreen. Double click the picture.");
            CheckMultiplier(res);
            return res;
        }

        // Veyra sometimes snaps its window back to 1280x800 just after it is sized, so size it until it sticks.
        void SizeVeyra(IntPtr wh, double s)
        {
            var pb = WinTools.PrimaryBounds;
            var want = new Rectangle(pb.X + VeyraWinX, pb.Y + VeyraWinY, WinTools.Px(VeyraWinW, s), WinTools.Px(VeyraWinH, s));
            for (int attempt = 1; attempt <= 5; attempt++)
            {
                Native.SetWindowPos(wh, IntPtr.Zero, want.X, want.Y, want.Width, want.Height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                Wait(400);
                var got = WinTools.WindowRect(wh);
                if (got.Size == want.Size)
                {
                    Detail($"Veyra window {got.Width}x{got.Height} at {got.X},{got.Y}, scale {s:0.##}" + (attempt > 1 ? $" (took {attempt} tries)" : ""));
                    return;
                }
                Detail($"Veyra window is {got.Width}x{got.Height}, sizing it again");
            }
            var final = WinTools.ClientSize(wh);
            Detail($"Veyra kept its own size, client {final.Width}x{final.Height}; the Start click follows that size");
        }

        // With frame generation on, Veyra logs the multiplier it actually runs once a second.
        void CheckMultiplier(VeyraResult res)
        {
            if (!o.FrameGen) return;
            long from = res.LogOffset;
            res.AdmissionLine = LastLine(ReadFrom(VeyraLog, ref from), "[live-fg-admission]");
            if (res.AdmissionLine == null) { Detail("Veyra has not logged its frame generation multiplier yet"); return; }
            var m = System.Text.RegularExpressions.Regex.Match(res.AdmissionLine, @"multiplier=(\d+) requestedMultiplier=(\d+)");
            Detail("Veyra: " + (m.Success ? m.Value : Trim(res.AdmissionLine)));
            if (m.Success && (m.Groups[1].Value != o.Multiplier.ToString() || m.Groups[2].Value != o.Multiplier.ToString()))
                Say(StepKind.Warn, $"Heads up: Veyra runs {m.Groups[1].Value}x frame generation, not {o.Multiplier}x.");
        }

        void CheckVeyraLog(string fresh, VeyraResult res)
        {
            res.UriLine = LastLine(fresh, "open uri screen:");
            res.GraphLine = LastLine(fresh, "[graph] initialized");
            res.NrModelLine = LastLine(fresh, "[nr-model]");
            Detail("Veyra: " + Trim(res.UriLine));
            Detail("Veyra: " + Trim(res.NrModelLine));
            Detail("Veyra: " + Trim(res.GraphLine));

            if (res.UriLine == null || !Regex.IsMatch(res.UriLine, @"open uri screen:\d+:\d+:\d+:30:"))
                Say(StepKind.Warn, "Heads up: Veyra is not capturing at 30 fps.");
            if (res.GraphLine != null)
            {
                if (!res.GraphLine.Contains(o.FrameGen ? "fg=1" : "fg=0"))
                    Say(StepKind.Warn, o.FrameGen ? "Heads up: Veyra's frame generation looks off." : "Heads up: Veyra's frame generation looks on.");
                if (!res.GraphLine.Contains("nr=1"))
                    Say(StepKind.Warn, "Heads up: DLSS 5 looks off in Veyra.");
            }
            string want = o.DlssMax ? "internal=2560x1440" : "internal=1920x1080";
            if (res.NrModelLine != null && !res.NrModelLine.Contains(want))
            {
                var m = Regex.Match(res.NrModelLine, @"internal=(\d+x\d+)");
                Say(StepKind.Warn, $"Heads up: DLSS 5 runs at {(m.Success ? m.Groups[1].Value : "an unexpected size")}, not {want.Substring(9)}.");
            }
        }

        bool IsFullscreen(IntPtr wh) => Native.IsWindow(wh) && WinTools.Covers(WinTools.WindowRect(wh), WinTools.PrimaryBounds);

        // ---------- waiting, failure and stop ----------

        void WaitWhilePlaying()
        {
            bool veyraNoted = false;
            while (!cts.Token.WaitHandle.WaitOne(1000))
            {
                if (!Procs.Alive(smoov)) { Say(StepKind.Warn, "SmoovPlay was closed. Closing the rest."); return; }
                if (o.Dlss5 && !veyraNoted && veyra != null && !Procs.Alive(veyra))
                {
                    veyraNoted = true;
                    Say(StepKind.Warn, "Veyra (DLSS 5) was closed. The stream is still running; press Stop to end it.");
                }
            }
        }

        void WaitAfterFailure()
        {
            if (!Touched) return;
            if (!Procs.Alive(smoov) && !Procs.Alive(veyra) && !Procs.Alive(chiaki)) return;
            SetState(RunState.Failed);
            Say(StepKind.Info, "Fix it by hand and carry on, or press Stop to close everything.");
            while (!cts.Token.WaitHandle.WaitOne(1000))
                if (!Procs.Alive(smoov) && !Procs.Alive(veyra) && !Procs.Alive(chiaki)) return;
        }

        void Cleanup()
        {
            Say(StepKind.Info, "Stopping");
            try
            {
                if (Procs.Alive(smoov) && Uia.Name(smoov.Id, "PlayButton") == "Stop" && Uia.Invoke(smoov.Id, "PlayButton"))
                {
                    Detail("Pressed Stop in SmoovPlay");
                    Thread.Sleep(4000);
                }
            }
            catch (Exception e) { Detail("Could not press Stop in SmoovPlay: " + e.Message); }

            AskClose(veyra, "Veyra", 12000);
            if (Procs.Alive(chiaki))
            {
                // Without this chiaki asks "sleep or not" and the close never finishes. chiaki reads it while running.
                try { ChiakiSettings.SetDisconnectAction(DisconnectAction); } catch (Exception e) { Detail("Could not set chiaki's disconnect action: " + e.Message); }
                Say(StepKind.Info, o.SleepOnStop ? "Ending the PS5 stream, the PS5 goes to sleep" : "Ending the PS5 stream");
                if (o.SleepOnStop && chiakiSession != null) lastSleepSent = DateTime.Now;
            }
            for (int round = 1; round <= 2; round++)     // the first ask ends the stream, the second closes chiaki
                AskClose(chiaki, "chiaki", 6000);
            if (priorSource != null && Procs.Alive(smoov))
            {
                try
                {
                    if (Uia.Invoke(smoov.Id, priorSource))
                    {
                        Thread.Sleep(800);
                        Detail("Put SmoovPlay's source back to " + SmoovSource.Label(priorSource));
                    }
                }
                catch (Exception e) { Detail("Could not put SmoovPlay's source back: " + e.Message); }
            }
            priorSource = null;
            AskClose(smoov, "SmoovPlay", 12000);

            if (chiakiBackedUp)
            {
                try
                {
                    ChiakiSettings.Restore();
                    chiakiBackedUp = false;
                    Detail("Put chiaki's auto_connect_mac and disconnect_action back");
                }
                catch (Exception e) { Say(StepKind.Warn, "Could not put the chiaki settings back: " + e.Message); }
            }

            if (settingsBackedUp)
            {
                try
                {
                    SmoovSettings.Restore();
                    settingsBackedUp = false;
                    Detail("Put the SmoovPlay settings back");
                }
                catch (Exception e) { Say(StepKind.Warn, "Could not put the SmoovPlay settings back: " + e.Message); }
            }

            var left = new List<string>();
            if (Procs.Alive(veyra)) left.Add("Veyra");
            if (Procs.Alive(chiaki)) left.Add("chiaki");
            if (Procs.Alive(smoov)) left.Add("SmoovPlay");
            if (Procs.Alive(video)) left.Add("the SmoovPlay video window");
            if (left.Count == 0) Say(StepKind.Good, "All closed");
            else Say(StepKind.Warn, $"Still open: {Join(left)}. Close {(left.Count == 1 ? "it" : "them")} by hand.");
        }

        void AskClose(Process p, string label, int waitMs)
        {
            if (!Procs.Alive(p)) return;
            bool gone;
            try
            {
                p.Refresh();
                p.CloseMainWindow();
                gone = p.WaitForExit(waitMs);
            }
            catch (Exception) { gone = !Procs.Alive(p); }
            Detail(gone ? label + " closed" : label + " is still open");
        }

        // ---------- test mode: Veyra only, against an existing "SmoovPlay" window ----------

        public int RunVeyraOnly()
        {
            OpenLog("--veyra-only");
            started = DateTime.Now;
            try
            {
                Detail($"Options: quality {(o.DlssMax ? "max" : "balanced")}, upscaler {o.Upscaler}, frame rate {o.Fps}");
                Detail("Veyra folder: " + (o.VeyraDir ?? "(none)"));
                if (!File.Exists(VeyraExe)) throw new ChainError("Veyra is not in " + (o.VeyraDir ?? "the Veyra folder") + ".");
                Preflight(false);
                var windows = WinTools.WindowsTitled("SmoovPlay");
                if (windows.Count == 0) throw new ChainError("No window titled \"SmoovPlay\" is open, so nothing was started.");
                IntPtr src = windows[0];
                var c = WinTools.ClientOnScreen(src);
                int pid = WinTools.ProcessOf(src);
                Detail($"Using the \"SmoovPlay\" window of {Procs.Open(pid)?.ProcessName ?? "?"} (process {pid}), client {c.Width}x{c.Height} at {c.X},{c.Y}");

                var res = RunVeyra(src);
                Say(StepKind.Info, "Letting it run for 15 seconds");
                Wait(15000);

                long from = res.LogOffset;
                string text = ReadFrom(VeyraLog, ref from);
                Findings.Add("graph: " + Trim(LastLine(text, "[graph] initialized")));
                Findings.Add("DLSS 5: " + Trim(LastLine(text, "[nr-model]")));
                Findings.Add("capture: " + Trim(LastLine(text, "open uri screen:")));
                string admission = LastLine(text, "[live-fg-admission]");
                var am = admission == null ? null : Regex.Match(admission, @"multiplier=\d+ requestedMultiplier=\d+ admitted=\w+");
                Findings.Add("frame generation: " + (admission == null ? "(no live-fg-admission line)" : am.Success ? am.Value : Trim(admission)));
                Findings.Add("fullscreen: " + (res.Fullscreen ? "yes" : "no"));
                bool? frames = FramesCheck(res);
                Findings.Add("frames check: " + (frames == true ? "real frames arriving" : frames == false ? "no picture (under 15 real frames a second)" : "not enough frame-rate lines"));
                var rates = text.Split('\n').Where(l => l.Contains("[frame-rate]")).Select(l => l.Trim()).ToList();
                var parsed = rates.Select(ParseRate).Where(r => r != null).ToList();
                foreach (var r in parsed.Skip(Math.Max(0, parsed.Count - 6)))
                    Findings.Add($"frame-rate {r.Item1}: {r.Item2:0.0} real, {r.Item3:0.0} on screen");
                var tail = parsed.Skip(Math.Max(0, parsed.Count - 10)).ToList();
                if (tail.Count > 0)
                    Findings.Add($"average of the last {tail.Count} seconds: {tail.Average(r => r.Item2):0.0} real, {tail.Average(r => r.Item3):0.0} on screen");
                else
                    Findings.Add("no frame-rate lines found");
                foreach (var f in Findings) WriteLog("FINDING " + f);
                return 0;
            }
            catch (OperationCanceledException) { return 3; }
            catch (ChainError e) { Say(StepKind.Error, e.Message); return 2; }
            catch (Exception e) { Say(StepKind.Error, "Something went wrong: " + e.Message); Detail(e.ToString()); return 1; }
            finally
            {
                if (veyra != null)
                {
                    AskClose(veyra, "Veyra", 15000);
                    if (Procs.Alive(veyra)) Say(StepKind.Warn, "Veyra is still open. Close it by hand.");
                }
                CloseLog();
            }
        }

        static Tuple<string, double, double> ParseRate(string line)
        {
            var m = Regex.Match(line, @"^(\S+).*gpuCompletedFps=([\d.]+).*presentSubmitFps=([\d.]+)");
            if (!m.Success) return null;
            string time = m.Groups[1].Value;
            int t = time.IndexOf('T');
            if (t >= 0 && time.Length > t + 9) time = time.Substring(t + 1, 8);
            return Tuple.Create(time,
                double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture),
                double.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture));
        }

        // ---------- small helpers ----------

        IntPtr WaitWindow(Process p, int timeoutMs)
        {
            var end = DateTime.Now.AddMilliseconds(timeoutMs);
            while (DateTime.Now < end)
            {
                if (!Procs.Alive(p)) return IntPtr.Zero;
                IntPtr h = WinTools.MainWindow(p);
                if (h != IntPtr.Zero) return h;
                Wait(400);
            }
            return IntPtr.Zero;
        }

        readonly HashSet<string> oldLogs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // logs of an attempt that was retried

        void ForgetCurrentLogs()
        {
            foreach (var dir in new[] { AppPaths.ChiakiLogDir, SmoovLogDir })
            {
                try { foreach (var f in Directory.GetFiles(dir, "*.log")) oldLogs.Add(f); } catch (Exception) { }
            }
        }

        FileInfo NewestSince(string dir, string pattern)
        {
            try
            {
                var d = new DirectoryInfo(dir);
                if (!d.Exists) return null;
                return d.GetFiles(pattern).Where(f => f.LastWriteTime >= started && !oldLogs.Contains(f.FullName))
                    .OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
            }
            catch (Exception) { return null; }
        }

        // Reads a log another program is still writing, from a byte offset, without blocking it.
        public static string ReadFrom(string path, ref long offset)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (offset > fs.Length) offset = 0;
                    fs.Seek(offset, SeekOrigin.Begin);
                    var buf = new byte[fs.Length - offset];
                    int n = 0;
                    while (n < buf.Length)
                    {
                        int r = fs.Read(buf, n, buf.Length - n);
                        if (r <= 0) break;
                        n += r;
                    }
                    offset += n;
                    return Encoding.UTF8.GetString(buf, 0, n);
                }
            }
            catch (Exception) { return ""; }
        }

        static long FileLength(string path)
        {
            try { return new FileInfo(path).Exists ? new FileInfo(path).Length : 0; }
            catch (Exception) { return 0; }
        }

        static string LastLine(string text, string needle) =>
            text.Split('\n').LastOrDefault(l => l.Contains(needle))?.TrimEnd('\r');

        static string Trim(string line)
        {
            if (line == null) return "(not in the log)";
            int i = line.IndexOf("] [", StringComparison.Ordinal);
            return i >= 0 ? line.Substring(i + 2).Trim() : line.Trim();
        }

        static DateTime SafeStart(Process p)
        {
            try { return p.StartTime; } catch (Exception) { return DateTime.MinValue; }
        }

        static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        public static string Join(IList<string> items)
        {
            if (items.Count == 1) return items[0];
            return string.Join(", ", items.Take(items.Count - 1)) + " and " + items[items.Count - 1];
        }
    }
}
