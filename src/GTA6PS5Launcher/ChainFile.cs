using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Gta6Ps5Launcher
{
    // Veyra 2.1.9 keeps its processing chain in chain-session.v1: whitespace separated tokens.
    // We start from a saved "max" preset and change only the token values below, keeping every
    // separator and quote exactly as Veyra wrote them. Token numbers are 0-based over the
    // whitespace split, and were found by changing one option at a time in Veyra and comparing files.
    public static class ChainFile
    {
        public const int UpscalerIndex = 6;     // RTX Video Super Resolution level: 4 Ultra, 3 High, 2 Medium
        public const int DlssResIndexA = 11;    // DLSS 5 internal resolution: 5 = 1440p, 0 = 1080p
        public const int DlssResIndexB = 272;   // the same value, stored a second time
        public const int FrameGenIndex = 360;   // DLSS frame generation: 1 on, 0 off
        public const int FgMultIndexA = 32;     // frame generation multiplier: 2 = 2x (60 fps), 3 = 3x, 4 = 4x (120 fps)
        public const int FgMultIndexB = 38;     // the same value, stored a second time
        public const int ExpectedTokenCount = 624;
        public const string Header = "VEYRA_CHAIN_SESSION";

        public static int UpscalerValue(string level)
        {
            switch ((level ?? "").ToLowerInvariant())
            {
                case "high": return 3;
                case "medium": return 2;
                default: return 4;
            }
        }

        public static int DlssResValue(string quality) => string.Equals(quality, "balanced", StringComparison.OrdinalIgnoreCase) ? 0 : 5;

        // On-screen frame rate from a 30 fps game: 30 = frame generation off, 60 = 2x, 90 = 3x, 120 = 4x.
        // With frame generation off the multiplier keeps the base file's 2x, so "off" matches what Veyra writes.
        public static int FrameGenValue(int fps) => fps > 30 ? 1 : 0;
        public static int MultiplierValue(int fps) => fps >= 120 ? 4 : fps >= 90 ? 3 : 2;

        public static bool IsSpace(byte b) => b == (byte)' ' || b == (byte)'\t' || b == (byte)'\r' || b == (byte)'\n' || b == 0x0B || b == 0x0C;

        public static List<string> Tokens(byte[] data)
        {
            var list = new List<string>();
            int i = 0;
            while (i < data.Length)
            {
                if (IsSpace(data[i])) { i++; continue; }
                int start = i;
                while (i < data.Length && !IsSpace(data[i])) i++;
                list.Add(Encoding.ASCII.GetString(data, start, i - start));
            }
            return list;
        }

        // Throws if the file does not look like the Veyra 2.1.9 layout these token numbers belong to.
        public static void Validate(byte[] data)
        {
            var t = Tokens(data);
            if (t.Count == 0 || t[0] != Header) throw new FormatException("Not a Veyra chain session file");
            if (t.Count != ExpectedTokenCount) throw new FormatException($"Unexpected Veyra chain layout ({t.Count} tokens, expected {ExpectedTokenCount})");
            foreach (int idx in new[] { UpscalerIndex, DlssResIndexA, DlssResIndexB, FrameGenIndex, FgMultIndexA, FgMultIndexB })
                if (!int.TryParse(t[idx], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                    throw new FormatException($"Token {idx} is not a number in this Veyra chain file");
        }

        public static byte[] Write(byte[] baseFile, int upscaler, int dlssRes, int frameGen, int multiplier)
        {
            string N(int v) => v.ToString(CultureInfo.InvariantCulture);
            var changes = new Dictionary<int, string>
            {
                [UpscalerIndex] = N(upscaler),
                [DlssResIndexA] = N(dlssRes),
                [DlssResIndexB] = N(dlssRes),
                [FrameGenIndex] = N(frameGen),
                [FgMultIndexA] = N(multiplier),
                [FgMultIndexB] = N(multiplier),
            };
            return Replace(baseFile, changes);
        }

        public static byte[] Write(byte[] baseFile, string upscalerLevel, string dlssQuality, int fps) =>
            Write(baseFile, UpscalerValue(upscalerLevel), DlssResValue(dlssQuality), FrameGenValue(fps), MultiplierValue(fps));

        public static byte[] Replace(byte[] data, IDictionary<int, string> changes)
        {
            Validate(data);
            var output = new List<byte>(data.Length + 16);
            int i = 0, token = -1;
            while (i < data.Length)
            {
                if (IsSpace(data[i])) { output.Add(data[i]); i++; continue; }
                int start = i;
                while (i < data.Length && !IsSpace(data[i])) i++;
                token++;
                if (changes.TryGetValue(token, out string v))
                    output.AddRange(Encoding.ASCII.GetBytes(v));
                else
                    for (int k = start; k < i; k++) output.Add(data[k]);
            }
            return output.ToArray();
        }
    }
}
