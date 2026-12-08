#!/usr/bin/env bash
# STATUS: used to make the test build zip on Linux. The zip it makes has never been run on Windows.
#
# Makes   artifacts/test-build/<ExeName>-<version>-win-x64-test-build.zip   (and SHA256SUMS.txt beside it):
#   * the program, published for any computer that has the .NET 10 runtime (framework-dependent), so it is plain .NET code and does not depend on where it was built
#   * WalnutDesk.exe, the launcher from this folder (build.sh), after selftest.sh has checked that very file under Wine when Wine is there
#   * portable.flag, Branding.props, the licences (LICENSE, NOTICE.md and LICENSES/DEsk-MIT.txt, DEsk's own licence word for word), the guides scripts\package.ps1 also packs,
#     and READ-ME-FIRST.txt
#   * beside that folder in the same zip, WalnutDesk-source-for-GitHub: the whole repository as it is to be uploaded to GitHub (README.md and the pictures and videos it
#     shows are in it; folders that are rebuilt, such as bin, obj and artifacts, are left out)
#
# This is the stand-in for scripts\package.ps1, which needs Windows and the .NET SDK's Windows packages. Prefer that one when you can run it.
#
#     tools/WalnutDesk.Launcher/make-test-build.sh
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../.." && pwd)"
out="$root/artifacts/test-build"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

command -v dotnet > /dev/null || { echo "make-test-build.sh: dotnet was not found." >&2; exit 2; }
command -v python3 > /dev/null || { echo "make-test-build.sh: python3 was not found." >&2; exit 2; }

eval "$(python3 -I - "$root/Branding.props" <<'PY'
import sys, shlex, xml.etree.ElementTree as ET
t = ET.parse(sys.argv[1])
def get(name):
    n = t.find('.//' + name)
    if n is None or not (n.text or '').strip():
        sys.exit('Branding.props has no value for ' + name)
    return n.text.strip()
for variable, name in (('product', 'BrandProductName'), ('exe', 'BrandExeName'), ('version', 'BrandVersion')):
    print(variable + '=' + shlex.quote(get(name)))
PY
)"
base="$exe-$version-win-x64-test-build"
github="$exe-source-for-GitHub"

echo "== the program (published for any computer with the .NET 10 runtime)"
dotnet publish "$root/src/WalnutDesk.App/WalnutDesk.App.csproj" -c Release -p:WalnutWindowsTfm=net10.0 -p:UseAppHost=false -p:DebugType=None -p:DebugSymbols=false \
    --nologo -v q -clp:NoSummary -o "$work/published"
[ -f "$work/published/$exe.dll" ] && [ -f "$work/published/$exe.runtimeconfig.json" ] || { echo "make-test-build.sh: the publish did not make $exe.dll and its runtimeconfig." >&2; exit 3; }

echo "== the launcher"
"$here/build.sh" "$work/launcher" | grep -E '^(built|imports)'

selftest="skipped (Wine was not found on this computer)"
if command -v wine64 > /dev/null || [ -x /usr/lib/wine/wine64 ]; then
    echo "== the launcher's self-test under Wine (this takes about a minute)"
    if ! "$here/selftest.sh" "$work/launcher/$exe.exe" > "$work/selftest.txt" 2>&1; then cat "$work/selftest.txt" >&2; echo "make-test-build.sh: the launcher failed its self-test; nothing was packed." >&2; exit 4; fi
    selftest="$(tail -n 1 "$work/selftest.txt") (under Wine, against a stand-in for the .NET host)"
fi
echo "   $selftest"

echo "== the zip"
stage="$work/stage/$base"
mkdir -p "$stage"
cp -r "$work/published/." "$stage/"
cp "$work/launcher/$exe.exe" "$stage/$exe.exe"
cp "$root/Branding.props" "$stage/Branding.props"
: > "$stage/portable.flag"
for document in LICENSE NOTICE.md docs/INSTALLATION.md docs/TROUBLESHOOTING.md docs/WINDOWS_LIMITATIONS.md; do
    [ -f "$root/$document" ] && cp "$root/$document" "$stage/$(basename "$document")"
done
# the licence notices that travel with the program: DEsk's own licence, word for word, is named in NOTICE.md and README.md
[ -f "$root/LICENSES/DEsk-MIT.txt" ] || { echo "make-test-build.sh: LICENSES/DEsk-MIT.txt is missing." >&2; exit 5; }
mkdir -p "$stage/LICENSES"
cp "$root"/LICENSES/* "$stage/LICENSES/"

# the repository, as it is to be uploaded to GitHub (README.md and the pictures and videos it shows are in it)
python3 -I - "$root" "$work/stage/$github" <<'PY'
import fnmatch, os, shutil, sys
root, target = sys.argv[1:3]
skip_dirs = {'bin', 'obj', 'artifacts', 'dist', '.vs', '__pycache__', 'node_modules'}
skip_files = ('*.user', '*.log', '*.tmp')
count = 0
for folder, dirs, files in os.walk(root):
    dirs[:] = sorted(d for d in dirs if d not in skip_dirs)
    for name in sorted(files):
        if any(fnmatch.fnmatch(name, pattern) for pattern in skip_files):
            continue
        source = os.path.join(folder, name)
        destination = os.path.join(target, os.path.relpath(source, root))
        os.makedirs(os.path.dirname(destination), exist_ok=True)
        shutil.copyfile(source, destination)
        count += 1
print('   the repository copy:', count, 'files')
PY

python3 -I - "$here/READ-ME-FIRST.txt.in" "$stage/READ-ME-FIRST.txt" "$product" "$version" "$exe" <<'PY'
import sys
template, target, product, version, exe = sys.argv[1:6]
text = open(template, encoding='utf-8').read()
for key, value in (('@PRODUCT@', product), ('@VERSION@', version), ('@EXE@', exe)):
    text = text.replace(key, value)
assert '@' not in text.replace('@ ', ''), 'a placeholder was left in READ-ME-FIRST.txt'
open(target, 'w', encoding='utf-8', newline='').write(text.replace('\r\n', '\n').replace('\n', '\r\n'))
PY

sdk="$(dotnet --version)"; gcc_version="$(x86_64-w64-mingw32-gcc --version | head -n 1)"
launcher_sum="$(sha256sum "$stage/$exe.exe" | cut -d' ' -f1)"
cat > "$stage/BUILD-INFO.txt" <<INFO
$product $version, test build
Made:        $(date -u +%Y-%m-%dT%H:%MZ) on $(uname -sr), not on Windows
.NET SDK:    $sdk (the program was compiled for net10.0 and runs on the .NET 10 runtime)
Launcher:    $exe.exe, built with $gcc_version; SHA-256 $launcher_sum
Launcher test: $selftest
Never run on Windows: the program, this launcher, and everything in this zip.
INFO
sed -i 's/$/\r/' "$stage/BUILD-INFO.txt"

mkdir -p "$out"
rm -f "$out/$base.zip"
python3 -I - "$work/stage" "$base" "$out/$base.zip" "$github" <<'PY'
import os, sys, zipfile
stage, base, target, github = sys.argv[1:5]
with zipfile.ZipFile(target, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for top in (base, github):
        for folder, dirs, files in os.walk(os.path.join(stage, top)):
            dirs.sort()
            for name in sorted(files):
                full = os.path.join(folder, name)
                z.write(full, os.path.relpath(full, stage).replace(os.sep, '/'))
PY
(cd "$out" && sha256sum "$base.zip" > SHA256SUMS.txt)
echo "made $out/$base.zip ($(stat -c %s "$out/$base.zip") bytes)"
cat "$out/SHA256SUMS.txt"
