#!/usr/bin/env bash
# STATUS: run on Linux under Wine. It is not Windows, and the host it talks to is a stand-in (fake_hostfxr.c), not .NET.
#
# Starts the launcher the way Windows would and checks what it does, against a stand-in for hostfxr.dll that writes down what it was given:
#   * which .NET folder it picks (environment variables first, then the registry value, then %ProgramFiles%\dotnet) and which hostfxr.dll in it (the newest
#     release; not a pre-release of the same number; not a folder without the library; not a folder whose name is not a version)
#   * that the arguments, the path of the program, the .NET folder and the path of WalnutDesk.dll reach the host exactly, in a folder with spaces and non-ASCII letters
#   * that the host's exit code is the launcher's exit code
#   * that every way of not being able to start ends in a message box (seen in Wine's call trace) and exit code 6, and that nothing else is started
#
#     tools/WalnutDesk.Launcher/selftest.sh path/to/WalnutDesk.exe
#
# Needs: wine64, x86_64-w64-mingw32-gcc (to build the stand-ins), python3. It leaves nothing outside a temporary folder.
set -uo pipefail

launcher="$(readlink -f "${1:?usage: selftest.sh path/to/WalnutDesk.exe}")"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PATH="$PATH:/usr/lib/wine"      # where Ubuntu puts wine64 and wineserver
for tool in wine64 x86_64-w64-mingw32-gcc python3; do
    command -v "$tool" > /dev/null || { echo "selftest.sh: '$tool' was not found." >&2; exit 2; }
done

work="$(mktemp -d)"
unset DOTNET_ROOT DOTNET_ROOT_X64 FAKE_HOSTFXR_LOG FAKE_HOSTFXR_RC
winedebug="-all"
# Every Wine call runs in a clean environment: only what is listed here reaches it. (On the machine this was written on, Wine's loader aborted with
# "free(): invalid pointer" in the ordinary environment, and it also keeps the person's own DOTNET_ROOT out of the checks.)
w() {
    local pass=() name
    for name in DOTNET_ROOT DOTNET_ROOT_X64 FAKE_HOSTFXR_LOG FAKE_HOSTFXR_RC; do
        if [ -n "${!name+set}" ]; then pass+=("$name=${!name}"); fi
    done
    env -i HOME="${HOME:-/root}" LANG=C.UTF-8 PATH="/usr/bin:/bin:/usr/lib/wine" WINEPREFIX="$work/prefix" WINEARCH=win64 WINEDLLOVERRIDES="mscoree,mshtml=" WINEDEBUG="$winedebug" "${pass[@]}" "$@"
}
trap 'w wineserver -k 2>/dev/null; rm -rf "$work"' EXIT

failures=0
passes=0
check() { # name, expected, actual
    if [ "$2" == "$3" ]; then passes=$((passes + 1)); printf '  ok    %s\n' "$1"
    else failures=$((failures + 1)); printf '  FAIL  %s\n          expected: %s\n          actual:   %s\n' "$1" "$2" "$3"; fi
}
contains() { # name, text that must be in the file, file
    if grep -qF -- "$2" "$3"; then passes=$((passes + 1)); printf '  ok    %s\n' "$1"
    else failures=$((failures + 1)); printf '  FAIL  %s\n          "%s" is not in %s\n' "$1" "$2" "$3"; fi
}
unix() { sed -e 's|^[A-Za-z]:||' -e 's|\\|/|g'; }   # Z:\tmp\x  ->  /tmp/x (Wine shows the Linux root as drive Z:)

echo "building the stand-ins"
x86_64-w64-mingw32-gcc -O2 -Wall -Wextra -Werror -shared -static -s -o "$work/hostfxr.dll" "$here/fake_hostfxr.c" || exit 2
printf 'int __stdcall DllMainCRTStartup(void *a, unsigned b, void *c) { (void)a; (void)b; (void)c; return 1; }\n' > "$work/nothing.c"
x86_64-w64-mingw32-gcc -O2 -shared -nostdlib -s -o "$work/nothing.dll" "$work/nothing.c" -Wl,--entry=DllMainCRTStartup || exit 2

echo "starting Wine (the first start makes its folder; it takes a little while)"
w timeout 180 wine64 wineboot --init > /dev/null 2>&1; w wineserver -w 2>/dev/null

# the program folder: a name with spaces and letters that are not ASCII, with the launcher and a file standing in for WalnutDesk.dll
app="$work/Wälnut Dësk – 日本"
mkdir -p "$app"
cp "$launcher" "$app/WalnutDesk.exe"
: > "$app/WalnutDesk.dll"

fxr() { # folder, version[, library file]: a .NET folder holding a hostfxr of that version
    mkdir -p "$1/host/fxr/$2"
    cp "${3:-$work/hostfxr.dll}" "$1/host/fxr/$2/hostfxr.dll"
}
dotnetA="$work/dotnet A"          # has several versions, to see which one is picked
for v in 9.0.20 10.0.2 10.0.15 10.0.20-rc.1 10.0.20 ; do fxr "$dotnetA" "$v"; done
mkdir -p "$dotnetA/host/fxr/10.0.99"            # newer, but no library in it
mkdir -p "$dotnetA/host/fxr/not-a-version"
cp "$work/hostfxr.dll" "$dotnetA/host/fxr/not-a-version/hostfxr.dll"
dotnetB="$work/dotnet B"; fxr "$dotnetB" 10.0.1
empty="$work/empty"; mkdir -p "$empty"

log="$work/host.log"; trace="$work/trace.txt"
launch() { # runs the launcher in $app with the arguments given; the exit code is in $code
    rm -f "$log"
    ( cd "$app" && FAKE_HOSTFXR_LOG="Z:${log//\//\\}" w timeout 60 wine64 "$app/WalnutDesk.exe" "$@" > /dev/null 2> "$trace" )
    code=$?
}
logged() { sed -n "s/^$1=//p" "$log" | head -n 1 | tr -d '\r'; }

echo
echo "which .NET folder and which hostfxr.dll"
DOTNET_ROOT="Z:${dotnetA//\//\\}" launch
check "DOTNET_ROOT: the newest release is used (10.0.20, not the pre-release, not the empty 10.0.99, not 'not-a-version')" "$dotnetA/host/fxr/10.0.20/hostfxr.dll" "$(logged fxr | unix)"
check "DOTNET_ROOT: the .NET folder is passed on" "$dotnetA" "$(logged root | unix)"
check "a successful host means exit code 0" "0" "$code"

DOTNET_ROOT_X64="Z:${dotnetB//\//\\}" DOTNET_ROOT="Z:${dotnetA//\//\\}" launch
check "DOTNET_ROOT_X64 comes before DOTNET_ROOT" "$dotnetB/host/fxr/10.0.1/hostfxr.dll" "$(logged fxr | unix)"
DOTNET_ROOT_X64="Z:${empty//\//\\}" DOTNET_ROOT="Z:${dotnetA//\//\\}" launch
check "a DOTNET_ROOT_X64 with no runtime in it is passed over" "$dotnetA/host/fxr/10.0.20/hostfxr.dll" "$(logged fxr | unix)"
DOTNET_ROOT="Z:${dotnetB//\//\\}\\" launch
check "a trailing backslash is taken off the .NET folder" "$dotnetB" "$(logged root | unix)"

# the registry value the .NET installer writes
python3 -I - "$work/install.reg" "$dotnetB" <<'PY'
import sys
path = 'Z:' + sys.argv[2].replace('/', '\\\\') + '\\\\'
open(sys.argv[1], 'w', encoding='utf-8').write('Windows Registry Editor Version 5.00\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\dotnet\\Setup\\InstalledVersions\\x64]\r\n"InstallLocation"="%s"\r\n' % path)
PY
w wine64 regedit /S "Z:${work//\//\\}\\install.reg" > /dev/null 2>&1; w wineserver -w 2>/dev/null
launch
check "the registry value is used when no variable is set" "$dotnetB/host/fxr/10.0.1/hostfxr.dll" "$(logged fxr | unix)"
check "the registry value's trailing backslash is taken off" "$dotnetB" "$(logged root | unix)"
DOTNET_ROOT="Z:${dotnetA//\//\\}" launch
check "a variable comes before the registry" "$dotnetA/host/fxr/10.0.20/hostfxr.dll" "$(logged fxr | unix)"

w wine64 reg delete 'HKLM\SOFTWARE\dotnet' /f > /dev/null 2>&1; w wineserver -w 2>/dev/null
launch
check "with no variable and no registry value there is no .NET (exit code 6)" "6" "$code"
programfiles="$work/prefix/drive_c/Program Files/dotnet"
fxr "$programfiles" 10.0.1
launch
check "%ProgramFiles%\\dotnet is the last place looked" 'C:\Program Files\dotnet\host\fxr\10.0.1\hostfxr.dll' "$(logged fxr)"
check "...and it is passed on as the .NET folder" 'C:\Program Files\dotnet' "$(logged root)"
rm -rf "$programfiles"

echo
echo "what reaches the host"
DOTNET_ROOT="Z:${dotnetA//\//\\}" launch --data "C:\\some folder\\here" plain "with \"quotes\""
check "the program's own path is the host path" "$app/WalnutDesk.exe" "$(logged host | unix)"
check "WalnutDesk.dll beside it is the application" "$app/WalnutDesk.dll" "$(logged app | unix)"
check "the number of arguments" "5" "$(logged argc)"
check "argument 0 is the full path of the program" "$app/WalnutDesk.exe" "$(logged argv0 | unix)"
check "argument 1" "--data" "$(logged argv1)"
check "argument 2 (spaces and backslashes kept)" 'C:\some folder\here' "$(logged argv2)"
check "argument 3" "plain" "$(logged argv3)"
check "argument 4 (quotes kept)" 'with "quotes"' "$(logged argv4)"
DOTNET_ROOT="Z:${dotnetA//\//\\}" launch
check "no arguments is one argument: the program itself" "1" "$(logged argc)"

echo
echo "the host's exit code is the launcher's"
for rc in 0 1 3 6 42; do
    FAKE_HOSTFXR_RC=$rc DOTNET_ROOT="Z:${dotnetA//\//\\}" launch
    check "exit code $rc" "$rc" "$code"
done

echo
echo "every way of not starting ends in a message box and exit code 6"
# Wine's call trace, limited to the one call that matters, shows the text each message box was given
w wine64 reg add 'HKCU\Software\Wine\Debug' /v RelayInclude /d 'user32.MessageBoxW' /f > /dev/null 2>&1; w wineserver -w 2>/dev/null
winedebug="+relay"
dialog() { # name, expected exit code, text the message must hold (the environment for the run is given before the call)
    launch
    check "$1: exit code" "$2" "$code"
    contains "$1: a message box was asked for" "MessageBoxW" "$trace"
    contains "$1: it says: $3" "$3" "$trace"
}
dialog "no .NET anywhere" 6 ".NET 10 Runtime"
mv "$app/WalnutDesk.dll" "$app/WalnutDesk.dll.away"
DOTNET_ROOT="Z:${dotnetA//\//\\}" dialog "WalnutDesk.dll missing" 6 "is missing from the folder"
mv "$app/WalnutDesk.dll.away" "$app/WalnutDesk.dll"
dotnetC="$work/dotnet C"; fxr "$dotnetC" 10.0.1 "$work/nothing.dll"
DOTNET_ROOT="Z:${dotnetC//\//\\}" dialog "a hostfxr.dll without the entry point" 6 "entry point"
dotnetD="$work/dotnet D"; mkdir -p "$dotnetD/host/fxr/10.0.1"; echo "this is not a library" > "$dotnetD/host/fxr/10.0.1/hostfxr.dll"
DOTNET_ROOT="Z:${dotnetD//\//\\}" dialog "a hostfxr.dll that is not a library" 6 "could not be loaded"

echo
echo "$passes checks passed, $failures failed"
[ "$failures" -eq 0 ]
