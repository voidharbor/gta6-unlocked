using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Gta6Ps5Launcher
{
    internal sealed class StatsContext
    {
        public bool Dlss5 = true, DlssMax = true, FrameGen = true;
        public string SmoovDir, VeyraDir;
    }

    internal sealed class OverlayLine
    {
        public string Text;
        public bool Big;
        public Color Color;
    }

    // Collects the numbers for the stats overlay, once a second. Reads logs and NVML; never starts other programs.
    internal sealed class StatsSampler
    {
        readonly Func<StatsContext> context;
        readonly string cpuName = Detect.ShortCpuName(Detect.CpuName());
        long lastIdle, lastKernel, lastUser;
        bool haveCpu;
        string framesFile;
        int colTime = -1, colSize = -1;
        string streamFormat;

        public StatsSampler(Func<StatsContext> context)
        {
            this.context = context;
            CpuPercent();
        }

        public List<OverlayLine> Sample()
        {
            var c = context();
            var lines = new List<OverlayLine>();

            string fps = c.Dlss5 ? VeyraFps(c.VeyraDir) : null;
            if (fps != null) lines.Add(new OverlayLine { Text = fps, Big = true, Color = Theme.Good });

            lines.Add(new OverlayLine { Text = ResolutionLine(c), Color = Theme.Fore });

            var gpus = Nvml.Read();
            int nameWidth = Math.Max(cpuName.Length, gpus.Count == 0 ? 0 : gpus.Max(g => Nvml.ShortName(g.Name).Length));
            foreach (var g in gpus)
            {
                string power = g.PowerWatts >= 0 ? string.Format(CultureInfo.InvariantCulture, "{0,4:0} W", g.PowerWatts) : "";
                lines.Add(new OverlayLine
                {
                    Text = string.Format(CultureInfo.InvariantCulture, "GPU {0}  {1}  {2,3}%  {3,4:0.0} GB {4}",
                        g.Index + 1, Nvml.ShortName(g.Name).PadRight(nameWidth), g.UtilPercent, g.UsedBytes / 1073741824.0, power).TrimEnd(),
                    Color = Theme.Fore,
                });
            }

            lines.Add(new OverlayLine { Text = string.Format(CultureInfo.InvariantCulture, "CPU    {0}  {1,3}%", cpuName.PadRight(nameWidth), CpuPercent()), Color = Theme.Fore });

            var mem = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX)) };
            if (Native.GlobalMemoryStatusEx(ref mem))
            {
                double total = mem.ullTotalPhys / 1073741824.0, used = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;
                lines.Add(new OverlayLine { Text = string.Format(CultureInfo.InvariantCulture, "RAM    {0:0.0} / {1:0.0} GB", used, total), Color = Theme.Fore });
            }

            string stream = StreamLine(c.SmoovDir);
            if (stream != null) lines.Add(new OverlayLine { Text = stream, Color = Theme.Fore });
            return lines;
        }

        static string ResolutionLine(StatsContext c)
        {
            if (!c.Dlss5) return "1080p stream + SmoovPlay frame generation";
            return c.DlssMax ? "1440p upscaled from 1080p + DLSS 5" : "1440p upscaled from 1080p + DLSS 5 at 1080p";
        }

        int CpuPercent()
        {
            if (!Native.GetSystemTimes(out long idle, out long kernel, out long user)) return 0;
            int pct = 0;
            if (haveCpu)
            {
                long di = idle - lastIdle, dk = kernel - lastKernel, du = user - lastUser;
                long total = dk + du;     // kernel time includes idle time
                if (total > 0) pct = (int)Math.Round(100.0 * (total - di) / total);
            }
            lastIdle = idle; lastKernel = kernel; lastUser = user; haveCpu = true;
            return Math.Max(0, Math.Min(100, pct));
        }

        // "60 FPS   30 real + 30 generated", from Veyra's newest per-second frame-rate line.
        static string VeyraFps(string veyraDir)
        {
            if (string.IsNullOrEmpty(veyraDir)) return null;
            string text = Tail(Path.Combine(veyraDir, "logs", "veyra-qml.log"), 32 * 1024);
            if (text == null) return null;
            string line = text.Split('\n').LastOrDefault(l => l.Contains("[frame-rate]"));
            if (line == null) return null;
            var m = Regex.Match(line, @"^(\S+)\s.*gpuCompletedFps=([\d.]+).*presentSubmitFps=([\d.]+)");
            if (!m.Success) return null;
            if (!DateTime.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime when)) return null;
            if ((DateTime.UtcNow - when).TotalSeconds > 5) return null;
            double real = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            double shown = double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            int r = (int)Math.Round(real), s = (int)Math.Round(shown), gen = Math.Max(0, s - r);
            return gen > 0 ? $"{s} FPS   {r} real + {gen} generated" : $"{s} FPS   {r} real";
        }

        // "PS5 stream 1080p H.265  21.4 Mbps": a 3 second average over SmoovPlay's per-frame log.
        string StreamLine(string smoovDir)
        {
            try
            {
                if (string.IsNullOrEmpty(smoovDir)) return null;
                var logs = new DirectoryInfo(Path.Combine(smoovDir, "logs"));
                if (!logs.Exists) return null;
                var newest = logs.GetFiles("frames-*.csv").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                if (newest == null || (DateTime.UtcNow - newest.LastWriteTimeUtc).TotalSeconds > 5) return null;

                if (newest.FullName != framesFile)
                {
                    framesFile = newest.FullName;
                    var header = Detect.ReadHead(framesFile, 2048).Split('\n')[0].Trim().Split(',');
                    colTime = Array.IndexOf(header, "t_arrival_ms");
                    colSize = Array.IndexOf(header, "size");
                    streamFormat = null;
                    string session = Path.Combine(logs.FullName, "session-" + Path.GetFileNameWithoutExtension(framesFile).Substring(7) + ".log");
                    if (File.Exists(session))
                    {
                        var sm = Regex.Match(Detect.ReadHead(session, 8192), @"\[chiaki\] stream: (\S+) (\d+)x(\d+)");
                        if (sm.Success) streamFormat = sm.Groups[3].Value + "p " + sm.Groups[1].Value;
                    }
                }
                if (colTime < 0 || colSize < 0) return null;

                string tail = Tail(framesFile, 96 * 1024);
                if (tail == null) return null;
                var rows = new List<Tuple<double, long>>();
                foreach (var raw in tail.Split('\n'))
                {
                    var f = raw.Trim().Split(',');
                    if (f.Length <= Math.Max(colTime, colSize)) continue;
                    if (double.TryParse(f[colTime], NumberStyles.Float, CultureInfo.InvariantCulture, out double t) &&
                        long.TryParse(f[colSize], NumberStyles.Integer, CultureInfo.InvariantCulture, out long size))
                        rows.Add(Tuple.Create(t, size));
                }
                if (rows.Count < 2) return null;
                double last = rows[rows.Count - 1].Item1;
                long bytes = rows.Where(r => r.Item1 > last - 3000).Sum(r => r.Item2);
                double mbps = bytes * 8 / 3.0 / 1e6;
                string format = streamFormat != null ? streamFormat + "  " : "";
                return string.Format(CultureInfo.InvariantCulture, "PS5 stream {0}{1:0.0} Mbps", format, mbps);
            }
            catch (Exception) { return null; }
        }

        // The last part of a file another program is writing; the first, partial line is dropped.
        static string Tail(string path, int maxBytes)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long start = Math.Max(0, fs.Length - maxBytes);
                    fs.Seek(start, SeekOrigin.Begin);
                    var buf = new byte[fs.Length - start];
                    int n = 0;
                    while (n < buf.Length)
                    {
                        int r = fs.Read(buf, n, buf.Length - n);
                        if (r <= 0) break;
                        n += r;
                    }
                    string s = Encoding.UTF8.GetString(buf, 0, n);
                    if (start > 0)
                    {
                        int nl = s.IndexOf('\n');
                        s = nl >= 0 ? s.Substring(nl + 1) : "";
                    }
                    return s;
                }
            }
            catch (Exception) { return null; }
        }
    }
}
