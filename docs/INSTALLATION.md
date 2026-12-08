# Installing and running Walnut Desk for Windows

> **Honest status.** This program and every script on this page were written on a Linux machine
> with no access to Windows. The program compiles there and its logic is tested against a fake
> Windows, but **none of it, and none of these scripts, has been run on Windows**. What follows is
> what the scripts are written to do. If a step does not do that, it is a bug, and
> [TROUBLESHOOTING.md](TROUBLESHOOTING.md) says what to look at. The full list of what has and has
> not been run is in [ARCHITECTURE.md](ARCHITECTURE.md#verification-matrix).

Nothing here replaces the Windows shell, touches the sign-in screen, needs administrator rights, or
changes a security setting. If you only want to *try* it, the portable zip (section 4) leaves
nothing behind but its own folder.

---

## 1. What you need

| For | You need |
| --- | --- |
| **Running** a package | Windows 11 (64-bit). The program checks at start and refuses on anything older than Windows 10 version 1809; Windows 10 is not a target and nothing has been done to make it look right there |
| Running a **framework-dependent** publish | The .NET 10 runtime (the Desktop Runtime includes it). The default publish is *self-contained* and needs nothing |
| Running the Linux-made **test build** (section 4) | The .NET 10 Runtime for x64 (the plain Runtime is enough). If it is missing the launcher says so in a message box and changes nothing |
| **Building** from source | The .NET 10 SDK (`global.json` asks for 10.0.100 or a newer feature band) and Windows PowerShell 5.1 or newer, which Windows already has |
| Building `setup.exe` (optional) | [Inno Setup 6](https://jrsoftware.org/isinfo.php). Without it `package.ps1` makes the two zip files and says it did not make the setup program |
| Fonts | None to install. The program draws its own text from the fonts Windows already has (Georgia or Cambria for the paper, Segoe UI for the small print, with fall-backs, and Microsoft YaHei, Malgun Gothic and Yu Gothic for Chinese, Korean and Japanese). No font is shipped |

The program needs no network access and makes no network connections.

---

## 2. Build from source

Open **Windows PowerShell** in the folder that holds `WalnutDesk.sln`.

```powershell
# build everything (the program, its libraries and the tests), Release
powershell -NoProfile -File .\scripts\build.ps1

# or a Debug build from nothing
powershell -NoProfile -File .\scripts\build.ps1 -Configuration Debug -Clean
```

The script checks that this is Windows and that the .NET SDK is new enough, restores the packages,
and builds. **Warnings in the program's own code are errors** (`Directory.Build.props`), so a build
that finishes has none. When it ends it prints where `WalnutDesk.exe` is
(`src\WalnutDesk.App\bin\<Configuration>\…`).

If your PowerShell blocks scripts, run them as shown (`-NoProfile -File …`); if it still says "running
scripts is disabled", add `-ExecutionPolicy Bypass` to that one command. That applies to that run
only and changes nothing on the computer.

Package restore needs NuGet, but only for the tests (`xunit` and friends): the program's own
projects use no packages. If you are offline, build the program alone, which should need no
download: `dotnet build src\WalnutDesk.App -c Release`.

### Run the tests

```powershell
powershell -NoProfile -File .\scripts\test.ps1
powershell -NoProfile -File .\scripts\test.ps1 -Filter "FullyQualifiedName~Quality"
```

[TESTING.md](TESTING.md) says what the tests do and do not prove.

---

## 3. Run it from the build folder (for trying and developing)

```powershell
powershell -NoProfile -File .\scripts\run.ps1 -Build -DataDirectory C:\Temp\desk-trial
```

`-DataDirectory` makes the desk keep its settings, notes, calendar and log in that folder
(`--data`), so a trial never touches your real ones. Anything after the named options is passed to
the program (`--help` lists them).

The desk runs on its own. **To end it:** its tray icon → *Quit*, or run the program again with
`--quit`.

What you should see on the first start: a short welcome page (once), then a dark walnut desk behind
your windows with a sheet of paper round each real window, and a small icon in the notification area.
**Escape** puts the desk behind the windows; the tray icon's *Put the desk away* puts it away
entirely (Windows looks as it always does).

---

## 4. Make packages

```powershell
powershell -NoProfile -File .\scripts\package.ps1
powershell -NoProfile -File .\scripts\package.ps1 -SkipPublish        # reuse an earlier publish
powershell -NoProfile -File .\scripts\package.ps1 -FrameworkDependent # much smaller; needs the .NET runtime
```

This publishes the program (`scripts\publish.ps1`: self-contained, `win-x64` by default; `-Runtime
win-arm64` is available but ARM64 has not been looked at). A **self-contained** publish needs the
.NET runtime pack, which the SDK does not carry: the first time, NuGet downloads it, so that one
step needs a network connection (the program itself never uses the network). `-FrameworkDependent`
needs no download. Then it makes, in `artifacts\package\`:

| File | What it is |
| --- | --- |
| `WalnutDesk-0.1.0-win-x64-portable.zip` | Unpack anywhere and run. Contains a file called `portable.flag`, which makes the desk keep **all** its data in a `WalnutDeskData` folder beside the program, and the licences, guides and README (with its pictures) laid out as in the repository. Nothing else is touched |
| `WalnutDesk-0.1.0-win-x64-setup.zip` | Unpack, then run `install.cmd`: a per-user install (section 5). Contains `uninstall.ps1` |
| `WalnutDesk-0.1.0-win-x64-setup.exe` | **Only if Inno Setup 6 is installed**: a conventional per-user setup program built from `installer\WalnutDesk.iss` |
| `SHA256SUMS.txt` | Checksums of the files above |

(The names follow `Branding.props`; the name is provisional.) When it finishes the script lists what
it made and, separately, **what it did not make and why**.

**None of these files is signed.** Windows SmartScreen will say the publisher is unknown. That is
expected; there is no certificate. Compare the SHA-256 of a download with `SHA256SUMS.txt` if you
want to know it is the file that was built.

> The packages have **not** been tried on another computer. Before handing one on, go through the
> checklist at the end of [TESTING.md](TESTING.md).

### Without a Windows build machine

`scripts\package.ps1` needs the .NET SDK **on Windows**. The self-contained packages carry Microsoft's own launcher (the ".NET apphost", which a Windows SDK has in its own packs) and a copy of the .NET runtime (downloaded from NuGet the first time, as described above). The Linux machine this was written on had neither, and NuGet could not be reached from it, so it could not make the official EXE. There are two other ways to get an EXE. **Neither has been run on Windows.**

**1. Let GitHub build the official packages.** `.github/workflows/windows-build.yml` runs `scripts\package.ps1` and `scripts\test.ps1` on a GitHub-hosted Windows machine and keeps the portable zip, the setup zip, the checksums and the xUnit results on the run's page (*Actions → Windows build → Run workflow*; it also runs when a tag beginning with `v` is pushed). It can only read the repository, uses no secrets, and publishes nothing anywhere; `GitHubWorkflowTests` keeps it that way. What it builds is the same self-contained package as above, so it needs nothing installed. The file was written without access to GitHub or to Windows and has never run: if a step fails, the log on the run's page says which. To put this folder on GitHub use `git` or GitHub Desktop: the web page's *Upload files* takes about 100 files at a time, and this folder has about 250.

**2. The test build.** `tools/WalnutDesk.Launcher/make-test-build.sh` (on Linux: the .NET 10 SDK, MinGW-w64 and Python 3, and Wine if you want its self-test to run) makes `artifacts/test-build/WalnutDesk-0.1.0-win-x64-test-build.zip` and a `SHA256SUMS.txt` beside it. It is *framework-dependent*: the program as .NET code (`WalnutDesk.dll`) plus `WalnutDesk.exe`, a small native launcher built from `tools/WalnutDesk.Launcher/launcher.c`. To run it you need the **.NET 10 Runtime for x64** (free, about 30 MB: <https://dotnet.microsoft.com/download/dotnet/10.0>, or `winget install Microsoft.DotNet.Runtime.10`). The zip also holds `portable.flag` (so that all data stays in a `WalnutDeskData` folder beside the program), the licences (`LICENSE`, `NOTICE.md` and `LICENSES/DEsk-MIT.txt`, DEsk's own licence word for word) and guides the portable zip holds, and a `READ-ME-FIRST.txt` that lists every way back to the normal desktop. Unpack all of it into a folder of its own, open the `WalnutDesk-0.1.0-win-x64-test-build` folder in it and start `WalnutDesk.exe`. Beside that folder the zip holds a second one, `WalnutDesk-source-for-GitHub`: the whole repository as it is to be uploaded (its `README.md` shows the pictures and videos); the program does not need it.

What the launcher is: it does what Microsoft's launcher does, and nothing more. It finds the installed .NET (the environment variables `DOTNET_ROOT_X64` and `DOTNET_ROOT` first, then the install location that the .NET installer records in the registry, which it only reads, then `%ProgramFiles%\dotnet`), loads that folder's `hostfxr.dll` by its full path, and calls `hostfxr_main_startupinfo` with the same five arguments Microsoft's launcher gives it, so the program runs inside the launcher's own process, with the program's own manifest and icon. It starts no other program, makes no network connection, and writes no file, registry value or environment variable; `LauncherSourceTests` fails if its source ever gains one of those abilities.

What was checked, and what was not:

- **Compiled** with MinGW-w64 as `-Wall -Wextra -Werror -pedantic`, with no warnings. The finished file is read back by `build.sh`, which refuses to finish unless it is a 64-bit windowed program with address-space randomisation and data-execution prevention on, and without any import for the network, for starting programs, for writing to the registry or for creating, deleting, moving or copying files. (The import table also lists functions that the MinGW C runtime's own start-up code uses; ARCHITECTURE.md, section 12, names them.) Its manifest, icon and version information were read back too: never elevated, per-monitor DPI, long paths.
- **Run under Wine** by `selftest.sh`, against a stand-in for `hostfxr.dll` that writes down what it was given: which .NET folder is chosen, that the command line, paths and exit code reach the host unchanged (in folders with spaces and non-English letters), and that each way of not being able to start ends in a message box and exit code 6. [TESTING.md](TESTING.md), section 2.3, has the details and the count.
- **Not checked:** anything on real Windows. Wine is not Windows and the stand-in is not .NET, so the launcher has **never started the real .NET host**; I wrote the call to it from my understanding of how Microsoft's launcher works. `RollForward=Major` in the program's configuration lets a newer .NET run the program when 10 is not installed; that is untried too. The launcher is for 64-bit Intel and AMD only, and it is unsigned, so SmartScreen will warn (and some antivirus programs may distrust it; if one blocks it, leave it blocked rather than switching protection off, and use the GitHub or self-built package instead).

---

## 5. Install for your own account

Unpack `…-setup.zip`, open the folder, and double-click **`install.cmd`**. (Or, in PowerShell:
`powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1`. Add `-WhatIf` to see what it
would do and change nothing.)

What it does, and **all** it does:

1. Checks that it is Windows; finds the program files (`app\` beside the script).
2. Refuses to install into a folder that holds other things (your profile, Desktop, Documents,
   `AppData`, Windows, Program Files, a drive's root) or into a non-empty folder that is not an earlier
   install of this program.
3. If a copy of the desk is running from the install folder, **asks it to quit** (it first puts back
   every window it had folded). It never ends the program from outside; if the desk will not quit,
   the install stops and says so.
4. Copies the program into `%LOCALAPPDATA%\Programs\WalnutDesk` (or `-InstallDirectory <folder>`),
   by copying beside it and swapping, and restoring the old folder if the swap fails.
5. Makes a **Start Menu shortcut** (`Walnut Desk.lnk`, in *your* Programs folder; skip with
   `-NoStartMenuShortcut`).
6. Adds an entry under `HKEY_CURRENT_USER\…\Uninstall\WalnutDesk` so Windows' *Installed apps* lists
   it and can remove it.

It does **not**: need administrator rights; write anything under `HKEY_LOCAL_MACHINE`, `Program
Files` or Windows' folders; turn on *Start with Windows* (that is your choice, section 7); change
security settings, the shell, or the sign-in screen; touch your settings, notes or calendar.

Add `-Launch` to start the desk when the install finishes.

**The setup program** (`…-setup.exe`, if you made one) does the same things the usual way: per-user,
no administrator prompt, under `%LOCALAPPDATA%\Programs`, a Start Menu shortcut, an *Installed apps*
entry. Its uninstaller asks the desk to quit and to bring its windows back first. It has never been
compiled or run.

### Updating

Run the new setup the same way. Your settings and notes live in `%LOCALAPPDATA%\WalnutDesk` and are
not touched by an install or an update.

---

## 6. Portable use

Unpack the portable zip anywhere (a USB stick is fine). The file `portable.flag` beside
`WalnutDesk.exe` makes the program keep its data in `WalnutDeskData` next to it. Delete the
folder and nothing remains on the computer, except (if you turned it on) the *Start with Windows*
value, which you should turn off first (section 7). To run from the command line with data somewhere
you choose, use `--data <folder>`.

---

## 7. Start with Windows (only if you ask for it)

**Nothing starts the desk automatically unless you choose it.** To choose it:

- the tray icon's menu → *Start with Windows*, or
- the settings notebook → *Startup* → *Start with Windows*.

Turning it on writes **one value**, named `WalnutDesk`, under
`HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`, holding the path of this program
and `--startup`. Turning it off, or uninstalling, removes it. The program refuses to write or
remove a value that does not start *this* program.

Windows shows it under **Settings → Apps → Startup** and in **Task Manager → Startup apps**, where
you can switch it off without the desk's help. With `--startup` the desk goes *behind* the windows
without taking the keyboard, so signing in is not interrupted.

---

## 8. Command line

`WalnutDesk.exe [options]`. The list is closed; nothing on the command line is ever run as a
command.

| Option | Does |
| --- | --- |
| `--show` | Bring the desk forward |
| `--hide` | Put the desk away (Windows looks as it always does) |
| `--toggle` | Switch between in front of the windows and behind them |
| `--drawer`, `--bookshelf`, `--post`, `--panel`, `--memo`, `--calendar`, `--settings` | Open (or close) that piece of furniture (`--panel` is the Control Panel) |
| `--restore-windows` | Bring back windows the desk folded, and exit. **Works even if the desk will not start** |
| `--quit` | End a running desk (it puts folded windows back first) |
| `--hidden` | Start with the desk put away |
| `--startup` | What Windows passes at sign-in (see section 7) |
| `--data <folder>` | Keep all settings, notes and logs in this folder |
| `--version`, `--help` | Print and exit. A program with no console of its own prints to the console it was started from, if there is one; otherwise it shows a small dialog |

There is **one desk per Windows session**. Run the program again, with or without an option, and the
second copy hands its command to the running one (no option means *bring it forward*) and ends.
A command goes over a named pipe that only your own Windows account can open, as one of the words
above, nothing else.

Exit codes: `0` ok · `1` crashed · `2` bad command line · `3` Windows too old · `4` the running desk
did not answer · `5` the data folder cannot be used · `6` could not start.

### The keyboard

| Chord | Opens |
| --- | --- |
| `Ctrl+Alt+D` | Drawer |
| `Ctrl+Alt+A` | Bookshelf |
| `Ctrl+Alt+N` | Post box |
| `Ctrl+Alt+C` | Control Panel |
| `Ctrl+Alt+M` | Memo pad |

If another program already holds a chord, the desk leaves it alone and tells you once (a letter in
the post box); change it under *Keyboard shortcuts* in the settings notebook. **Win+L** and
**Ctrl+Alt+Delete** are never touched. On keyboards where AltGr is Ctrl+Alt, a chord like
`Ctrl+Alt+D` can collide with typing; see [TROUBLESHOOTING.md](TROUBLESHOOTING.md).

---

## 9. Where things are kept

| What | Where |
| --- | --- |
| Settings, drawer, memo, calendar, post box | `%LOCALAPPDATA%\WalnutDesk\data\` |
| Recovery journal, program index, room cache (safe to delete) | `%LOCALAPPDATA%\WalnutDesk\cache\` |
| Log (`WalnutDesk.log`, rolls at 1 MB) and the newest five `crash-*.txt` | `%LOCALAPPDATA%\WalnutDesk\logs\` |
| Portable | `WalnutDeskData\{data,cache,logs}` beside the program |
| `--data <folder>` | `<folder>\{data,cache,logs}` |

Logs and crash reports stay on the computer and are never sent anywhere. An error message can
contain file names, so read a crash report before you share it.

---

## 10. Uninstall

- **Installed with `install.cmd`:** Settings → Apps → Installed apps → *Walnut Desk for Windows* →
  Uninstall, or run `uninstall.ps1` from the install folder (`-WhatIf` shows what it would do).
- **Installed with `setup.exe`:** the same entry, or its own uninstaller.
- **Portable:** turn *Start with Windows* off, quit the desk, delete the folder.

The uninstaller, in this order: asks a running desk to quit (and to bring back any windows it still
holds); runs `--restore-windows` as a second check; removes the Start Menu shortcut, the *Installed
apps* entry, the program folder, and the *Start with Windows* value **if** it starts this program;
and **keeps your settings, notes, calendar and log** unless you pass `-RemoveUserData` or answer
yes when asked. It never ends a program from outside: if the desk will not quit it stops and tells
you to use the tray icon.

If the desk has gone wrong and you cannot quit it, [TROUBLESHOOTING.md](TROUBLESHOOTING.md) lists
every way back to the ordinary desktop.
