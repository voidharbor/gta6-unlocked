using System;
using System.IO;
using System.Text;

namespace Gta6Ps5Launcher
{
    // The launcher's own choices, kept in %APPDATA%\voidharbor\gta6-ps5-launcher\settings.json.
    // Defaults are the highest quality.
    internal sealed class AppSettings
    {
        public bool Dlss5 = true;
        public string DlssQuality = "max";     // max (1440p) or balanced (1080p)
        public string Upscaler = "ultra";      // ultra, high or medium
        public int Fps = 60;                   // on screen: 30 (frame generation off), 60, 90 or 120
        public int BitrateMbps = 200;          // 200, 100, 50 or 15
        public bool? SecondCard;               // null until the user picks; then on when two NVIDIA cards exist
        public bool SleepOnStop = true;        // chiaki's disconnect_action while a run is stopped: sleep, or nothing
        public string Hotkey = "F10";
        public string SmoovDir;                // null = found automatically
        public string VeyraDir;

        public static readonly int[] Bitrates = { 200, 100, 50, 15 };
        public static readonly string[] Upscalers = { "ultra", "high", "medium" };
        public static readonly int[] FrameRates = { 30, 60, 90, 120 };

        public static AppSettings Load()
        {
            var s = new AppSettings();
            try
            {
                if (!File.Exists(AppPaths.SettingsFile)) return s;
                if (!(MiniJson.Parse(File.ReadAllText(AppPaths.SettingsFile, Encoding.UTF8)) is JsonObject o)) return s;
                s.Dlss5 = MiniJson.AsBool(o["dlss5"], s.Dlss5);
                string q = MiniJson.AsString(o["dlss_quality"], s.DlssQuality);
                if (q == "max" || q == "balanced") s.DlssQuality = q;
                string u = MiniJson.AsString(o["upscaler"], s.Upscaler);
                if (Array.IndexOf(Upscalers, u) >= 0) s.Upscaler = u;
                int fps = (int)MiniJson.AsLong(o["fps"], 0);
                if (Array.IndexOf(FrameRates, fps) >= 0) s.Fps = fps;
                else if (o["frame_generation"] is bool fg) s.Fps = fg ? 60 : 30;   // settings saved by 0.1.0
                int b = (int)MiniJson.AsLong(o["bitrate_mbps"], s.BitrateMbps);
                if (Array.IndexOf(Bitrates, b) >= 0) s.BitrateMbps = b;
                if (o["second_card"] is bool sc) s.SecondCard = sc;
                s.SleepOnStop = MiniJson.AsBool(o["sleep_ps5_on_stop"], s.SleepOnStop);
                string hk = MiniJson.AsString(o["overlay_hotkey"], s.Hotkey);
                if (Gta6Ps5Launcher.Hotkey.TryParse(hk, out _)) s.Hotkey = hk;
                s.SmoovDir = Blank(MiniJson.AsString(o["smoovplay_dir"], null));
                s.VeyraDir = Blank(MiniJson.AsString(o["veyra_dir"], null));
            }
            catch (Exception) { }
            return s;
        }

        static string Blank(string v) => string.IsNullOrWhiteSpace(v) ? null : v;

        public void Save()
        {
            var o = new JsonObject();
            o["dlss5"] = Dlss5;
            o["dlss_quality"] = DlssQuality;
            o["upscaler"] = Upscaler;
            o["fps"] = JsonNumber.Of(Fps);
            o["bitrate_mbps"] = JsonNumber.Of(BitrateMbps);
            o["second_card"] = SecondCard.HasValue ? (object)SecondCard.Value : null;
            o["sleep_ps5_on_stop"] = SleepOnStop;
            o["overlay_hotkey"] = Hotkey;
            o["smoovplay_dir"] = SmoovDir;
            o["veyra_dir"] = VeyraDir;
            AppPaths.EnsureRoot();
            File.WriteAllText(AppPaths.SettingsFile, MiniJson.Write(o, new JsonStyle { TrailingNewLine = true }), new UTF8Encoding(false));
        }
    }
}
