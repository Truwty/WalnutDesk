# Troubleshooting Walnut Desk for Windows

> **Honest status.** The program has never been run on Windows (it was written and tested on Linux,
> against a fake Windows; see [ARCHITECTURE.md](ARCHITECTURE.md#verification-matrix)). Expect to be one
> of the first people to see it on a real PC. Section 2 lists where I would look first, and section
> 12 says what to send if something is wrong.

---

## 1. First: getting back to the normal desktop

The Windows desktop, taskbar and Explorer are never replaced or switched off, so the way out is
always there. Try these in order; each is stronger than the one before.

1. **Escape**, if the desk is in front of everything. It goes behind your windows.
2. The notification-area icon (it may be under the **^** arrow): **Put the desk away**. Windows then
   looks as it always does, and the icon and shortcut keys stay.
3. The icon's menu → **Unfold all my windows**, if a window is still folded away. (Folding only
   *minimises* a window; the program inside carries on running. Its taskbar button is still there.)
4. The icon's menu → **Quit**. Folded windows are put back first.
5. No icon? Open a terminal and run `WalnutDesk.exe --quit` (it asks the running desk to quit and is
   never a forced end).
6. The desk will not start, or something is left folded: `WalnutDesk.exe --restore-windows`. It works
   **without starting the desk**, straight from a small journal the desk keeps while it runs, and it
   only touches windows that still belong to the same program they did when they were folded.
7. Last resort: Task Manager → Details → `WalnutDesk.exe` → End task. Nothing is lost: the journal
   survives, and the next start of the desk (or `--restore-windows`) brings back anything that was
   folded.
8. Signing out and in always gives you the plain desktop again; the desk starts only if you turned on
   *Start with Windows* (section 9).

None of these needs the desk's cooperation except the first two. **Win+L** (lock) and
**Ctrl+Alt+Delete** are never taken by the desk and always work.

---

## 2. What to expect on a first real run

Because nothing here has run on Windows, these are the places where I would expect a real difference
from what the tests showed. If you see one, you have found a bug, not done something wrong.

- **Paper in the wrong layer.** The sheet is meant to sit just *under* the program's window and its
  corner just *over* it. If a sheet covers a window, or a corner is hidden, the stacking is wrong.
  Switch **Settings → Window integration → Paper round windows** off to confirm the cause.
- **A corner over the program's own buttons.** It should not happen: the strip lies in the header band
  *above* the window (ending at its top edge), or along the lower right of the window when there is no
  room above it, and not at all on a window too short for it. If you see it covering a program's
  minimise, maximise or close button, note the program, the window's size and the monitor's scale, and
  report it; switching **Paper round windows** off is the way out meanwhile.
- **The furniture on the panels looks flat.** The drawer, bookshelf, post box and Control Panel are
  drawn in 3D by the processor on a background thread: one picture for each size and layout of a panel, a
  second or two each on a modest computer. The desk makes them in advance a few seconds after it starts
  (except at the *Low* and *Compatibility* graphics levels), and again whenever a panel gets a new size,
  text size or scale. A panel shows its plain flat drawing until its picture is ready, always in
  *Compatibility* graphics (which *Auto* picks for a Remote Desktop session) and always with Windows high
  contrast on. **Settings → Diagnostics** has a "3D furniture" line that says which of these applies, how
  many pictures have been drawn and how long the last took. If it says "on" and a piece stays flat for
  good, that is a fault: report it with the log.
- **The drawer and the bookcase are not the wood I chose.** They are made of the wood set in
  **Settings → Appearance** (tone, grain and seed) and are drawn again, in a second or two, the next time
  they are opened after a change. The post box (red enamel and brass) and the Control Panel (ribbed
  walnut, metal and glass) have no such wood, and the **lamp** settings light the room only: the furniture
  has a lamp of its own.
- **Clicks that do not reach a window**, or reach it through the paper. Transparent parts of the
  paper are meant to let the pointer through.
- **A window that should have been left alone** (a pop-up, a tool palette, a launcher) getting paper.
  Add the program to *Programs left alone* and report its file name.
- **A window folded but not minimised**, or a card that does not unfold it. Use *Unfold all my
  windows* (section 1).
- **The first start taking several seconds** to show the room. It is drawn by the processor (section
  7) and then kept on disk.
- **Fonts**: if none of the expected fonts is found the lettering falls back to whatever the program
  can find; it may not look like the screenshots.

---

## 3. The desk or its icon does not appear

- **Look under the ^ arrow** in the notification area. Windows 11 puts new icons there; drag the icon
  out to keep it visible.
- **Run the program again.** One desk runs per Windows session; a second copy hands its request to the
  first (no option means *bring it forward*) and ends. If it says the running desk **did not answer**
  (exit code 4), that desk is stuck: end it in Task Manager (section 1, step 7) and start again.
- **The desk is "put away".** Starting the program again, or the icon, brings it back. Check
  *Settings → Startup → Start with the desk put away*.
- **There is no icon** if you turned off *Settings → Startup → Icon in the notification area*. Start the
  program again to bring the desk forward, or press a shortcut key (section 5).
- **An administrator copy and a normal copy** are not meant to run together, and they may not see
  each other. Do not run the desk as administrator; there is no reason to.
- **Read the log** (section 12).

If the desk crashes, a message says so, the windows it had folded are brought back, and a report is
written to the log folder (`crash-*.txt`; the newest five are kept). Your notes and settings are
written out as the desk ends, so they are not lost. (If the process is killed outright, only the last
moment of typing, before the memo pad's next save, could be missing.)

### If you are using the Linux-made test build

`WalnutDesk.exe` in that zip is a small launcher (ADR 15 in [ARCHITECTURE.md](ARCHITECTURE.md)). Before it hands over to .NET it can stop with a message box of its own. It has changed nothing, and it ends with exit code 6.

| The box says | What it means | What to do |
| --- | --- | --- |
| *…needs the .NET 10 Runtime (64-bit), and it was not found on this computer* | No 64-bit .NET runtime with a `hostfxr.dll` was found in the places the launcher looks: the `DOTNET_ROOT_X64` and `DOTNET_ROOT` variables, the install location the .NET installer records, and `%ProgramFiles%\dotnet` | Install the .NET 10 Runtime for x64 (the page and the `winget` command are in the box and in `READ-ME-FIRST.txt`). If .NET is somewhere unusual, set `DOTNET_ROOT_X64` to that folder |
| *WalnutDesk.dll is missing from the folder this program is in* | The zip was not unpacked completely, or `WalnutDesk.exe` was copied out of its folder | Unpack **all** of the zip into a folder of its own and start it from there |
| *The .NET runtime was found but could not be loaded (Windows error …)* | `hostfxr.dll` is there, but Windows would not load it: it is damaged, or it is for another kind of processor | Install the 64-bit .NET 10 Runtime again |
| *…does not have the entry point this program needs* | The `hostfxr.dll` that was found is not one that works the way the launcher expects | The same |

If the runtime is found but is too old, or one of the program's own files is damaged, the **.NET host itself** reports it, usually in a box of its own; the launcher adds nothing. The program's log (section 12) is written only once the program itself has started, so a failure before that leaves no log and the box is all there is. Windows may also stop the file before it runs at all ("Windows protected your PC": the file is unsigned; *More info*, then *Run anyway*, if you trust where it came from). If Windows Security or another antivirus program blocks or removes it instead, do not switch protection off to get round that: leave it blocked and make the program from the source (README.md, *Getting an EXE*). Nothing in this program needs protection to be off.

---

## 4. A window has no paper, or the paper looks wrong

A window gets no paper if it is any of these. All are on purpose.

| Why | What to do |
| --- | --- |
| **It runs as administrator** (more rights than the desk) | Nothing: the desk will not frame a window it could not safely command |
| It is **full-screen** (a game, a video) | Nothing: it is left entirely alone, and notices never pop over it |
| It has **no title bar** (many launchers, splash screens, overlays) | Nothing |
| It is a **tool window**, a **dialog owned by another window**, a pop-up, or marked non-activating | Nothing |
| It is **hidden, cloaked** (on another virtual desktop) or **click-through** | Nothing |
| It is **smaller than 120 × 60** or has **no title** | Nothing |
| It is **maximised** and *Paper on maximised windows* is off | Turn it on; with it on, a maximised window has a small folded corner at its lower right and no paper round it |
| The program is on the **Programs left alone** list | Remove it from *Settings → Window integration* |

To see whether the paper is the cause of a problem with some program, turn **Paper round windows**
off: every window is then left exactly as Windows draws it.

**The paper's header sits above the program's own title bar.** The program keeps its own title bar
and frame (the desk does not remove them), so a program that draws its own odd frame can look
doubled under the paper.

**Windows' own *Show desktop* (Win+D)** can raise the real desktop above the desk until you press it
again, or press Escape, or use the icon.

**The desk covers the wallpaper and desktop icons** while it is shown (behind the windows), because it
*is* the wallpaper. The taskbar is never covered. *Put the desk away* gives you the icons back.

---

## 5. Shortcut keys

Defaults: `Ctrl+Alt+D` drawer · `Ctrl+Alt+A` bookshelf · `Ctrl+Alt+N` post box · `Ctrl+Alt+C` Control
Panel · `Ctrl+Alt+M` memo pad.

- **Another program already holds the chord.** The desk leaves it alone and tells you once (a letter in
  the post box, and the *Keyboard shortcuts* page says which). Pick another chord there.
- **AltGr keyboards.** Many keyboard layouts (German, Polish, Czech, Spanish, …) treat **AltGr as
  Ctrl+Alt**, so `Ctrl+Alt+D` can collide with typing a character. Choose chords with a different
  shape (for example add Shift) in *Settings → Keyboard shortcuts*.
- **Win-key chords** such as `Win+Ctrl+letter` are often refused by Windows, and are reported, not
  forced.
- **A chord is refused as unsafe** if it would take over ordinary typing (a single modifier, or Shift
  alone) or if two pieces of furniture would share it. The page says why.
- **Windows keeps some chords for itself**: `Win+L` and `Ctrl+Alt+Delete` can never be used.
- **No chords at all:** *Use shortcuts* off in the same page. The icon and the command line still work.

The desk uses `RegisterHotKey`, never a keyboard hook, so it sees only the chords it registered, never
what you type.

---

## 6. Folded windows, Discard and unsaved work

- **Fold** minimises the window. The program is untouched and keeps running; its taskbar button stays.
  The window appears as a small folded card on the desk and in the drawer ("Folded on the desk").
- **Unfold** (from the card, the drawer, or *Unfold all my windows*) restores it, and brings it to the
  front. A window folded while maximised comes back maximised.
- **Discard is a polite request to close**, exactly what the window's own close button sends. The
  program decides: it may ask *"Save changes?"*, or refuse. **The desk never forces anything and never
  ends a process.** If the program has not closed, the sheet shows that it was only asked. To close it
  for real, answer the program's question, or close it yourself.
- **Windows folded when you quit the desk** are unfolded first (*Settings → Startup → Unfold windows
  when the desk quits*, on by default). If you turned it off, they stay minimised and `--restore-windows`
  brings them back later.
- **A window moved entirely off the screen** (a monitor was unplugged) is moved back onto a screen when
  it is restored or opened.
- At most **24** cards are shown on the desk (all folded windows are still in the drawer).

---

## 7. Drawing, speed and a dark desk

The room is drawn **by the processor, not the graphics card** (there is no GPU path), once, and kept
on disk.

- **Slow to appear the first time**, quick afterwards. A large or high-resolution screen takes
  longer (a 1920 × 1080 room took about four seconds on two slow cores). Changing the quality, a
  setting that changes the room, or the screen size draws it again.
- **The desk feels slow.** *Settings → Graphics → Quality*: **Auto** chooses for the machine (and
  falls back to a plainer level by itself if a picture takes too long); try **Low** or
  **Compatibility**. *Show the frame rate* writes the speed in a corner. Turning **Animations** off
  (*Settings → Behaviour*) or *Reduce motion* (*Accessibility*) also helps.
- **Only plain dark wood is shown**, and a letter in the post box says "could not draw the room". The
  picture could not be made (usually too little memory for a very large screen). Try a lower quality;
  the desk and your windows keep working. Delete the `cache\room` folder if you suspect a bad cache.
- **Remote Desktop** is detected and the plainest drawing (Compatibility) is used.
- **Several monitors and scaling.** There is one desk per monitor, drawn at that monitor's size and
  scale; plugging or unplugging a screen, or changing its scale, redraws it. This is among the
  untested parts; if a sheet lands on the wrong monitor or the wrong size, report the layout.

The Diagnostics page (*Settings → Diagnostics*) says what quality was chosen, how long each picture
took, and how many windows have paper.

---

## 8. Sound

Sounds are **off** until you turn them on (*Settings → Audio → Sounds*, or the welcome page). They are
made by the program (no recordings) and played through Windows' default output at the volume on that
page, which is separate from Windows' volume. *Ring the bell* plays one so you can judge it. If there
is silence, check that Windows is not muted. **The sounds have only ever been measured, never
listened to**; if one is harsh, too loud or wrong, that is useful to hear.

---

## 9. Starting with Windows

*Start with Windows* is **off** unless you turn it on (tray menu, *Settings → Startup*, or the welcome
page). It adds one value to your own list of start-up programs. With it, the desk starts at sign-in
*behind* your windows and does not take the keyboard.

- **To switch it off without the desk's help:** Settings → Apps → Startup, or Task Manager → Startup
  apps, and turn **Walnut Desk** off. Or delete the value `WalnutDesk` under
  `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`.
- **If the desk crashes every time it starts**, each sign-in shows a message and then your normal
  desktop; turn start-up off as above. There is no crash-loop guard yet.
- If *Start with Windows* seems on but the desk does not start, the value may point to a program that
  was moved or deleted; turn it off and on again.

---

## 10. The notification-area icon

- **Hidden under ^**: Windows 11 does this to new icons. Drag it out.
- **An icon left behind** after a crash disappears when the pointer passes over it (a Windows
  behaviour).
- **Gone after Explorer restarted**: the desk adds it again by itself.
- **The tray menu stops the desk's timers while it is open** (Windows menus run their own loop), so a
  clock may jump when you close it.

---

## 11. Your notes, calendar and settings

Everything is under `%LOCALAPPDATA%\WalnutDesk\data\` (or the portable folder) and is plain JSON text.

- **A file could not be read.** The desk never deletes or overwrites it blindly. It is kept beside the
  originals as `memo.json.bad-<time>` (the newest five of each are kept), the copy from the previous
  save (`memo.json.bak`) is used if there is one, and a letter in the post box says what happened.
  *Settings* does the same, copying the unreadable file aside and using the standard settings.
- **To get an older version back by hand:** quit the desk, then copy `memo.json.bak` over
  `memo.json` (or a `.bad-` file, if you can read it, once you have mended it).
- **To reset the settings:** quit the desk and rename `settings.json`; the next start writes a fresh
  one. Your notes, calendar, drawer and letters are separate files and are not touched.
- **To start with nothing at all:** quit the desk and rename the whole `WalnutDesk` folder.
- **The memo pad saves a moment after you stop typing** (*Settings → Calendar and notes → Memo saves
  after*), and again when the desk quits or the session ends. If the disk refuses a write, the pad says
  so and tries again; nothing you typed is dropped.
- **Text from a newer version of the program** is read as if current (there is no version negotiation
  yet).

---

## 12. Reading the log and reporting a problem

- The log is `%LOCALAPPDATA%\WalnutDesk\logs\WalnutDesk.log` (it rolls at 1 MB and keeps three older
  files). *Settings → Diagnostics → Open the log folder* opens it. *Log detail* there turns on more
  lines.
- Crash reports are `crash-*.txt` in the same folder.
- *Settings → Diagnostics → Copy to the clipboard* copies a summary: version, drawing level, screens
  and scales, counts, shortcut status, whether the last run ended as asked. It contains folder paths,
  which include your Windows user name.
- **Read before you share.** Logs and crash reports stay on your computer and are never sent
  anywhere, but a few log lines (for example when a window is brought back onto the screen) contain
  **window titles**, and error messages can contain file names.

What helps most: the Windows version and build, whether the display is scaled or has several
monitors, what you did, what you expected, the last lines of the log, and any crash report.

---

## 13. Uninstalling goes wrong

- *"The desk is still running"*: use the tray icon → **Quit**, then run the uninstaller again. It never
  ends the program from outside.
- *The program folder will not delete*: something still has a file open. Quit the desk, close any
  window showing that folder, and try again.
- **Your data is kept** by default, in `%LOCALAPPDATA%\WalnutDesk`. Delete that folder yourself, or
  uninstall with `-RemoveUserData`.
- *Start with Windows* is removed by the uninstaller, but only if it points at this program (section 9
  says how to check).
