using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Gta6Unlocked.Tests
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
                SameBytes(ChainFile.Write(baseFile, "ultra", "max", 60), baseFile));

            Check("upscaler High changes only token 6", () => OnlyTokens(baseFile, ChainFile.Write(baseFile, "high", "max", 60), new[] { 6 }, "3"));
            Check("upscaler Medium changes only token 6", () => OnlyTokens(baseFile, ChainFile.Write(baseFile, "medium", "max", 60), new[] { 6 }, "2"));
            Check("DLSS 5 Balanced changes only tokens 11 and 272", () => OnlyTokens(baseFile, ChainFile.Write(baseFile, "ultra", "balanced", 60), new[] { 11, 272 }, "0"));
            Check("frame generation off changes only token 360", () => OnlyTokens(baseFile, ChainFile.Write(baseFile, "ultra", "max", 30), new[] { 360 }, "0"));
            Check("all options at once change only tokens 6, 11, 272 and 360", () =>
            {
                var t = ChainFile.Tokens(ChainFile.Write(baseFile, "medium", "balanced", 30));
                var b = ChainFile.Tokens(baseFile);
                var changed = Enumerable.Range(0, b.Count).Where(i => t[i] != b[i]).ToArray();
                Expect(changed.SequenceEqual(new[] { 6, 11, 272, 360 }), "changed tokens: " + string.Join(",", changed));
                Expect(t[6] == "2" && t[11] == "0" && t[272] == "0" && t[360] == "0", "wrong values");
            });
            Check("separators and quotes are kept exactly", () =>
            {
                byte[] w = ChainFile.Write(baseFile, "medium", "balanced", 30);
                Expect(w.Length == baseFile.Length, "length changed");
                for (int i = 0; i < w.Length; i++)
                    if (ChainFile.IsSpace(baseFile[i]) || baseFile[i] == (byte)'"' || baseFile[i] == (byte)'\\')
                        Expect(w[i] == baseFile[i], "byte " + i + " changed");
            });

            Check("120 fps changes only tokens 32 and 38 (multiplier 4)", () => OnlyTokens(baseFile, ChainFile.Write(baseFile, "ultra", "max", 120), new[] { 32, 38 }, "4"));
            Check("120 fps with Medium, Balanced changes only tokens 6, 11, 32, 38 and 272", () =>
            {
                var t = ChainFile.Tokens(ChainFile.Write(baseFile, "medium", "balanced", 120));
                var b = ChainFile.Tokens(baseFile);
                var changed = Enumerable.Range(0, b.Count).Where(i => t[i] != b[i]).ToArray();
                Expect(changed.SequenceEqual(new[] { 6, 11, 32, 38, 272 }), "changed tokens: " + string.Join(",", changed));
                Expect(t[360] == "1", "frame generation switched off");
            });
            Check("matches Veyra's own file for frame generation 4x (120 fps)", () => SameBytes(ChainFile.Write(baseFile, "ultra", "max", 120), Load("veyra-written-fg4x.v1")));
            Check("90 fps changes only tokens 32 and 38 (multiplier 3)", () => OnlyTokens(baseFile, ChainFile.Write(baseFile, "ultra", "max", 90), new[] { 32, 38 }, "3"));
            Check("matches Veyra's own file for frame generation 3x (90 fps)", () => SameBytes(ChainFile.Write(baseFile, "ultra", "max", 90), Load("veyra-written-fg3x.v1")));
            Check("matches Veyra's own file for upscaler High", () => SameBytes(ChainFile.Write(baseFile, "high", "max", 60), Load("veyra-written-high.v1")));
            Check("matches Veyra's own file for DLSS 5 at 1080p", () => SameBytes(ChainFile.Write(baseFile, "ultra", "balanced", 60), Load("veyra-written-dlss1080.v1")));
            Check("matches Veyra's own file for frame generation off", () => SameBytes(ChainFile.Write(baseFile, "ultra", "max", 30), Load("veyra-written-fgoff.v1")));

            Check("refuses a file with a different layout", () =>
            {
                bool threw = false;
                try { ChainFile.Write(System.Text.Encoding.ASCII.GetBytes("VEYRA_CHAIN_SESSION 1.0 1 0.0 4"), 4, 5, 1, 2); }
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
                // Veyra's own file, plus the one key the app adds (Qt keeps keys in alphabetical order).
                string theirs = new System.Text.UTF8Encoding(false).GetString(Load("veyra-written-qml-preferences.v1.json"))
                    .Replace("    \"contentRate\": 0,\n", "    \"contentRate\": 0,\n    \"introMusic\": false,\n");
                Expect(theirs.Contains("introMusic"), "fixture layout changed");
                SameBytes(ours, new System.Text.UTF8Encoding(false).GetBytes(theirs));
            });

            // Is the stream really up? Log text modelled on real chiaki and SmoovPlay logs.
            const string goodChiaki = "[I] Ctrl received Login message: success\n[I] StreamConnection successfully received bang\n";
            const string goodSmoov = "[chiaki] stream: H.265 1920x1080, up to 60 fps\n[run] source: PS5 Remote Play\n[run] playing\n";
            const string remoteChiaki = "[I] websocket_thread_func: connecting to wss://example.pushcl.np.communication.playstation.net\n" +
                                        "[I] >> Created session\n[I] holepunch_session_create_offer: Added local UPNP port mapping\n";
            Check("stream up: bang plus SmoovPlay playing", () => Expect(StreamChecks.Decide(goodChiaki, goodSmoov) == StreamState.Up, "not up"));
            Check("stream not up: SmoovPlay says playing but chiaki has no bang", () =>
                Expect(StreamChecks.Decide("[I] >> Created session\n", goodSmoov) == StreamState.Waiting, "taken as up"));
            Check("internet route (holepunch) is spotted before any timeout", () =>
                Expect(StreamChecks.Decide(remoteChiaki, goodSmoov + "[watchdog] no picture from the PS5 for 8 s\n") == StreamState.RemoteRoute, "not spotted"));
            Check("watchdog after the bang means no picture", () =>
                Expect(StreamChecks.Decide(goodChiaki, goodSmoov + "[watchdog] no picture from the PS5 for 8 s (chiaki-ng isn't streaming)\n") == StreamState.NoPicture, "taken as up"));
            Check("watchdog followed by pictures again counts as up", () =>
                Expect(StreamChecks.Decide(goodChiaki, goodSmoov + "[watchdog] no picture from the PS5 for 8 s\n[pipeline] steady HUD OFF\n[watchdog] pictures again\n") == StreamState.Up, "not up"));
            Check("failed session is a failure", () =>
                Expect(StreamChecks.Decide("[E] !! Failed to start session\n", goodSmoov) == StreamState.Failed, "not failed"));

            // Which source is SmoovPlay on? Button names and log lines copied from SmoovPlay 0.3.11.
            Check("SmoovPlay source button: Playing from means selected", () =>
            {
                Expect(StreamChecks.SourceSelected("Playing from PS5 Remote Play"), "selected button not seen");
                Expect(!StreamChecks.SourceSelected("Play from Frame tap (for developers)"), "unselected button taken as selected");
                Expect(!StreamChecks.SourceSelected(null), "missing button taken as selected");
            });
            Check("session log names a source other than the PS5", () =>
            {
                Expect(StreamChecks.OtherSource("\uFEFF[launcher] SmoovPlay 0.3.11, 2026-11-28 12:32:14, NVIDIA GeForce RTX 5070 Ti, driver 621.40, source tap\r\n[tap] waiting for an app to start sending frames...\r\n") == "tap", "tap not spotted");
                Expect(StreamChecks.OtherSource("[launcher] SmoovPlay 0.3.11, 2026-11-27 20:40:01, NVIDIA GeForce RTX 5070 Ti, driver 621.24\n[chiaki] waiting for chiaki-ng to start a stream\n") == null, "a PS5 run taken as another source");
                Expect(StreamChecks.OtherSource("") == null && StreamChecks.OtherSource(null) == null, "empty log");
            });

            // PS5 discovery replies.
            Check("discovery reply from an awake PS5", () =>
            {
                var r = StreamChecks.ParseDiscovery("HTTP/1.1 200 Ok\nhost-id:AABBCC0D0EF1\nhost-type:PS5\nhost-name:PS5-400\nhost-request-port:997\n");
                Expect(r != null && r.Awake && !r.Standby, "not awake");
                Expect(r.HostName == "PS5-400" && r.HostId == "AABBCC0D0EF1", "fields wrong");
            });
            Check("discovery reply from a PS5 in rest mode", () =>
            {
                var r = StreamChecks.ParseDiscovery("HTTP/1.1 620 Server Standby\r\nhost-id:AABBCC0D0EF1\r\nhost-name:PS5-400\r\n");
                Expect(r != null && r.Standby && !r.Awake && r.HostName == "PS5-400", "not standby");
            });
            Check("other replies are ignored", () =>
                Expect(StreamChecks.ParseDiscovery("HTTP/1.1 404 Not Found\n") == null && StreamChecks.ParseDiscovery("hello") == null, "accepted"));
            Check("the registered PS5 is recognised by name or by chiaki's stored MAC", () =>
            {
                var r = StreamChecks.ParseDiscovery("HTTP/1.1 200 Ok\nhost-id:AABBCC0D0EF1\nhost-name:Living Room\n");
                string qtMac = "@ByteArray(" + new string(new[] { (char)0xAA, (char)0xBB, (char)0xCC, (char)0x0D, (char)0x0E, (char)0xF1 }) + ")";
                Expect(StreamChecks.MatchesByName(r, "living room"), "name not matched");
                Expect(!StreamChecks.MatchesByName(r, "PS5-400"), "wrong name matched");
                Expect(StreamChecks.MatchesById(r, qtMac), "Qt byte array MAC not matched");
                Expect(StreamChecks.MatchesById(r, "aa:bb:cc:0d:0e:f1"), "text MAC not matched");
                Expect(!StreamChecks.MatchesById(r, "@ByteArray(" + new string('\x01', 6) + ")"), "wrong MAC matched");
            });

            // Ready means frames.
            string Rate(double real, double shown) => $"2026-11-28T00:52:47.000Z t=1 [INFO ] [frame-rate] revision=9 gpuCompletedFps={real:0.00} completedReal=1 presentSubmitFps={shown:0.00} windowMs=1000\n";
            Check("frames check: a dead picture is caught", () =>
                Expect(StreamChecks.FramesArriving(Rate(30, 60) + Rate(4.7, 8.7) + Rate(5, 9) + Rate(4, 8)) == false, "not caught"));
            Check("frames check: real frames pass", () =>
                Expect(StreamChecks.FramesArriving(Rate(4.7, 8.7) + Rate(29, 117) + Rate(30, 120)) == true, "not passed"));
            Check("frames check: too few lines to tell", () =>
                Expect(StreamChecks.FramesArriving(Rate(30, 60) + Rate(30, 60)) == null, "decided too early"));

            // Guided setup: checking downloaded files and unzipping, against files made here in a temp folder.
            string temp = Path.Combine(Path.GetTempPath(), "gta6-unlocked-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                Check("SHA-256 of a known file", () =>
                {
                    string f = Path.Combine(temp, "abc.txt");
                    File.WriteAllBytes(f, System.Text.Encoding.ASCII.GetBytes("abc"));
                    var p = new Recorder();
                    Expect(Installer.Sha256(f, p) == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", "wrong hash");
                    Expect(p.Last == 100, "progress did not reach 100");
                });
                Check("a file that is not the official one is refused", () =>
                {
                    string f = Path.Combine(temp, "SmoovPlay-Setup.exe");
                    File.WriteAllBytes(f, new byte[1000]);
                    Expect(!Installer.Matches(f, Installer.SmoovSetup, null), "accepted a wrong file");
                    Expect(!Installer.Matches(f, Installer.VeyraZip, null), "accepted a wrong file");
                });
                Check("unzips a one-folder zip with progress, and leaves an existing copy alone", () =>
                {
                    string zip = Path.Combine(temp, "test.zip");
                    using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
                    {
                        Entry(z, "Veyra-test/veyra_qml_ui.exe", new string('x', 300000));
                        Entry(z, "Veyra-test/sub/readme.txt", "hello");
                    }
                    string dest = Path.Combine(temp, "Programs", "Veyra");
                    var p = new Recorder();
                    string folder = Installer.UnzipSingleFolder(zip, dest, "veyra_qml_ui.exe", p);
                    Expect(folder == Path.Combine(dest, "Veyra-test"), "wrong folder " + folder);
                    Expect(File.ReadAllText(Path.Combine(folder, "sub", "readme.txt")) == "hello", "content wrong");
                    Expect(new FileInfo(Path.Combine(folder, "veyra_qml_ui.exe")).Length == 300000, "exe size wrong");
                    Expect(p.Last == 100 && p.Count > 1, "progress not reported");
                    File.WriteAllText(Path.Combine(folder, "sub", "readme.txt"), "changed by the user");
                    Installer.UnzipSingleFolder(zip, dest, "veyra_qml_ui.exe", null);
                    Expect(File.ReadAllText(Path.Combine(folder, "sub", "readme.txt")) == "changed by the user", "an existing copy was overwritten");
                });
                Check("refuses a zip with a path that leaves the target folder", () =>
                {
                    string zip = Path.Combine(temp, "evil.zip");
                    using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
                    {
                        Entry(z, "Top/veyra_qml_ui.exe", "x");
                        Entry(z, "Top/../../evil.txt", "x");
                    }
                    string dest = Path.Combine(temp, "safe", "inner");
                    bool threw = false;
                    try { Installer.UnzipSingleFolder(zip, dest, "veyra_qml_ui.exe", null); }
                    catch (InvalidDataException) { threw = true; }
                    Expect(threw, "no error");
                    Expect(!File.Exists(Path.Combine(temp, "safe", "evil.txt")) && !File.Exists(Path.Combine(temp, "evil.txt")), "wrote outside the target");
                });
                Check("refuses a zip without the expected program", () =>
                {
                    string zip = Path.Combine(temp, "empty.zip");
                    using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
                        Entry(z, "Top/other.txt", "x");
                    bool threw = false;
                    try { Installer.UnzipSingleFolder(zip, Path.Combine(temp, "out3"), "veyra_qml_ui.exe", null); }
                    catch (InvalidDataException) { threw = true; }
                    Expect(threw, "no error");
                });
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch (Exception) { }
            }

            Console.WriteLine(failures == 0 ? "All checks passed." : failures + " check(s) failed.");
            return failures == 0 ? 0 : 1;
        }

        sealed class Recorder : IProgress<int>
        {
            public int Last = -1, Count;
            public void Report(int value) { Last = value; Count++; }
        }

        static void Entry(System.IO.Compression.ZipArchive z, string name, string text)
        {
            using (var w = new StreamWriter(z.CreateEntry(name).Open())) w.Write(text);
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
