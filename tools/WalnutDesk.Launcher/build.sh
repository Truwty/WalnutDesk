#!/usr/bin/env bash
# STATUS: used to make the launcher of the test build on Linux. Never run on Windows (the launcher it makes has not been either).
#
# Builds WalnutDesk.exe, the small native launcher (launcher.c), with MinGW-w64, for a computer that has no .NET SDK for Windows to make the official
# one (scripts\publish.ps1 does that on Windows; prefer it).
#
#     tools/WalnutDesk.Launcher/build.sh [output-folder]          default: artifacts/launcher
#
# Needs: x86_64-w64-mingw32-gcc, x86_64-w64-mingw32-windres, x86_64-w64-mingw32-objdump (on Ubuntu: gcc-mingw-w64-x86-64 binutils-mingw-w64-x86-64) and python3.
# The names, the version and the company come from Branding.props, the manifest is the program's own (src/WalnutDesk.App/app.manifest), and the
# icon is assets/icons/WalnutDesk.ico, so nothing here is a second copy of them.
#
# After building, the script reads the finished file back and refuses to finish if it is not a 64-bit windowed program or if it imports anything
# from the list of things the launcher must never use (network, starting programs, writing to the registry or to disk).
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../.." && pwd)"
out="${1:-$root/artifacts/launcher}"

for tool in x86_64-w64-mingw32-gcc x86_64-w64-mingw32-windres x86_64-w64-mingw32-objdump python3; do
    command -v "$tool" > /dev/null || { echo "build.sh: '$tool' was not found (see the notes at the top of this file)." >&2; exit 2; }
done

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
mkdir -p "$out"

# the names, from the one place they are kept
eval "$(python3 -I - "$root/Branding.props" <<'PY'
import sys, xml.etree.ElementTree as ET
t = ET.parse(sys.argv[1])
def get(name):
    n = t.find('.//' + name)
    if n is None or not (n.text or '').strip():
        sys.exit('Branding.props has no value for ' + name)
    return n.text.strip()
import shlex
print('product=' + shlex.quote(get('BrandProductName')))
print('exe=' + shlex.quote(get('BrandExeName')))
print('version=' + shlex.quote(get('BrandVersion')))
print('company=' + shlex.quote(get('BrandCompany')))
PY
)"

IFS=. read -r major minor patch _ <<< "${version}.0"
file_version="${major:-0},${minor:-0},${patch:-0},0"

cp "$root/assets/icons/WalnutDesk.ico" "$work/WalnutDesk.ico"
cp "$root/src/WalnutDesk.App/app.manifest" "$work/app.manifest"
sed -e "s|@FILE_VERSION@|$file_version|g" -e "s|@VERSION@|$version|g" -e "s|@PRODUCT@|$product|g" -e "s|@EXE@|$exe|g" -e "s|@COMPANY@|$company|g" \
    "$here/launcher.rc.in" > "$work/launcher.rc"

(cd "$work" && x86_64-w64-mingw32-windres --input launcher.rc --output launcher.res.o --output-format=coff)

x86_64-w64-mingw32-gcc -std=c11 -O2 -Wall -Wextra -Werror -pedantic \
    -D_WIN32_WINNT=0x0A00 -DWINVER=0x0A00 \
    "-DWD_PRODUCT_NAME=L\"$product\"" "-DWD_APP_DLL=L\"$exe.dll\"" \
    -municode -mwindows -static -s \
    -Wl,--dynamicbase -Wl,--nxcompat -Wl,--high-entropy-va -Wl,--tsaware \
    "$here/launcher.c" "$work/launcher.res.o" -o "$out/$exe.exe" \
    -lshell32 -ladvapi32 -luser32 -lkernel32

# ---- read it back ------------------------------------------------------------------------------------------------------------------------------
dump="$work/dump.txt"
x86_64-w64-mingw32-objdump -p "$out/$exe.exe" > "$dump"

grep -q "^Subsystem[[:space:]]*00000002" "$dump"              || { echo "build.sh: the program is not a windowed (GUI) program." >&2; exit 3; }
grep -q "pei-x86-64" "$dump"                                   || { echo "build.sh: the program is not a 64-bit program." >&2; exit 3; }
characteristics="$(sed -n 's/^DllCharacteristics[[:space:]]*//p' "$dump" | head -n 1)"
# address-space randomisation (0x40), the 64-bit form of it (0x20) and "no code in data" (0x100) must all be on
[ -n "$characteristics" ] && [ $(( 0x$characteristics & 0x160 )) -eq $(( 0x160 )) ] || { echo "build.sh: the program does not ask for ASLR and DEP (DllCharacteristics $characteristics)." >&2; exit 3; }

imports="$(sed -n 's/^[[:space:]]*DLL Name: //p' "$dump" | tr 'A-Z' 'a-z' | sort -u)"
echo "imports from: $(echo "$imports" | tr '\n' ' ')"
for forbidden_library in ws2_32.dll wsock32.dll wininet.dll winhttp.dll urlmon.dll mswsock.dll dnsapi.dll iphlpapi.dll netapi32.dll crypt32.dll wintrust.dll; do
    if echo "$imports" | grep -qx "$forbidden_library"; then echo "build.sh: the launcher imports $forbidden_library, which it must never use." >&2; exit 3; fi
done
# the functions (every name in the import tables)
names="$(grep -E '^[[:space:]]+[0-9a-f]+[[:space:]]+[0-9a-f]+[[:space:]]+[A-Za-z_][A-Za-z0-9_@]*$' "$dump" | awk '{print $3}' | sort -u)"
for pattern in '^CreateProcess' '^ShellExecute' '^WinExec$' '^Reg(Set|Create|Delete|Save|Load|Restore)' '^(WriteFile|CreateFile|DeleteFile|MoveFile|CopyFile|RemoveDirectory|CreateDirectory)' \
               '^(WinHttp|Internet|URLDownload|socket|connect|send|recv|WSA)' '^(SetEnvironmentVariable|SetCurrentDirectory)' '^(OpenProcess|WriteProcessMemory|ReadProcessMemory|VirtualAllocEx|CreateRemoteThread)' \
               '^(SetWindowsHook|GetAsyncKeyState|GetKeyState|keybd_event|SendInput)'; do
    hit="$(echo "$names" | grep -E "$pattern" || true)"
    if [ -n "$hit" ]; then echo "build.sh: the launcher imports a function it must never use: $hit" >&2; exit 3; fi
done

size="$(stat -c %s "$out/$exe.exe")"
echo "built $out/$exe.exe ($size bytes)"
echo "$names" | tr '\n' ' ' | fold -s -w 150; echo
