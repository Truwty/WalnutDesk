# What Windows does not allow, and what the desk does instead

Walnut Desk is an ordinary program in your own Windows session. That is deliberate (see
[ARCHITECTURE.md](ARCHITECTURE.md), ADR 1), and it means there are things a Linux desktop shell can do
that this program cannot, and things it could do but **chooses not to**. This page lists them
plainly, so nothing is promised that is not delivered.

> **Not run on Windows.** Where this page says what Windows does, it is from my understanding of the
> documented behaviour, not from watching this program run. Items marked *(unverified)* are ones I
> would specifically want checked on a real PC.

---

## 1. Everything the desk does to another program's window

This is the complete list. If it is not here, the desk does not do it.

| It does | How | When |
| --- | --- | --- |
| **Reads** a window's title, class, position, size, owner, minimised / maximised state, whether it is cloaked or full-screen, and its process's file name and elevation | Ordinary window queries; a process handle opened with *query limited information* only | Always, for windows that might get paper |
| **Listens** for windows appearing, disappearing, moving, being minimised, getting focus | Windows' own event hooks, *out of context*: nothing is loaded into any other program, and nothing polls | Always |
| **Asks it to minimise, restore or maximise** | `WM_SYSCOMMAND` posted to the window (what its own buttons send) | When you press **Fold**, **Unfold** or **Refold**, a card, or *Unfold all*, and when the desk quits |
| **Asks it to close** | `WM_CLOSE` posted to the window (what its close button sends). The program may ask about unsaved work, or refuse | When you press **Discard** |
| **Starts Windows' own move or resize** | `WM_NCLBUTTONDOWN` posted with a title-bar or edge code | When you drag a sheet's header or edge |
| **Brings it forward** | Restore if minimised, then `SetForegroundWindow` / `BringWindowToTop` | When you open a card or unfold a window. Windows may refuse to give focus to a program that is not the one you are using; then the window is only raised |
| **Moves it back onto a screen** | `SetWindowPos` | Only when the window is entirely off every screen (an unplugged monitor, say) |

It does **not**: change a window's styles, remove or hide its title bar, resize it behind your back,
rename it, read what is inside it, copy its picture, send it keystrokes or mouse clicks, inject
anything into its process, or end its process. A folded window is simply a minimised window. Nothing
the desk shows for it is a copy of its contents: a card carries the program's **name** and icon only.

---

## 2. Notifications from other programs

**The post box holds letters from this program only.** It does not show Windows toast notifications
from other programs, and it never imitates one.

- Windows offers an ordinary desktop program no supported way to intercept, replace or relocate other
  programs' notifications. The nearest supported route is a Windows Runtime notification-listener API
  that needs your explicit permission and, as far as I know, an app with package identity. This
  program does not use it. Reading the Action Center's private database or hooking the notification
  service would be undocumented, fragile, and would amount to reading other programs' private
  messages. This program does not do that either.
- What *does* arrive in the post box: the desk's own messages (a shortcut key another program holds,
  a data file that was damaged and how it was recovered, a settings file that could not be read, a
  window that would not unfold, a picture the desk could not draw, Windows refusing the start-up
  entry, the desk not having closed properly last time) and **calendar reminders**.
- The small slip of paper that comes up in the lower-right corner of the screen for a few seconds
  when a letter arrives is the desk's own note, and the settings say so (*Settings → Notifications →
  Slip of paper on the desk*). It never pretends to be a Windows notification. It comes up only while
  the desk is in use (not put away) and the post box is not already open, and it can be switched off.
- **The slip and the bell wait while Windows says the person should not be interrupted**: a
  full-screen program or a Direct3D game is in front, a presentation is running, or Windows is in its
  first-hour quiet time. The program asks the shell the same question Windows asks itself before it
  shows a pop-up (`SHQueryUserNotificationState`, a read-only query). The slip also waits while the
  screen is locked. The letter is kept in the post box either way. *(Written and tested against a
  fake; unverified on Windows. Windows' own answer for a particular game or player may differ.)*
- Windows' own notifications keep appearing where Windows puts them, exactly as before.

---

## 3. Windows that get no paper

The rule is one function (`WindowFilter.Reject`) that gives the reason; `WindowFilterTests` has a case for
each row below. A window gets no paper if it is:

| Window | Why |
| --- | --- |
| Running **as administrator** (more rights than the desk), or one whose rights cannot be examined | *User Interface Privilege Isolation*: a program with fewer rights cannot send window messages to a program with more. The desk could neither fold nor close such a window, so it does not frame one. **Do not run the desk as administrator to get round this**: that would give the desk more power than it needs |
| **Full-screen** (a game, a video player, a presentation) | Nothing is framed or drawn over a full-screen program. A program using *exclusive* full-screen takes the whole display from Windows' compositor, and the desk cannot be seen over it at all *(unverified)* |
| With **no title bar** | Splash screens, launchers and overlays are left alone |
| A **tool window**, a window that **never takes the keyboard**, a **dialog owned by another window**, a **child window** | They are parts of other windows, not windows you would fold |
| **Tiny** (under 120 × 60 pixels) or **untitled** | Not a window anyone works in |
| **Transparent to the pointer** (a click-through overlay), **hidden** | There is nothing to frame |
| **Cloaked** | Windows hides windows on other virtual desktops, and suspended Store apps, this way; there is nothing to frame. A Store app can appear through Windows' app-frame host rather than as itself *(unverified)* |
| Part of **Windows' own shell** | The desktop, the taskbar, the Start menu and search, menus, tool tips, the task-switching views and the like, found by class name |
| This **program's own** | The desk never frames itself |
| A program you list under *Settings → Window integration → Programs left alone* | Your choice (by file name, or the whole path) |

---

## 4. Things the desk does not replace or restyle

- **The taskbar, Start menu, Search, Widgets, Task View, Snap layouts, the notification area, the lock
  screen and the sign-in screen** are Windows' own. The desk never hides or disables them. The
  taskbar stays visible and clickable; the desk fills only the work area above it.
- **Programs keep their own title bars and frames.** The paper's header sits above them. A program
  that draws its own unusual frame can look doubled under the paper. (The brief forbids rewriting
  window styles on other programs, and I agree.)
- **Windows' own minimise and restore animations** still play; the desk's folding is drawn on its own
  sheets and cards.
- **Wallpaper and desktop icons.** The desk is drawn *above* the desktop and below every program, so
  while it is shown it covers the wallpaper and the desktop icons. It fills each screen's *work area*
  (the screen without the taskbar). *Put the desk away* gives the wallpaper and icons back.
- **Virtual desktops** are not handled specially *(unverified)*. The desk's own windows belong to the
  virtual desktop that was current when they were made, so the room may show only on that one while
  paper appears round windows wherever they are. There is no supported way for an ordinary program to
  put a window on every desktop; this is a known gap.
- **Multiple monitors** get one desk each, drawn at that monitor's size and scale. A mixed-scale
  setup is handled in logic and in tests with a fake, never on real hardware *(unverified)*.

---

## 5. Keyboard

- **Win+L** (lock) and **Ctrl+Alt+Delete** are handled by Windows before any program can see them. The
  desk cannot take them and does not try.
- The desk registers **five chords** with Windows' `RegisterHotKey` (default `Ctrl+Alt+D`, `A`, `N`,
  `C`, `M`) and **never installs a keyboard hook**, so it cannot see anything you type outside those
  chords. If another program holds a chord, Windows refuses it to the desk; the desk says so once and
  leaves the chord alone.
- Windows reserves many chords that include the **Win key**; some are refused outright. Prefer
  Ctrl+Alt (or Ctrl+Shift+Alt) chords.
- On keyboard layouts where **AltGr counts as Ctrl+Alt**, a Ctrl+Alt chord can collide with typing a
  character. Pick a different shape (see [TROUBLESHOOTING.md](TROUBLESHOOTING.md)).
- The **secure desktop** (UAC prompts, the lock screen, Ctrl+Alt+Delete's screen) is a separate desktop
  that no ordinary program can draw on or receive input from. The desk is not visible there. That is
  Windows protecting you.

---

## 6. The Control Panel's honest limits

| Control | What it really does | What it cannot do |
| --- | --- | --- |
| **Volume, mute** | Reads and sets the **default playback device's** master volume and mute, and follows changes made elsewhere | It does not change per-program volumes, or choose the output device |
| **Network** | Reads the adapters (online or not; Wi-Fi, Ethernet or mobile; the connection's name) and opens Windows' *Network & internet* settings | It does not switch Wi-Fi on or off, connect, or send anything over the network (not even a test) |
| **Bluetooth** | Reports whether a **Bluetooth adapter exists**, and opens Windows' *Bluetooth & devices* settings. If it cannot tell whether the radio is on, it says "Present", not a guess | It does not switch the radio on or off, and does not list or connect devices |
| **Screen brightness** | A laptop's built-in panel through its driver, or an external monitor over DDC/CI **if the monitor allows it**. If neither works the slider is **hidden** and the panel says "No backlight" | It cannot dim a monitor that does not support DDC/CI, and it does not touch Night light, HDR or colour profiles *(unverified on real hardware)* |
| **Lamp** | Sets how bright the lamp is **in the picture of the room** (30 % to 150 %). It is entirely separate from your screen's brightness, and the panel keeps the two apart. The picture is drawn again when you let go of the knob | — |
| **Lock** | `LockWorkStation`, after you confirm | — |
| **Sign out, Restart, Shut down** | Ask Windows to end the session or the machine, after you confirm, with the **normal, polite** request (never forced). Programs with unsaved work can ask you what to do and may stop it | It never forces programs to close and never uses `EWX_FORCE`. If a program blocks the shutdown, Windows shows its own "this app is preventing…" screen; the desk does not override it |
| **Sleep, hibernate** | Not offered | |

Every power operation asks first, and a path back to the ordinary desktop is always open.

---

## 7. Starting with Windows

*Start with Windows* writes one value under your own `HKCU\…\Run` key, only after you ask. Windows runs
such programs **after** the shell is up (and may delay them a little), so the desk always starts on top
of a working desktop and never takes part in signing in. It does not run for other accounts, does not
need administrator rights, and is removed by turning the option off or by uninstalling. A scheduled
task, a service, a Winlogon entry or a logon-shell change would each be more persistent, and this
program uses none of them.

---

## 8. Accessibility

- Supported: **Reduce motion** (and *Follow the Windows animation setting*, on by default, which
  honours Windows' "show animations" switch), **High contrast** (also on whenever Windows' own
  high-contrast mode is on), **Text size** from 100 % to 200 %, a **keyboard focus ring** (always shown
  in high contrast), and panels that can be used from the keyboard (Tab, Shift+Tab, Escape).
- **Not supported: screen readers.** The desk draws everything itself and has **no UI Automation
  provider**, so Narrator, NVDA and JAWS cannot read it. Panels do announce what changed ("Lamp at
  80%."), but only into the debug log, which is no substitute. The real windows of other programs are
  unaffected and stay as accessible as they were. This is a significant gap (ARCHITECTURE.md, section
  17).
- **IME composition** (typing Chinese, Japanese, Korean) is built, but has only been tried against a
  fake *(unverified)*.
- **Touch and pen** reach the desk as Windows' emulated mouse input; there are no gestures.

---

## 9. Drawing

- The room is drawn **by the processor**. There is no GPU path and no hardware ray tracing, and the
  program never says otherwise (the Diagnostics page states it). The first draw of a large screen can
  take a few seconds; a rough picture is shown meanwhile, and the finished one is kept on disk and
  read back next time.
- **Remote Desktop** sessions are detected (Windows' "remote session" flag), and *Compatibility*, the
  plainest drawing, is chosen unless you picked a level yourself.
- **HDR**, wide colour and per-display colour management are not handled; the room is drawn in plain
  sRGB.
- **ARM64** has not been looked at. **Windows 11** is the target. The program refuses to start on
  anything older than Windows 10 version 1809 (build 17763); on Windows 10 from that version on it
  is allowed to start, but nothing was designed or checked for it.

---

## 10. Games and anti-cheat software

The desk draws overlay windows. Windows lets any program do that, but some anti-cheat or capture
software distrusts overlays *(unverified)*. Full-screen games get no paper, and while Windows says
one is in front the desk shows no slip and rings no bell (the letter waits in the post box). You can
add a game to *Programs left alone*, or simply **Put the desk away** while you play.

---

## 11. What the desk will never do, by design

No telemetry. No network connections of any kind. No collection of credentials. No hidden remote
control (the only way in is a pipe your own account can open, taking command words only). No ending
other programs' processes. No disabling Defender, UAC or the firewall. No automatic elevation of
programs it starts. No settings file that can run a command. No screen capture or recording. No
persistence beyond the one *Start with Windows* value you ask for. No fake system notifications and
no fake sign-in screen. The code behind each of these, and the tests that pin them, are in
[ARCHITECTURE.md](ARCHITECTURE.md), section 11.

---

## 12. The EXE in the Linux-made test build

The zip made by `tools/WalnutDesk.Launcher/make-test-build.sh` is not the official package (`scripts\package.ps1`; [INSTALLATION.md](INSTALLATION.md), section 4), and it differs in ways that you will notice:

- **It needs the .NET 10 Runtime for x64 installed** (free, about 30 MB). The official package carries its own copy of .NET and needs nothing.
- **`WalnutDesk.exe` is not Microsoft's launcher** but a small stand-in written for this project (`launcher.c`; ADR 15 in [ARCHITECTURE.md](ARCHITECTURE.md)). It finds the .NET runtime and runs the program inside its own process, which is what Microsoft's launcher does. It starts no other program, uses no network and writes nothing. It has been tried only under Wine, against a stand-in for .NET, and never on Windows.
- **64-bit Intel and AMD only.** Nothing was done for ARM64 Windows.
- **Unsigned.** SmartScreen will say "Windows protected your PC" (*More info*, then *Run anyway*, if you trust where the zip came from). Signing needs a certificate, which this project does not have. Some antivirus programs also distrust a launcher that nobody has signed or seen before; if one blocks it, leave it blocked (nothing here needs protection to be off) and make the program from the source instead.
- **`RollForward=Major`** is set in the program's configuration, so that a newer .NET can run the program when 10 is not installed. That has not been tried.
- **If something fails before the program starts**, the launcher says so in a message box and ends with exit code 6; the program's own log exists only once the program has started. [TROUBLESHOOTING.md](TROUBLESHOOTING.md), section 3, lists the boxes.
