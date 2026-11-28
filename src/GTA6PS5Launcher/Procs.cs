using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Gta6Ps5Launcher
{
    internal sealed class ProcEntry
    {
        public int Pid;
        public int ParentPid;
        public string Exe;
    }

    internal static class Procs
    {
        const uint TH32CS_SNAPPROCESS = 0x2;
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        public static List<ProcEntry> Snapshot()
        {
            var list = new List<ProcEntry>();
            IntPtr snap = Native.CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return list;
            try
            {
                var e = new Native.PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf(typeof(Native.PROCESSENTRY32)) };
                if (Native.Process32FirstW(snap, ref e))
                {
                    do list.Add(new ProcEntry { Pid = (int)e.th32ProcessID, ParentPid = (int)e.th32ParentProcessID, Exe = e.szExeFile ?? "" });
                    while (Native.Process32NextW(snap, ref e));
                }
            }
            finally { Native.CloseHandle(snap); }
            return list;
        }

        public static List<ProcEntry> Named(string exe) =>
            Snapshot().Where(p => string.Equals(p.Exe, exe, StringComparison.OrdinalIgnoreCase)).ToList();

        public static List<ProcEntry> Children(int parentPid, string exe) =>
            Snapshot().Where(p => p.ParentPid == parentPid && string.Equals(p.Exe, exe, StringComparison.OrdinalIgnoreCase)).ToList();

        public static string ImagePath(int pid)
        {
            IntPtr h = Native.OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return Native.QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally { Native.CloseHandle(h); }
        }

        public static bool IsUnder(string file, string dir)
        {
            if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(dir)) return false;
            try
            {
                string d = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
                return Path.GetFullPath(file).StartsWith(d, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        public static Process Open(int pid)
        {
            try { return Process.GetProcessById(pid); }
            catch (Exception) { return null; }
        }

        public static bool Alive(Process p)
        {
            if (p == null) return false;
            try { return !p.HasExited; }
            catch (Exception) { return false; }
        }
    }
}
