# Notice

## Walnut Desk for Windows is an independent port, not an official release

**Walnut Desk for Windows** is an independent implementation, written for Windows 11, of the
desktop idea created by the **DEsk** project:

> DEsk — "a Wayland desktop for Linux in realistic skeuomorphism … where the desktop is a desk."
> Upstream repository: <https://github.com/fyzugx/DEsk/>
> Licence: MIT — Copyright (c) 2026 The DEsk authors

It is **not** made, endorsed, reviewed or released by the DEsk authors. It is not "DEsk for
Windows", and the DEsk authors are not responsible for any of its defects. If you want the
original, run DEsk itself on Linux.

## What was taken from DEsk, and how

| Taken | How |
| --- | --- |
| The design philosophy: the desktop is a physical desk; windows are sheets of paper; the dock is a drawer; apps live in binders on a bookshelf with an ALL APPS index book; notifications arrive in a post box; system controls are a mechanical Control Panel; a calendar, memo pad and clock stand on the shelf | Ideas and documented behaviour, taken from DEsk's README, `docs/ARCHITECTURE.md`, `docs/CONFIGURATION.md`, `docs/MODDING.md` and its published screenshots |
| The vocabulary of the paper-window interaction: **Fold**, **Unfold / Refold**, **Discard**; the folded sheet lying under open windows or stored in the drawer; the nine shelf categories | Re-implemented from the documented behaviour |
| The keyboard-shortcut *intent* (drawer, bookshelf, Control Panel, post box) | Re-mapped to Windows-safe defaults (`Ctrl+Alt+…`), see `docs/INSTALLATION.md` |

**No DEsk source code, shader code, texture, icon, font, sound, screenshot or other picture is included in this repository.**
The room renderer, paper geometry, materials, sounds and every other asset here were written
from scratch for this project (the upstream `src/` tree was read for architecture only, and its
screenshots were looked at, not copied).

The MIT licence asks that its notice travel with copies or substantial portions of the *Software it
covers*. Nothing of that kind is here, so it is not required; it is kept with this project anyway, in
plain sight, so that nobody has to wonder, and so that any future direct port of upstream material
already has its notice in place.

### How that was checked

`tools/audit-desk-notice.py` compares this repository with a clone of DEsk, reading files only, with no
network. It looks for **files with identical bytes** (a picture, a texture, a shader, a source file, a
sound) and for **lines of 45 or more characters** that occur in a text file of both projects; the lines of the MIT
licence text itself are counted apart, because both projects hold that text on purpose.

| | |
| --- | --- |
| Compared against | DEsk commit `41a7a8da01dc1abb0366f4ca5ee6a4e13b4e30b5` (5 November 2026): 230 files, 217 of them text |
| Run on | 8 December 2026 |
| Identical files | **0** (the licence copy below apart) |
| The licence copy kept on purpose | **1**: `LICENSES/DEsk-MIT.txt`, byte for byte upstream's `LICENSE` |
| Shared lines of 45+ characters, apart from the licence text | **0** |

That is a net with a coarse mesh and not a judgement: it cannot see a re-typed paraphrase, a picture
redrawn by eye, or an idea, and the ideas are credited in the table above. Run it again before a release:

```
python3 tools/audit-desk-notice.py /path/to/a/clone/of/DEsk
```

### Where DEsk's licence notice is kept

* here, in this file, and **word for word in [LICENSES/DEsk-MIT.txt](LICENSES/DEsk-MIT.txt)** (a byte-for-byte copy of upstream's `LICENSE`);
* in the credits of [README.md](README.md);
* in every package the scripts make: the portable zip, the setup zip and the test-build zip hold `LICENSE`, `NOTICE.md` and `LICENSES/`
  beside the program.

### If DEsk material is ever added

Anything copied or closely derived from DEsk (code, a shader, a picture, a sound, a texture, text) must

1. carry, at the top of the file or beside the picture, the line
   `Portions derived from DEsk (https://github.com/fyzugx/DEsk/), Copyright (c) 2026 The DEsk authors, MIT licence: see LICENSES/DEsk-MIT.txt`;
2. be listed in the table above, with what it is and which upstream file it came from;
3. keep `LICENSES/DEsk-MIT.txt` in every package and in the repository.

### DEsk licence text (MIT), reproduced from upstream `LICENSE`

```
MIT License

Copyright (c) 2026 The DEsk authors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Third-party components

The program itself (everything under `src/`) uses **no third-party package**: only the .NET libraries and the Windows
programming interfaces that come with the operating system. What else is involved, and where:

| Component | Where it is | Licence |
| --- | --- | --- |
| The .NET runtime and libraries (Microsoft and the .NET Foundation) | Inside a *self-contained* publish (`scripts\publish.ps1` without `-FrameworkDependent`), and installed separately for the test build | MIT |
| xUnit (`xunit`, `xunit.runner.visualstudio`), `Microsoft.NET.Test.Sdk` | The three test projects only (their versions are in those projects' `.csproj` files); not redistributed | Apache-2.0 / MIT |
| The MinGW-w64 C runtime (the mingw-w64 project) | Linked into `WalnutDesk.exe` of the **test build** only, the small launcher made by `tools/WalnutDesk.Launcher` | Zope Public License 2.1, with some files under other permissive licences; their texts ship with the MinGW-w64 packages and upstream |
| `libgcc` (GCC's runtime library) | Linked into the same launcher | GPL-3.0 with the GCC Runtime Library Exception, which allows linking it into a program under another licence |
| Fonts | **None bundled.** The interface uses fonts already installed with Windows (see `assets/README.md`) | n/a |

All sounds are synthesised at run time (see the checklist in `docs/ARCHITECTURE.md`); all textures are generated procedurally.

## Pictures and videos in the README

Every picture and video in [README.md](README.md) and `docs/media/` was drawn by this project's own renderer and tools
(`tools/WalnutDesk.Preview`: the `desk`, `panel`, `paper` and `clip` commands), on a Linux computer, and then encoded
with `ffmpeg`. None is a screenshot of DEsk, of Windows or of anyone else's program; the "windows" in the paper pictures are plain stand-ins drawn for
the purpose. They are renders, not recordings of a running Windows desk. The text in them is set in the DejaVu fonts (a free licence)
because Georgia and Segoe UI are not on the machine that made them; no font file is distributed.

## This project's own licence

Everything not listed above is © 2026 Walnut Desk contributors, released under the MIT licence
in `LICENSE`.
