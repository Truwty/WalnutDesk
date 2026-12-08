# Architecture of Walnut Desk for Windows

> **Read this first.** This program was written and compiled on a Linux machine with no access to
> Windows. Every line that talks to Windows (overlay windows, window events, hotkeys, the tray icon,
> audio, power, the installer scripts, the launcher of the test build) has **been compiled but never run** (the launcher only under Wine, against a stand-in for .NET). Everything that does not
> need Windows (the logic, the drawing, the panels, the stores) has been run, under a small
> stand-in for the xUnit runner, against a fake Windows. The exact list of what ran and what did not
> is in the [verification matrix](#verification-matrix) below. Please read it before trusting
> anything on this page that sounds finished.

Walnut Desk for Windows is an independent port, for Windows 11, of the idea behind the Linux desktop
[DEsk](https://github.com/fyzugx/DEsk/) (MIT). It is not made or endorsed by the DEsk authors. See
[`NOTICE.md`](../NOTICE.md). The product name is provisional and lives in one file,
[`Branding.props`](../Branding.props); code reads it through `WalnutDesk.Core.Branding`.

The original brief this was built from is kept in [`docs/brief/MASTER-PROMPT.txt`](brief/MASTER-PROMPT.txt).

---

## Contents

1. [What it is, and what it deliberately is not](#1-what-it-is-and-what-it-deliberately-is-not)
2. [Solution layout](#2-solution-layout)
3. [How a run goes](#3-how-a-run-goes)
4. [The platform seam](#4-the-platform-seam)
5. [Real windows and their paper](#5-real-windows-and-their-paper)
6. [The room and how it is drawn](#6-the-room-and-how-it-is-drawn)
7. [Furniture, panels and the interface toolkit](#7-furniture-panels-and-the-interface-toolkit)
8. [Data on disk](#8-data-on-disk)
9. [Threads, time and wake-ups](#9-threads-time-and-wake-ups)
10. [Safety and recovery](#10-safety-and-recovery)
11. [Security and privacy rules, and how each is met](#11-security-and-privacy-rules-and-how-each-is-met)
12. [The Windows functions the program calls](#12-the-windows-functions-the-program-calls)
13. [Decisions (ADRs)](#13-decisions-adrs)
14. [Implementation checklist](#14-implementation-checklist)
15. [Verification matrix](#verification-matrix)
16. [Differences from upstream DEsk](#16-differences-from-upstream-desk)
17. [Known gaps](#17-known-gaps)

---

## 1. What it is, and what it deliberately is not

It is an **ordinary program that runs in the person's own Windows session**, under the person's own
rights. It draws a walnut desk, lit by one lamp, *behind* the normal windows, and puts a sheet of
paper around each program's real window. The windows stay real: they are the programs' own
windows, with live content, real input and real focus. The person can bring the desk forward, put it
away, or quit it at any moment without signing out.

It is **not**:

- a replacement for `explorer.exe`, a logon shell or a login manager (it never touches any of them);
- something that needs Windows security switched off or the program run as administrator
  (its manifest says `asInvoker`, and it never asks for more rights);
- a program that changes other programs' title bars or window styles. It reads their state, and
  asks them to minimise, restore, maximise or close (the requests a person's own clicks would
  send), starts Windows' own move and resize on them, brings them forward, and moves one back onto
  a screen if it is entirely off every screen;
- a screen recorder: it never copies another program's pixels. A folded window is shown as a **card
  with the program's name** on it, not as a picture of the window.

If anything goes wrong, the ordinary Windows desktop is still there underneath and is the way out.
Section 10 lists every other way back.

---

## 2. Solution layout

Thirteen projects in `WalnutDesk.sln` (the seven program projects, four test projects and two tools), and
two more tools that are built on their own: the offline test runner (a .NET project) and the launcher (C, not
a .NET project at all). The seven program projects hold about 32,800 lines in 145 files; the test projects
hold about 26,700 more.

| Project | Target | Depends on | What is in it |
| --- | --- | --- | --- |
| `src/WalnutDesk.Core` | `net10.0` | nothing | The contracts (`IDeskPlatform`, `IWindowSystem`, `IOverlay` and friends), geometry, animation, hotkey rules, logging, atomic files, the data stores (drawer, memo, calendar, post box), the window model and filter, the quality table, PNG/ICO encoders |
| `src/WalnutDesk.Settings` | `net10.0` | Core | The settings model (14 sections), its JSON form, validation, and the store that keeps it on disk |
| `src/WalnutDesk.Rendering` | `net10.0` | Core | The software renderer: rasteriser, paths, strokes, blur; a TrueType reader and text renderer written for this project; procedural wood; the room scene and its ray tracer; the furniture stage (a perspective tracer for solid objects, and the drawer, bookcase, post box and console built for it); the program icon |
| `src/WalnutDesk.Components` | `net10.0` | Core, Rendering, Settings | The interface toolkit (widgets, lists, text boxes, a text editor with IME support), every panel (drawer, bookshelf, post box, control panel, calendar, memo, clock, settings notebook, first-run), the studio that draws the 3D furniture in the background, the program catalogue, and the synthesised sounds |
| `src/WalnutDesk.Desktop` | `net10.0` | Core, Settings, Rendering, Components | The logic that puts it together: `DeskDirector`, one `DeskSurface` per monitor, the paper-window layer, window tracking, the recovery journal, the room service and cache, startup, single-instance and the command pipe |
| `src/WalnutDesk.WindowsInterop` | `net10.0-windows` | **Core only** | The Windows implementation of the contracts. The only project that calls Windows |
| `src/WalnutDesk.App` | `net10.0-windows` (WinExe) | all of the above | 70 lines: `Main` and the Windows host. Everything it decides is in `ProgramMain` (in Desktop), which is tested without Windows |
| `tests/WalnutDesk.Core.Tests` | `net10.0` | libraries | Stores, settings, the interface toolkit, every panel, the 3D furniture and the studio that draws it, the editor, sounds, packaging-script checks, the checks on the documents |
| `tests/WalnutDesk.Integration.Tests` | `net10.0` | libraries | The whole desk run against a fake Windows: director, paper windows, registry, startup, recovery, the 3D furniture as the desk wires it, acceptance |
| `tests/WalnutDesk.WindowsInterop.Tests` | `net10.0-windows` | WindowsInterop | Structure layouts against the SDK headers; the pure parts of program discovery |
| `tests/WalnutDesk.TestSupport` | `net10.0` | the five libraries (not WindowsInterop) | The fake Windows (`FakePlatform`, `FakeWindowSystem`, `FakeOverlayFactory`, `FakeScheduler`, …) |
| `tools/OfflineTestRunner` | `net10.0` | all six libraries | A small stand-in for the xUnit runner, used where NuGet is not reachable (see [TESTING.md](TESTING.md)) |
| `tools/WalnutDesk.Preview` | `net10.0` | libraries | Draws the room, a paper window, panels, the furniture and the icon to PNG files, and the clips for the README, so the drawing can be looked at without Windows |
| `tools/AcceptanceApp` | `net10.0-windows` (WinExe) | none | A tiny disposable window used by `scripts\acceptance.ps1` as the "real application" to fold and discard |
| `tools/WalnutDesk.Launcher` | C (MinGW-w64), not in the solution | none | `launcher.c`, the stand-in for Microsoft's launcher that makes `WalnutDesk.exe` in the Linux-made test build (ADR 15); the scripts that build it, try it under Wine and pack the test build; the note that goes in that zip |

Two rules keep the layers honest, and the project references enforce them:

- **Nothing above `WindowsInterop` can call Windows**, because only `App` references it. The
  program's logic talks to Windows through the interfaces in `Core/Windows/PlatformContracts.cs`.
- **`WindowsInterop` knows nothing about the desk.** It references Core only (for the contracts and
  the pixel type). It does not know what a drawer or a post box is.

---

## 3. How a run goes

```
Main (App/Program.cs, STA thread)
  └─ ProgramMain.Run(args, host)                    Desktop/Startup/ProgramMain.cs
       ├─ parse the command line                    StartupArguments        (a closed list of switches; nothing is ever run from it)
       ├─ --version / --help                        printed to the console it was started from, else a dialog
       ├─ --restore-windows                         works even when the desk will not start (reads the journal)
       ├─ one desk per Windows session              SingleInstance: Local\<InstanceName>.s<sessionId> mutex
       │     └─ a second copy sends its command over a pipe and ends      CommandPipe (current user only)
       ├─ open the log, watch for crashes           FileLog, CrashReport
       └─ DeskDirector.Start()                      the one place everything is wired together
            ├─ load settings, drawer, memo, calendar, post box   (damaged files are kept aside, never deleted)
            ├─ read the recovery journal            (a run that did not end cleanly is noticed)
            ├─ one DeskSurface per monitor          (the room picture comes from RoomService, from cache if it can)
            ├─ the tray icon, the five key chords
            ├─ track windows (WinEvent hooks)       WindowRegistry → PaperShell → PaperFrames
            └─ platform.Run()                       the message loop, until Quit
```

The desk is in one of three states (`DeskPresence`): **Forward** (in front of everything, to look
at the desk and use what is on it; it takes the keyboard), **Behind** (the usual state: directly
above the wallpaper and below every program's window, with paper round the windows), and **Away**
(no desk and no paper; Windows looks as it always does, and only the tray icon and the chords
remain). Escape, the tray icon, the `Ctrl+Alt+…` chords and the command line move between them.

---

## 4. The platform seam

`IDeskPlatform` (in `Core/Windows/PlatformContracts.cs`) is everything the program needs from Windows,
behind one door:

| Part | What it does |
| --- | --- |
| `IScheduler` | Runs work on the interface thread now or later (animation steps, timers, debounces) |
| `IWindowSystem` | Lists top-level windows, reports changes as events, and carries out minimise / restore / maximise / close / activate / move for one window |
| `IOverlayFactory` / `IOverlay` | The desk's own windows: a picture with transparency, pointer, key and text input, a place in the stacking order |
| `IHotkeyService` | Registers key chords with Windows and reports which were taken |
| `ITrayIcon` | The notification-area icon and its menu |
| `ISystemControls` | Volume, network, Bluetooth, brightness, battery, load, power actions, and a fixed list of Windows Settings pages |
| `IAppSource` | The Start Menu: finding programs, starting one, loading its icon, watching for changes |
| `IClipboard`, `IDialogs`, `ISoundPlayer`, `IStartupRegistration` | Small services |

The real implementation is `WalnutDesk.WindowsInterop.Win32.Win32Platform`. The tests use
`FakePlatform`, which has no screen at all and records every command given to it. That is why the
whole desk can be exercised, including a window being folded, unfolded and discarded, on a machine
that is not Windows. It is also the main limit of what has been shown to work: **the fake behaves
the way I believe Windows behaves.** Where Windows behaves differently, the fake hides it.

---

## 5. Real windows and their paper

### What is tracked

`Win32WindowSystem` enumerates top-level windows once (`EnumWindows`) and after that listens to
Windows' own event hooks (`SetWinEventHook`: create, destroy, show, hide, reorder, move and size,
minimise start and end, foreground, name change, cloak, uncloak). The hooks are *out of context*
(`WINEVENT_OUTOFCONTEXT`), so **nothing is injected into any other program**, and they skip this
program's own windows. **There is no polling loop.** Location changes, which a window being dragged
reports for every pixel, are gathered and passed on about 8 ms later, once per window.

`WindowRegistry` keeps one record per tracked window. A handle that Windows has reused for another
program is a *new* window (the process id and thread id are compared), and a command for a handle
that has gone answers `Gone` instead of acting on whatever now owns the number.

### Which windows get paper

`WindowFilter.Reject` names the reason a window is not wanted; `null` means it gets paper:

`no-handle`, `own` (this program's own windows), `shell` (taskbar, desktop, search, Start, …),
`child`, `elevated` (a program running with more rights than this one), `tool`, `noactivate`,
`owned` (dialogs belonging to another window), `cloaked`, `click-through`, `hidden`, `no-caption`
(a window with no title bar is left entirely alone), `tiny` (under 120 × 60), `untitled`,
`fullscreen`.

On top of that, a window opened out to fill the screen has **no paper round it, only a small folded
corner at its lower right** so it can be refolded; with "Paper on maximised windows" turned off it is
left completely alone. The person can also list programs that get no paper at all; these are matched
on the program's file name.

### What the paper is

Two small overlays per window (`PaperFrame`):

- a **sheet** placed *directly below* the program's window in the stacking order, drawn only
  around it (a header strip 26 device-independent pixels high above the window, and margins at the
  sides and below, all scaled to the monitor's DPI), so the window itself is never covered;
- a small **corner** overlay placed directly above the window. At rest it is a folded corner of
  paper, 22 device-independent pixels across. When the pointer rests on it, it grows into a **strip of
  paper** with **Fold**, **Unfold / Refold** and **Discard** printed on it side by side.

**The corner never lies over the program's own title bar or its buttons.** `PaperLayout` decides where
the strip goes (`CornerPlacement`), and it is a pure function of the window, the monitor's work areas
and the scale:

| Placement | When | Where |
| --- | --- | --- |
| `Header` | There is room for the whole strip on a work area above the window | In the header band of the sheet, ending **exactly at the window's top edge**; the picture is cut off there, so it cannot touch the program |
| `Lower` | A maximised window, or one with no room above it (put against the top of the screen) | Along the window's **lower right, inside it**, kept on the screen and clear of a guard band below the window's top edge (56 device-independent pixels, which is where every program keeps its own caption buttons) |
| `None` | The window is too short to carry the strip without covering its caption | No corner is drawn at all; such a window keeps its sheet, and the program's own minimise, maximise and close buttons are its only controls |

A narrow window gets a strip of three icon-only slots (32 px each) instead of three labelled ones
(92 px each). Only the pixels that are actually painted take the pointer (`OverlayInput.Drawn`), so
the folded corner at rest steals nothing but its own small triangle.

Both are layered windows whose transparent parts let the pointer through to whatever is
underneath, so the program's window is never in the way of its own paper, nor the paper in the way
of the program. Dragging the sheet's header or an edge starts Windows' **own** move or resize on the
program's window (`WM_NCLBUTTONDOWN`), so snapping, DPI and multi-monitor behaviour are Windows'.
When the pointer first rests on a corner, the corner overlay is put back directly above the window
(`Restack`, once per visit), in case the program was raised since.

### The three actions

| Label | What it does | What it never does |
| --- | --- | --- |
| **Fold** | `SC_MINIMIZE` on the window; a card with the program's name appears on the desk | Hide or move the window by any other means |
| **Unfold** / **Refold** | `SC_MAXIMIZE` / `SC_RESTORE` | Change the window's styles |
| **Discard** | `WM_CLOSE`: the same request the window's close button sends. The program may refuse or ask about unsaved work; if it does, the sheet shows that it was asked and nothing else happens | Kill a process, or close anything by force |

Clicking a card on the desk restores the window and brings it to the front. A window that was
folded while maximised comes back maximised. A window that opens or is restored entirely off every
screen is moved back onto one, so no sheet is ever lost off-screen.

### Stacking

`ZOrder` places each overlay with `SetWindowPos`, which puts a window directly *below* another, so
"directly above Y" is expressed as "directly below whatever is above Y". The desk surface sits
directly above the desktop window (`Progman`), under every program. Panels (drawer, shelf, …) are
placed at the top while they are open.

### What happens to windows when the desk ends

Every window the desk folded is restored (`Quit`, `Dispose`, a crash, `--restore-windows`), in the
order it was folded. A window **the person** minimised is never touched. The list of what the desk
has folded is kept in a journal on disk while the desk runs (section 10).

---

## 6. The room and how it is drawn

**The room is drawn by the processor, not the graphics card.** There is no Direct3D, no GPU and no
ray-tracing hardware anywhere in this project, and the program never claims otherwise. This was a
deliberate choice (ADR 3): it works on any computer and in a remote session, and it cannot be
broken by a driver. The cost is that the room is a *picture drawn once and kept*, not a scene
re-rendered every frame.

The room is one picture seen from above, so what stands on it is the *front of a thing*. The four pieces that
**open** (the drawer, the bookcase, the post box and the Control Panel) are therefore drawn a second time, as
solid objects with depth, by a separate renderer on the same principles: see
[The furniture stage](#the-furniture-stage) at the end of this section, and ADR 17.

### The pipeline

1. **`RoomView`** maps the screen to the desk with an oblique parallel projection (the desk seen from
   above, slightly sheared) at a pixel-per-centimetre scale chosen for the screen.
2. **`RoomScene`** builds the furniture as signed-distance shapes: the desk, the console with its
   lit display and four buttons, the Control Panel, the post box, the ALL APPS plate, the drawer
   front and handle, the notebook.
3. **`RoomTracer`** follows a sight line through every pixel (in parallel, with antialiasing at the
   levels that have it), finds the surface, and lights it with one warm lamp: soft shadows found by
   marching toward the lamp, ambient occlusion (the darkened corners where things meet the desk
   and each other), and a faint fill light. There is no separate contact-shadow pass; the occlusion
   does that job. Alongside the picture it writes a **map of which object is under every pixel**,
   which is how the desk knows what the pointer is over.
4. **`WoodMaterial`** makes the walnut by rule, not from a picture: planks of slightly different
   width and tone, growth rings bent by slow waves, fine pores along the grain, an occasional knot,
   the seams between planks, and the marks of use (cup rings, scratches, worn places). No texture
   file is shipped (`assets/README.md`).
5. **`RoomService`** does this on **one background thread, one picture at a time**. When there is
   nothing yet to show it draws a coarse **draft** first and the real picture after; only the newest
   request is ever shown; a request that arrives while one is being drawn replaces it; and a change
   to something already on screen waits for the person to stop adjusting.
6. **`RoomCache`** keeps drawn rooms on disk (picture, object map, positions). A cache file that is
   cut short, from another version or the wrong size is ignored and removed, and the room is
   drawn again. So most starts draw nothing at all. The cache lives in `cache\room`; deleting it
   costs nothing.
7. `DeskSurface` (one per monitor, a layer over that monitor's work area) shows the picture with
   the live parts on top: the console clock, the folded cards, and a label for what the pointer is
   over. It draws only when something changed, and no more often than the quality level allows,
   and hands the result to the monitor's desk overlay whole.

### Quality

`QualityProfile` has five levels: **Ultra, High, Medium, Low, Compatibility**. A level sets the
size the room is drawn at (`RoomScale`), the shadow samples, whether shadows are soft, the wood
detail, paper fibres, vignette, whether things animate, and a ceiling of frames per second.

On **Auto**, `QualityProfile.Choose` looks at the logical processors, the memory the runtime may use,
the biggest screen's pixel count and whether this is a remote session:

| Machine | Level |
| --- | --- |
| Remote desktop session | Compatibility |
| ≤ 2 processors, or < 3.5 GB | Low |
| ≤ 4 processors, or < 6 GB | Medium |
| ≥ 12 processors and ≥ 15 GB and a screen no bigger than 3840 × 2160 | Ultra |
| anything else | High |

Then `QualityGovernor` **watches itself**: a picture that takes far too long means the choice was
too ambitious, so it steps down one level and says so. It never steps below Low by itself, and
never steps back up in the same run. A level the person picks by hand is always kept. The
Diagnostics page of the settings notebook shows the level, why, and the time the last picture took.

If a picture **cannot be drawn at all** (for example, out of memory on a huge screen), the failure
is logged, one letter titled "could not draw the room" is put in the post box, and the screen
shows plain dark wood. The desk and its windows keep working.

### The camera

`CameraRig` is a **zoom** over the same picture: at rest the whole picture fills the screen, and to
look at a piece of furniture (the console, the Control Panel, the post box, the drawer, …) the view
moves in toward it (1.22 times by default) and back again afterwards. A new movement starts from
wherever the last had got to; with motion switched off the view simply jumps. It is **not** a free
3D camera (section 16). (The pieces that open are drawn with a camera of their own, in perspective but
fixed: see [The furniture stage](#the-furniture-stage).)

### Motion

All motion goes through one `Animator` / `AnimationDriver`: time-based, reversible, cancelable,
and subject to the person's **Reduce motion** setting (also followed from Windows' own animation
setting). While nothing animates, nothing is scheduled.

### The furniture stage

The room is one still seen from above; a piece that **opens** is a different matter, because the person looks at it
closely and works its controls. So the four pieces with their own panel (the **drawer**, the **bookcase**, the **post box**
and the **Control Panel**) are drawn a second time, as solid objects with depth, by a second renderer written for the
purpose: `Rendering/Stage` (the tracer and the four pieces) and `Components/Furniture` (the part that draws them in the
background). It is the same kind of renderer as the room's, **on the processor, not the graphics card**, and it is
used only where a panel stands on a piece of furniture. The calendar, the memo pad, the clock, the settings notebook and
the welcome sheet are still flat drawings (section 17).

How a piece gets from a panel to the screen:

1. **The panel lays itself out first**, as every panel does, in pixels, for the screen's size, scale and text size. That
   layout is turned into a **plan** (`DrawerPlan`, `BookcasePlan`, `PostBoxPlan`, `ControlPanelPlan`): rectangles for
   the parts, and a `Signature()` that names everything the picture depends on, so that two plans with the same
   signature give the same picture.
2. **A scene is built round the plan** (`DrawerSet`, `BookcaseSet`, `PostBoxSet`, `ControlPanelSet`) out of solid bodies
   (boxes with rounded edges, drums, rings, spheres, openings carved out of them) in materials (walnut, ribbed
   walnut, brushed and black metal, brass, enamel, felt, cloth, glass, paper, plastic), each at a depth in front of or
   behind the face. The front of each part is placed so that it **lands exactly on the rectangle its widget has**, so
   the button that is drawn is where the button is. This is what `FurnitureKit` does for every piece.
3. **`StageTracer` draws the scene.** A sight line from one eye through every pixel is walked through the shapes (sphere
   tracing, in parallel); what it meets is lit by one warm lamp with soft shadows, a gentle fill from the front, the
   glow of the room and a darkening wherever two parts meet; metals mirror a made-up room; glass lets the line go on.
   The eye is above and in front of the piece with its lens **shifted**, as on a view camera, so that the face of the
   piece stays square and upright lines stay upright: whatever stands out from the face is larger and moves against
   it as the eye moves, and whatever sinks behind it is smaller. That is the depth in the picture (the pictures in the
   README that show one piece from two eyes are made with `StageScene.Viewed`). The result has a see-through
   background, carries the soft shadow of the piece on the desk, and comes with a map of which body is under every
   pixel (used by the tests and by the tool that makes the pictures; the running program does not use it, because the
   widgets do their own pointer work).
4. **`FurnitureStudio`**, one for the whole desk, draws on **one background thread** (below normal priority, leaving
   a processor free), keeps the newest pictures (ten by default), draws the piece being looked at before one being
   got ready in advance, drops a drawing that is no longer wanted when its panel is resized, does not draw
   twice what it has already drawn, and **never tries again** at what failed (it is logged and counted, and the panel
   stays on its flat drawing). When a picture is ready it says so on the interface thread, and the panel paints again.
5. **The panel** asks the studio for its picture under the key `<width>x<height>@<scale>|<plan signature>`. Until it has
   one the panel paints **its own flat drawing**, which is complete and works, so opening a panel is never held up.
   When the picture is there the panel lays it over its whole area, paints its live parts (text, values, focus
   rings, the needle of the dial, the glow of a key under the pointer) on top of it, and tells the desk that it
   carries its own shadow, so the desk does not put the rectangle of shadow under it that it puts under a flat panel.
6. **Warm-up.** Three seconds after start the desk draws the four pieces at the sizes it will open them at, one at a
   time, 400 ms apart, for the primary monitor, so that the first opening of each finds its picture waiting. It does
   not do this at the **Low** or **Compatibility** graphics levels, and it waits (trying again every two
   seconds) while a panel is open or something is moving. Each panel first reads the state of the computer it will
   show (`Prepare`), so the picture drawn in advance is the picture the opening needs: without that the Control
   Panel's picture was drawn for one layout and the opened panel needed another.

**When there is no 3D picture.** At the **Compatibility** graphics level (also what Auto picks for a remote session); in Windows
**high contrast**; for the few seconds before a piece's first picture is ready (if the warm-up has not already made it);
for a piece that could not be drawn; and in the automated tests, which use a studio only where a test is about it. The
panel then shows its flat drawing. The Diagnostics page of the settings says which of these applies, how many
pictures have been drawn and how long the last took.

**What it costs.** Drawn once for each size and layout and then kept, so the cost is a few seconds of one
processor's time in the background, not a cost per frame. Measured with a Release build on a Linux machine with two
processors: drawer about 1.3 s, bookcase about 2.0 s, post box about 0.7 s, Control Panel about 1.5 s. A Windows
computer may be quicker or slower, and these are numbers to compare yours against, not promises.

**What it follows, and what it does not.** The drawer and the bookcase are made of **the wood chosen in Settings** (wood
tone, grain and seed, `WoodFinish`), as the flat drawings of the same panels are, so with another choice the next
opening draws them again in that wood; the post box (enamel and brass) and the console (ribbed wood cheeks, metal,
glass) have no such wood and are not drawn again for it. The **lamp settings** (intensity, warmth, side, ambient light,
softness of shadows) drive the room only: each piece has a lamp of its own, fixed. The drawer's slide (it comes out
of the desk) is a smooth rise and fade of its finished picture, not a three-dimensional drawer travelling through
space; there is no free camera.

---

## 7. Furniture, panels and the interface toolkit

The room picture is the desk. **Everything that opens from it is a panel** drawn by the program's
own interface toolkit into its own overlay (and four of them, the drawer, the bookshelf, the post box and the
Control Panel, stand on 3D furniture: see [The furniture stage](#the-furniture-stage)):

| Opens from | Panel |
| --- | --- |
| the drawer handle | **Drawer**: the programs the person pinned (reorder, unpin, launch) and the windows folded onto the desk (unfold one, or all) |
| the ALL APPS plate | **Bookshelf**: nine binders (Accessories, Development, Internet, Multimedia, Productivity, System Tools, Utilities, Games, Other) and an alphabetical index; search; anything unfiled goes in Other |
| the post box | **Post box**: letters from this program only |
| the Control Panel | **Control Panel**: volume and mute, network, Bluetooth, brightness, the lamp, Lock / Sign out / Restart / Shut down |
| the DAY button | **Calendar**: month grid, events, things to do, a note for any day, reminders, iCalendar export |
| the MEMO button | **Memo pad**: pages, saved a moment after the last keystroke |
| the CLOCK button | **Clock**: digital and analogue |
| the POWER button | The **Control Panel**, at its power keys (Lock, Sign out, Restart, Shut down) |
| the notebook | **Settings**: a notebook with 14 pages |
| the first start | **First-run**: a short welcome, once |

`Components/Ui` is a small retained-mode toolkit written for this project (labels, buttons,
sliders, toggles, lists, month grid, scroller, confirm sheet, a text box on top of `TextEditor`).
`TextEditor` has selection, undo and redo, clipboard, wrapping, and **IME composition**
(`WM_IME_*` → `CompositionEvent`), which is meant to let text in Chinese, Japanese or Korean be
typed. (IME composition has been tested only against a fake; no real input method has been used.)

Panels are laid out for the screen's size, scale, the person's **text size** and **high contrast**;
tests check that nothing overlaps or leaves the panel across sizes, scales and text sizes.
`Tab`, `Shift+Tab` and `Escape` move through and out of every panel, and keyboard focus rings can be
turned on.

**Accessibility, honestly:** panels announce what they are doing to the log, but there is **no UI
Automation provider**, so a screen reader will not read the desk. That is a real gap (section 17).

### The Settings notebook

Fourteen pages: Appearance, Graphics, Audio, Behaviour, Window integration, Keyboard shortcuts,
Applications, Drawer, Notifications, Calendar and notes, Accessibility, Startup, Diagnostics, About.
Changes apply at once and are written to `settings.json`.

Default chords: `Ctrl+Alt+D` drawer, `Ctrl+Alt+A` bookshelf, `Ctrl+Alt+N` post box,
`Ctrl+Alt+C` Control Panel, `Ctrl+Alt+M` memo. A chord another program holds is left alone and the
person is told once; a chord that would take over ordinary typing (a single modifier, or Shift
alone) is refused with the reason; two pieces of furniture cannot share a chord. **Win+L and
Ctrl+Alt+Delete are never touched.**

---

## 8. Data on disk

Everything is under `%LOCALAPPDATA%\WalnutDesk\` unless `portable.flag` sits next to the program
(then `<program folder>\WalnutDeskData\`) or `--data <folder>` is given:

| Folder | Holds |
| --- | --- |
| `data\` | `settings.json`, `drawer.json`, `memo.json`, `calendar.json`, `post.json`. The last four keep a `.bak` copy of their previous save beside them; a damaged file is kept aside as `<name>.bad-<time>` |
| `cache\` | `session.journal.json` (recovery), `apps.json` (program index), `room\` (drawn rooms). Safe to delete |
| `logs\` | `WalnutDesk.log` (rolls at 1 MB, keeps 3 older), `crash-*.txt` (the newest 5) |

(The folder and file names follow `Branding.props`.)

**Writing** (`AtomicFile`): the text goes to a temporary file in the same folder, is flushed through
to disk, and then replaces the real file (`File.Replace`), keeping the previous version as `.bak`. A
crash or a power cut leaves the old file or the new one, never half of each. A write that fails
removes its temporary file.

**Reading** (`DataFile<T>`): a file that cannot be read or is the wrong shape is **never deleted
and never overwritten blindly**. It is renamed aside (the newest five are kept), the previous good
copy is used if there is one, and the person is told in the post box. Text that came from a file is
cleaned of control characters and limited in length; counts are limited (drawer pins, pages, letters).
JSON is read with a depth limit of 16.

**Settings** go through `SettingsValidator`, which puts a bad or duplicate chord back to its
default, clamps numbers, and drops unknown values. Settings are *data only*: there is no field in
them that names a program to run, a command line or an address.

A write the disk refuses keeps the change in memory, says so, and tries again later; nothing the
person typed is dropped.

---

## 9. Threads, time and wake-ups

| Thread | What runs on it |
| --- | --- |
| **Interface thread** (the STA thread `Main` runs on) | The message loop and **everything the desk does**: the director, panels, painting, window commands, hotkeys |
| "Room drawing" thread (below normal priority) | `RoomService`: one picture at a time |
| Log thread | `FileLog`: lines are queued and written here so logging never waits on the disk |
| Thread-pool threads | `AppCatalog` (reading the Start Menu and loading icons, off the interface thread); `CommandPipe` (reads one short line, then calls `DeskDirector.Post`, the one way into the interface thread) |

**Nothing polls.** Windows events arrive from WinEvent hooks; the Start Menu is watched for changes;
animation steps exist only while something is animating. `Win32Scheduler` keeps all timers itself
and sets *one* high-resolution waitable timer to the earliest; while nothing is scheduled **no timer
runs**. A window timer is kept as a back-up because a menu or message box runs its own message loop
and the main one does not turn while it is open. An idle desk wakes about once a second (to keep the
console clock right) and never at a frame rate; a test pins that.

---

## 10. Safety and recovery

**Rule: the conventional Windows desktop is always the way out, and nothing the desk does stops it
being there.** Concretely:

| Situation | What happens |
| --- | --- |
| The person quits (tray → Quit, Settings → Startup → *Quit the desk*, or `--quit`) | Windows the desk folded are restored; the journal is marked as ended cleanly; hotkeys are given back; overlays are destroyed; the tray icon is removed |
| The desk is disposed without a quit command | The same |
| A failure in the message loop | The failure is logged, a crash report written (`logs\crash-*.txt`), the desk ends properly, windows the journal lists are brought back, and the person is told where the report is |
| A failure on another thread | The same, from the crash handler |
| The process is killed or the power goes | The journal on disk still lists what was folded. Starting the desk again (or `--restore-windows`) restores them: **only** windows whose handle still belongs to the same program (process id and class) |
| The desk will not start at all | `WalnutDesk.exe --restore-windows` works without starting the desk, straight from the journal |
| The rescue itself fails | That failure does not hide the original problem |
| A folded window's program ends meanwhile | The card just disappears |
| The program refuses to close | It is never forced |
| The taskbar restarts (Explorer crash) | The tray icon is added again (`TaskbarCreated`), the desk is put back in place |
| A monitor is plugged in, unplugged or changes size | A desk is made, dropped or resized |
| The screen is locked, or the machine is going to sleep | The slip is put away and no slip or bell comes up until the person is back (letters wait in the post box); the clock stops ticking; before sleep, data is written out; on coming back the screens are looked at again |
| The session is ending (sign-out, shut down) | Data is written out and the journal is marked as an ordinary ending |
| A letter arrives while Windows says a full-screen program, a Direct3D game or a presentation is in front (or it is Windows' first-hour quiet time) | No slip and no bell; the letter waits in the post box. The question is Windows' own (`SHQueryUserNotificationState`, read-only); never run on Windows |

**What it never does:** disable the taskbar or hide it; take `Win+L` or `Ctrl+Alt+Delete`; sign out
or shut down without a confirmation, and never with `EWX_FORCE`; leave a window it folded folded
(unless the person turned off *Unfold windows when the desk quits* on the Startup page of the
settings; the windows then stay minimised, and the journal keeps them so that `--restore-windows`
can bring them back later).

**Exit codes** (`ExitCodes`): `0` ok, `1` crashed, `2` bad command line, `3` Windows too old,
`4` the running desk did not answer, `5` the data folder cannot be used, `6` could not start.

**Ways back to the normal desktop**, in the order to try them: Escape (puts the desk behind the
windows); the tray icon's *Put the desk away*; the tray icon's *Quit*; running `WalnutDesk.exe --quit`;
running `WalnutDesk.exe --restore-windows`; ending the process in Task Manager (the journal then
restores windows on the next start or with `--restore-windows`); signing out. None needs the desk's
own cooperation except the first two.

---

## 11. Security and privacy rules, and how each is met

These come from the brief (§21). "Checked by" names tests that exist and pass under the offline
runner; the Windows behaviour behind them is not verified (see the matrix).

| Rule | How it is met | Checked by |
| --- | --- | --- |
| No credential collection | There is no password field and nothing asks for one. The only text inputs are the memo, calendar notes, the search box and settings fields | by construction |
| No hidden remote control | The program opens **no network listener**. The only way in is a named pipe that **only the same Windows user can open**, which accepts one line of at most 64 bytes holding one of the desk's own command words, and reads it for at most 2 seconds | `CommandPipeTests`: *Anything_that_is_not_exactly_a_command_is_ignored*, *A_very_long_line_is_ignored*, *Garbage_sent_to_the_pipe_is_ignored_and_the_pipe_keeps_working* |
| No telemetry; no unnecessary network requests | The program makes **no network connections at all**. (`System.Net.NetworkInformation` is used to *read* the adapter list for the Control Panel's network line; nothing is sent.) The log and crash reports stay on the computer | audited: no `HttpClient`, socket, web request or ping anywhere in `src` |
| No arbitrary command execution from untrusted settings files | Settings and data files contain no command, path to run or address. A drawer pin is only started if the Start Menu **still lists that program** | `DrawerStoreTests.A_pin_is_only_ever_started_if_the_start_menu_still_lists_that_program`; `StartupArgumentsTests.Nothing_else_is_accepted_and_nothing_is_ever_run_from_the_command_line` |
| No scanning the whole filesystem | Programs come from the two Start Menu folders and the packaged-apps list Windows keeps for the Start Menu. The disk is never searched. Fonts are read from the font folders only. The calendar is exported to Documents, and only on request | `AppSourceTests` |
| No launching an untrusted executable from a display name | A program is started from the **shortcut or packaged-app id it was found under**, never from a name. A launch outside the Start Menu is refused | `AppSourceTests`: refusal of launches outside the Start Menu, of bad packaged ids, of non-program paths |
| No automatic elevation of child programs | Programs are started through the shell's ordinary `open`; the verb `runas` is never used; the manifest says `asInvoker` | `AppSourceTests`; reviewed |
| No disabling Defender or UAC | Nothing in the code or the scripts touches either | `ScriptSafetyTests` for the scripts; reviewed for the program |
| No persistence beyond the person's explicit startup choice | The **only** thing written outside the program's own folders is one value in `HKCU\…\Run`, written when the person turns "Start with Windows" on, and removed when they turn it off or uninstall. `StartsThisProgram` refuses to write or remove a value that is not this program | `DeskDirectorStartTests.Starting_never_adds_the_desk_to_the_start_up_programs_by_itself`, `DeskDirectorStartTests.The_start_up_setting_follows_what_windows_says_and_never_writes_the_list`; `ScriptSafetyTests` |
| No background screenshots or recording of application contents | The program never reads another window's pixels (no `BitBlt`, `PrintWindow` or capture API). `GetDC(0)` is used only as the device context `GetDIBits` needs to turn a program's **icon bitmap** into pixels | audited |
| No unnecessary access to sensitive Windows APIs | See section 12: no hooks, no input injection, no process-memory access, no remote threads; token privileges touched only to enable `SeShutdownPrivilege` inside a confirmed Shut down / Restart | `NativeSurfaceTests` (the list of 134 declared functions must equal the reviewed list; nothing that watches, injects, captures, ends or types may be declared), `NativeLayoutTests` |
| Never kill unknown processes | There is no code that ends a process. Discard is `WM_CLOSE` only | `PaperShellTests.A_program_that_keeps_its_window_open_is_never_forced_and_the_sheet_stops_looking_discarded` |
| No fake system notifications, no fake login screen | The post box holds letters **from this program only**, labelled as such. There is no screen that asks the person to sign in | by construction |
| Power operations confirmed, never forced | Lock, Sign out, Restart and Shut down each show a confirmation first; `ExitWindowsEx` is never called with `EWX_FORCE`. Sleep and hibernate are not offered | `ControlPanelTests.Each_power_key_asks_first_and_only_the_confirming_button_does_anything`, `…A_refused_power_request_says_nothing_was_changed`; `NativeLayoutTests.Ending_the_session_is_never_forced_so_programs_can_ask_about_unsaved_work` |
| Keep `Win+L` and `Ctrl+Alt+Delete` | `RegisterHotKey` only, never a keyboard hook, and only the five chords above | `HotkeyTests`, `ShortcutBindingsTests`, `DeskDirectorShortcutTests` |

---

## 12. The Windows functions the program calls

The Windows layer declares **134 functions from 13 libraries**, and every one of them is called
somewhere. (A few are declared more than once, for the different kinds of value they take, such as
`SystemParametersInfoW`: 137 declarations in all.) An audit found functions that were declared but
never called, or reachable only through code no screen uses: `SetWindowTextW`, `SetWindowPlacement`,
`SendMessageW`, `SendMessageTimeoutW`, `GetAsyncKeyState`, `DwmSetWindowAttribute`, `SetSuspendState` and
eighteen more. They were removed, so the program cannot do those things even by mistake. **The list is
now pinned by a test** (`NativeSurfaceTests`): adding a function fails it until the new function has
been reviewed and the list, and these counts, are changed on purpose.

| Library | Used for |
| --- | --- |
| `user32` (75) | The desk's own windows and message loop; `EnumWindows` and window queries (class, title, owner, rectangle, minimised, maximised); `SetWinEventHook`; `RegisterHotKey`; layered windows (`UpdateLayeredWindow`); clipboard; cursors; monitors; `SystemParametersInfo` (animation, high contrast); `ExitWindowsEx` and `LockWorkStation`; `SetProcessDpiAwarenessContext`. **What it does to another program's window:** read its state; `PostMessage` of `WM_SYSCOMMAND` (minimise, restore, maximise), `WM_CLOSE`, and `WM_NCLBUTTONDOWN` (to start Windows' own move or resize); `ShowWindowAsync(SW_RESTORE)`, `SetForegroundWindow` and `BringWindowToTop` (to bring a window forward); and `SetWindowPos` (only to move a window that is entirely off every screen back onto one). `SetWindowLongPtr` is used on the desk's own windows only |
| `kernel32` (24) | Handles, waitable timers, process id and image name (`QueryFullProcessImageNameW`, opened with `PROCESS_QUERY_LIMITED_INFORMATION` only), power status, system times and memory load, the laptop-panel brightness driver (`CreateFileW` + `DeviceIoControl`), console attach for `--help` and `--version` |
| `gdi32` (8) | The pictures the overlays present, and turning a program's icon bitmap into pixels |
| `dwmapi` (1) | `DwmGetWindowAttribute`, **read only**: whether a window is cloaked, and its true frame rectangle |
| `shell32` (4) | `Shell_NotifyIconW` (the tray icon); `ShellExecuteExW` (start a program found in the Start Menu, or open a Windows Settings page from a fixed list); shell items for the packaged-apps list; `SHQueryUserNotificationState`, a read-only question ("may the person be interrupted?") that decides whether a letter's slip and bell are shown |
| `shcore` (1) | Per-monitor DPI |
| `imm32` (5) | IME composition and where its candidate window opens |
| `ole32` (2) | COM start-up and freeing memory. The Core Audio interfaces behind the volume control are reached through .NET's COM support |
| `advapi32` (4) | Reading whether a process is elevated (to leave elevated windows alone), and enabling `SeShutdownPrivilege` for this process only while carrying out a confirmed Shut down or Restart |
| `dxva2` (5) | Brightness of an external monitor over DDC/CI, where the monitor allows it |
| `bthprops.cpl` (2) | Whether a Bluetooth radio is present |
| `winmm` (1) | `PlaySoundW`, for the desk's own synthesised sounds, from memory |
| `wtsapi32` (2) | Being told that the session was locked or unlocked |

**Not used anywhere:** `SetWindowsHookEx` (no keyboard or mouse hook), `SendInput` / `keybd_event`,
`ReadProcessMemory` / `WriteProcessMemory` / `CreateRemoteThread` (nothing is injected into or read
from another program), `PrintWindow` / `BitBlt` / any screen capture, `TerminateProcess` /
`Process.Kill`, `SetWindowLongPtr` or `SetWindowText` on anyone else's window, any change to Defender
or UAC, any network API that sends data.

**The launcher of the test build** (`tools/WalnutDesk.Launcher/launcher.c`) is a separate native program with its own, much shorter list: eighteen Windows functions and two macros (`CopyMemory`, `ZeroMemory`), pinned by `LauncherSourceTests` the way `NativeSurfaceTests` pins the program's. They find the .NET folder (`GetEnvironmentVariableW`, `RegGetValueW` on one `HKEY_LOCAL_MACHINE` value, `FindFirstFileW`, `FindNextFileW`, `FindClose`, `GetFileAttributesW`), load `hostfxr.dll` by its full path (`LoadLibraryExW`, `GetProcAddress`), pass on the command line (`GetCommandLineW`, `CommandLineToArgvW`, `LocalAlloc`), and say why it could not start (`MessageBoxW`, `wsprintfW`, `GetLastError`, `GetModuleFileNameW`, `lstrlenW`, `lstrcpynW`, `lstrcmpW`). It starts no program, uses no network, and writes no file, registry value or environment variable. The finished file's import table also lists functions that the MinGW C runtime's own start-up code brings in (`VirtualProtect` and `VirtualQuery` for its relocation fix-ups, `fprintf` and `fwrite` for its own error messages, `Sleep`, `TlsGetValue`, `SetUnhandledExceptionFilter` and some C library functions; the link map of the build shows which object file brings each one). `build.sh` reads the table back and refuses to finish if any import for the network, for starting programs, for writing to the registry or for creating, deleting, moving or copying files appears in it.

---

## 13. Decisions (ADRs)

**ADR 1 — A companion, not a shell.** *Decision:* run as a normal program in the person's own
session; draw behind the windows; frame real windows with overlays. *Why:* replacing the shell
breaks sign-in, security software and the way back, and the brief forbids it. *Cost:* the taskbar
and the wallpaper's icons stay Windows'; while the desk is in front it covers the work area (the
taskbar stays visible) and the desktop icons.

**ADR 2 — Plain Win32 for the host, not WinUI 3 or WPF.** *Why:* the program draws everything itself
into layered windows, so a UI framework would only be in the way; a plain host has no framework
dependency or Windows App SDK runtime to install; and WinUI 3 could not be restored on the machine
this was built on. *Cost:* the program implements its own text input, IME and accessibility
plumbing (the last unfinished: section 17).

**ADR 3 — Software rendering, not Direct3D.** *Why:* it works everywhere, including remote
sessions and old drivers, cannot be broken by a driver, and could be built and looked at without a
GPU. The room is a still that is drawn once, cached on disk, and only drawn again when the screen or
settings change. *Cost:* no real-time camera, no live lamp flicker, and ultra-high-resolution
screens take a second or two on the first start. If real-time 3D is wanted later, `IOverlay.Present`
takes a pixel buffer, so a GPU path can replace the picture source without touching the rest.

**ADR 4 — Overlays, not thumbnails or chrome removal.** *Decision:* paper is a pair of layered windows
around the real window; the real window keeps its own title bar and frame. *Why:* the brief forbids
faking windows with screenshots and forbids rewriting styles on other programs' windows. *Cost:* the
program's own title bar is still there beside the paper's header, and a program that draws its own
frame can look odd under the paper. That is why windows with no caption get no paper.

**ADR 5 — Fold is minimise; Discard is a close *request*.** *Why:* these are the operations the
window's own buttons perform, so every program already handles them. *Cost:* a folded window is a
normally minimised window; Windows' own minimise animation plays.

**ADR 6 — Programs come from the Start Menu only.** *Why:* it is what a person already sees as
"their programs", it can be read without scanning the disk, and it gives launch targets that are not
just names. *Cost:* a program with no Start Menu entry will not appear on the shelf (it can still be
pinned in the drawer by path if the Start Menu lists it — and only then).

**ADR 7 — `RegisterHotKey`, not a keyboard hook.** *Why:* a hook sees every key the person types; the
brief forbids hijacking secured shortcuts and unnecessary sensitive API use. *Cost:* a chord another
program holds cannot be shared; the person is told, and can pick another.

**ADR 8 — One desk per Windows session, found by a per-session mutex; commands travel over a
current-user-only pipe as fixed words.** *Why:* it lets `--toggle`, `--drawer`, `--quit` from a
shortcut or script work, and it gives no way to send anything but a command word. *Cost:* a desk
started *elevated* and one started *normally* are two programs to Windows; the second is told "a desk
is already running" or cannot open the pipe.

**ADR 9 — JSON files with atomic writes, a backup and damaged-file quarantine.** *Why:* the person's
notes and calendar are the one thing that cannot be lost. *Cost:* a few extra files in the data folder.

**ADR 10 — Event-driven everything.** See section 9.

**ADR 11 — All names in `Branding.props`.** The name is provisional. Changing five properties in one
file changes the window titles, the data folder, the executable, the installer and the startup value.
A test checks that the scripts and the installer read the same names the code does.

**ADR 12 — A fake platform, and an offline test runner.** *Why:* nearly everything worth testing is
logic, and the machine this was written on is not Windows and cannot reach NuGet. *Cost:* the tests
prove the logic is consistent with itself and with my understanding of Windows, **not** that Windows
agrees. `tools/OfflineTestRunner` is a stand-in for xUnit (it runs `[Fact]` and `[Theory]` with
`[InlineData]`, and a small `Assert` set). The test projects themselves are ordinary xUnit projects.

**ADR 13 — Panels, not objects in a scene, for the shelf, drawer, post box, Control Panel, calendar, memo and settings.**
*Why:* a panel can use the toolkit's text, lists and scrolling, scale with text size, be reached with the keyboard
and a screen reader, and be tested. *Cost:* this is not how upstream does it (section 16). The four pieces of furniture
that open are made solid behind their panels all the same: ADR 17.

**ADR 14 — Packaging scripts are PowerShell 5.1-compatible, per-user, and have not been run.**
They are checked by a test that parses them and enforces rules (no network, no process killing, no
`HKLM`, no Defender or UAC changes, no `Run`-key writes at install, same product names as the
code). That test proves the scripts are *shaped* safely; it does not prove they work.

**ADR 15 — A launcher of our own for the Linux-made test build; the official launcher for everything else.**
*Why:* a .NET program is a `.dll`, and what makes it a double-clickable `WalnutDesk.exe` is Microsoft's launcher
(the "apphost"), which a Windows SDK has in its own packs. The Linux SDK used here has no such pack for
Windows, and NuGet could not be reached to fetch one (a 403 from the network gateway), so the official EXE
could not be built (section 15), and the person asked for an EXE. *Decision:* write the one thing the apphost does, in C, in about
340 lines: find the installed .NET runtime and call `hostfxr_main_startupinfo` with the same five arguments, so
that the program runs inside the launcher's own process, with the program's own manifest and icon. Ship it beside
a *framework-dependent* build of the program (plain .NET code, `RollForward=Major`), labelled a test build.
`scripts\package.ps1`, or the workflow of ADR 16, remains the real route and the better one. *Cost:* the person
must have the .NET 10 Runtime (x64); the launcher is a second program in a second language that has never run
on Windows or against the real .NET host (only under Wine, against a stand-in); it is x64 only; the MinGW
runtime is linked in (licences in `NOTICE.md`); and it is unsigned. *Guards:* `LauncherSourceTests` (the source may
not gain the ability to start a program, use the network or write, and the exact list of calls is pinned),
`build.sh` (reads the finished file back: windowed, 64-bit, address-space randomisation and data-execution
prevention on, imports), `selftest.sh` (38 checks under Wine).

**ADR 16 — A GitHub Actions workflow builds the official packages, and can only read.**
*Why:* it is the one way to get the official self-contained EXE without owning a Windows machine that has the
.NET SDK, and it runs the repository's own scripts, so there is no second definition of what a build is.
*Decision:* `.github/workflows/windows-build.yml`: started by a button or by a pushed `v*` tag, never by a pull
request; `contents: read` and nothing else; no secrets; no text from outside spliced into a command; only three
first-party actions; no credentials left in the checkout; an hour's limit on each job; the setup program in
its own optional job that cannot fail the run. *Cost:* it has never run, it needs the repository to be on
GitHub, and its files live on the run's page. `GitHubWorkflowTests` keeps it read-only and shaped as described;
it cannot say that it works.

**ADR 17 — Solid furniture is a picture drawn behind a working panel, on the processor, in the background.**
*Why:* the first version drew the drawer, the bookshelf, the post box and the Control Panel as flat designs, and the
first look at it on a real PC said that what is meant to be 3D was not 3D. Making the buttons themselves objects in a
scene would throw away what a panel gives (ADR 13); a graphics-card renderer would be one more thing that cannot be
tried here and that fails in a remote session or on an old driver (ADR 3). *Decision:* each piece is built as a scene
of solid bodies round the panel's own layout, drawn by a perspective tracer (`Rendering/Stage`) on one background
thread, once for each size and layout, kept, and laid under the panel's live controls; the panel stays flat until the
picture has come, and always at the Compatibility level and in high contrast. The picture is put in the same
place as the widgets by construction (`FurnitureKit`), not by eye. *Cost:* a few seconds of one processor for each
piece and each new size (about 0.7 to 2 s each in a Release build on two processors here), spent in the background
and, after a short wait at start, before the person opens the piece; a new layout (a resized panel, another text size
or scale) draws again; the pieces cannot be turned, and the lamp settings do not light them; the calendar, memo, clock,
settings and welcome sheet are still flat; the drawer's slide is a rise and fade, not a movement in depth; a tracer on
the processor is slower than a graphics card would be. *Guards:* `Signature()` (a picture is remade whenever
what it depends on changes, and only then); tests that find which body is under each pixel where the panel paints
a key, the dial, the scope, a window, a binder, a plate or the flap; the studio's own tests (one thread, cache,
cancelling, failures never retried, closing); the director's (graphics levels, warm-up, shutting down); and the
Diagnostics page, which says whether the furniture is on and what it has drawn.

---

## 14. Implementation checklist

State: **Built** = implemented and its logic tested; **Built, differs** = implemented, not quite as
the brief says (see the note); **Partly** = some of it; **Not built**. *Every Windows-facing item is
unrun on Windows*, whatever its state here.

| # | Area (from the brief) | State | Where | Note |
| --- | --- | --- | --- | --- |
| 1 | Walnut desk room, one warm lamp | Built, differs | `Rendering/Room`, `Desktop/Room` | A cached still drawn by the processor, not a real-time 3D scene (ADR 3) |
| 2 | Soft shadows, ambient occlusion, contact shadows | Built, differs | `RoomTracer` | Marched soft shadows and ambient occlusion; no separate contact-shadow pass (the occlusion darkens where things touch) |
| 3 | Hybrid / cached rendering | Built | `RoomService`, `RoomCache` | Draft first, then the real picture; kept on disk |
| 4 | Adapts to aspect ratio and DPI | Built | `RoomView`, `DeskSurface` | Tests across sizes and scales |
| 5 | Independent hit-testing of every object | Built, differs | object map; panels' own widgets | 7 objects come from the picture's object map; shelf, binders, calendar, memo, clock are panel widgets |
| 6 | Camera transitions per object | Built, differs | `CameraRig` | Zoom and pan, not a free 3D camera |
| 7 | Paper round real windows (live, input, focus kept) | Built | `Desktop/Paper` | Two overlays per window; never a screenshot |
| 8 | Fold / Unfold / Refold / Discard | Built | `PaperShell` | `SC_MINIMIZE`, `SC_MAXIMIZE`, `SC_RESTORE`, `WM_CLOSE` |
| 9 | Corner lifts on hover into Fold / Unfold / Discard, clear of the program's own buttons | Built | `PaperFrame`, `PaperLayout`, `CornerPainter` | Hover time configurable; never run on Windows |
| 10 | Drag, resize, stacking | Built | `PaperFrame`, `ZOrder` | Windows' own move/resize is started |
| 11 | No sheet permanently off-screen | Built | `PaperFrames` | Brought back on restore |
| 12 | Drawer (pinned programs) | Built | `DrawerPanel`, `DrawerStore`, `DrawerSet` | A pin is started only if the Start Menu still lists the program. A solid walnut drawer with felt and a brass pull (ADR 17); its slide out is a rise and fade of that picture |
| 12a | Folded windows as cards on the desk, and in the drawer | Built | `FoldedCards`, `DeskSurface`, `DrawerPanel` | A card for each folded window on every monitor's desk (at most 24), and the same windows listed under "Folded on the desk" in the drawer |
| 13 | Bookshelf, nine binders, ALL APPS index | Built, differs | `BookshelfPanel`, `AppCatalog`, `BookcaseSet` | A panel standing on a solid bookcase picture with cloth binders (ADR 17), not a bookcase in the room scene |
| 14 | Post box (first-party letters only) | Built | `PostBoxPanel`, `PostBox`, `LetterSlips`, `PostBoxSet` | A red enamel box on a solid picture (ADR 17). Windows' notification limits: [WINDOWS_LIMITATIONS.md](WINDOWS_LIMITATIONS.md). The slip and bell wait while Windows says a full-screen program or a presentation is in front, or the screen is locked |
| 15 | Control Panel: volume, network, Bluetooth, brightness, lamp, power | Built | `ControlPanelPanel`, `Win32SystemControls`, `ControlPanelSet` | Brightness is real or says it is unsupported; the lamp is separate. The console is a solid picture with its dial, keys, screen and windows in the places the widgets are (ADR 17) |
| 16 | Calendar | Built | `CalendarPanel`, `CalendarStore` | Events, to-dos, notes, reminders, iCalendar export |
| 17 | Memo pad | Built | `MemoPanel`, `MemoStore` | Pages |
| 18 | Clock | Built | `ClockPanel`, console display | |
| 19 | One animation system, reduced motion | Built | `Core/Animation` | |
| 20 | Original synthesised audio, master volume, mute | Built | `SoundSynth`, `DeskSounds` | **Off by default.** Measured, never listened to |
| 21 | Windows interop (enumerate, events, DWM, hotkeys, per-monitor DPI) | Built | `WindowsInterop` | Compiled, never run |
| 22 | Default hotkeys, conflict notification | Built | `ShortcutBindings`, `Win32Hotkeys` | |
| 23 | Multi-monitor, mixed DPI | Built | `DeskDirector`, `DeskSurface` | One desk overlay per monitor |
| 24 | Quality modes, auto selection, diagnostics | Built | `QualityProfile`, `QualityGovernor` | Never claims hardware ray tracing |
| 25 | Settings as a notebook, 14 categories | Built | `SettingsPanel` | The notebook is an addition (section 16) |
| 26 | First-run setup | Built | `FirstRunPanel` | |
| 27 | Exit and crash recovery | Built | `RecoveryJournal`, `CrashReport`, `Win32Rescue` | |
| 28 | Accessibility | Partly | panels | Reduce motion, high contrast, text scale, focus rings, keyboard use: yes. **No UI Automation / screen-reader bridge** |
| 29 | Tray icon and CLI | Built | `Win32Tray`, `StartupArguments` | |
| 30 | Start with Windows (explicit choice only) | Built | `Win32Startup` | One `HKCU\…\Run` value |
| 31 | Build / run / test / publish / package scripts | Built, unrun | `scripts\*.ps1` | Never executed |
| 32 | Per-user installer, uninstall, portable | Built, unrun | `scripts\install.ps1`, `installer\WalnutDesk.iss` | Never executed or compiled |
| 33 | Automated tests for the 17 required areas | Built | `tests\` | Mapping in [TESTING.md](TESTING.md); installer tests are static checks only |
| 34 | End-to-end acceptance (disposable app) | Built | `AcceptanceTests`; `scripts\acceptance.ps1`; `tools\AcceptanceApp` | The test runs over fakes; the script and app have never been run on Windows |
| 35 | Release build | Built | | Compiled in Release here with 0 warnings as a generic `net10.0` build; not the Windows-targeted publish |
| 36 | Documentation | Built | `README.md`, `docs\` | |
| 37 | Real GPU rendering | Not built | | ADR 3 |
| 38 | UI Automation provider | Not built | | Section 17 |
| 39 | Code signing | Not built | | Everything produced is unsigned |
| 40 | Notifications from other programs in the post box | Not built | | Not possible for an ordinary program; see limits |

---

<a id="verification-matrix"></a>

## 15. Verification matrix

What actually ran, where, and with what result. Anything not listed as **Ran** did not run.

| What | Ran? | Result | Caveat |
| --- | --- | --- | --- |
| Compile the seven program projects (Debug, warnings are errors) | **Ran** | 0 warnings, 0 errors | On Linux, as plain `net10.0` (`-p:WalnutWindowsTfm=net10.0`), because the Windows target cannot be built here. Calls into Windows are P/Invoke, so they compile |
| Compile them in Release | **Ran** | 0 warnings, 0 errors | The same caveat |
| `Core.Tests` | **Ran** (offline runner) | 806 passed, 0 failed | |
| `Integration.Tests` (the whole desk over a fake Windows) | **Ran** (offline runner) | 711 passed, 0 failed | |
| `WindowsInterop.Tests` | **Ran** (offline runner) | 55 passed, 0 failed | Structure sizes and offsets were derived by hand from the SDK headers; no Windows compiler checked them |
| Run under the **real xUnit** | **Did not run** | — | NuGet could not be reached. The test projects name `xunit 2.9.3`, `Microsoft.NET.Test.Sdk 17.14.1`, `xunit.runner.visualstudio 3.0.2` **from memory, never restored**. If restore fails, change the versions |
| Anything that calls Windows at run time (overlays, hooks, hotkeys, tray, clipboard, IME, audio, power, brightness, Start Menu, startup value, the "may the person be interrupted?" question) | **Did not run** | — | Compiled only. This is the biggest gap |
| The first run on a real PC, on several monitors, with mixed DPI | **Did not run** | — | |
| `scripts\*.ps1` | **Did not run** | — | PowerShell could not be installed here. A C# test parses them and enforces rules; that proves shape, not function |
| `installer\WalnutDesk.iss` (Inno Setup) | **Did not run** | — | Never compiled |
| `tools\AcceptanceApp` | Compiled only | 0 warnings | The window was never shown |
| The launcher `WalnutDesk.exe` (`launcher.c`), compiled on Linux with MinGW-w64 as `-Wall -Wextra -Werror -pedantic` | **Ran** | 0 warnings; about 220 KB; read back: 64-bit windowed program, address-space randomisation and data-execution prevention on, the program's manifest, icon and version information, imports as in section 12 | A cross-compile. Never run on Windows |
| The launcher's self-test (`selftest.sh`) under **Wine 9**, against a stand-in for `hostfxr.dll` | **Ran** | 38 checks passed, 0 failed | Wine is not Windows and the stand-in is not .NET: the launcher has **never started the real .NET host**. I wrote the call to it from my understanding of what Microsoft's launcher does |
| The Linux-made test build zip (`make-test-build.sh`) | **Made** | `WalnutDesk-0.1.0-win-x64-test-build.zip` and its `SHA256SUMS.txt` | Never run on Windows. Needs the .NET 10 Runtime (x64). `RollForward=Major` (so that a newer .NET can run it) is untried |
| The **official** self-contained `WalnutDesk.exe` | **Not built here** | — | The packages that make it come from NuGet, which could not be reached. `scripts\package.ps1` on Windows, or the GitHub workflow, makes it |
| `.github/workflows/windows-build.yml` | **Did not run** | — | Never run on GitHub. `GitHubWorkflowTests` checks its shape and its read-only rules |
| The drawn room, paper, panels, icon | **Ran** | PNG files looked at | `tools/WalnutDesk.Preview`; the 1920 × 1080 room took about 4 s on 2 cores |
| The 3D furniture: the drawer, the bookcase, the post box and the Control Panel, drawn by the real renderer | **Ran** | Pictures looked at; times measured: about 1.3 s, 2.0 s, 0.7 s and 1.5 s | In a Release build on a Linux machine with 2 processors, with the program's own fonts replaced by DejaVu. The pictures and clips in `docs/media` (made by `tools/make-media.sh`) are renders of this kind, **not recordings of Windows**. Never drawn on Windows, never seen on a real screen, never timed on a Windows PC |
| The sounds | **Measured** | | Analysed as numbers, **never listened to** |
| A screen reader | **Did not run** | — | There is no UI Automation provider |
| GPU rendering | **Not built** | — | |

`docs/TESTING.md` says how to run each of these yourself and what to look for.

---

## 16. Differences from upstream DEsk

I read upstream's `README.md`, `docs/`, its source layout and its screenshots, and built to the same
*ideas*. **None of its code, shaders, textures, icons, fonts or sounds is used** (see
[`NOTICE.md`](../NOTICE.md)). Where this port differs:

- **Not a compositor.** Upstream *is* the Wayland shell; this is a companion program in a Windows
  session (ADR 1). The windows are real Windows windows with paper laid around them.
- **The room is a cached still, drawn on the processor.** Upstream renders a live 3D scene. Here
  the camera zooms in toward the thing you point at, over the same still; there is no free 3D
  camera (ADR 3).
- **The furniture that opens is a panel standing on a solid picture**, not an object in the room's
  scene. The drawer, the bookcase, the post box and the Control Panel are drawn as solid objects behind
  their working panels (ADR 17); the calendar, memo, clock, settings notebook and welcome sheet are flat
  panels. Upstream shows a real bookcase in its live scene; here the room stays a still, and the bookcase
  is a solid picture of one with the panel's controls laid on it (ADR 13).
- **Settings open from a notebook lying on the desk** (the brief asked for a physical notebook, and
  it has 14 pages). Upstream opens its *Shell Settings*, also a spiral-bound sheet with tabs, from a
  screwdriver in its drawer, and lists Linux system programs; none of that is reproduced.
- **Windows-safe key chords** (`Ctrl+Alt+…`) instead of upstream's.
- **Fold, Unfold and Discard act on real Windows commands** (minimise, maximise, close request).
- **The paper does not replace the program's title bar** (ADR 4).
- **No UI Automation provider**; upstream's accessibility story is not matched.

---

## 17. Known gaps

- **Nothing here has run on Windows.** The first real run will find problems. The most likely places:
  the layered-window overlays' stacking and pointer pass-through; the WinEvent hook sequence for
  minimise/restore; a window class that should have been excluded; first-run focus.
- **No UI Automation**, so screen readers do not see the desk.
- **Some of the furniture is still flat, and none of it moves in depth.** The calendar, the memo pad, the
  clock, the settings notebook and the welcome sheet are flat drawings. The drawer, the bookcase, the post
  box and the Control Panel are solid, but drawn on the processor on one background thread, a piece at a
  time: while the first picture of a piece is being made (a second or two, if the warm-up has not already
  made it) its panel shows the flat drawing and then changes to the solid one; the drawer comes out as a
  rise and fade of its picture. At the Compatibility level and in Windows high contrast they stay flat, on
  purpose. The drawing times in this document were measured on a Linux machine with two processors, and
  the solid pictures have been looked at only as image files made there, never on a real screen.
- **Virtual desktops are not handled.** The room and the slips are windows of the desktop that was
  current when they were made; paper follows other programs' windows wherever they are. Nothing asks
  Windows to show the desk on every virtual desktop. Expect the room to be missing on the others.
- **Whether a full-screen program is in front** is decided by Windows' own answer
  (`SHQueryUserNotificationState`), which is never run here; a program that does not tell Windows it is
  full-screen may still be interrupted by a slip. The paper is withheld from full-screen windows by
  their window rectangle alone.
- **No real xUnit run**, and the test package versions are unverified.
- **The scripts, the Inno Setup file, the GitHub workflow, the launcher of the test build and the acceptance window have never run** (the launcher only under Wine, against a stand-in for .NET).
- **Everything is unsigned**, so Windows SmartScreen will warn.
- **The test build is not self-contained**: it needs the .NET 10 Runtime (x64) installed, and its launcher is for 64-bit Intel and AMD only (nothing was done for ARM64).
- **Settings from a newer version are read as if current** (no schema negotiation yet).
- **No crash-loop guard**: a desk that crashes at start is started again by "Start with Windows" and
  will crash again, with a message each time, until the person turns that off (in Windows Settings →
  Apps → Startup, or Task Manager's Startup tab; see [TROUBLESHOOTING.md](TROUBLESHOOTING.md)).
  The windows it folded are always brought back, and `--restore-windows` always works.
- **The tray menu is modal**: while it is open, timers stall (a Windows property of menus; the back-up
  window timer softens it).
- **A ghost tray icon may linger** after a hard crash until the mouse passes over it (Windows).
- **One desk per Windows session**, so an elevated copy and a normal copy count as "another desk".
- **Cards are limited to 24** and appear on every monitor's desk.

More detail, and what to do about each, is in [TROUBLESHOOTING.md](TROUBLESHOOTING.md) and
[WINDOWS_LIMITATIONS.md](WINDOWS_LIMITATIONS.md).
