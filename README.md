<p align="center">
  <img src="docs/media/logo.png" width="112" alt="The Walnut Desk icon: a sheet of paper with a turned corner on a square of walnut">
</p>

<h1 align="center">Walnut Desk for Windows</h1>

<p align="center">
  <b>Your Windows desktop, as a walnut desk.</b><br>
  Every program's window gets a sheet of paper round it. Fold it away, spread it out, or discard it,<br>
  from a corner that never lies over the program's own buttons.
</p>

<p align="center">
  <a href="LICENSE"><img alt="Licence: MIT" src="https://img.shields.io/badge/licence-MIT-b08d57"></a>
  <img alt="For Windows 11" src="https://img.shields.io/badge/for-Windows%2011-0078d4">
  <img alt="Built with .NET 10" src="https://img.shields.io/badge/.NET-10-512bd4">
  <img alt="Drawn in software, on the processor" src="https://img.shields.io/badge/renderer-software%20(CPU)-6b4a2f">
  <a href="#what-has-been-checked-and-what-has-not"><img alt="Status: test build, not yet run on Windows" src="https://img.shields.io/badge/status-test%20build%2C%20not%20yet%20run%20on%20Windows-c0392b"></a>
</p>

<p align="center">
  <a href="#a-tour">Tour</a> ·
  <a href="#the-paper-corner">Paper corner</a> ·
  <a href="#real-depth">Real depth</a> ·
  <a href="#quick-start">Quick start</a> ·
  <a href="#what-has-been-checked-and-what-has-not">Status</a> ·
  <a href="#credits-and-licence">Credits</a>
</p>

<p align="center">
  <a href="docs/media/tour.mp4"><img src="docs/media/tour.gif" width="820" alt="A tour of the desk: the drawer, the bookshelf, the post box and the control panel come up over a lamp-lit walnut desk, one after another"></a><br>
  <sub>A tour of the desk. Drawn frame by frame by this project's own renderer, <b>not a screen recording</b>; the rise and fade are slowed five times so that they can be seen.
  <a href="docs/media/tour.mp4">Watch it as a video.</a></sub>
</p>

---

## What it is

Walnut Desk is a **companion to the ordinary Windows desktop**. It draws a walnut desk, lit by one warm lamp, *behind* your windows, and puts a sheet of paper round each program's own window.
The programs stay real: the same processes, live content, their own title bars and buttons, normal input and focus. Nothing is a screenshot.

It is an independent Windows port of the idea behind [**DEsk**](https://github.com/fyzugx/DEsk/), the Linux desktop where windows are sheets of paper on a desk. It is not made or endorsed by the
DEsk authors; see [Credits and licence](#credits-and-licence).

<table>
  <tr>
    <td width="33%" valign="top"><b>Paper, not chrome</b><br>A sheet round each window. Drag it by the header, resize it from the edges. A folded corner turns back into <i>Fold</i>, <i>Unfold</i> and <i>Discard</i>.</td>
    <td width="33%" valign="top"><b>Furniture with depth</b><br>The drawer, bookshelf, post box and control panel are real 3D scenes, drawn by a ray-marcher written for this project. No GPU, no game engine, no stock art.</td>
    <td width="33%" valign="top"><b>A guest in your session</b><br>Your own rights, your own explorer, your own taskbar. No network, no telemetry, no administrator, and a way back to the plain desktop that is always there.</td>
  </tr>
</table>

<p align="center">
  <img src="docs/media/desk.jpg" width="820" alt="The empty desk: planked walnut under a warm lamp, with the clock, the control panel, the post box and the book index along the back edge">
</p>

## The furniture

Each piece opens over the desk with a shortcut. All of them are drawn by the program itself, and every name, program and letter in these pictures is made up for the picture; nothing real was read.

<table>
  <tr>
    <td width="50%" valign="top"><a href="docs/media/drawer.jpg"><img src="docs/media/drawer.jpg" alt="The drawer: papers folded away on the desk, and pinned programs"></a><br>
      <b>The drawer</b> · <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>D</kbd><br>Pinned programs, and the papers you have folded away.</td>
    <td width="50%" valign="top"><a href="docs/media/bookshelf.jpg"><img src="docs/media/bookshelf.jpg" alt="The bookshelf: a walnut case with nine binders, one for each kind of program"></a><br>
      <b>The bookshelf</b> · <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>A</kbd><br>Every program from your Start Menu, filed in binders, with an <i>ALL APPS</i> index and search.</td>
  </tr>
  <tr>
    <td width="50%" valign="top"><a href="docs/media/bookshelf-binder.jpg"><img src="docs/media/bookshelf-binder.jpg" alt="A binder opened on the bookshelf, showing four programs on its pages"></a><br>
      <b>A binder, opened</b><br>Programs are never started from a bare name: what you press is what is on the page.</td>
    <td width="50%" valign="top"><a href="docs/media/post-box.jpg"><img src="docs/media/post-box.jpg" alt="The red post box with a list of letters and one of them open"></a><br>
      <b>The post box</b> · <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>N</kbd><br>Letters from the desk itself: reminders, shortcut conflicts, problems.</td>
  </tr>
  <tr>
    <td width="50%" valign="top"><a href="docs/media/control-panel.jpg"><img src="docs/media/control-panel.jpg" alt="The control panel: a load scope, a volume dial, lamp and screen sliders, and four round buttons for lock, sign out, restart and shut down"></a><br>
      <b>The control panel</b> · <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>C</kbd><br>Volume, network, Bluetooth, battery, brightness, the lamp, and Lock, Sign out, Restart and Shut down, each asking first.</td>
    <td width="50%" valign="top"><a href="docs/media/calendar.jpg"><img src="docs/media/calendar.jpg" alt="The calendar: a month of days with events, to-dos and a note for the chosen day"></a><br>
      <b>Calendar</b>, <b>memo pad</b>, <b>clock</b> and <b>settings</b><br>Kept in your own folder. These four are plain paper for now (see <a href="#real-depth">the honest limits under Real depth</a>).</td>
  </tr>
  <tr>
    <td width="50%" valign="top"><a href="docs/media/memo.jpg"><img src="docs/media/memo.jpg" alt="The memo pad with a page list and an empty page ready for writing"></a><br>
      <b>Memo pad</b> · <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>M</kbd><br>A real text editor: selection, undo, clipboard and input-method support.</td>
    <td width="50%" valign="top"><a href="docs/media/settings.jpg"><img src="docs/media/settings.jpg" alt="The settings notebook, open at the Appearance page"></a><br>
      <b>Settings</b><br>A notebook: Appearance, Graphics, Audio, Behaviour, Window integration, Shortcuts, Accessibility, Startup and more.</td>
  </tr>
</table>

## A tour

The film at the top of this page, frame by frame: the desk is empty, <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>D</kbd> brings the drawer, <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>A</kbd> the bookshelf (a binder is opened and put back),
<kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>N</kbd> the post box (two letters are read) and <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>C</kbd> the control panel (Mute is switched on and off). The panels are the
real ones, driven the way the tests drive them; the rise and fade use the desk's own formulas. Where the desk puts each panel is where the film puts it.

## The paper corner

A window's paper has one small thing on it: a **folded corner**. Rest the pointer on it and the paper behind the fold slides out as a strip with three choices printed on it.

<p align="center">
  <a href="docs/media/corner.mp4"><img src="docs/media/corner.gif" width="760" alt="The folded corner of a sheet turning back into a strip with Fold, Unfold and Discard, beside a stand-in window with its own minimise, maximise and close buttons"></a><br>
  <sub>A close-up, three times slower than the desk. The "window" is a plain stand-in, with its own buttons. <a href="docs/media/corner.mp4">Video</a></sub>
</p>

<p align="center">
  <img src="docs/media/paper-corner.jpg" width="820" alt="Four close-ups: the folded corner at rest; the strip slid out above the window's title bar; the strip along the lower right of a window with no room above it; the strip as three pictures on a narrow window">
</p>

| Choice | What it does | What it never does |
| --- | --- | --- |
| **Fold** | Minimises the window. The program keeps running; a folded sheet lies on the desk, or in the drawer | Hides or moves a window by any other means |
| **Unfold** / **Refold** | Maximises the window / puts it back, remembering both sizes | Changes the window's styles |
| **Discard** | Sends the close request that the close button sends. A program that wants to ask about unsaved work still can | Ends a process, or closes anything by force |

**It stays out of the way.** The program's own minimise, maximise and close buttons are the program's, and the corner is placed so that it never lies over them:

* with room above the window, the strip lies in the **header band of the paper** and ends exactly at the window's top edge;
* with no room above (a window against the top of the screen, or maximised), it lies along the window's **lower right**, clear of the band where title-bar buttons live;
* a window too short for either gets no corner at all, and a narrow one gets three small pictures instead of three words.

Only the pixels that are really painted take the pointer, so the paper never steals a click meant for the program. The geometry is tested over many window sizes, positions and screen scales; the behaviour on a real
Windows desktop has not been seen yet (see [the status](#what-has-been-checked-and-what-has-not)).

## Real depth

The furniture is not a picture of furniture. Each piece is a small 3D scene (boxes, rings, drums and printed plates with real materials), lit by a warm lamp and traced by the processor on a background thread (the drawer and the bookcase are made of
the wood you chose in Settings); the panel's buttons, texts and lamps are painted on top. These two views are the **same control panel** seen from a camera at the right and at the left:

<p align="center">
  <img src="docs/media/depth-control.jpg" width="820" alt="The control panel from a camera on the right and from a camera on the left: the wooden posts at its sides, and the ridges on them, show different faces">
</p>

<p align="center">
  <a href="docs/media/depth.mp4"><img src="docs/media/depth.gif" width="760" alt="The control panel and the bookshelf seen from a camera that swings from side to side"></a><br>
  <sub>The camera moves in these pictures; <b>the desk itself draws one fixed view</b>. The film is made only to show that there is something to move round. <a href="docs/media/depth.mp4">Video, with the drawer and the post box too.</a></sub>
</p>

Honest limits: the drawer's slide is a smooth rise and fade of its finished 3D picture, not a 3D drawer travelling in space; the furniture has a lamp of its own, so the lamp settings light the room but not the furniture; the first picture of a piece takes a second or two to draw (until then, and always in
*Compatibility* graphics or with high contrast on, a panel shows its plain flat drawing); and the calendar, memo pad, clock, settings and first-run pages are still flat paper.

## What it does

| | |
| --- | --- |
| **The room** | A walnut desk lit by one warm lamp, with soft shadows, ambient occlusion and contact shadows, drawn by a built-in software ray-marcher and cached. Five graphics levels (Ultra, High, Medium, Low, Compatibility) are chosen from the computer, with a plain fallback for remote sessions. |
| **Paper windows** | A sheet round each program window: drag by the header, resize from the edges, a folded corner with *Fold / Unfold (Refold) / Discard*; the window in front is brighter. No sheet is ever left off every screen. |
| **Drawer** | Pinned programs and folded sheets, kept between runs. |
| **Bookshelf** | Programs from your Start Menu filed in binders (Accessories, Development, Internet, Multimedia, Productivity, System Tools, Utilities, Games, Other) plus the *ALL APPS* index. Nothing else on disk is scanned. |
| **Post box** | Letters from the desk itself. It **cannot** show other programs' Windows notifications: Windows gives an ordinary program no way to read them. |
| **Control panel** | Speaker volume, network, Bluetooth presence, battery, display brightness *where the display allows it* (otherwise it says so), the lamp, and Lock, Sign out, Restart, Shut down with a confirmation each. Nothing is forced. |
| **Calendar, memo pad, clock** | Stored in your own folder. |
| **Sound** (off by default) | Small paper, wood and bell sounds that the program synthesises itself. |
| **Safety nets** | A journal of what the desk has folded, so a crash never leaves a window stuck; crash reports kept locally and never sent; a rescue command that works with no desk running. |

## What it will not do

It runs in your own session, with your own rights. It does **not**

* replace Explorer or the Windows shell, touch the logon screen or install a login manager;
* disable, work around or ask you to turn off any security feature, or ask for administrator rights;
* strip title bars or rewrite the window styles of the programs you run;
* send anything over the network, collect credentials, record the screen or take screenshots of your programs;
* start Windows programs by guessing at a bare name, or end a process that is not its own;
* start with Windows unless you switch that on yourself.

Win+L, Ctrl+Alt+Del and the other keys Windows keeps for itself are never touched.

## Quick start

> [!NOTE]
> There are two ways to get a program to run. Neither has been run on a real Windows machine yet; please read [the status](#what-has-been-checked-and-what-has-not) first.

**The test build** (a zip with a small `WalnutDesk.exe`, made by [`tools/WalnutDesk.Launcher/make-test-build.sh`](tools/WalnutDesk.Launcher/make-test-build.sh) and kept off the repository: attach it to a
GitHub *Release*, or hand it round directly. It needs the free [.NET 10 Runtime for x64](https://dotnet.microsoft.com/download/dotnet/10.0), or `winget install Microsoft.DotNet.Runtime.10`):

1. Unpack **all** of the zip into a folder of your own (not from inside the zip).
2. Open the `WalnutDesk-0.1.0-win-x64-test-build` folder and double-click `WalnutDesk.exe`.
3. Windows may say "Windows protected your PC", because the file is **unsigned** (signing needs a paid certificate). Choose *More info*, then *Run anyway*, only if you trust where you got the zip. If your antivirus
   blocks it instead, leave it blocked. Nothing here needs protection to be turned off.

**From source** (on Windows with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0); none of these scripts has been run yet):

```powershell
powershell -NoProfile -File .\scripts\build.ps1      # restore and build the whole solution (Release)
powershell -NoProfile -File .\scripts\test.ps1       # the test projects
powershell -NoProfile -File .\scripts\run.ps1 -DataDirectory $env:TEMP\desk-trial   # try it without touching your own settings
powershell -NoProfile -File .\scripts\package.ps1    # a self-contained portable zip and a per-user setup zip
```

Installing, the portable version, the command line and where your files live are in [docs/INSTALLATION.md](docs/INSTALLATION.md).

**Getting back to the normal desktop.** Any one of these works at any time: the tray icon's **Quit** (every folded window is put back first); `WalnutDesk.exe --quit`; `WalnutDesk.exe --restore-windows`
(works even if the desk has crashed); the taskbar, which is never covered; or ending the program in Task Manager (the next start brings back anything it had folded: folded windows are only minimised, so they are also in the
taskbar all the time).

## What has been checked, and what has not

This program was written in a Linux workspace with **no Windows machine, no Windows SDK and no display**. So:

* **What ran.** All of the code compiles (as .NET 10, with warnings as errors), and its logic is covered by 1,572 automated tests that run the real program code over a *fake* Windows (fake windows, overlays, tray and
  hotkeys). The room and the panels were drawn to pictures and looked at; every picture on this page is one of them. The numbers are in [docs/TESTING.md](docs/TESTING.md).
* **What never ran.** Every call into the real Windows: the overlay windows, the window-event hooks, the hotkeys, the tray icon, the clipboard and input-method code, sound playback, volume, brightness, power, the installer
  scripts, the GitHub build file, and the EXE launcher of the test build (that one only under Wine, against a stand-in for .NET). They are written from the Windows documentation and **have not been executed even once**: expect to find faults the first time it runs
  on a real PC. [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md) and the log files are there for that.
* The tests use a small offline runner that stands in for xUnit (the package could not be downloaded where this was written). They are written for real xUnit and should run under `dotnet test` on Windows, which has not been tried.
* The room is drawn **in software, by your processor**. There is no GPU path, and the program never claims one.

The full list of what is missing or unproven is in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md#15-verification-matrix) and [docs/WINDOWS_LIMITATIONS.md](docs/WINDOWS_LIMITATIONS.md).

## How it is built

A plain Win32 host written in C# (no WinUI, no WPF, no browser engine, no third-party package). Only one project talks to Windows; everything above it is ordinary code that the tests run against a fake.

```mermaid
flowchart TB
    App["WalnutDesk.App: Main and the Windows host"] --> Desktop
    App --> Interop
    Interop["WalnutDesk.WindowsInterop: the only project that calls Windows (overlays, hooks, hotkeys, tray)"] --> Core
    Desktop["WalnutDesk.Desktop: the desk director, paper frames, window tracking, recovery"] --> Components
    Components["WalnutDesk.Components: panels, widgets, the furniture studio"] --> Rendering
    Rendering["WalnutDesk.Rendering: rasteriser, text, the room tracer, the 3D stage tracer"] --> Core
    Desktop --> Settings["WalnutDesk.Settings"]
    Components --> Settings
    Settings --> Core
    Core["WalnutDesk.Core: contracts, geometry, stores, logging"]
```

The brief this was built from is kept in [docs/brief/MASTER-PROMPT.txt](docs/brief/MASTER-PROMPT.txt). How it works, decision by decision, is in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## About these pictures and videos

Every picture and video here was made by [`tools/make-media.sh`](tools/make-media.sh), which runs this project's own code (the room renderer, the 3D furniture renderer, the panels, the paper-corner painter) and turns the
result into JPEG, GIF and MP4 with ImageMagick and ffmpeg. So, plainly:

* they are **renders, not recordings of a running desk**, and they were made on Linux: nothing in them has been seen on Windows;
* the text is set in DejaVu, because Georgia and Segoe UI are not on the machine that made them (on Windows the program uses those);
* the "windows" in the paper pictures are plain stand-ins; the programs, names and letters in the panels are made up;
* the rise and fade in the tour are slowed five times and the corner is slowed three times; in the depth film the camera moves, which the desk never does.

[`docs/media/social-preview.jpg`](docs/media/social-preview.jpg) is made for GitHub's *social preview* (the picture shown when the repository's link is shared): in the repository, open
*Settings*, then *General*, and upload it under *Social preview*. [`docs/media/logo.png`](docs/media/logo.png) is the program's icon at 256 pixels, with a transparent background.

## Documents

| | |
| --- | --- |
| [docs/INSTALLATION.md](docs/INSTALLATION.md) | Building, installing, portable use, command line, data locations |
| [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md) | What to do when something does not work; where the logs are |
| [docs/WINDOWS_LIMITATIONS.md](docs/WINDOWS_LIMITATIONS.md) | What Windows does not allow, and what the desk does instead |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | How it is built, the decisions behind it, the checklist and the verification matrix |
| [docs/TESTING.md](docs/TESTING.md) | The test areas and which tests cover them; the acceptance walk; the manual checklist |
| [NOTICE.md](NOTICE.md) | Where this comes from, the DEsk credit and licence, third-party licences |
| [assets/README.md](assets/README.md) | Where the pictures, sounds and fonts come from (nothing is borrowed) |

## Credits and licence

**Credit where it is due.** The idea of a desktop that is a physical desk, with paper windows, a drawer, a bookshelf of binders, a post box and a mechanical control panel, is **DEsk's**: [github.com/fyzugx/DEsk](https://github.com/fyzugx/DEsk/),
*Copyright (c) 2026 The DEsk authors*, MIT licence. Walnut Desk for Windows is an independent re-implementation for Windows 11; it is **not** DEsk, and the DEsk authors have not made, reviewed or endorsed it.

DEsk is MIT-licensed. Nothing of DEsk's was copied into this repository (no code, shader, texture, icon, sound or picture; [NOTICE.md](NOTICE.md) says how that was checked, and
[`tools/audit-desk-notice.py`](tools/audit-desk-notice.py) repeats the check), but its licence notice is kept with this project anyway, word for word, in
[**LICENSES/DEsk-MIT.txt**](LICENSES/DEsk-MIT.txt), and it travels in every package the scripts make. Anything taken from DEsk in the future must carry that notice with it.

Walnut Desk for Windows itself is MIT-licensed: see [LICENSE](LICENSE). The name is provisional; it lives in one file, [`Branding.props`](Branding.props).
