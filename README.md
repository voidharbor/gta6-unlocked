# GTA 6 PS5 Launcher

A small Windows app that plays GTA 6 from your own PS5 on your PC at 1440p and 60 fps, with DLSS 5 on top. Press Play and it starts SmoovPlay, connects to the PS5 through chiaki-ng, starts Veyra to upscale the picture and add frame generation, and goes fullscreen. Press Stop and it closes everything again.

Demo video: https://youtu.be/irz4OzjJQKY

## How it works

PS5 Remote Play (chiaki-ng, bundled inside SmoovPlay) > SmoovPlay video window (1080p) > Veyra: RTX Video Super Resolution to 1440p, DLSS 5, DLSS frame generation from 30 to 60 fps > fullscreen.

DLSS 5 here runs on the finished video, not inside the game. The game still runs at 30 fps on the PS5 and your controller goes through the Remote Play stream, so input feels like a 30 fps game with stream delay. The generated frames make motion smoother on screen; they do not make the game respond faster.

What happens when you press Play:

1. chiaki gets the stream bitrate you picked, is told to wake and connect to your paired PS5 when it starts, and is told what to do when the stream ends (so closing it later does not stop at a question).
2. A few SmoovPlay settings change for this run: its own frame generation off, its stats overlay off, chiaki left visible. SmoovPlay's settings file is backed up first.
3. SmoovPlay starts (on your second graphics card if you have two NVIDIA cards and the option is on) and its Play button is pressed through UI Automation.
4. The app waits for chiaki to wake the PS5 and for the picture. If the PS5 asks for your login passcode and chiaki does not have the right one stored, the chiaki window comes to the front and you type it there. chiaki's Update Console Pin button keeps it for next time.
5. chiaki is minimized and the SmoovPlay window is sized to exactly 1920x1080 inside its frame.
6. Veyra starts with its own private data folder, so your normal Veyra settings stay as they are. The app clicks Start on "Continue last", then double clicks the picture for fullscreen.

Stop ends the stream (and puts the PS5 to sleep if that option is on), closes Veyra, chiaki and SmoovPlay politely, and puts the settings back. Nothing is force closed; if something stays open the app tells you.

With DLSS 5 off, Veyra is not used. SmoovPlay makes the 60 fps itself and runs fullscreen.

## Requirements

- A PS5 with Remote Play already paired inside SmoovPlay's chiaki. Do this once in SmoovPlay before using this app.
- SmoovPlay 0.3.11: https://github.com/smoovplay/smoovplay
- Veyra 2.1.9 NVIDIA portable: https://github.com/Likely7/Veyra-NRVideo
- An NVIDIA RTX graphics card. Tested on RTX 5070 Ti.
- Windows 10 or 11. The app is built on .NET Framework 4.8, which Windows already includes.

Other versions of SmoovPlay or Veyra may work. The app shows a yellow dot next to an untested version and lets you try.

## Setup

1. Install SmoovPlay from its GitHub page and pair your PS5 in it once.
2. Download Veyra 2.1.9 NVIDIA portable from its GitHub releases and unpack it, for example to `%LOCALAPPDATA%\Programs\Veyra\`.
3. Download `GTA6-PS5-Launcher.exe` from this repo's Releases page and run it.
4. Check the Paths section. Both dots should be green. If one is red, use Browse and pick the folder that holds `SmoovPlay.exe` or `veyra_qml_ui.exe`.
5. Press Play. The PS5 can be asleep; chiaki wakes it.

## Settings

- DLSS 5: On uses Veyra. Off skips Veyra and lets SmoovPlay make the 60 fps.
- DLSS 5 quality: Max works at 1440p. Balanced works at 1080p and is lighter on the graphics card.
- Upscaler level: the RTX Video Super Resolution quality in Veyra (Ultra, High, Medium).
- Frame generation to 60 fps: Veyra's DLSS frame generation, 30 fps in, 60 fps out.
- Stream bitrate: 200, 100, 50 or 15 Mbps. chiaki's own slider stops at 100, but the PS5 accepts 200. If the picture breaks up on Wi-Fi, try 100 or 50.
- Stream window on second graphics card: only available with two NVIDIA cards. SmoovPlay runs on card 2 while Veyra uses card 1.
- Put the PS5 to sleep when I stop: on, Stop sends the PS5 to rest mode. Off, the stream ends and the PS5 stays on.

The defaults are the highest quality. Settings are saved in `%APPDATA%\voidharbor\gta6-ps5-launcher\settings.json`.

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
- `%APPDATA%\voidharbor\gta6-ps5-launcher\`: the app's own settings, the two backups, Veyra's private data folder and `last-run.log`.

The app does not include SmoovPlay, Veyra or chiaki-ng. You install those yourself from their own pages.

## Safety

- Download SmoovPlay and Veyra only from their GitHub pages linked above. There is a fake Veyra website that spreads malware.
- This exe is not signed, so Windows SmartScreen warns the first time you run it (More info, then Run anyway). The exe on the Releases page is built by the public GitHub Actions workflow in this repo from this source, and the release lists its SHA-256. You can also build it yourself.
- The app never asks for, reads or stores your PS5 passcode or PSN login. From chiaki's paired console entry it reads only the console's name (for display) and its network address (so chiaki knows which PS5 to wake).

## Command line

These switches are for testing and stay in the release:

- `--selftest` prints what was found (folders, versions, PS5 name, graphics cards, screen scaling) and exits.
- `--overlay-demo` shows the stats overlay for 8 seconds and exits.
- `--veyra-only` starts only the Veyra part against a window titled `SmoovPlay` that is already open, lets it run 15 seconds, prints what Veyra logged, closes Veyra and exits. Takes `--dlss-quality max|balanced`, `--upscaler ultra|high|medium` and `--framegen on|off`.

In PowerShell, add `| Out-Host` so the console waits for the output.

## Building

```
dotnet build -c Release
tests\ChainFile.Tests\bin\Release\net48\ChainFile.Tests.exe
```

The exe lands in `src\GTA6PS5Launcher\bin\Release\net48\GTA6-PS5-Launcher.exe`. It has no NuGet dependencies at run time.

## Known limits

- Tested on one PC: Ryzen 7 9800X3D, two RTX 5070 Ti, 3440x1440 main screen at 100% scaling, Windows 11, PS5 on Wi-Fi.
- First release. Every step has been done by hand on that PC and the Veyra part has been tested through the app, but the whole chain has not yet run end to end through the app.
- Veyra's window has no accessibility support, so the app makes two posted clicks into it: Start on "Continue last", then a double click for fullscreen. They depend on Veyra 2.1.9's layout. If an update moves things, the app says what to click by hand.
- The positions of the settings inside Veyra's chain file were found by changing one option at a time in Veyra 2.1.9. The app refuses to write a chain file with a different layout.
- The PS5 sends a 16:9 picture, so an ultrawide screen shows black bars on the sides.
- Veyra plays its startup music each time it starts.

## Credits

- SmoovPlay: https://github.com/smoovplay/smoovplay
- Veyra: https://github.com/Likely7/Veyra-NRVideo
- chiaki-ng: https://github.com/streetpea/chiaki-ng

## License

MIT, see LICENSE.

Not affiliated with Rockstar Games, Take-Two, Sony or NVIDIA. You need your own PS5 and your own copy of the game.
