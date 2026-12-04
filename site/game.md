---
title: Install, updates and saves
kicker: Help
lead: How to install the game, keep it up to date, switch between the stable and the test version, and where your saves live.
description: Installing Datacenter Architect, updates, stable and test channel, savegames, options and controls.
---

## Install on Windows

1. Go to the [latest release]({{ site.repo }}/releases/latest) and download `DatacenterArchitect-<version>-Setup.exe`.
2. Run it. It installs for your Windows user only, so it does not ask for administrator rights.
3. Start **Datacenter Architect** from the Start menu.

Requirements: Windows 11 (64-bit) and a graphics card that supports Vulkan. The game runs fully offline; only the update check uses the internet.

## Install on macOS

1. Go to the [latest release]({{ site.repo }}/releases/latest) and download `DatacenterArchitect-<version>-macOS.dmg`.
2. Open the .dmg and drag **Datacenter Architect** onto the **Applications** folder.
3. Open the game once by hand, because it is not signed with an Apple developer certificate yet and macOS blocks it the first time:
   - **macOS 15 Sequoia and newer**: double-click the game, click **Done** in the warning, open **System Settings › Privacy & Security**, scroll down to *"Datacenter Architect" was blocked* and click **Open Anyway**. Confirm with your password or Touch ID.
   - **macOS 12 to 14**: in Finder, <kbd>Control</kbd>-click (or right-click) the game in Applications, choose **Open** and click **Open** again.
4. After that it starts normally from Launchpad or Applications.

Requirements: macOS 12 Monterey or newer, on an Apple Silicon (M1 or later) or Intel Mac. One app runs natively on both. A mouse is easiest; on a trackpad, two-finger scrolling zooms.

> **Updates on a Mac** come from the Info screen too. Keep the game in **Applications** (not in Downloads): the updater replaces the app there and opens the new version. If it cannot (for example when your user may not change Applications), it opens the downloaded zip so you can drag the new version in yourself.

## Install on Linux

1. Go to the [latest release]({{ site.repo }}/releases/latest) and download `DatacenterArchitect-<version>-Linux-x86_64.tar.gz`.
2. Unpack it somewhere in your home folder, for example `~/Games`: `tar -xzf DatacenterArchitect-*-Linux-x86_64.tar.gz -C ~/Games`. You get one folder, `DatacenterArchitect`.
3. Start `DatacenterArchitect.x86_64` in that folder (double-click it, or run `./DatacenterArchitect.x86_64`).
4. Optional: run `./install.sh` in the same folder to put the game in your application menu. `./install.sh --remove` takes it out again.

Requirements: a 64-bit (x86_64) Linux desktop with X11 or Wayland and a Vulkan graphics driver (Mesa 22 or newer for AMD and Intel, or the NVIDIA driver). Tested on Ubuntu 24.04; other current distributions work the same way.

> **Updates on Linux** come from the Info screen too. Keep the game folder somewhere your user may write (like `~/Games`): the updater replaces the folder and starts the new version. If it cannot, it opens the downloaded archive so you can unpack it over the old folder yourself.

## System requirements

These are estimates for 1920×1080; the game has not been measured on every card yet.

| | Minimum (Performance) | Recommended (Quality) | Ultra |
|---|---|---|---|
| Graphics card | Vulkan 1.2, 2 GB: GTX 1050 Ti, RX 560, Intel Iris Xe | 6 GB: GTX 1660 Super, RTX 2060, RX 5600 XT | 8 GB or more: RTX 3060, RX 6700 XT or better (1440p: RTX 3070 / 4060 Ti) |
| Processor | 4 cores (i5-6500, Ryzen 3 1200) | 6 cores (i5-10400, Ryzen 5 3600) | 6–8 cores, recent |
| Memory | 8 GB | 16 GB | 16 GB |
| Mac | Apple M1 | M1 Pro / M2 or newer | M2 Pro / M3 Pro or newer |
| Disk | 1 GB | 1 GB | 1 GB |

Very large campuses (thousands of racks) lean on the processor more than on the graphics card. On a 1440p or 4K screen, **Upscaling (FSR 2)** in Options › Graphics gives a lot of extra speed while the picture stays sharp.

## Updates and channels

Open the **Info** screen (the ⓘ button at the bottom of the left rail, or Info in the main menu). It shows the version you are running and lets you:

- **Check for updates** – the game asks GitHub for the newest release on your channel.
- **Update** – downloads the installer (Windows), the app (macOS) or the game folder (Linux), checks its size and SHA-256 fingerprint, installs it in the background and restarts the game.
- **Switch channel**:
  - **Stable** gets the tested releases (from the `main` branch).
  - **Test** also gets the test builds (from the `test` branch): new features first, sometimes a rough edge.

You can switch back from test to stable at any time; the next update takes you to the newest stable version.

{% include shot.html src="info" nl=true caption="The Info screen: version, update check, install update and the switch between the stable and test channel." %}

## Savegames

- Saves live in `%APPDATA%\Datacenter Architect\saves` on Windows , in `~/Library/Application Support/Datacenter Architect/saves` on macOS and in `~/.local/share/Datacenter Architect/saves` on Linux. Give them any name with **Save** in the game menu (<kbd>Esc</kbd> or ☰ at the bottom of the left rail).
- <kbd>Ctrl</kbd>+<kbd>S</kbd> saves quickly (on a Mac <kbd>Cmd</kbd> works as well as <kbd>Ctrl</kbd> for save, undo and redo).
- **Autosave**: three rotating autosaves, by default every 5 minutes and when you quit. Change how often under Options › Game.
- **Continue** in the main menu loads your latest save.
- A save is a folder with one file for the company and one per campus (`site-1.json` is the head office). Saves from before multiple campuses load as campus 1 and are written as a folder the next time.
- Older saves keep working after an update; new features that would change an old game (like weather effects) stay off for it.

Achievements, your best scenario medals and your weekly challenge results are kept in a profile over all saves. Timelapse pictures are stored per game.

## Options

Options open from the main menu, the pause menu and the gear at the bottom of the left rail. Everything applies straight away.

| Tab | What you can set |
|---|---|
| Display | Window, borderless or fullscreen, resolution (4:3 up to 32:9 and 4K), screen, interface size (75–150%), V-Sync, frame rate limit. <kbd>Alt</kbd>+<kbd>Enter</kbd> or <kbd>F11</kbd> toggles fullscreen |
| Graphics | Performance / Balanced / Quality / Ultra presets, shadows, shadow quality, ambient occlusion, fog, anti-aliasing, edge smoothing (FXAA, TAA, FSR 2), upscaling (FSR 2) and sharpness, lighting quality, reflections, volumetric haze, detail, eye adaptation, grass, blinking LEDs, moving parts, smooth camera, day/night, weather, seasons |
| Audio | Master volume, music, server room, interface; sound effects on or off; mute in the background |
| Game | Language (English or Dutch), autosave interval, mouse sensitivity and inverted look for walking |

## Controls

| Key | Action |
|---|---|
| Right-drag | Rotate the camera |
| Mouse wheel | Zoom |
| <kbd>W</kbd> <kbd>A</kbd> <kbd>S</kbd> <kbd>D</kbd> or middle-drag | Pan |
| <kbd>Q</kbd> / <kbd>E</kbd> | Turn 90° |
| <kbd>R</kbd> | Rotate what you are placing |
| <kbd>T</kbd> | Roofs on or off |
| <kbd>Page Up</kbd> / <kbd>Page Down</kbd> | Floor up or down |
| <kbd>P</kbd> / <kbd>H</kbd> / <kbd>N</kbd> | Power, cooling and network overlay |
| <kbd>B</kbd> | Plan mode |
| <kbd>M</kbd> | Region map |
| <kbd>F</kbd> | Walk around (first person) |
| <kbd>E</kbd> / <kbd>T</kbd> / <kbd>R</kbd> (walking) | Badge in or open a rack / thermal camera / report a failed disk |
| <kbd>F9</kbd> | Photo mode |
| <kbd>F1</kbd> – <kbd>F8</kbd> | Overview, Company, Customers, Infrastructure, Staff, Reputation and research, Growth, Progress |
| <kbd>Space</kbd> | Pause / play |
| <kbd>1</kbd> <kbd>2</kbd> <kbd>3</kbd> <kbd>4</kbd> | Game speed (4 = fastest, a game year in about 15 minutes) |
| <kbd>Ctrl</kbd>+<kbd>Z</kbd> / <kbd>Ctrl</kbd>+<kbd>Y</kbd> | Undo / redo |
| <kbd>Ctrl</kbd>+<kbd>S</kbd> | Quick save |
| <kbd>Ctrl</kbd>+<kbd>1</kbd> … <kbd>Ctrl</kbd>+<kbd>8</kbd> | Show campus 1 to 8 (1 = HQ) |
| <kbd>[</kbd> / <kbd>]</kbd> | Narrower or wider curved road |
| <kbd>Esc</kbd> | Close a screen, cancel, or open the game menu |

## Problems?

Found a bug or have an idea? Open an [issue on GitHub]({{ site.repo }}/issues). Log files are in `%APPDATA%\Datacenter Architect\logs` (Windows) , `~/Library/Application Support/Datacenter Architect/logs` (macOS) or `~/.local/share/Datacenter Architect/logs` (Linux).
