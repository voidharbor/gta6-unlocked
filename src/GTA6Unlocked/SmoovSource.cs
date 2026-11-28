namespace Gta6Unlocked
{
    // SmoovPlay can take its picture from PS5 Remote Play, a capture card, another app's window or a frame tap.
    // Its Play page has one button per source. Only PS5 Remote Play starts chiaki, so a run needs that one.
    internal static class SmoovSource
    {
        public const string Ps5 = "source-chiaki";
        static readonly string[] Ids = { Ps5, "source-capture", "source-window", "source-tap" };

        // True when SmoovPlay's source buttons can be read. Shows the Play page first if they cannot.
        public static bool Ready(int pid)
        {
            if (Uia.Name(pid, Ps5) != null) return true;
            Uia.Select(pid, "NavPlay");
            return false;
        }

        // The automation id of the selected source, or null when none reads as selected.
        public static string Current(int pid)
        {
            foreach (var id in Ids)
                if (StreamChecks.SourceSelected(Uia.Name(pid, id))) return id;
            return null;
        }

        public static string Label(string id)
        {
            switch (id)
            {
                case Ps5: return "PS5 Remote Play";
                case "source-capture": return "Capture card";
                case "source-window": return "App window";
                case "source-tap": return "Frame tap";
                default: return "an unknown source";
            }
        }
    }
}
