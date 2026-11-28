using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Gta6Ps5Launcher.Tests
{
    // Checks the Veyra chain file writer. The fixtures are chain files Veyra 2.1.9 saved itself
    // after one option was changed in its window, starting from the max preset.
    internal static class Program
    {
        static int failures;

        static int Main()
        {
            byte[] baseFile = Load("base.v1");

            Check("base file has the expected layout", () => ChainFile.Validate(baseFile));

            Check("unchanged write is byte identical to the base", () =>
                SameBytes(ChainFile.Write(baseFile, "ultra", "max", true), baseFile));

            Check("upscaler High changes only token 6", () => OnlyTokens(baseFile, ChainFile.Write(baseFile, "high", "max", true), new[] { 6 }, "3"));
            Check("upscaler Medium changes only token 6", () => OnlyTokens(baseFile, ChainFile.Write(baseFile, "medium", "max", true), new[] { 6 }, "2"));
            Check("DLSS 5 Balanced changes only tokens 11 and 272", () => OnlyTokens(baseFile, ChainFile.Write(baseFile, "ultra", "balanced", true), new[] { 11, 272 }, "0"));
            Check("frame generation off changes only token 360", () => OnlyTokens(baseFile, ChainFile.Write(baseFile, "ultra", "max", false), new[] { 360 }, "0"));
            Check("all options at once change only tokens 6, 11, 272 and 360", () =>
            {
                var t = ChainFile.Tokens(ChainFile.Write(baseFile, "medium", "balanced", false));
                var b = ChainFile.Tokens(baseFile);
                var changed = Enumerable.Range(0, b.Count).Where(i => t[i] != b[i]).ToArray();
                Expect(changed.SequenceEqual(new[] { 6, 11, 272, 360 }), "changed tokens: " + string.Join(",", changed));
                Expect(t[6] == "2" && t[11] == "0" && t[272] == "0" && t[360] == "0", "wrong values");
            });
            Check("separators and quotes are kept exactly", () =>
            {
                byte[] w = ChainFile.Write(baseFile, "medium", "balanced", false);
                Expect(w.Length == baseFile.Length, "length changed");
                for (int i = 0; i < w.Length; i++)
                    if (ChainFile.IsSpace(baseFile[i]) || baseFile[i] == (byte)'"' || baseFile[i] == (byte)'\\')
                        Expect(w[i] == baseFile[i], "byte " + i + " changed");
            });

            Check("matches Veyra's own file for upscaler High", () => SameBytes(ChainFile.Write(baseFile, "high", "max", true), Load("veyra-written-high.v1")));
            Check("matches Veyra's own file for DLSS 5 at 1080p", () => SameBytes(ChainFile.Write(baseFile, "ultra", "balanced", true), Load("veyra-written-dlss1080.v1")));
            Check("matches Veyra's own file for frame generation off", () => SameBytes(ChainFile.Write(baseFile, "ultra", "max", false), Load("veyra-written-fgoff.v1")));

            Check("refuses a file with a different layout", () =>
            {
                bool threw = false;
                try { ChainFile.Write(System.Text.Encoding.ASCII.GetBytes("VEYRA_CHAIN_SESSION 1.0 1 0.0 4"), 4, 5, 1); }
                catch (FormatException) { threw = true; }
                Expect(threw, "no error for a short file");
            });

            // The JSON files the app writes for the other programs.
            byte[] smoovFile = Load("smoovplay-0.3.11-settings.json");
            string smoovText = new System.Text.UTF8Encoding(false).GetString(smoovFile);
            Check("SmoovPlay settings file round trips byte for byte", () =>
            {
                var o = MiniJson.Parse(smoovText);
                string again = MiniJson.Write(o, JsonStyle.Python(smoovText.Contains("\r\n") ? "\r\n" : "\n", smoovText.EndsWith("\n")));
                Expect(again == smoovText, "the rewritten file differs");
            });
            Check("editing SmoovPlay keys leaves every other key as it was", () =>
            {
                var before = (JsonObject)MiniJson.Parse(smoovText);
                var after = (JsonObject)MiniJson.Parse(smoovText);
                after["interp"] = true; after["hz"] = JsonNumber.Of(60); after["game_fps"] = "30"; after["fullscreen"] = true; after["minimize_chiaki"] = false;
                var reread = (JsonObject)MiniJson.Parse(MiniJson.Write(after, JsonStyle.Python("\r\n", false)));
                Expect(reread.Items.Count == before.Items.Count, "key count changed");
                var edited = new[] { "interp", "hz", "game_fps", "fullscreen", "minimize_chiaki" };
                for (int i = 0; i < before.Items.Count; i++)
                {
                    Expect(reread.Items[i].Key == before.Items[i].Key, "key order changed at " + i);
                    if (Array.IndexOf(edited, before.Items[i].Key) >= 0) continue;
                    Expect(MiniJson.Write(reread.Items[i].Value, new JsonStyle()) == MiniJson.Write(before.Items[i].Value, new JsonStyle()), before.Items[i].Key + " changed");
                }
                Expect(reread["interp"] is bool b && b, "interp not set");
                Expect(reread["game_fps"] as string == "30", "game_fps not set");
            });
            Check("Veyra preferences are written the way Veyra writes them", () =>
            {
                var crop = new Crop { Left = 1, Top = 31, Right = 1, Bottom = 1, ClientWidth = 1920, ClientHeight = 1080 };
                byte[] ours = new System.Text.UTF8Encoding(false).GetBytes(VeyraData.Preferences(crop, "SmoovPlay · 1920x1080", "1280x800"));
                SameBytes(ours, Load("veyra-written-qml-preferences.v1.json"));
            });

            Console.WriteLine(failures == 0 ? "All checks passed." : failures + " check(s) failed.");
            return failures == 0 ? 0 : 1;
        }

        static void OnlyTokens(byte[] baseFile, byte[] written, int[] indexes, string value)
        {
            var b = ChainFile.Tokens(baseFile);
            var t = ChainFile.Tokens(written);
            Expect(t.Count == b.Count, "token count changed");
            var changed = Enumerable.Range(0, b.Count).Where(i => t[i] != b[i]).ToArray();
            Expect(changed.SequenceEqual(indexes), "changed tokens: " + string.Join(",", changed));
            foreach (int i in indexes) Expect(t[i] == value, $"token {i} is {t[i]}, expected {value}");
        }

        static void SameBytes(byte[] a, byte[] b)
        {
            Expect(a.Length == b.Length, $"length {a.Length} vs {b.Length}");
            for (int i = 0; i < a.Length; i++) Expect(a[i] == b[i], "first difference at byte " + i);
        }

        static void Expect(bool ok, string why)
        {
            if (!ok) throw new Exception(why);
        }

        static void Check(string name, Action test)
        {
            try { test(); Console.WriteLine("PASS  " + name); }
            catch (Exception e) { failures++; Console.WriteLine("FAIL  " + name + ": " + e.Message); }
        }

        static byte[] Load(string name)
        {
            using (var s = typeof(Program).Assembly.GetManifestResourceStream(name))
            {
                var ms = new MemoryStream();
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }
    }
}
