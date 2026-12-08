#!/usr/bin/env bash
# STATUS: used to make the pictures and videos in docs/media (the ones README.md shows). Nothing here needs Windows, and nothing here was recorded from a running desk.
#
# Every picture is drawn by this repository's own code (tools/WalnutDesk.Preview: the room renderer, the 3D furniture renderer, the panels and the paper-corner painter, the
# same code the desk runs), then turned into JPEG, GIF and MP4 files with ImageMagick and ffmpeg. The "windows" in the paper pictures are plain stand-ins.
#
#     tools/make-media.sh [output folder]        (default: docs/media; takes about five minutes on two processors)
#
# Needs: the .NET 10 SDK, ffmpeg (with libx264), and ImageMagick (convert, montage). The text in the pictures is set in DejaVu when Georgia and Segoe UI are not installed, which is
# so on the Linux computer these were made on.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/.." && pwd)"
out="${1:-$root/docs/media}"
for tool in dotnet ffmpeg convert montage; do
    command -v "$tool" > /dev/null || { echo "make-media.sh: $tool was not found." >&2; exit 2; }
done
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
raw="$work/raw"
mkdir -p "$raw" "$out"

echo "== building the preview tool"
dotnet build "$root/tools/WalnutDesk.Preview" -c Release -p:WalnutWindowsTfm=net10.0 -p:WalnutStrict=false --nologo -v q -clp:NoSummary -o "$work/preview"
preview() { dotnet "$work/preview/WalnutDesk.Preview.dll" "$@"; }

echo "== the photographs (the desk, and each panel where the desk puts it)"
preview clip "$raw" stills 1.5 | tail -n 1
echo "== the paper corner (a close-up, three times slower than the desk)"
preview clip "$raw" corner | tail -n 1
echo "== the furniture seen from a moving camera"
preview clip "$raw" depth control,bookshelf,post,drawer 40 stills | tail -n 1
preview clip "$raw" depth | tail -n 1
echo "== the tour"
preview clip "$raw" tour | tail -n 1
preview icon "$raw" | tail -n 1

echo "== turning them into files for a page"
photo() { convert "$raw/$1.png" -resize "${3:-1600}x" -quality 88 -sampling-factor 4:4:4 -strip "$out/$2.jpg"; }
for name in desk drawer bookshelf bookshelf-binder post-box control-panel memo calendar settings; do photo "$name" "$name"; done

# the paper corner, four ways: cut to the part that matters, with a line under each
font="DejaVu-Sans"
crop() { convert "$raw/$1.png" -crop "760x270+$2+$3" +repage "$work/$4.png"; }
crop corner-header-rest 360 215 c1
crop corner-header-hover 360 215 c2
crop corner-lower-hover 480 140 c3
crop corner-narrow-hover 380 300 c4
montage -font "$font" -pointsize 22 -background '#1b1410' -fill '#efe6d0' -geometry +6+6 -tile 2x2 \
    -label 'At rest: a folded corner' "$work/c1.png" \
    -label 'Resting on it: the strip slides out above the title bar' "$work/c2.png" \
    -label 'No room above the window: along its lower right' "$work/c3.png" \
    -label 'A narrow window: pictures only' "$work/c4.png" \
    -quality 90 -sampling-factor 4:4:4 "$out/paper-corner.jpg"

# the control panel from two sides of the room
view() { convert "$raw/depth-control-$1.png" -crop 960x720+160+30 +repage "$work/v-$1.png"; }
view right
view left
montage -font "$font" -pointsize 22 -background '#1b1410' -fill '#efe6d0' -geometry +6+6 -tile 2x1 \
    -label 'camera to the right' "$work/v-right.png" -label 'camera to the left' "$work/v-left.png" \
    -quality 90 -sampling-factor 4:4:4 "$out/depth-control.jpg"

# the picture GitHub shows when the repository's link is shared (Settings, General, Social preview): the name on the left, the control panel on the right
convert -size 1280x640 xc:'#1b1410' \
    \( "$raw/control-panel.png" -crop 1344x1120+288+36 +repage -resize 768x640! \) -geometry +512+0 -composite \
    \( -size 640x240 gradient:'#1b1410-#1b141000' -rotate 270 \) -geometry +512+0 -composite \
    \( "$raw/icon-256.png" -resize 84x84 \) -geometry +58+64 -composite \
    -font DejaVu-Serif-Bold -pointsize 58 -fill '#efe6d0' -annotate +56+282 'Walnut Desk' -annotate +56+352 'for Windows' \
    -font DejaVu-Serif -pointsize 25 -fill '#d9c9a4' -annotate +58+420 'Your desktop, as a walnut desk.' \
    -font "$font" -pointsize 18 -fill '#a89674' -annotate +58+596 'An unofficial Windows port of DEsk (MIT)' \
    -quality 90 -sampling-factor 4:4:4 -strip "$out/social-preview.jpg"

cp "$raw/icon-256.png" "$out/logo.png"
for name in tour depth corner; do cp "$raw/$name.mp4" "$raw/$name.gif" "$out/"; done

echo "== done"
ls -l "$out"
