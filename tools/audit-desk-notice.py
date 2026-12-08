#!/usr/bin/env python3
"""
Checks, as far as a script can, whether anything of the DEsk project (https://github.com/fyzugx/DEsk/, MIT licence) has been copied into this repository, so that
NOTICE.md can say what is true and the DEsk licence notice is kept with anything that was.

    python3 tools/audit-desk-notice.py /path/to/a/clone/of/DEsk [--show]

It reads files only; it needs no network and writes nothing. It looks for two things:

  1. FILES: any file here whose bytes are identical to a file of DEsk (a picture, a texture, a shader, a source file, a sound).
  2. LINES: any line of 45 or more characters (after trimming) that is in a text file of DEsk and also in a text file here. A shared sentence of prose or a shared line of
     code is not proof of copying, and a short line proves nothing, so this is a net with a coarse mesh, not a judgement; every hit is printed so that a person can judge.

The text of the MIT licence itself is in both projects by design (NOTICE.md and LICENSES/DEsk-MIT.txt reproduce it, and LICENSE is the same licence with other
authors), so those lines are named separately and are not counted as hits.

The one file that is meant to be a byte-for-byte copy, DEsk's own licence kept with this project as LICENSES/DEsk-MIT.txt (see LICENCE_COPIES), is named separately and is not
counted as a hit.

Exit status: 0 when there is no identical file (that licence copy apart) and no shared line apart from licence text and the quotations listed in QUOTED, 1 otherwise.
"""
import hashlib
import os
import sys

IGNORED_DIRS = {".git", "bin", "obj", "artifacts", ".vs", "node_modules", "__pycache__"}
MIN_LINE = 45
MAX_TEXT_BYTES = 2_000_000

# Lines that DEsk's text and this repository's text have in common on purpose (a sentence of DEsk's quoted with its source named), each with the reason. A line is only
# listed here after a person has read it. There are none now; the licence text is named separately below.
QUOTED = {}

# Files here that are a byte-for-byte copy of a DEsk file on purpose, by their path here and the path of the DEsk file: DEsk's licence, kept word for word with this project
# (NOTICE.md says so). Any other identical file is a hit.
LICENCE_COPIES = {"LICENSES/DEsk-MIT.txt": "LICENSE"}


def walk(root):
    for folder, dirs, files in os.walk(root):
        dirs[:] = sorted(d for d in dirs if d not in IGNORED_DIRS)
        for name in sorted(files):
            yield os.path.join(folder, name)


def digest(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


def text_lines(path):
    try:
        if os.path.getsize(path) > MAX_TEXT_BYTES:
            return None
        with open(path, "rb") as f:
            raw = f.read()
        if b"\0" in raw:
            return None
        return raw.decode("utf-8").splitlines()
    except (OSError, UnicodeDecodeError):
        return None


def normal(line):
    return " ".join(line.strip().split()).lower()


def main(argv):
    show = "--show" in argv
    args = [a for a in argv[1:] if not a.startswith("--")]
    if len(args) != 1:
        print(__doc__)
        return 2
    upstream = os.path.abspath(args[0])
    here = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
    if not os.path.isdir(upstream):
        print(f"audit-desk-notice: {upstream} is not a folder")
        return 2
    if os.path.abspath(upstream) == here:
        print("audit-desk-notice: give the folder of the DEsk clone, not this repository")
        return 2

    licence_lines = set()
    for licence in ("LICENSE", os.path.join("LICENSES", "DEsk-MIT.txt")):
        for base in (upstream, here):
            lines = text_lines(os.path.join(base, licence)) if os.path.isfile(os.path.join(base, licence)) else None
            if lines:
                licence_lines.update(normal(l) for l in lines if len(normal(l)) >= MIN_LINE)

    up_files = list(walk(upstream))
    my_files = list(walk(here))

    up_hash = {}
    for p in up_files:
        try:
            if os.path.getsize(p) > 0:
                up_hash.setdefault(digest(p), os.path.relpath(p, upstream))
        except OSError:
            pass
    identical, licence_copies = [], []
    for p in my_files:
        try:
            if os.path.getsize(p) > 0 and (d := digest(p)) in up_hash:
                mine, theirs = os.path.relpath(p, here).replace(os.sep, "/"), up_hash[d].replace(os.sep, "/")
                (licence_copies if LICENCE_COPIES.get(mine) == theirs else identical).append((mine, theirs))
        except OSError:
            pass

    up_lines = {}
    up_text = 0
    for p in up_files:
        lines = text_lines(p)
        if lines is None:
            continue
        up_text += 1
        for n, l in enumerate(lines, 1):
            k = normal(l)
            if len(k) >= MIN_LINE:
                up_lines.setdefault(k, (os.path.relpath(p, upstream), n))
    shared, licence_only, quoted = [], 0, []
    my_text = 0
    for p in my_files:
        rel = os.path.relpath(p, here)
        lines = text_lines(p)
        if lines is None:
            continue
        my_text += 1
        for n, l in enumerate(lines, 1):
            k = normal(l)
            if len(k) < MIN_LINE or k not in up_lines:
                continue
            if k in licence_lines:
                licence_only += 1
                continue
            reason = next((why for (f, start), why in QUOTED.items() if f == rel.replace(os.sep, "/") and k.startswith(start)), None)
            (quoted if reason else shared).append((rel, n, up_lines[k], reason, l.strip()))

    print(f"DEsk clone:  {upstream}")
    print(f"             {len(up_files)} files, {up_text} read as text")
    print(f"This repo:   {here}")
    print(f"             {len(my_files)} files, {my_text} read as text")
    print(f"Identical files (same bytes):                     {len(identical)}")
    for mine, theirs in identical:
        print(f"    {mine}  ==  DEsk/{theirs}")
    print(f"Licence copies kept on purpose (expected):        {len(licence_copies)}")
    for mine, theirs in licence_copies:
        print(f"    {mine}  ==  DEsk/{theirs}")
    print(f"Shared lines of {MIN_LINE}+ characters:                   {len(shared)}")
    for rel, n, (uf, un), _, text in shared[: (None if show else 20)]:
        print(f"    {rel}:{n}  ==  DEsk/{uf}:{un}   {text[:90]}")
    if len(shared) > 20 and not show:
        print(f"    ... and {len(shared) - 20} more (--show lists all)")
    print(f"Lines that are MIT licence text (expected):       {licence_only}")
    print(f"Quotations with their source named (expected):    {len(quoted)}")
    for rel, n, (uf, un), why, text in quoted:
        print(f"    {rel}:{n}  ({why})")
    return 0 if not identical and not shared else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
