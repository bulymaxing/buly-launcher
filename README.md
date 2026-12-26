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
| **F11** | In the game: window or borderless full screen. In BULY: BULY on the full screen |

**STOP** in the BULY window closes the game. Progress you have not saved in the game is lost.

## Good to know

- **Shaders:** every shader the game uses is stored and prepared before the next start. After a driver update use **SYSTEM → Health → Prepare shaders**.
- **Frame generation on RTX 20 and 30** needs [MFG Unlocker](https://github.com/dashdogy/MFG-Unlocker) and is experimental. Choose its DLL in **SYSTEM → Runtimes** and turn on hardware-accelerated GPU scheduling in Windows. It makes the picture smoother, not the controls faster.
- **DualSense speaker:** connect the controller with a USB cable before you start the game. Volume and vibration are in **Game → Controller**.
- **Controls:** **Settings → Controls** sets the keys, the mouse buttons and the controller buttons.
- **Emulator:** BULY tells you when a newer one is out and installs it after a click in **SYSTEM → Health**. **Repair files** in **Runtimes** downloads it again. Saves and shaders stay.
- **Memory:** **Fix it** in **SYSTEM → Health** lets Windows manage the paging file. Windows asks for permission. The old setting is kept in `engine\nhl27-tuner-paging.txt`.
- **DLSS 5** is experimental and needs your own `nvngx_dlssnr.dll`: **SYSTEM → Runtimes → Choose file**.
- **Online play** is not part of BULY. Set **Settings → Game → Start the game with** to Faceoff for it.
- Options marked **test** have not been tried in the game by the emulator's author.

## Privacy

BULY has no accounts and sends nothing about you unless you say yes. It asks once, and you can change the answer in **Settings → Game → Send reports by itself**.

| When | Connects to | What it sends |
|---|---|---|
| At start, and every few hours while open | GitHub | A request for the newest version of BULY and of the emulator package. Turn it off in **Game → Automatic updates** |
| First start and emulator updates, only after you click | GitHub | A request for the emulator package |
| After every game if you said yes, or when you press **Send report** | A small service of BULY on Cloudflare, which passes it to a private Discord channel | A report: game logs, BULY settings, graphics card, processor, memory, Windows version, FPS and stutters |

Before a report is saved or sent, BULY removes your user name, PC name, folders, IP and MAC addresses, e-mail addresses, Windows and device identifiers, keys and webhook addresses found in the logs. You can open the ZIP in `BULY_logs` and check it. As with any website, GitHub and Cloudflare themselves see the IP address you connect from. The service uses it only to stop floods, stores nothing and does not pass it on, so the people who read the reports do not see it. Its source is in [`relay`](relay/src/index.js).

The game and the emulator package are other programs with their own behaviour, this page speaks only for BULY.

## Updates

BULY downloads its own source files from this repository, checks their checksums, builds them on your PC with the compiler that is part of Windows and restarts. It never installs anything while the game runs. You can turn this off in **Settings → Game → Automatic updates** and update by hand with **SYSTEM → Health → Update**.

## Problems

| Problem | What to do |
|---|---|
| The game closes after a few seconds | Files are probably missing in the game folder. **SYSTEM → Health** shows which ones it can tell |
| Stutters after the second match | See **LAST GAME** and **SYSTEM → Logs** |
| F9 or F10 does nothing | BULY has to stay open and the game has to be in front |
| Panels are not visible over the game | Set **Display mode** to Windowed, or in NVIDIA Control Panel set **Vulkan/OpenGL present method** to **Prefer layered on DXGI Swapchain** |
| The game crashes after a change | **Profile → Before my first change**, then **Save** |

Before you post a log anywhere, use a report: **SYSTEM → Health → Send report** also saves the cleaned ZIP in `BULY_logs`. The raw `play_log.txt` is not cleaned, and never share `freeze_*.dmp` files: they hold parts of your PC's memory.

## Build it yourself

Download the source, put it in one folder and run `Build.cmd`. It needs nothing but Windows.

## Uninstall

Uninstall BULY in Windows settings. Your saves stay in the hidden folder `engine` next to where `BULY.exe` was. Delete it when you no longer want them.

## Based on

BULY is based on [Faceoff](https://github.com/MatusRiedl/nhl27-pc-faceoff) by Puck Peak and uses its emulator package, which is downloaded from its own page and is not part of BULY. BULY is a separate project and Faceoff's authors have nothing to do with it, so please report problems here, not to them.

Thanks also to KytyPS5 and its contributors, duy64 for the emulator build and dashdogy for MFG Unlocker. Headings use a modified Archivo by Omnibus-Type under the SIL Open Font License, see `BulyWide-OFL.txt`. BULY itself is under the [MIT license](LICENSE).
