using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Gta6Ps5Launcher
{
    internal sealed class GpuReading
    {
        public int Index;
        public string Name;
        public uint UtilPercent;
        public ulong UsedBytes, TotalBytes;
        public double PowerWatts = -1;
    }

    // NVIDIA's management library (nvml.dll ships with the driver). If it is missing, GPU lines are left out.
    internal static class Nvml
    {
        [StructLayout(LayoutKind.Sequential)] struct Utilization { public uint Gpu, Memory; }
        [StructLayout(LayoutKind.Sequential)] struct Memory { public ulong Total, Free, Used; }

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlInit_v2();
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetCount_v2(out uint count);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetName(IntPtr device, [Out] byte[] name, uint length);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Utilization u);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out Memory m);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);

        static readonly object gate = new object();
        static bool tried, ok;
        static readonly List<IntPtr> handles = new List<IntPtr>();
        static readonly List<string> names = new List<string>();

        public static bool Available { get { Init(); return ok; } }
        public static int Count { get { Init(); return handles.Count; } }
        public static IReadOnlyList<string> Names { get { Init(); return names; } }

        static void Init()
        {
            lock (gate)
            {
                if (tried) return;
                tried = true;
                try
                {
                    if (Native.LoadLibrary("nvml.dll") == IntPtr.Zero)
                    {
                        string alt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvml.dll");
                        if (!File.Exists(alt) || Native.LoadLibrary(alt) == IntPtr.Zero) return;
                    }
                    if (nvmlInit_v2() != 0) return;
                    if (nvmlDeviceGetCount_v2(out uint n) != 0) return;
                    for (uint i = 0; i < n; i++)
                    {
                        if (nvmlDeviceGetHandleByIndex_v2(i, out IntPtr h) != 0) continue;
                        var buf = new byte[96];
                        string name = nvmlDeviceGetName(h, buf, (uint)buf.Length) == 0 ? Encoding.ASCII.GetString(buf).TrimEnd('\0') : "NVIDIA GPU";
                        handles.Add(h);
                        names.Add(name);
                    }
                    ok = true;
                }
                catch (Exception) { ok = false; handles.Clear(); names.Clear(); }
            }
        }

        public static List<GpuReading> Read()
        {
            var list = new List<GpuReading>();
            Init();
            if (!ok) return list;
            for (int i = 0; i < handles.Count; i++)
            {
                var r = new GpuReading { Index = i, Name = names[i] };
                try
                {
                    if (nvmlDeviceGetUtilizationRates(handles[i], out Utilization u) == 0) r.UtilPercent = u.Gpu;
                    if (nvmlDeviceGetMemoryInfo(handles[i], out Memory m) == 0) { r.UsedBytes = m.Used; r.TotalBytes = m.Total; }
                    if (nvmlDeviceGetPowerUsage(handles[i], out uint mw) == 0) r.PowerWatts = mw / 1000.0;
                }
                catch (Exception) { }
                list.Add(r);
            }
            return list;
        }

        public static string ShortName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "GPU";
            string s = name.StartsWith("NVIDIA ", StringComparison.Ordinal) ? name.Substring(7) : name;
            return s.StartsWith("GeForce ", StringComparison.Ordinal) ? s.Substring(8) : s;
        }
    }
}
