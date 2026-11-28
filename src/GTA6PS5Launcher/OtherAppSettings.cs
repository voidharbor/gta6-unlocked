using System;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace Gta6Ps5Launcher
{
    // SmoovPlay's settings file, %APPDATA%\framegen\settings.json. We change a few keys for the
    // length of a run and put the original file back afterwards.
    internal static class SmoovSettings
    {
        public static bool HasPendingBackup => File.Exists(AppPaths.SmoovBackup) || File.Exists(AppPaths.SmoovWasMissing);

        public static void Backup()
        {
            AppPaths.EnsureRoot();
            if (File.Exists(AppPaths.SmoovSettingsFile))
            {
                File.Copy(AppPaths.SmoovSettingsFile, AppPaths.SmoovBackup, true);
                if (File.Exists(AppPaths.SmoovWasMissing)) File.Delete(AppPaths.SmoovWasMissing);
            }
            else
            {
                File.WriteAllText(AppPaths.SmoovWasMissing, "SmoovPlay had no settings file before this run.\r\n");
            }
        }

        public static void Restore()
        {
            if (File.Exists(AppPaths.SmoovBackup))
            {
                File.Copy(AppPaths.SmoovBackup, AppPaths.SmoovSettingsFile, true);
                File.Delete(AppPaths.SmoovBackup);
            }
            else if (File.Exists(AppPaths.SmoovWasMissing))
            {
                // There was no file before the run, so remove the one the run created.
                if (File.Exists(AppPaths.SmoovSettingsFile)) File.Delete(AppPaths.SmoovSettingsFile);
                File.Delete(AppPaths.SmoovWasMissing);
            }
        }

        // Edits only the keys this chain needs and keeps everything else, including key order,
        // line endings and number formatting.
        public static void Apply(bool dlss5)
        {
            string path = AppPaths.SmoovSettingsFile;
            bool exists = File.Exists(path);
            string text = exists ? File.ReadAllText(path, Encoding.UTF8) : "";
            JsonObject o = null;
            if (exists)
            {
                try { o = MiniJson.Parse(text) as JsonObject; }
                catch (FormatException) { o = null; }
            }
            if (o == null) o = new JsonObject();

            if (dlss5)
            {
                o["interp"] = false;          // SmoovPlay's own frame generation off; Veyra does it after DLSS 5
                o["present"] = "gl";
                o["fullscreen"] = false;
                o["minimize_chiaki"] = false; // keep chiaki visible so a passcode prompt can be seen
                o["overlay"] = false;         // keep SmoovPlay's stats out of the captured picture
            }
            else
            {
                o["interp"] = true;           // SmoovPlay alone makes 60 fps from the 30 fps game
                o["hz"] = JsonNumber.Of(60);
                o["game_fps"] = "30";
                o["fullscreen"] = true;
                o["minimize_chiaki"] = false;
            }

            string newLine = !exists || text.Contains("\r\n") ? "\r\n" : "\n";
            bool trailing = exists && text.EndsWith("\n", StringComparison.Ordinal);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, MiniJson.Write(o, JsonStyle.Python(newLine, trailing)), new UTF8Encoding(false));
        }
    }

    // chiaki-ng keeps its settings in the registry. The app writes exactly three values under
    // HKCU\Software\Chiaki\Chiaki\settings: bitrate_local_ps5 (kept), auto_connect_mac and
    // disconnect_action (both put back as they were when a run stops).
    internal static class ChiakiSettings
    {
        const string SettingsKey = @"Software\Chiaki\Chiaki\settings";
        const string HostKey = @"Software\Chiaki\Chiaki\registered_hosts\1";
        static readonly string[] Restored = { "auto_connect_mac", "disconnect_action" };

        public static void SetBitrate(int kbps)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(SettingsKey))
                k.SetValue("bitrate_local_ps5", kbps, RegistryValueKind.DWord);
        }

        public static bool HasHostMac()
        {
            try
            {
                using (var h = Registry.CurrentUser.OpenSubKey(HostKey))
                    return h?.GetValue("server_mac") != null;
            }
            catch (Exception) { return false; }
        }

        // With auto_connect_mac set to the paired PS5, chiaki wakes the PS5 and connects by itself when it starts.
        public static bool SetAutoConnect()
        {
            using (var h = Registry.CurrentUser.OpenSubKey(HostKey))
            {
                object mac = h?.GetValue("server_mac", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (mac == null) return false;
                var kind = h.GetValueKind("server_mac");
                using (var k = Registry.CurrentUser.CreateSubKey(SettingsKey))
                    k.SetValue("auto_connect_mac", mac, kind);
                return true;
            }
        }

        // "sleep" or "nothing". With chiaki's default ("ask") closing it mid-stream opens a dialog and never finishes.
        public static void SetDisconnectAction(string value)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(SettingsKey))
                k.SetValue("disconnect_action", value, RegistryValueKind.String);
        }

        public static string DisconnectAction()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(SettingsKey))
                    return k?.GetValue("disconnect_action") as string;
            }
            catch (Exception) { return null; }
        }

        public static bool HasPendingBackup => File.Exists(AppPaths.ChiakiBackup);

        // Notes whether each restored value existed, its kind and its value, in our own folder,
        // so even a run that crashed can put them back next time.
        public static void Backup()
        {
            var o = new JsonObject();
            using (var k = Registry.CurrentUser.OpenSubKey(SettingsKey))
            {
                foreach (string name in Restored)
                {
                    var e = new JsonObject();
                    object v = k?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    e["exists"] = v != null;
                    if (v != null)
                    {
                        var kind = k.GetValueKind(name);
                        e["kind"] = kind.ToString();
                        switch (v)
                        {
                            case string s: e["value"] = s; break;
                            case int i: e["value"] = JsonNumber.Of(i); break;
                            case long l: e["value"] = JsonNumber.Of(l); break;
                            case byte[] b: e["value"] = Convert.ToBase64String(b); break;
                            case string[] m: e["value"] = new System.Collections.Generic.List<object>(m); break;
                            default: e["value"] = v.ToString(); break;
                        }
                    }
                    o[name] = e;
                }
            }
            AppPaths.EnsureRoot();
            File.WriteAllText(AppPaths.ChiakiBackup, MiniJson.Write(o, new JsonStyle { TrailingNewLine = true }), new UTF8Encoding(false));
        }

        public static void Restore()
        {
            if (!File.Exists(AppPaths.ChiakiBackup)) return;
            if (MiniJson.Parse(File.ReadAllText(AppPaths.ChiakiBackup, Encoding.UTF8)) is JsonObject o)
            {
                using (var k = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    foreach (string name in Restored)
                    {
                        if (!(o[name] is JsonObject e)) continue;
                        if (!MiniJson.AsBool(e["exists"], false))
                        {
                            k.DeleteValue(name, false);
                            continue;
                        }
                        if (!Enum.TryParse(MiniJson.AsString(e["kind"], "String"), out RegistryValueKind kind)) kind = RegistryValueKind.String;
                        object v = e["value"];
                        switch (kind)
                        {
                            case RegistryValueKind.DWord: k.SetValue(name, (int)MiniJson.AsLong(v, 0), kind); break;
                            case RegistryValueKind.QWord: k.SetValue(name, MiniJson.AsLong(v, 0), kind); break;
                            case RegistryValueKind.Binary: k.SetValue(name, Convert.FromBase64String(MiniJson.AsString(v, "")), kind); break;
                            case RegistryValueKind.MultiString:
                                var list = v as System.Collections.Generic.List<object>;
                                k.SetValue(name, list == null ? new string[0] : list.ConvertAll(x => x as string ?? "").ToArray(), kind);
                                break;
                            default: k.SetValue(name, MiniJson.AsString(v, ""), kind); break;
                        }
                    }
                }
            }
            File.Delete(AppPaths.ChiakiBackup);
        }
    }
}
