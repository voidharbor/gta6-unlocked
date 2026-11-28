using System;
using System.IO;

namespace Gta6Unlocked
{
    internal static class AppPaths
    {
        public static string RoamingAppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        public static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        // Everything this app writes for itself lives here.
        public static string Root => Path.Combine(RoamingAppData, "voidharbor", "gta6-unlocked");
        public static string OldRoot => Path.Combine(RoamingAppData, "voidharbor", "gta6-ps5-launcher");   // before the rename
        public static string SettingsFile => Path.Combine(Root, "settings.json");
        public static string VeyraData => Path.Combine(Root, "veyra-data");
        public static string RunLog => Path.Combine(Root, "last-run.log");
        public static string SmoovBackup => Path.Combine(Root, "smoovplay-settings.backup.json");
        public static string SmoovWasMissing => Path.Combine(Root, "smoovplay-settings.was-missing");
        public static string ChiakiBackup => Path.Combine(Root, "chiaki-settings.backup.json");

        // Other programs' files this app reads (and, for the SmoovPlay settings, edits while it runs).
        public static string SmoovSettingsFile => Path.Combine(RoamingAppData, "framegen", "settings.json");
        public static string ChiakiLogDir => Path.Combine(RoamingAppData, "Chiaki", "Chiaki", "log");
        public static string DefaultSmoovDir => Path.Combine(LocalAppData, "Programs", "SmoovPlay");
        public static string VeyraParentDir => Path.Combine(LocalAppData, "Programs", "Veyra");

        public static void EnsureRoot() => Directory.CreateDirectory(Root);

        // The app was called GTA 6 PS5 Launcher before; carry its folder (settings, backups) over once.
        public static void MoveOldFolder()
        {
            try
            {
                if (Directory.Exists(OldRoot) && !Directory.Exists(Root)) Directory.Move(OldRoot, Root);
            }
            catch (Exception) { }
        }
    }
}
