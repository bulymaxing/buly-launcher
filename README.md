# BULY

A launcher that picks the settings for your PC, starts the game, shows FPS and shader progress over it and tells you what caused every stutter.

> BULY contains no game files and does not help you get any. You need your own legally obtained copy of the game. BULY is not affiliated with or endorsed by EA, the NHL, Sony, NVIDIA or any project named below.

![BULY](release/banner.png)

## Install

1. Download `BULY-Setup.exe` from the [latest release](https://github.com/bulymaxing/buly-launcher/releases/latest) and run it.
2. Start BULY. The first time, it offers to download the emulator package from its official page and checks it.
3. Press **PLAY** and pick your game folder, the one with `eboot.bin`.

You will see only `BULY.exe` in the folder, everything else is in the hidden folder `engine`. If you already have the package on the same drive, the installer moves it there together with your saves and shaders. Old shortcuts to it stop working.

Windows may warn about an unknown app, because the installer is not signed: **More info → Run anyway**. You can also build BULY yourself, see below.

**The first match stutters.** The emulator has to build every shader once. Play one full match without skipping cutscenes, then start the game again.

## Profiles

| Profile | For whom |
|---|---|
| **Recommended** | Picked for your graphics card, memory and monitor. After one full game it learns from your real FPS and from what held it back |
| **Smooth** | Lowest delay. 1080p, DLSS Balanced, 60 fps, lighter reflections and shadows |
| **Max FPS** | When Smooth can't hold 60 fps. DLSS Performance, softer picture |
| **Quality** | When the graphics card has power to spare |

**Profile → Before my first change** brings the original settings back.

## In the game

| Key | What it does |
|---|---|
| **F9** | FPS counter: small, full, off |
| **F10** | Settings over the game. F10 or Esc closes them |
| **F11** | Window or borderless full screen |

**STOP** in the BULY window closes the game. Progress you have not saved in the game is lost.

## Good to know

- **Shaders:** every shader the game uses is stored and prepared before the next start. After a driver update use **SYSTEM → Health → Prepare shaders**.
- **Frame generation on RTX 20 and 30** needs [MFG Unlocker](https://github.com/dashdogy/MFG-Unlocker) and is experimental. Choose its DLL in **SYSTEM → Runtimes** and turn on hardware-accelerated GPU scheduling in Windows. It makes the picture smoother, not the controls faster.
- **DualSense speaker:** connect the controller with a USB cable before you start the game. Volume and vibration are in **Game → Controller**.
- **Online play and controls** are set in the Faceoff window: **SYSTEM → Health → Open Faceoff**.
- Options marked **test** have not been tried in the game by the emulator's author.

## Privacy

BULY has no telemetry, no accounts and no server of its own.

| When | Connects to | What it sends |
|---|---|---|
| At start, and every few hours while open | GitHub | A request for the newest version. Turn it off in **Game → Automatic updates** |
| First start, only after you click | GitHub | A request for the emulator package |
| Only if you set a Discord webhook yourself | Discord | A report: game logs, BULY settings, graphics card, processor, memory, Windows version, FPS and stutters |

Before a report is saved or sent, BULY removes your user name, PC name, folders, IP and MAC addresses, e-mail addresses, Windows and device identifiers, keys and webhook addresses. You can open the ZIP in `BULY_logs` and check it. As with any website, GitHub and Discord themselves see the IP address you connect from. The people who read your reports do not.

Your webhook is stored encrypted by Windows, only your account on your PC can read it. The game and the emulator package are other programs with their own behaviour, this page speaks only for BULY.

## Updates

BULY downloads its own source files from this repository, checks their checksums, builds them on your PC with the compiler that is part of Windows and restarts. It never installs anything while the game runs.

## Problems

| Problem | What to do |
|---|---|
| The game closes after a few seconds | Files are probably missing in the game folder. Open Faceoff from **SYSTEM → Health**, it checks them |
| Stutters after the second match | See **LAST GAME** and **SYSTEM → Logs** |
| F9 or F10 does nothing | BULY has to stay open and the game has to be in front |
| Panels are not visible over the game | Set **Display mode** to Windowed, or in NVIDIA Control Panel set **Vulkan/OpenGL present method** to **Prefer layered on DXGI Swapchain** |
| The game crashes after a change | **Profile → Before my first change**, then **Save** |

Before you post a log anywhere, use **Make a report**. The raw `play_log.txt` is not cleaned, and never share `freeze_*.dmp` files: they hold parts of your PC's memory.

## Build it yourself

Download the source, put it in one folder and run `Build.cmd`. It needs nothing but Windows.

## Uninstall

Uninstall BULY in Windows settings. Your saves stay in the hidden folder `engine` next to where `BULY.exe` was. Delete it when you no longer want them.

## Based on

BULY is based on [Faceoff](https://github.com/MatusRiedl/nhl27-pc-faceoff) by Puck Peak and uses its emulator package, which is downloaded from its own page and is not part of BULY. BULY is a separate project and Faceoff's authors have nothing to do with it, so please report problems here, not to them.

Thanks also to KytyPS5 and its contributors, duy64 for the emulator build and dashdogy for MFG Unlocker. Headings use a modified Archivo by Omnibus-Type under the SIL Open Font License, see `BulyWide-OFL.txt`. BULY itself is under the [MIT license](LICENSE).
