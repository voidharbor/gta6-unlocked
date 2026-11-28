using System.IO;
using System.Text;

namespace Gta6Ps5Launcher
{
    // Pixels to cut from a captured window frame so only its client area (the picture) is left.
    internal struct Crop
    {
        public int Left, Top, Right, Bottom, ClientWidth, ClientHeight;
    }

    // A private data folder for Veyra (passed with --data-dir), so the user's own Veyra settings stay untouched.
    internal static class VeyraData
    {
        public static void Prepare(string dir, byte[] chain, byte[] migration, Crop crop, string sourceLabel)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "chain-session.v1"), chain);
            File.WriteAllBytes(Path.Combine(dir, "migration-from-1.4.4.v1"), migration);
            File.WriteAllText(Path.Combine(dir, "qml-preferences.v1.json"), Preferences(crop, sourceLabel), new UTF8Encoding(false));
        }

        // What Veyra's "Continue last" starts: a screen capture of the SmoovPlay window, capped at 30 fps
        // ("fps": 1), cropped to its client area. Written the way Veyra (Qt) writes it.
        public static string Preferences(Crop crop, string sourceLabel, string lastWindow = "1920x914")
        {
            var source = new JsonObject();
            source["kind"] = "screen";
            source["label"] = sourceLabel;
            source["screenKind"] = JsonNumber.Of(0);

            var screen = new JsonObject();
            screen["bottom"] = JsonNumber.Of(crop.Bottom);
            screen["cursor"] = false;
            screen["fps"] = JsonNumber.Of(1);
            screen["left"] = JsonNumber.Of(crop.Left);
            screen["right"] = JsonNumber.Of(crop.Right);
            screen["top"] = JsonNumber.Of(crop.Top);

            var o = new JsonObject();
            o["cinePillHidden"] = true;
            o["contentRate"] = JsonNumber.Of(0);
            o["introMusic"] = false;                  // no startup music each time the launcher starts Veyra
            o["lastPage"] = "home";
            o["lastSource"] = source;
            o["lastWindow"] = lastWindow;
            o["screen"] = screen;
            return MiniJson.Write(o, JsonStyle.Qt());
        }
    }
}
