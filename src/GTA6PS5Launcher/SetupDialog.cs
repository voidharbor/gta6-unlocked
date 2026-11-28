using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Gta6Ps5Launcher
{
    internal enum SetupItem { SmoovPlay, Ps5, Veyra }

    // Guides one setup step. Downloads happen in the user's browser; this window checks the downloaded
    // file against the official SHA-256 and only then runs the SmoovPlay installer or unzips Veyra.
    internal sealed class SetupDialog : Form
    {
        readonly SetupItem item;
        readonly AppSettings settings;
        readonly Action changed;
        readonly ProgressBar progress;
        readonly Label status;
        readonly Button mainButton, secondButton, closeButton;
        readonly Label checklist;
        bool busy;

        public SetupDialog(SetupItem item, AppSettings settings, Action changed)
        {
            this.item = item;
            this.settings = settings;
            this.changed = changed;

            SuspendLayout();
            Text = item == SetupItem.SmoovPlay ? "Install SmoovPlay" : item == SetupItem.Ps5 ? "Pair your PS5" : "Get Veyra";
            Icon = Res.AppIcon();
            BackColor = Theme.Back;
            ForeColor = Theme.Fore;
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;

            string title, body, first, firstNote, second = null, secondNote = null, sizes = null;
            switch (item)
            {
                case SetupItem.SmoovPlay:
                    title = "Install SmoovPlay 0.3.11";
                    body = "SmoovPlay shows the PS5 stream on your PC and brings chiaki-ng, the Remote Play client, with it.";
                    sizes = "About 140 MB download, about 8 GB installed.";
                    first = "Download"; firstNote = "Opens the official installer on GitHub. Your browser downloads it.";
                    second = "I have it"; secondNote = "Pick the downloaded SmoovPlay-Setup.exe. It is checked, then its setup opens.";
                    break;
                case SetupItem.Ps5:
                    title = "Pair your PS5";
                    body = "SmoovPlay's own Connect your PS5 guide pairs the PS5 with chiaki. You sign in to PlayStation Network there once; this launcher never sees your login or passcode.";
                    first = "Pair my PS5"; firstNote = "Opens SmoovPlay on its Connect your PS5 page.";
                    break;
                default:
                    title = "Get Veyra 2.1.9 NVIDIA portable";
                    body = "Veyra does the RTX upscale, DLSS 5 and frame generation. It is a portable app, so it only needs unzipping.";
                    sizes = "About 730 MB download, about 1.1 GB unzipped.";
                    first = "Download"; firstNote = "Opens the official zip on GitHub. Your browser downloads it.";
                    second = "I have it"; secondNote = "Pick the downloaded zip. It is checked, then unzipped to " + VeyraTarget + ".";
                    break;
            }

            int y = 16;
            Controls.Add(new Label { Text = title, Font = new Font("Segoe UI Semibold", 13f), AutoSize = true, Location = new Point(20, y), BackColor = Theme.Back });
            y += 36;
            var bodyLabel = new Label { Text = body + (sizes != null ? " " + sizes : ""), Location = new Point(20, y), Size = new Size(480, 40), ForeColor = Theme.Muted, BackColor = Theme.Back };
            Controls.Add(bodyLabel);
            y += 50;

            mainButton = MakeButton(first, 20, y, true);
            mainButton.Click += (s, e) => OnFirst();
            Controls.Add(new Label { Text = firstNote, Location = new Point(160, y + 2), Size = new Size(340, 32), ForeColor = Theme.Fore, BackColor = Theme.Back });
            y += 42;
            if (second != null)
            {
                secondButton = MakeButton(second, 20, y, false);
                secondButton.Click += (s, e) => OnSecond();
                Controls.Add(new Label { Text = secondNote, Location = new Point(160, y + 2), Size = new Size(340, 32), ForeColor = Theme.Fore, BackColor = Theme.Back });
                y += 42;
            }

            if (item == SetupItem.Ps5)
            {
                var toggle = new LinkLabel { Text = "Show the PS5 settings checklist", AutoSize = true, Location = new Point(20, y + 2), LinkColor = Theme.Accent, ActiveLinkColor = Theme.AccentHover, BackColor = Theme.Back };
                Controls.Add(toggle);
                y += 26;
                checklist = new Label
                {
                    Text = "On the PS5:\n" +
                           "•  Settings > System > Remote Play: turn on Enable Remote Play.\n" +
                           "•  Settings > System > Power Saving > Features Available in Rest Mode: turn on Stay Connected to the Internet and Enable Turning On PS5 from Network.\n" +
                           "•  If the PS5 has a login passcode, press Update Console Pin once in chiaki so it is sent automatically.\n" +
                           "•  So the PS5 does not drop to rest mode mid game: Settings > System > HDMI: turn off Enable Power Off Link.",
                    Location = new Point(20, y),
                    Size = new Size(480, 120),
                    ForeColor = Theme.Fore,
                    BackColor = Theme.Surface,
                    Padding = new Padding(8, 6, 8, 6),
                    Visible = false,
                };
                Controls.Add(checklist);
                toggle.LinkClicked += (s, e) =>
                {
                    checklist.Visible = !checklist.Visible;
                    toggle.Text = checklist.Visible ? "Hide the PS5 settings checklist" : "Show the PS5 settings checklist";
                    int shift = checklist.Visible ? checklist.Height + 8 : -(checklist.Height + 8);
                    foreach (Control c in new Control[] { progress, status, closeButton }) c.Top += shift;
                    ClientSize = new Size(ClientSize.Width, ClientSize.Height + shift);
                };
            }

            progress = new ProgressBar { Location = new Point(20, y + 4), Size = new Size(480, 10), Visible = false, Minimum = 0, Maximum = 100 };
            Controls.Add(progress);
            status = new Label { Location = new Point(20, y + 20), Size = new Size(480, 40), ForeColor = Theme.Muted, BackColor = Theme.Back };
            Controls.Add(status);

            if (item != SetupItem.Ps5)
            {
                var browse = new LinkLabel
                {
                    Text = item == SetupItem.SmoovPlay ? "Already installed somewhere else? Pick its folder" : "Already unzipped somewhere else? Pick its folder",
                    AutoSize = true,
                    LinkColor = Theme.Accent,
                    ActiveLinkColor = Theme.AccentHover,
                    BackColor = Theme.Back,
                    Location = new Point(20, y + 70),
                };
                browse.LinkClicked += (s, e) => PickFolder();
                Controls.Add(browse);
            }

            closeButton = MakeButton("Close", 420, y + 66, false);
            closeButton.Size = new Size(80, 28);
            closeButton.Click += (s, e) => Close();
            Controls.Add(closeButton);

            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(520, y + 108);
            ResumeLayout(false);
        }

        static string VeyraTarget => AppPaths.VeyraParentDir;

        Button MakeButton(string text, int x, int y, bool primary)
        {
            var b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(126, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = primary ? Theme.Accent : Theme.Surface,
                ForeColor = primary ? Color.White : Theme.Fore,
                Font = new Font("Segoe UI Semibold", 9.5f),
                UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand,
            };
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.FlatAppearance.BorderColor = Theme.Border;
            b.FlatAppearance.MouseOverBackColor = primary ? Theme.AccentHover : Theme.SurfaceHover;
            Controls.Add(b);
            return b;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int on = 1; Native.DwmSetWindowAttribute(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, 4); } catch (Exception) { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy) { e.Cancel = true; Say("Still working, one moment.", Theme.Warn); return; }
            base.OnFormClosing(e);
        }

        void Say(string text, Color color)
        {
            status.Text = text;
            status.ForeColor = color;
        }

        void SetBusy(bool on)
        {
            busy = on;
            mainButton.Enabled = !on;
            if (secondButton != null) secondButton.Enabled = !on;
            UseWaitCursor = on;
        }

        void OnFirst()
        {
            if (item == SetupItem.Ps5) { PairPs5(); return; }
            OpenUrl((item == SetupItem.SmoovPlay ? Installer.SmoovSetup : Installer.VeyraZip).Url);
            Say("Your browser is downloading it. When it is done, press I have it.", Theme.Muted);
        }

        static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
        }

        async void OnSecond()
        {
            var official = item == SetupItem.SmoovPlay ? Installer.SmoovSetup : Installer.VeyraZip;
            string file;
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Pick the downloaded " + official.Name;
                dlg.Filter = official.Name + "|" + official.Pattern + "|All files|*.*";
                string found = Installer.FindInDownloads(official);
                dlg.InitialDirectory = found != null ? Path.GetDirectoryName(found) : Installer.DownloadsFolder();
                if (found != null) dlg.FileName = Path.GetFileName(found);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                file = dlg.FileName;
            }

            SetBusy(true);
            progress.Value = 0;
            progress.Visible = true;
            Say("Checking that this is the official file", Theme.Muted);
            var report = new Progress<int>(v => progress.Value = Math.Max(0, Math.Min(100, v)));
            try
            {
                bool ok = await Task.Run(() => Installer.Matches(file, official, report));
                if (!ok)
                {
                    Say($"This file is not the official {official.Name}, so it was not {(item == SetupItem.SmoovPlay ? "run" : "unzipped")}. Use the Download button to get the right one.", Theme.Bad);
                    return;
                }
                if (item == SetupItem.SmoovPlay)
                {
                    Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
                    Say("The file checks out. Finish SmoovPlay's setup, then come back.", Theme.Good);
                }
                else
                {
                    Say("The file checks out. Unzipping", Theme.Muted);
                    progress.Value = 0;
                    string folder = await Task.Run(() => Installer.UnzipSingleFolder(file, VeyraTarget, "veyra_qml_ui.exe", report));
                    settings.VeyraDir = folder;
                    try { settings.Save(); } catch (Exception) { }
                    Say("Veyra is ready in " + folder + ".", Theme.Good);
                }
                changed?.Invoke();
            }
            catch (Exception e)
            {
                Say("That did not work: " + e.Message, Theme.Bad);
            }
            finally
            {
                SetBusy(false);
            }
        }

        async void PairPs5()
        {
            var st = Detect.Smoov(settings.SmoovDir);
            if (!st.Found) { Say("Install SmoovPlay first.", Theme.Warn); return; }
            int pid;
            var running = Procs.Named("SmoovPlay.exe").FirstOrDefault(p => Procs.IsUnder(Procs.ImagePath(p.Pid), st.Dir));
            try
            {
                if (running != null) pid = running.Pid;
                else pid = Process.Start(new ProcessStartInfo(Path.Combine(st.Dir, "SmoovPlay.exe")) { WorkingDirectory = st.Dir, UseShellExecute = false }).Id;
            }
            catch (Exception e) { Say("Could not start SmoovPlay: " + e.Message, Theme.Bad); return; }

            SetBusy(true);
            Say("Opening SmoovPlay's Connect your PS5 page", Theme.Muted);
            bool ok = await Task.Run(() =>
            {
                for (int i = 0; i < 40; i++)
                {
                    if (Uia.Select(pid, "NavGuide")) return true;
                    Thread.Sleep(500);
                }
                return false;
            });
            SetBusy(false);
            Say(ok ? "SmoovPlay is open on its Connect your PS5 page. Follow it, then close SmoovPlay and come back."
                   : "SmoovPlay is open. Pick Connect your PS5 in its menu, follow it, then close SmoovPlay and come back.", Theme.Good);
            changed?.Invoke();
        }

        void PickFolder()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                bool smoov = item == SetupItem.SmoovPlay;
                dlg.Description = smoov ? "Pick the SmoovPlay folder (the one with SmoovPlay.exe)" : "Pick the Veyra folder (the one with veyra_qml_ui.exe)";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string exe = smoov ? "SmoovPlay.exe" : "veyra_qml_ui.exe";
                if (!File.Exists(Path.Combine(dlg.SelectedPath, exe))) { Say(exe + " is not in that folder.", Theme.Bad); return; }
                if (smoov) settings.SmoovDir = dlg.SelectedPath; else settings.VeyraDir = dlg.SelectedPath;
                try { settings.Save(); } catch (Exception) { }
                Say("Using " + dlg.SelectedPath + ".", Theme.Good);
                changed?.Invoke();
            }
        }
    }
}
