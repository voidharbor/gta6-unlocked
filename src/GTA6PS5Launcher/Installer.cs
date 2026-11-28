using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Gta6Ps5Launcher
{
    // One of the two official files the guided setup accepts. The browser downloads it; the app only checks
    // its size and SHA-256 and then runs (SmoovPlay) or unzips (Veyra) it. The app never downloads anything.
    internal sealed class OfficialFile
    {
        public string Name;
        public string Url;
        public string Pattern;    // what the browser saves it as (a copy may get " (1)" added)
        public long Size;
        public string Sha256;
    }

    internal static class Installer
    {
        public static readonly OfficialFile SmoovSetup = new OfficialFile
        {
            Name = "SmoovPlay 0.3.11 installer",
            Url = "https://github.com/smoovplay/smoovplay/releases/download/v0.3.11/SmoovPlay-Setup.exe",
            Pattern = "SmoovPlay-Setup*.exe",
            Size = 140508160,
            Sha256 = "4f9579c985346b483669ad1cddd1cb45a3d918644d7b5f4644a474fd80d08877",
        };

        public static readonly OfficialFile VeyraZip = new OfficialFile
        {
            Name = "Veyra 2.1.9 NVIDIA portable zip",
            Url = "https://github.com/Likely7/Veyra-NRVideo/releases/download/v2.1.9/Veyra-2.1.9-NVIDIA-win64-portable.zip",
            Pattern = "Veyra-2.1.9-NVIDIA-win64-portable*.zip",
            Size = 731012476,
            Sha256 = "4225ecb11a8e96c2826b4b0b798feb811d7ae237f3edf0b627f3b6895c79f362",
        };

        public static string Sha256(string path, IProgress<int> progress)
        {
            using (var sha = SHA256.Create())
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan))
            {
                var buf = new byte[1 << 20];
                long total = fs.Length, done = 0;
                int last = -1, n;
                while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                {
                    sha.TransformBlock(buf, 0, n, null, 0);
                    done += n;
                    int pct = total == 0 ? 100 : (int)(done * 100 / total);
                    if (pct != last) { last = pct; progress?.Report(pct); }
                }
                sha.TransformFinalBlock(buf, 0, 0);
                return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            }
        }

        // True only for the exact official file: same size and same SHA-256.
        public static bool Matches(string path, OfficialFile file, IProgress<int> progress)
        {
            var fi = new FileInfo(path);
            if (!fi.Exists || fi.Length != file.Size) { progress?.Report(100); return false; }
            return Sha256(path, progress) == file.Sha256;
        }

        // Unzips a zip that holds one top folder into destParent and returns that folder.
        // If the folder is already there with exeName in it, nothing is written.
        public static string UnzipSingleFolder(string zipPath, string destParent, string exeName, IProgress<int> progress)
        {
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                var tops = zip.Entries.Select(e => e.FullName.Replace('\\', '/').Split('/')[0]).Where(t => t.Length > 0).Distinct().ToList();
                if (tops.Count != 1) throw new InvalidDataException("The zip does not have exactly one top folder.");
                string final = Path.Combine(destParent, tops[0]);
                if (File.Exists(Path.Combine(final, exeName))) { progress?.Report(100); return final; }

                Directory.CreateDirectory(destParent);
                string root = Path.GetFullPath(destParent).TrimEnd('\\') + "\\";
                long total = Math.Max(1, zip.Entries.Sum(e => e.Length)), done = 0;
                int last = -1;
                var buf = new byte[1 << 20];
                foreach (var e in zip.Entries)
                {
                    string target = Path.GetFullPath(Path.Combine(destParent, e.FullName));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unsafe path in the zip: " + e.FullName);
                    if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) { Directory.CreateDirectory(target); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using (var src = e.Open())
                    using (var dst = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            dst.Write(buf, 0, n);
                            done += n;
                            int pct = (int)(done * 100 / total);
                            if (pct != last) { last = pct; progress?.Report(Math.Min(100, pct)); }
                        }
                    }
                }
                progress?.Report(100);
                if (!File.Exists(Path.Combine(final, exeName))) throw new InvalidDataException("The zip did not contain " + exeName + ".");
                return final;
            }
        }

        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

        public static string DownloadsFolder()
        {
            try
            {
                if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out IntPtr p) == 0)
                {
                    string s = Marshal.PtrToStringUni(p);
                    Marshal.FreeCoTaskMem(p);
                    if (Directory.Exists(s)) return s;
                }
            }
            catch (Exception) { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        // The newest file in Downloads (or one folder below it) that looks like the official file, or null.
        public static string FindInDownloads(OfficialFile file)
        {
            try
            {
                string downloads = DownloadsFolder();
                if (!Directory.Exists(downloads)) return null;
                var dirs = new[] { downloads }.Concat(Directory.GetDirectories(downloads));
                return dirs.SelectMany(d =>
                {
                    try { return Directory.GetFiles(d, file.Pattern); } catch (Exception) { return new string[0]; }
                }).OrderByDescending(f => new FileInfo(f).Length == file.Size).ThenByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            }
            catch (Exception) { return null; }
        }
    }
}
