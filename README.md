# GTA 6 Unlocked

GTA 6 Unlocked unlocks the frame rate and picture quality of the GTA 6 you already own on PS5: it streams the game from your PS5 to your Windows PC and runs it there at 1440p with DLSS 5 and 60, 90 or 120 fps, started with one button. It is not a crack, not a PC port, and it contains no game files.

Download: https://github.com/voidharbor/gta6-unlocked/releases/latest/download/GTA6-Unlocked.exe

![The GTA 6 Unlocked window](docs/launcher.png)

## Quick start

1. Install SmoovPlay and pair your PS5 in it. The app can walk you through both: run it, press Fix on the SmoovPlay row (Download, then I have it), then Fix on the PS5 row (Pair my PS5).
2. Download Veyra 2.1.9 NVIDIA portable and unzip it anywhere. Or press Fix on the Veyra row: Download, then I have it, and the app checks the zip and unzips it for you.
3. Run the app. If it does not find Veyra, press Fix on the Veyra row and pick the Veyra folder.
4. Press Play.

The first time you run it, Windows may say "Windows protected your PC". Click More info, then Run anyway. This appears because the exe is not code signed. The exe is built from this source by the public workflow in this repo.

Demo video: https://youtu.be/irz4OzjJQKY

Questions and help: join the S6cial Network community on Fluxer, https://fluxer.gg/vzG9Hsvi

## What it does

Press Play and the app starts SmoovPlay, connects to the PS5 through chiaki-ng, starts Veyra to upscale the picture and add frame generation, and goes fullscreen. Press Stop and it closes everything again.

## How it works

PS5 Remote Play (chiaki-ng, bundled inside SmoovPlay) > SmoovPlay video window (1080p) > Veyra: RTX Video Super Resolution to 1440p, DLSS 5, DLSS frame generation from 30 fps to 60 (or 90 or 120) > fullscreen.

DLSS 5 here runs on the finished video, not inside the game. The game still runs at 30 fps on the PS5 and your controller goes through the Remote Play stream, so input feels like a 30 fps game with stream delay. The generated frames make motion smoother on screen; they do not make the game respond faster.

What happens when you press Play:

1. chiaki gets the stream bitrate you picked, is told to wake and connect to your paired PS5 when it starts, and is told what to do when the stream ends (so closing it later does not stop at a question).
2. A few SmoovPlay settings change for this run: its own frame generation off, its stats overlay off, chiaki left visible. SmoovPlay's settings file is backed up first.
3. SmoovPlay starts (on your second graphics card if you have two NVIDIA cards and the option is on). If SmoovPlay was left on another source (capture card, app window or frame tap), the app switches it to PS5 Remote Play for the run and puts it back on Stop. Then SmoovPlay's Play button is pressed through UI Automation.
4. Before SmoovPlay starts, the app looks for your PS5 on the local network (the PS5's own discovery message, which does not wake it) and logs whether it is awake or in rest mode. If you press Play within 30 seconds of a Stop that put the PS5 to sleep, it waits out the rest of those 30 seconds first. Then it waits for chiaki to wake the PS5 and for the picture. The stream only counts as up once chiaki has really received it and SmoovPlay shows it. If chiaki tries to reach the PS5 over the internet (PSN) instead of your local network, the app closes SmoovPlay and chiaki and starts again, up to two more times. If the PS5 asks for your login passcode and chiaki does not have the right one stored, the chiaki window comes to the front and you type it there. chiaki's Update Console Pin button keeps it for next time.
5. chiaki is minimized and the SmoovPlay window is sized to exactly 1920x1080 inside its frame.
6. Veyra starts with its own private data folder, so your normal Veyra settings stay as they are. Veyra's startup music is turned off in that folder only. The app clicks Start on "Continue last", then double clicks the picture for fullscreen.

The app only says Ready once real frames arrive: with DLSS 5 on, Veyra's last three seconds must show at least 15 real frames a second. Otherwise it says "No picture is arriving from the stream" and closes everything.

Stop ends the stream (and puts the PS5 to sleep if that option is on), closes Veyra, chiaki and SmoovPlay politely, and puts the settings back. Nothing is force closed; if something stays open the app tells you.

With DLSS 5 off, Veyra is not used. SmoovPlay makes the 60 fps itself and runs fullscreen.

## Requirements

- A PS5 with Remote Play already paired inside SmoovPlay's chiaki. Do this once in SmoovPlay before using this app.
- SmoovPlay 0.3.11: https://github.com/smoovplay/smoovplay
- Veyra 2.1.9 NVIDIA portable: https://github.com/Likely7/Veyra-NRVideo
- An NVIDIA RTX graphics card. Tested on RTX 5070 Ti.
- Windows 10 or 11. The app is built on .NET Framework 4.8, which Windows already includes.

Other versions of SmoovPlay or Veyra may work. The app shows a yellow dot next to an untested version and lets you try.

## Guided setup

While something is missing, the window shows a Setup check with one row each for SmoovPlay, a PS5 paired in SmoovPlay, and Veyra. A row shows a green tick when it is done, or a Fix button. Play stays off, with the reason shown, until the rows you need are green (with DLSS 5 off, Veyra is not needed). When everything is green the check folds away.

- SmoovPlay: Download opens the official installer in your browser (about 140 MB, about 8 GB once installed). I have it lets you pick the downloaded file, checks it, and then opens SmoovPlay's own setup window. Finish that setup and come back.
- PS5: Pair my PS5 opens SmoovPlay on its Connect your PS5 page. A checklist in the same window lists the PS5 settings that matter: Remote Play on, the two rest mode network options on, Update Console Pin in chiaki if the PS5 has a login passcode, and Enable Power Off Link off so the PS5 does not drop to rest mode mid game.
- Veyra: Download opens the official zip in your browser (about 730 MB, about 1.1 GB unzipped). I have it lets you pick the zip, checks it, and unzips it to `%LOCALAPPDATA%\Programs\Veyra\`.

The app never downloads anything; your browser does. During setup the only files it runs or unzips are these two, and only after their size and SHA-256 match the official release files:

| File | Size | SHA-256 |
|---|---|---|
| [SmoovPlay-Setup.exe 0.3.11](https://github.com/smoovplay/smoovplay/releases/download/v0.3.11/SmoovPlay-Setup.exe) | 140,508,160 bytes | `4f9579c985346b483669ad1cddd1cb45a3d918644d7b5f4644a474fd80d08877` |
| [Veyra-2.1.9-NVIDIA-win64-portable.zip](https://github.com/Likely7/Veyra-NRVideo/releases/download/v2.1.9/Veyra-2.1.9-NVIDIA-win64-portable.zip) | 731,012,476 bytes | `4225ecb11a8e96c2826b4b0b798feb811d7ae237f3edf0b627f3b6895c79f362` |

Any other file is refused with a plain message. If you already have SmoovPlay or Veyra somewhere else, use Browse under Paths (or the link in the Fix window) and pick its folder. Other versions are allowed; the app says in its log that they are untested.

## Settings

- DLSS 5: On uses Veyra. Off skips Veyra and lets SmoovPlay make the 60 fps.
- DLSS 5 quality: Max works at 1440p. Balanced works at 1080p and is lighter on the graphics card.
- Upscaler level: the RTX Video Super Resolution quality in Veyra (Ultra, High, Medium).
- Frame rate: 30 (off), 60, 90 or 120. This is Veyra's DLSS frame generation on a 30 fps game. At 60, one of every two frames on screen is generated; at 120, three of every four are. Higher looks smoother in camera pans but shows more artifacts around the HUD and fast edges, and the controls feel the same at every setting. 90 looks best on a monitor with variable refresh (G-SYNC or FreeSync) and can look uneven on a fixed 120 Hz screen.
- Stream bitrate: 200, 100, 50 or 15 Mbps. chiaki's own slider stops at 100, but the PS5 accepts 200. If the picture breaks up on Wi-Fi, try 100 or 50.
- Stream window on second graphics card: only available with two NVIDIA cards. SmoovPlay runs on card 2 while Veyra uses card 1.
- Put the PS5 to sleep when I stop: on, Stop sends the PS5 to rest mode. Off, the stream ends and the PS5 stays on.

The defaults are the highest quality. Settings are saved in `%APPDATA%\voidharbor\gta6-unlocked\settings.json`.

## Stats overlay

Press F10 while playing (you can pick another key in the window). A see-through panel in the bottom right corner of the main screen shows:

```
60 FPS   30 real + 30 generated
1440p upscaled from 1080p + DLSS 5
GPU 1  RTX 5070 Ti       58%   4.6 GB  149 W
CPU    Ryzen 7 9800X3D   20%
RAM    28.3 / 63.6 GB
PS5 stream 1080p H.265  21.4 Mbps
```

The frame rate comes from Veyra's log, the graphics card numbers from the NVIDIA driver, and the stream bitrate from SmoovPlay's frame log. A line is left out when its source is not available. Mouse clicks go through the panel. Press the key again to hide it.

## What it changes on your PC

- Registry, `HKCU\Software\Chiaki\Chiaki\settings`, exactly these three values:
  - `bitrate_local_ps5`: set to the bitrate you pick, and left that way.
  - `auto_connect_mac`: set to your paired PS5 during a run, then put back as it was (or removed if it was not there before).
  - `disconnect_action`: set to `sleep` or `nothing` during a run, then put back as it was.
- `%APPDATA%\framegen\settings.json` (SmoovPlay's settings): a few keys change during a run. The file is backed up first and put back on Stop. If the app or the PC crashes mid run, the backup is put back the next time you press Play.
- `%APPDATA%\voidharbor\gta6-unlocked\`: the app's own settings, the two backups, `last-run.log`, and Veyra's private data folder (`veyra-data`). The app writes Veyra's chain settings and preferences there, including startup music off. Your own Veyra settings folder is not touched. If you used this app under its old name (GTA 6 PS5 Launcher), its old folder `gta6-ps5-launcher` is moved here once.

The app does not include SmoovPlay, Veyra or chiaki-ng. You install those yourself from their own pages.

## Safety

- Download SmoovPlay and Veyra only from their GitHub pages linked above. There is a fake Veyra website that spreads malware.
- This exe is not signed, so Windows SmartScreen warns the first time you run it (More info, then Run anyway). The exe on the Releases page is built by the public GitHub Actions workflow in this repo from this source, and the release lists its SHA-256. You can also build it yourself.
- The app never asks for, reads or stores your PS5 passcode or PSN login. From chiaki's paired console entry it reads only the console's name (for display) and its network address (so chiaki knows which PS5 to wake).

## Command line

These switches are for testing and stay in the release:

- `--probe-ps5` looks for your paired PS5 on the local network and prints awake, rest mode or no answer. It sends only the small PS5 discovery message; it does not wake the PS5 or connect to it.
- `--check-source` opens SmoovPlay, prints which source it is on and switches it to PS5 Remote Play if needed. It does not press Play.
- `--verify-only <file>` checks a file against the two official downloads above and prints match or mismatch. It never runs or unzips the file.
- `--pretend-missing smoovplay,ps5,veyra` opens the window (or `--selftest`) as if those were missing, to see the Setup check. It changes nothing else.
- `--selftest` prints what was found (folders, versions, PS5 name, graphics cards, screen scaling) and exits.
- `--overlay-demo` shows the stats overlay for 8 seconds and exits.
- `--veyra-only` starts only the Veyra part against a window titled `SmoovPlay` that is already open, lets it run 15 seconds, prints what Veyra logged, closes Veyra and exits. Takes `--dlss-quality max|balanced`, `--upscaler ultra|high|medium` and `--fps 30|60|90|120` (`--framegen on|off` also works and means 60 or 30).

In PowerShell, add `| Out-Host` so the console waits for the output.

## Building

```
dotnet build -c Release
tests\ChainFile.Tests\bin\Release\net48\ChainFile.Tests.exe
```

The exe lands in `src\GTA6Unlocked\bin\Release\net48\GTA6-Unlocked.exe`. It has no NuGet dependencies at run time.

## Known limits

- Tested on one PC: Ryzen 7 9800X3D, two RTX 5070 Ti, 3440x1440 main screen at 100% scaling, Windows 11, PS5 on Wi-Fi.
- The whole chain has run end to end through the app on that PC, from a sleeping PS5 to fullscreen in under a minute.
- Veyra's window has no accessibility support, so the app makes two posted clicks into it: Start on "Continue last", then a double click for fullscreen. They depend on Veyra 2.1.9's layout. If an update moves things, the app says what to click by hand.
- The positions of the settings inside Veyra's chain file (upscaler level, DLSS 5 resolution, frame generation on or off and its multiplier) were found by changing one option at a time in Veyra 2.1.9. The app refuses to write a chain file with a different layout.
- The PS5 sends a 16:9 picture, so an ultrawide screen shows black bars on the sides.

## Credits

- SmoovPlay: https://github.com/smoovplay/smoovplay
- Veyra: https://github.com/Likely7/Veyra-NRVideo
- chiaki-ng: https://github.com/streetpea/chiaki-ng

## License

MIT, see LICENSE.

Not affiliated with Rockstar Games, Take-Two, Sony or NVIDIA. You need your own PS5 and your own copy of the game.
