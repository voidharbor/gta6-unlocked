using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Gta6Unlocked
{
    internal enum StreamState
    {
        Waiting,       // nothing decisive yet
        Up,            // chiaki has the stream and SmoovPlay is showing it
        RemoteRoute,   // chiaki went for the PSN internet route instead of the PS5 on the local network
        Failed,        // chiaki's session ended or failed to start
        NoPicture,     // the stream started but SmoovPlay's watchdog says no picture is arriving
    }

    internal sealed class Ps5Reply
    {
        public bool Awake, Standby;
        public string HostName, HostId;
    }

    // Decisions made from log text and network replies. No files, windows or sockets here, so they can be tested.
    internal static class StreamChecks
    {
        public const string Bang = "StreamConnection successfully received bang";

        public static StreamState Decide(string chiakiLog, string smoovLog)
        {
            chiakiLog = chiakiLog ?? "";
            smoovLog = smoovLog ?? "";
            if (IsRemoteRoute(chiakiLog)) return StreamState.RemoteRoute;
            if (chiakiLog.Contains("Failed to start session") || chiakiLog.Contains("Session has quit")) return StreamState.Failed;
            if (!chiakiLog.Contains(Bang)) return StreamState.Waiting;
            if (!smoovLog.Contains("[run] playing") || !smoovLog.Contains("[chiaki] stream:")) return StreamState.Waiting;
            return LastWatchdogSaysNoPicture(smoovLog) ? StreamState.NoPicture : StreamState.Up;
        }

        public static bool IsRemoteRoute(string chiakiLog) =>
            chiakiLog.Contains("holepunch") || chiakiLog.Contains("pushcl.np.communication.playstation.net");

        // SmoovPlay's log has no timestamps. Its watchdog writes "no picture" when frames stop and
        // "pictures again" when they come back, so the newest of the two is the current state.
        public static bool LastWatchdogSaysNoPicture(string smoovLog)
        {
            int noPicture = smoovLog.LastIndexOf("[watchdog] no picture", StringComparison.Ordinal);
            if (noPicture < 0) return false;
            int again = smoovLog.LastIndexOf("[watchdog] pictures again", StringComparison.Ordinal);
            return again < noPicture;
        }

        // SmoovPlay's Play page has one button per source. The selected one reads "Playing from ...",
        // the others "Play from ...".
        public static bool SourceSelected(string buttonName) =>
            buttonName != null && buttonName.StartsWith("Playing from", StringComparison.OrdinalIgnoreCase);

        // The first line of a SmoovPlay session log ends in ", source X" when the run is not PS5 Remote Play.
        // Returns that X ("tap", "capture", "window"), or null for a PS5 run.
        public static string OtherSource(string smoovLog)
        {
            if (string.IsNullOrEmpty(smoovLog)) return null;
            var m = Regex.Match(smoovLog, @"\[launcher\] SmoovPlay [^\r\n]*, source (\w+)[ \t]*\r?$", RegexOptions.Multiline);
            if (!m.Success) return null;
            string source = m.Groups[1].Value.ToLowerInvariant();
            return source == "chiaki" ? null : source;
        }

        // The last three per-second frame-rate lines from Veyra: null if there are fewer than three,
        // false if every one has fewer than 15 real frames a second.
        public static bool? FramesArriving(string veyraLog)
        {
            var real = new List<double>();
            foreach (var line in (veyraLog ?? "").Split('\n'))
            {
                if (!line.Contains("[frame-rate]")) continue;
                var m = Regex.Match(line, @"gpuCompletedFps=([\d.]+)");
                if (m.Success) real.Add(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
            }
            if (real.Count < 3) return null;
            return real.Skip(real.Count - 3).Any(v => v >= 15);
        }

        // PS5 discovery reply: "HTTP/1.1 200 Ok" (awake) or "HTTP/1.1 620 Server Standby" (rest mode),
        // then "key:value" lines. Returns null for anything else.
        public static Ps5Reply ParseDiscovery(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var lines = text.Replace("\r", "").Split('\n');
            var first = lines[0].Trim();
            var reply = new Ps5Reply
            {
                Awake = first.StartsWith("HTTP/1.1 200", StringComparison.OrdinalIgnoreCase),
                Standby = first.StartsWith("HTTP/1.1 620", StringComparison.OrdinalIgnoreCase),
            };
            if (!reply.Awake && !reply.Standby) return null;
            foreach (var line in lines.Skip(1))
            {
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                string key = line.Substring(0, colon).Trim().ToLowerInvariant();
                string value = line.Substring(colon + 1).Trim();
                if (key == "host-name") reply.HostName = value;
                else if (key == "host-id") reply.HostId = value;
            }
            return reply;
        }

        public static bool MatchesByName(Ps5Reply r, string nickname) =>
            r != null && !string.IsNullOrEmpty(nickname) && string.Equals(r.HostName, nickname, StringComparison.OrdinalIgnoreCase);

        public static bool MatchesById(Ps5Reply r, string serverMac)
        {
            if (r == null || string.IsNullOrEmpty(r.HostId)) return false;
            string mine = MacHex(serverMac), theirs = HexOnly(r.HostId);
            return mine.Length > 0 && string.Equals(mine, theirs, StringComparison.OrdinalIgnoreCase);
        }

        // chiaki keeps server_mac as Qt's "@ByteArray(...)" with the six raw bytes inside; other forms are
        // read as text with the hex digits kept.
        public static string MacHex(string serverMac)
        {
            if (string.IsNullOrEmpty(serverMac)) return "";
            const string prefix = "@ByteArray(";
            if (serverMac.StartsWith(prefix, StringComparison.Ordinal) && serverMac.EndsWith(")", StringComparison.Ordinal))
            {
                string inner = serverMac.Substring(prefix.Length, serverMac.Length - prefix.Length - 1);
                if (inner.Length == 6)
                {
                    var sb = new StringBuilder(12);
                    foreach (char c in inner) sb.Append(((int)c & 0xFF).ToString("x2", CultureInfo.InvariantCulture));
                    return sb.ToString();
                }
                serverMac = inner;
            }
            return HexOnly(serverMac);
        }

        static string HexOnly(string s) => new string((s ?? "").Where(Uri.IsHexDigit).ToArray()).ToLowerInvariant();
    }
}
