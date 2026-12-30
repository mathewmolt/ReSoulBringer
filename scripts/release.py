#!/usr/bin/env python3
"""Builds the ready-made downloads: python3 scripts/release.py OUT [linux-x64|win-x64 ...]

Each is one folder with the program, .NET included, so that a player needs nothing but the original game. Works on any
system with the .NET SDK; the Windows one can be built on Linux. OUT gets the archives, SHA256SUMS.txt and
release-notes.md, the instructions that the release's page starts with.
"""
import hashlib
import json
import re
import shutil
import subprocess
import sys
import tarfile
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
NAME = "ReSoulBringer"
SYSTEMS = ("linux-x64", "win-x64")
# what a download may hold beside the program itself; anything else stops the build (never a file of the original)
ALLOWED = {".so", ".0", ".dll", ".ttf", ".txt", ".md", ""}

START = """{name} {version}

You need your own copy of Soulbringer (2000), installed for example from Steam or GOG.

1. Unpack this whole folder anywhere you like.
2. Start {program}.
3. The first time, it looks for your copy of the game, or asks for its folder, and converts the files once.
   That takes about a minute and 2 GB of free space. Your original files are only read, never changed.

Saves and options are kept in {data}
To convert the files again or choose another copy of the game, start the program with --setup
{extra}
The licences are in the folder licences. The source code is where you got this download.
"""

# the start of the release's page; GitHub keeps line breaks there, so one line for each paragraph
NOTES = """## Which file do I need?

{files}

Download it under **Assets** below, unpack the whole folder anywhere and start `{name}`. The first time, it looks for your copy of the game, or asks for its folder, and converts the files once.

**You need your own copy of the original Soulbringer**, for example from Steam or GOG. The downloads hold no files of the original game.

The two "Source code" files are only for developers: there is no ready-made game in them.
"""


def version():
    return re.search(r"<Version>(.*?)</Version>", (ROOT / "Directory.Build.props").read_text()).group(1)


# the licence texts: those kept in scripts/licences, and those the NuGet packages bring themselves
def licences(to, system):
    to.mkdir()
    for f in ("LICENSE", "NOTICE.md"):
        shutil.copy(ROOT / f, to / f)
    for f in sorted((ROOT / "scripts/licences").iterdir()):
        shutil.copy(f, to / f.name)
    where = subprocess.run(["dotnet", "nuget", "locals", "global-packages", "--list"], check=True, capture_output=True, text=True).stdout
    packages = Path(where.split(":", 1)[1].strip())
    used = json.loads((ROOT / "src/Soulbringer.Host/obj/project.assets.json").read_text())["libraries"]
    for name, file, copy in (("MonoGame.Library.SDL", "LICENSE.txt", "SDL2.txt"), ("MonoGame.Library.OpenAL", "LICENSE", "OpenAL-Soft-parts.txt"),
                             ("NVorbis", "LICENSE", "NVorbis.txt")):
        package = next(k for k in used if k.startswith(name + "/"))
        shutil.copy(packages / package.lower() / file, to / copy)
    runtime = max((packages / f"microsoft.netcore.app.runtime.{system}").iterdir(), key=lambda p: p.stat().st_mtime)
    shutil.copy(runtime / "LICENSE.TXT", to / "NET.txt")
    shutil.copy(runtime / "THIRD-PARTY-NOTICES.TXT", to / "NET-third-party.txt")


def build(system, out):
    windows = system.startswith("win")
    folder = out / f"{NAME}-{version()}-{system}"
    shutil.rmtree(folder, ignore_errors=True)
    subprocess.run(["dotnet", "publish", str(ROOT / "src/Soulbringer.Host"), "-c", "Release", "-r", system, "--self-contained",
                    "-p:PublishSingleFile=true", "-p:DebugType=none", "-p:DebugSymbols=false", "-o", str(folder), "--nologo", "-v", "q"], check=True)
    program = NAME + (".exe" if windows else "")
    (folder / ("Soulbringer.Host" + (".exe" if windows else ""))).rename(folder / program)
    licences(folder / "licences", system)
    text = START.format(name=NAME, version=version(), program=program,
                        data=rf"%LOCALAPPDATA%\{NAME}" if windows else f"~/.local/share/{NAME}",
                        extra="\nWindows may warn about an unknown publisher at the first start: More info, Run anyway.\n" if windows else "")
    (folder / "START HERE.txt").write_text(text, encoding="utf-8", newline="\r\n" if windows else "\n")
    for p in sorted(folder.rglob("*")):
        if p.is_file() and p.name != program and p.suffix not in ALLOWED:
            sys.exit(f"{p.relative_to(folder)} does not belong in a download")
    if windows:
        archive = out / (folder.name + ".zip")
        with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as z:
            for p in sorted(folder.rglob("*")):
                if p.is_file():
                    z.write(p, f"{folder.name}/{p.relative_to(folder).as_posix()}")
    else:
        archive = out / (folder.name + ".tar.gz")
        with tarfile.open(archive, "w:gz") as t:
            t.add(folder, folder.name, filter=nobody)
    return archive


def nobody(info):
    info.uid = info.gid = 0
    info.uname = info.gname = ""
    return info


def main():
    if len(sys.argv) < 2 or any(s not in SYSTEMS for s in sys.argv[2:]):
        print(__doc__)
        return 2
    out = Path(sys.argv[1]).resolve()
    out.mkdir(parents=True, exist_ok=True)
    sums, files = [], []
    for system in sys.argv[2:] or SYSTEMS:
        archive = build(system, out)
        sums.append(f"{hashlib.sha256(archive.read_bytes()).hexdigest()}  {archive.name}")
        files.append(f"- **{'Windows' if system.startswith('win') else 'Linux'}:** `{archive.name}`")
        print(f"{archive.name}: {archive.stat().st_size / 1e6:.0f} MB")
    (out / "SHA256SUMS.txt").write_text("\n".join(sums) + "\n")
    (out / "release-notes.md").write_text(NOTES.format(name=NAME, files="\n".join(reversed(files))), encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())
