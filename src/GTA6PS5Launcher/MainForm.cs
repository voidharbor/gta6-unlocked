using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Gta6Ps5Launcher
{
    internal sealed class MainForm : Form
    {
        const int HotkeyId = 0x6A60;
        const int LabelX = 20, ControlX = 236, RightEdge = 540;

        readonly AppSettings settings;
        readonly int gpuCount;
        readonly ToolTip tips = new ToolTip { InitialDelay = 400, AutoPopDelay = 12000 };
        bool loading = true;

        Button playButton;
        Label statusLabel;
        TextBox logBox;
        RadioButton[] dlssSeg, qualitySeg, upscalerSeg, frameGenSeg, bitrateSeg;
        CheckBox secondCard, sleepOnStop;
        HotkeyBox hotkeyBox;
        Label hotkeyNote;
        Dot smoovDot, veyraDot;
        Label smoovPath, veyraPath, smoovVersion, veyraVersion;
        Button smoovBrowse, veyraBrowse;

        AppStatus smoov, veyra;
        StatsOverlay overlay;
        StatsSampler sampler;
        System.Windows.Forms.Timer overlayTimer;

        ChainRunner runner;
        ChainOptions runOptions;
        RunState state = RunState.Idle;
        bool closeWhenIdle;

        public MainForm()
        {
            settings = AppSettings.Load();
            gpuCount = Nvml.Count;

            SuspendLayout();
            Text = "GTA 6 PS5 Launcher";
            Icon = Res.AppIcon();
            BackColor = Theme.Back;
            ForeColor = Theme.Fore;
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;

            BuildHeader();
            BuildPlayArea();
            BuildDlss(228);
            BuildGraphics(314);
            BuildOverlay(488);
            BuildPaths(544);

            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(560, 654);
            ResumeLayout(false);

            RefreshPaths();
            UpdateEnabled();
            loading = false;
            Greet();
        }

        // ---------- layout ----------

        void BuildHeader()
        {
            Controls.Add(new IconBox { Image = Res.IconBitmap(256), Location = new Point(20, 14), Size = new Size(52, 52) });
            Controls.Add(new Label { Text = "GTA 6 PS5 Launcher", Font = new Font("Segoe UI Semibold", 16f), ForeColor = Theme.Fore, AutoSize = true, Location = new Point(82, 12), BackColor = Theme.Back });
            Controls.Add(new Label { Text = "1440p, 60 fps, DLSS 5 from your own PS5", Font = new Font("Segoe UI", 9.5f), ForeColor = Theme.Muted, AutoSize = true, Location = new Point(85, 44), BackColor = Theme.Back });
        }

        void BuildPlayArea()
        {
            playButton = new Button
            {
                Text = "Play",
                Location = new Point(20, 78),
                Size = new Size(520, 46),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Accent,
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 14f),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false,
            };
            playButton.FlatAppearance.BorderSize = 0;
            playButton.FlatAppearance.MouseOverBackColor = Theme.AccentHover;
            playButton.FlatAppearance.MouseDownBackColor = Theme.AccentDown;
            playButton.Click += (s, e) => OnPlayClick();
            Controls.Add(playButton);

            statusLabel = new Label { Location = new Point(20, 130), Size = new Size(520, 20), ForeColor = Theme.Muted, AutoEllipsis = true, BackColor = Theme.Back, Text = "" };
            Controls.Add(statusLabel);

            var frame = new Panel { Location = new Point(20, 152), Size = new Size(520, 64), BackColor = Theme.Surface, Padding = new Padding(8, 5, 2, 5) };
            logBox = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Surface,
                ForeColor = Theme.Muted,
                Dock = DockStyle.Fill,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Segoe UI", 8.5f),
                TabStop = false,
                WordWrap = true,
            };
            logBox.HandleCreated += (s, e) => Native.SetWindowTheme(logBox.Handle, "DarkMode_Explorer", null);
            frame.Controls.Add(logBox);
            Controls.Add(frame);
        }

        void BuildDlss(int y)
        {
            Section("DLSS 5", y);
            Row("DLSS 5", y + 20, "DLSS 5 in Veyra, run on the finished video. Off: SmoovPlay alone makes 60 fps, no Veyra.");
            dlssSeg = Seg(ControlX, y + 20, 160, new[] { "On", "Off" }, settings.Dlss5 ? 0 : 1, i => { settings.Dlss5 = i == 0; Save(); UpdateEnabled(); });
            Row("DLSS 5 quality", y + 52, "The resolution DLSS 5 works at inside Veyra. Max looks best; Balanced is lighter on the graphics card.");
            qualitySeg = Seg(ControlX, y + 52, 304, new[] { "Max (1440p)", "Balanced (1080p)" }, settings.DlssQuality == "balanced" ? 1 : 0,
                i => { settings.DlssQuality = i == 1 ? "balanced" : "max"; Save(); });
        }

        void BuildGraphics(int y)
        {
            Section("Graphics", y);
            Row("Upscaler level", y + 20, "RTX Video Super Resolution quality in Veyra (1080p to 1440p).");
            upscalerSeg = Seg(ControlX, y + 20, 240, new[] { "Ultra", "High", "Medium" }, Math.Max(0, Array.IndexOf(AppSettings.Upscalers, settings.Upscaler)),
                i => { settings.Upscaler = AppSettings.Upscalers[i]; Save(); });
            Row("Frame generation to 60 fps", y + 52, "DLSS frame generation in Veyra: the 30 fps game becomes 60 fps on screen.");
            frameGenSeg = Seg(ControlX, y + 52, 160, new[] { "On", "Off" }, settings.FrameGen ? 0 : 1, i => { settings.FrameGen = i == 0; Save(); });
            Row("Stream bitrate", y + 84, "How much data the PS5 may send per second. Higher is clearer; lower copes better with weak Wi-Fi.");
            bitrateSeg = Seg(ControlX, y + 84, 240, new[] { "200", "100", "50", "15" }, Math.Max(0, Array.IndexOf(AppSettings.Bitrates, settings.BitrateMbps)),
                i => { settings.BitrateMbps = AppSettings.Bitrates[i]; Save(); });
            Controls.Add(new Label { Text = "Mbps", ForeColor = Theme.Muted, AutoSize = true, Location = new Point(ControlX + 248, y + 89), BackColor = Theme.Back });

            secondCard = MakeCheck("Stream window on second graphics card", LabelX, y + 116);
            secondCard.Checked = gpuCount >= 2 && (settings.SecondCard ?? true);
            secondCard.CheckedChanged += (s, e) => { if (!loading) { settings.SecondCard = secondCard.Checked; Save(); } };
            tips.SetToolTip(secondCard, gpuCount >= 2
                ? "Runs SmoovPlay on card 2 while Veyra uses card 1, so the two do not compete."
                : "Needs two NVIDIA graphics cards.");
            Controls.Add(secondCard);

            sleepOnStop = MakeCheck("Put the PS5 to sleep when I stop", LabelX, y + 144);
            sleepOnStop.Checked = settings.SleepOnStop;
            sleepOnStop.CheckedChanged += (s, e) => { if (!loading) { settings.SleepOnStop = sleepOnStop.Checked; Save(); } };
            tips.SetToolTip(sleepOnStop, "On: Stop sends the PS5 to rest mode. Off: Stop only ends the stream and the PS5 stays on.");
            Controls.Add(sleepOnStop);
        }

        CheckBox MakeCheck(string text, int x, int y)
        {
            var c = new CheckBox
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Theme.Fore,
                BackColor = Theme.Back,
                Cursor = Cursors.Hand,
            };
            c.FlatAppearance.BorderColor = Theme.Border;
            c.FlatAppearance.CheckedBackColor = Theme.Accent;
            return c;
        }

        void BuildOverlay(int y)
        {
            Section("Overlay", y);
            Row("Show stats overlay", y + 20, "Frame rate, graphics cards, CPU, memory and stream bitrate in the bottom right corner.");
            hotkeyBox = new HotkeyBox { Location = new Point(ControlX, y + 20), Size = new Size(120, 26) };
            hotkeyBox.Value = Hotkey.TryParse(settings.Hotkey, out var hk) ? hk : Hotkey.Default;
            hotkeyBox.CaptureStarted += (s, e) => { if (IsHandleCreated) Native.UnregisterHotKey(Handle, HotkeyId); };
            hotkeyBox.CaptureEnded += (s, e) => RegisterOverlayHotkey();
            hotkeyBox.ValueChanged += (s, e) => { settings.Hotkey = hotkeyBox.Value.ToString(); Save(); RegisterOverlayHotkey(); };
            Controls.Add(hotkeyBox);
            hotkeyNote = new Label { Text = "Press it while playing", ForeColor = Theme.Muted, AutoSize = true, Location = new Point(ControlX + 130, y + 25), BackColor = Theme.Back };
            Controls.Add(hotkeyNote);
        }

        void BuildPaths(int y)
        {
            Section("Paths", y);
            PathRow(y + 20, "SmoovPlay", out smoovDot, out smoovPath, out smoovVersion, out smoovBrowse);
            smoovBrowse.Click += (s, e) => Browse(true);
            PathRow(y + 48, "Veyra", out veyraDot, out veyraPath, out veyraVersion, out veyraBrowse);
            veyraBrowse.Click += (s, e) => Browse(false);

            var small = new Font("Segoe UI", 8.25f);
            var lead = new Label { Text = "Official downloads:", ForeColor = Theme.Muted, AutoSize = true, Font = small, Location = new Point(LabelX, y + 80), BackColor = Theme.Back };
            Controls.Add(lead);
            int x = LabelX + TextRenderer.MeasureText(lead.Text, small).Width + 2;
            x = AddLink("github.com/smoovplay/smoovplay", "https://github.com/smoovplay/smoovplay", x, y + 80, small) + 10;
            AddLink("github.com/Likely7/Veyra-NRVideo", "https://github.com/Likely7/Veyra-NRVideo", x, y + 80, small);
        }

        int AddLink(string text, string url, int x, int y, Font font)
        {
            var link = new LinkLabel
            {
                Text = text,
                AutoSize = true,
                Font = font,
                Location = new Point(x, y),
                LinkColor = Theme.Accent,
                ActiveLinkColor = Theme.AccentHover,
                VisitedLinkColor = Theme.Accent,
                LinkBehavior = LinkBehavior.HoverUnderline,
                BackColor = Theme.Back,
            };
            link.LinkClicked += (s, e) => OpenUrl(url);
            var menu = new ContextMenuStrip();
            menu.Items.Add("Copy link", null, (s, e) => { try { Clipboard.SetText(url); } catch (Exception) { } });
            link.ContextMenuStrip = menu;
            tips.SetToolTip(link, url + "  (right click to copy)");
            Controls.Add(link);
            return x + TextRenderer.MeasureText(text, font).Width;
        }

        void PathRow(int y, string name, out Dot dot, out Label path, out Label version, out Button browse)
        {
            dot = new Dot { Location = new Point(LabelX, y + 8) };
            Controls.Add(dot);
            Controls.Add(new Label { Text = name, ForeColor = Theme.Fore, AutoSize = false, Size = new Size(72, 20), Location = new Point(LabelX + 16, y + 4), BackColor = Theme.Back });
            path = new Label { ForeColor = Theme.Muted, AutoSize = false, AutoEllipsis = true, Size = new Size(222, 20), Location = new Point(LabelX + 90, y + 4), BackColor = Theme.Back };
            Controls.Add(path);
            version = new Label { AutoSize = false, AutoEllipsis = true, Size = new Size(124, 20), Location = new Point(LabelX + 316, y + 4), BackColor = Theme.Back };
            Controls.Add(version);
            browse = new Button
            {
                Text = "Browse",
                Location = new Point(RightEdge - 70, y),
                Size = new Size(70, 25),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Surface,
                ForeColor = Theme.Fore,
                UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand,
            };
            browse.FlatAppearance.BorderColor = Theme.Border;
            browse.FlatAppearance.MouseOverBackColor = Theme.SurfaceHover;
            Controls.Add(browse);
        }

        void Section(string title, int y)
        {
            var font = new Font("Segoe UI Semibold", 8.25f);
            string text = title.ToUpperInvariant();
            Controls.Add(new Label { Text = text, Font = font, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(LabelX - 2, y), BackColor = Theme.Back });
            int w = TextRenderer.MeasureText(text, font).Width;
            Controls.Add(new Panel { Location = new Point(LabelX + w + 4, y + 8), Size = new Size(RightEdge - (LabelX + w + 4), 1), BackColor = Theme.Line });
        }

        void Row(string text, int y, string tip)
        {
            var l = new Label { Text = text, ForeColor = Theme.Fore, AutoSize = true, Location = new Point(LabelX, y + 5), BackColor = Theme.Back };
            if (tip != null) tips.SetToolTip(l, tip);
            Controls.Add(l);
        }

        RadioButton[] Seg(int x, int y, int width, string[] labels, int selected, Action<int> changed)
        {
            var host = new Panel { Location = new Point(x, y), Size = new Size(width, 26), BackColor = Theme.Back };
            int n = labels.Length, w = width / n;
            var buttons = new RadioButton[n];
            for (int i = 0; i < n; i++)
            {
                var rb = new RadioButton
                {
                    Appearance = Appearance.Button,
                    FlatStyle = FlatStyle.Flat,
                    Text = labels[i],
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(i * w - (i > 0 ? 1 : 0), 0),
                    Size = new Size(i == n - 1 ? width - i * w + (i > 0 ? 1 : 0) : w + (i > 0 ? 1 : 0), 26),
                    BackColor = Theme.Surface,
                    ForeColor = Theme.Fore,
                    UseVisualStyleBackColor = false,
                    Cursor = Cursors.Hand,
                    Checked = i == selected,
                };
                rb.FlatAppearance.BorderColor = Theme.Border;
                rb.FlatAppearance.CheckedBackColor = Theme.Accent;
                rb.FlatAppearance.MouseDownBackColor = Theme.AccentDown;
                int index = i;
                rb.CheckedChanged += (s, e) =>
                {
                    StyleSeg(buttons);
                    if (rb.Checked && !loading) changed(index);
                };
                host.Controls.Add(rb);
                buttons[i] = rb;
            }
            StyleSeg(buttons);
            Controls.Add(host);
            return buttons;
        }

        static void StyleSeg(RadioButton[] buttons)
        {
            foreach (var b in buttons)
            {
                if (b == null) continue;
                bool on = b.Enabled;
                b.FlatAppearance.CheckedBackColor = on ? Theme.Accent : Theme.AccentDim;
                b.FlatAppearance.MouseOverBackColor = b.Checked ? (on ? Theme.AccentHover : Theme.AccentDim) : Theme.SurfaceHover;
                b.ForeColor = on ? (b.Checked ? Color.White : Theme.Fore) : Theme.Dim;
            }
        }

        static void SetSegEnabled(RadioButton[] buttons, bool enabled)
        {
            foreach (var b in buttons) b.Enabled = enabled;
            StyleSeg(buttons);
        }

        // ---------- window handle, hotkey, overlay ----------

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int on = 1;
                Native.DwmSetWindowAttribute(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, 4);
            }
            catch (Exception) { }
            RegisterOverlayHotkey();
        }

        void RegisterOverlayHotkey()
        {
            if (!IsHandleCreated) return;
            Native.UnregisterHotKey(Handle, HotkeyId);
            var hk = hotkeyBox.Value;
            bool ok = Native.RegisterHotKey(Handle, HotkeyId, hk.Modifiers | Native.MOD_NOREPEAT, (uint)hk.Key);
            hotkeyNote.Text = ok ? "Press it while playing" : "Another app uses that key, pick another";
            hotkeyNote.ForeColor = ok ? Theme.Muted : Theme.Warn;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId) { ToggleOverlay(); return; }
            base.WndProc(ref m);
        }

        StatsContext CurrentStats()
        {
            var o = runOptions;
            if (o != null && state != RunState.Idle)
                return new StatsContext { Dlss5 = o.Dlss5, DlssMax = o.DlssMax, FrameGen = o.FrameGen, SmoovDir = o.SmoovDir, VeyraDir = o.VeyraDir };
            return new StatsContext { Dlss5 = settings.Dlss5, DlssMax = settings.DlssQuality != "balanced", FrameGen = settings.FrameGen, SmoovDir = smoov.Dir, VeyraDir = veyra.Found ? veyra.Dir : null };
        }

        void ToggleOverlay()
        {
            if (overlay == null)
            {
                overlay = new StatsOverlay();
                sampler = new StatsSampler(CurrentStats);
                overlayTimer = new System.Windows.Forms.Timer { Interval = 1000 };
                overlayTimer.Tick += (s, e) => { try { overlay.SetLines(sampler.Sample()); } catch (Exception) { } };
            }
            if (overlay.Visible)
            {
                overlayTimer.Stop();
                overlay.Hide();
            }
            else
            {
                try { overlay.SetLines(sampler.Sample()); } catch (Exception) { }
                overlay.Show();
                overlayTimer.Start();
            }
        }

        // ---------- paths ----------

        void RefreshPaths()
        {
            smoov = Detect.Smoov(settings.SmoovDir);
            veyra = Detect.Veyra(settings.VeyraDir);
            ShowPath(smoov, smoovDot, smoovPath, smoovVersion);
            ShowPath(veyra, veyraDot, veyraPath, veyraVersion);
        }

        void ShowPath(AppStatus st, Dot dot, Label path, Label version)
        {
            path.Text = st.Dir ?? "";
            tips.SetToolTip(path, st.Dir ?? "");
            dot.DotColor = !st.Found ? Theme.Bad : st.Tested ? Theme.Good : Theme.Warn;
            version.ForeColor = dot.DotColor;
            version.Text = st.Summary();
            tips.SetToolTip(version, st.Found && !st.Tested
                ? $"Tested with {st.Name} {st.TestedVersion}. Other versions may work, but the clicks into Veyra depend on its layout."
                : st.Found ? $"Tested with {st.Name} {st.TestedVersion}." : $"{st.Name} was not found here. Use Browse to pick its folder.");
        }

        void Browse(bool isSmoov)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = isSmoov ? "Pick the SmoovPlay folder (the one with SmoovPlay.exe)" : "Pick the Veyra folder (the one with veyra_qml_ui.exe)";
                var current = isSmoov ? smoov.Dir : veyra.Dir;
                if (!string.IsNullOrEmpty(current) && Directory.Exists(current)) dlg.SelectedPath = current;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string exe = isSmoov ? "SmoovPlay.exe" : "veyra_qml_ui.exe";
                if (!File.Exists(Path.Combine(dlg.SelectedPath, exe)))
                {
                    MessageBox.Show(this, exe + " is not in that folder.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (isSmoov) settings.SmoovDir = dlg.SelectedPath; else settings.VeyraDir = dlg.SelectedPath;
                Save();
                RefreshPaths();
            }
        }

        static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
        }

        // ---------- state ----------

        void Save()
        {
            if (loading) return;
            try { settings.Save(); }
            catch (Exception e) { Status(StepKind.Warn, "Could not save settings: " + e.Message); }
        }

        void Greet()
        {
            if (!smoov.Found) Status(StepKind.Warn, "SmoovPlay not found. Set its folder under Paths.");
            else if (!veyra.Found && settings.Dlss5) Status(StepKind.Warn, "Veyra not found. Set its folder under Paths, or turn DLSS 5 off.");
            else Status(StepKind.Info, "Press Play to start");
            string ps5 = Detect.Ps5Nickname();
            AppendLog(ps5 != null ? $"PS5 paired in chiaki: {ps5}" : "No PS5 paired in chiaki yet. Pair it once inside SmoovPlay first.");
            AppendLog($"SmoovPlay {smoov.Summary()}, Veyra {veyra.Summary()}");
        }

        void UpdateEnabled()
        {
            bool idle = state == RunState.Idle;
            bool dlss = settings.Dlss5;
            SetSegEnabled(dlssSeg, idle);
            SetSegEnabled(qualitySeg, idle && dlss);
            SetSegEnabled(upscalerSeg, idle && dlss);
            SetSegEnabled(frameGenSeg, idle && dlss);
            SetSegEnabled(bitrateSeg, idle);
            secondCard.Enabled = idle && gpuCount >= 2;
            sleepOnStop.Enabled = idle;
            smoovBrowse.Enabled = idle;
            veyraBrowse.Enabled = idle;
        }

        void Status(StepKind kind, string text)
        {
            statusLabel.Text = text;
            statusLabel.ForeColor = kind == StepKind.Good ? Theme.Good : kind == StepKind.Warn ? Theme.Warn : kind == StepKind.Error ? Theme.Bad : Theme.Fore;
        }

        void AppendLog(string text)
        {
            if (logBox.TextLength > 0) logBox.AppendText("\r\n");
            logBox.AppendText(DateTime.Now.ToString("HH:mm:ss") + "   " + text);
        }

        void Ui(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(a); } catch (InvalidOperationException) { }
        }

        void OnPlayClick()
        {
            if (state == RunState.Idle) StartRun();
            else if (state != RunState.Stopping && runner != null)
            {
                SetState(RunState.Stopping);
                runner.RequestStop();
            }
        }

        void StartRun()
        {
            RefreshPaths();
            if (!smoov.Found) { Status(StepKind.Error, "SmoovPlay not found. Set its folder under Paths."); return; }
            if (settings.Dlss5 && !veyra.Found) { Status(StepKind.Error, "Veyra not found. Set its folder under Paths, or turn DLSS 5 off."); return; }
            if (!smoov.Tested) AppendLog($"Heads up: SmoovPlay {smoov.Version ?? "(unknown version)"} is not the tested {Detect.SmoovTested}.");
            if (settings.Dlss5 && !veyra.Tested) AppendLog($"Heads up: Veyra {veyra.Version ?? "(unknown version)"} is not the tested {Detect.VeyraTested}. Its clicks may miss.");

            runOptions = ChainOptions.From(settings, smoov.Dir, veyra.Found ? veyra.Dir : null, gpuCount >= 2 && secondCard.Checked);
            runner = new ChainRunner(runOptions);
            runner.Step += (k, t) => Ui(() => { Status(k, t); AppendLog(t); });
            runner.StateChanged += st => Ui(() => SetState(st));
            SetState(RunState.Running);
            var thread = new Thread(runner.RunFull) { IsBackground = true, Name = "launch sequence" };
            thread.Start();
        }

        void SetState(RunState st)
        {
            if (state == RunState.Stopping && (st == RunState.Running || st == RunState.Ready || st == RunState.Failed)) return;
            state = st;
            switch (st)
            {
                case RunState.Idle:
                    playButton.Text = "Play";
                    playButton.Enabled = true;
                    playButton.BackColor = Theme.Accent;
                    playButton.FlatAppearance.MouseOverBackColor = Theme.AccentHover;
                    playButton.FlatAppearance.MouseDownBackColor = Theme.AccentDown;
                    runner = null;
                    if (closeWhenIdle) BeginInvoke(new Action(Close));
                    break;
                case RunState.Stopping:
                    playButton.Text = "Stopping";
                    playButton.Enabled = false;
                    playButton.BackColor = Theme.StopBack;
                    break;
                default:
                    playButton.Text = "Stop";
                    playButton.Enabled = true;
                    playButton.BackColor = Theme.StopBack;
                    playButton.FlatAppearance.MouseOverBackColor = Theme.StopHover;
                    playButton.FlatAppearance.MouseDownBackColor = Theme.StopBack;
                    break;
            }
            UpdateEnabled();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (state != RunState.Idle)
            {
                e.Cancel = true;
                if (!closeWhenIdle)
                {
                    closeWhenIdle = true;
                    if (state != RunState.Stopping) { SetState(RunState.Stopping); runner?.RequestStop(); }
                    Status(StepKind.Info, "Closing everything first");
                }
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (IsHandleCreated) Native.UnregisterHotKey(Handle, HotkeyId);
            overlayTimer?.Stop();
            overlay?.Close();
            base.OnFormClosed(e);
        }
    }
}
