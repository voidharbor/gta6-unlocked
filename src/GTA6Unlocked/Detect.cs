using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Gta6Unlocked
{
    internal sealed class AppStatus
    {
        public string Name;
        public string Dir;
        public bool Found;
        public string Version;    // e.g. "0.3.11" or "2.1.9 NVIDIA"; null when unknown
        public bool Tested;
        public string TestedVersion;

        public string Summary()
        {
            if (!Found) return "not found";
            if (Version == null) return "version unknown";
            return Tested ? Version + ", tested" : Version + ", not tested";
        }
    }

    internal static class Detect
    {
        public const string SmoovTested = "0.3.11";
        public const string VeyraTested = "2.1.9 NVIDIA";
        public const string SmoovUrl = "https://github.com/smoovplay/smoovplay";
        public const string VeyraUrl = "https://github.com/Likely7/Veyra-NRVideo";

        // Test switch --pretend-missing smoovplay,ps5,veyra: detection reports these as missing. Nothing else changes.
        public static readonly HashSet<string> PretendMissing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static AppStatus Smoov(string chosenDir)
        {
            string dir = string.IsNullOrEmpty(chosenDir) ? AppPaths.DefaultSmoovDir : chosenDir;
            var st = new AppStatus { Name = "SmoovPlay", Dir = dir, TestedVersion = SmoovTested };
            st.Found = File.Exists(Path.Combine(dir, "SmoovPlay.exe")) && !PretendMissing.Contains("smoovplay");
            if (!st.Found) return st;
            st.Version = SmoovVersion(dir);
            st.Tested = st.Version == SmoovTested;
            return st;
        }

        public static AppStatus Veyra(string chosenDir)
        {
            string dir = string.IsNullOrEmpty(chosenDir) ? FindVeyraDir() : chosenDir;
            var st = new AppStatus { Name = "Veyra", Dir = dir ?? AppPaths.VeyraParentDir, TestedVersion = VeyraTested };
            st.Found = dir != null && File.Exists(Path.Combine(dir, "veyra_qml_ui.exe")) && !PretendMissing.Contains("veyra");
            if (!st.Found) return st;
            st.Version = VeyraVersion(dir);
            st.Tested = st.Version == VeyraTested;
            return st;
        }

        public static string ChiakiExe(string smoovDir) => Path.Combine(smoovDir, "chiaki", "chiaki.exe");

        // SmoovPlay.exe carries no file version; its session logs and install log name it.
        static string SmoovVersion(string dir)
        {
            var re = new Regex(@"SmoovPlay (\d+\.\d+\.\d+)");
            try
            {
                var logs = new DirectoryInfo(Path.Combine(dir, "logs"));
                if (logs.Exists)
                {
                    var newest = logs.GetFiles("session-*.log").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                    if (newest != null)
                    {
                        var m = re.Match(ReadHead(newest.FullName, 512));
                        if (m.Success) return m.Groups[1].Value;
                    }
                }
                string install = Path.Combine(dir, "install.log");
                if (File.Exists(install))
                {
                    var last = Regex.Matches(File.ReadAllText(install), @"SmoovPlay (\d+\.\d+\.\d+) (setup|update)").Cast<Match>().LastOrDefault();
                    if (last != null) return last.Groups[1].Value;
                }
            }
            catch (Exception) { }
            return null;
        }

        static string FindVeyraDir()
        {
            string parent = AppPaths.VeyraParentDir;
            try
            {
                if (File.Exists(Path.Combine(parent, "veyra_qml_ui.exe"))) return parent;
                if (!Directory.Exists(parent)) return null;
                var candidates = Directory.GetDirectories(parent)
                    .Where(d => File.Exists(Path.Combine(d, "veyra_qml_ui.exe")))
                    .OrderByDescending(d => Path.GetFileName(d).Contains("2.1.9") && Path.GetFileName(d).Contains("NVIDIA"))
                    .ThenByDescending(d => Directory.GetLastWriteTimeUtc(d))
                    .ToList();
                return candidates.FirstOrDefault();
            }
            catch (Exception) { return null; }
        }

        static string VeyraVersion(string dir)
        {
            try
            {
                string manifest = Path.Combine(dir, "package-manifest.json");
                if (File.Exists(manifest))
                {
                    string head = ReadHead(manifest, 4096);
                    var v = Regex.Match(head, "\"version\"\\s*:\\s*\"([^\"]+)\"");
                    var g = Regex.Match(head, "\"gpuPackage\"\\s*:\\s*\"([^\"]+)\"");
                    if (v.Success) return g.Success ? v.Groups[1].Value + " " + g.Groups[1].Value : v.Groups[1].Value;
                }
                var info = FileVersionInfo.GetVersionInfo(Path.Combine(dir, "veyra_qml_ui.exe"));
                if (!string.IsNullOrEmpty(info.ProductVersion) && info.ProductVersion != "0.0.0.0") return info.ProductVersion;
            }
            catch (Exception) { }
            return null;
        }

        public static string ReadHead(string path, int bytes)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var buf = new byte[Math.Min(bytes, (int)Math.Min(int.MaxValue, fs.Length))];
                int n = fs.Read(buf, 0, buf.Length);
                return Encoding.UTF8.GetString(buf, 0, n);
            }
        }

        // The PS5's name as paired in chiaki. Only this one value is read; keys and passcodes are never touched.
        // A PS5 is paired once chiaki has a registered host.
        public static bool Ps5Paired()
        {
            if (PretendMissing.Contains("ps5")) return false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Chiaki\Chiaki\registered_hosts\1"))
                    return k != null;
            }
            catch (Exception) { return false; }
        }

        // The paired PS5's MAC address as chiaki stores it. Used only to recognise the PS5's discovery reply; never shown.
        public static string Ps5ServerMac()
        {
            if (PretendMissing.Contains("ps5")) return null;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Chiaki\Chiaki\registered_hosts\1"))
                    return k?.GetValue("server_mac", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            }
            catch (Exception) { return null; }
        }

        public static string Ps5Nickname()
        {
            if (PretendMissing.Contains("ps5")) return null;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Chiaki\Chiaki\registered_hosts\1"))
                {
                    object v = k?.GetValue("server_nickname");
                    if (v is string s) return s;
                    if (v is byte[] b) return Encoding.UTF8.GetString(b).TrimEnd('\0');
                }
            }
            catch (Exception) { }
            return null;
        }

        public static int? ChiakiBitrateKbps()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Chiaki\Chiaki\settings"))
                {
                    object v = k?.GetValue("bitrate_local_ps5");
                    if (v is int i) return i;
                }
            }
            catch (Exception) { }
            return null;
        }

        public static string CpuName()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    return (k?.GetValue("ProcessorNameString") as string)?.Trim();
            }
            catch (Exception) { return null; }
        }

        public static string ShortCpuName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "CPU";
            string s = name.Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", "");
            s = Regex.Replace(s, @"\s+\d+-Core Processor\s*$", "");
            s = Regex.Replace(s, @"\s+CPU\s+@.*$", "");
            s = Regex.Replace(s, @"\s+Processor\s*$", "");
            s = Regex.Replace(s, @"^(AMD|Intel)\s+", "");
            return Regex.Replace(s, @"\s{2,}", " ").Trim();
        }
    }
}
