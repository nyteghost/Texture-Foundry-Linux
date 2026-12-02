"""The few things the worker does differently on Linux than on Windows.

Texture Foundry was written for Windows. On Linux the worker runs natively (CUDA PyTorch works the same way), but
two of its helper programs are Windows builds:

* DirectXTex's texconv.exe, which encodes the rebuilt DXT1/DXT3 textures. It is pinned by hash so every install
  encodes byte-identically, so on Linux the same pinned texconv.exe runs through Wine rather than being swapped
  for a different encoder. FFXI itself runs under Wine on Linux, so Wine is already installed.
* The NCNN/Vulkan runner, which Linux builds from native/ncnn as tools/ncnn/tf-ncnn (no .exe).

Environment overrides (Linux only):
  FFXI_TEXTURE_FOUNDRY_WINE          the Wine command used to run texconv.exe (default: wine)
  FFXI_TEXTURE_FOUNDRY_TEXCONV_PREFIX the WINEPREFIX texconv runs in (default: a private one under the
                                     Texture Foundry cache, so it never touches the game's prefix)
"""
from __future__ import annotations

import os
import shlex
from pathlib import Path, PurePosixPath
from typing import IO

IS_WINDOWS = os.name == "nt"

WINE_ENV = "FFXI_TEXTURE_FOUNDRY_WINE"
TEXCONV_PREFIX_ENV = "FFXI_TEXTURE_FOUNDRY_TEXCONV_PREFIX"


def venv_python_hint() -> str:
    """How the developer docs name the project's Python, for messages that tell someone what to run."""
    return r".venv\Scripts\python.exe" if IS_WINDOWS else ".venv/bin/python"


def ncnn_runner_name() -> str:
    return "tf-ncnn.exe" if IS_WINDOWS else "tf-ncnn"


def ncnn_runner(root: Path) -> Path:
    return root / "tools" / "ncnn" / ncnn_runner_name()


def runs_through_wine(tool: Path) -> bool:
    """A Windows .exe on a non-Windows system runs through Wine; anything else runs directly."""
    return not IS_WINDOWS and tool.suffix.lower() == ".exe"


def wine_command() -> list[str]:
    return shlex.split(os.environ.get(WINE_ENV, "wine")) or ["wine"]


def tool_cache_root() -> Path:
    base = os.environ.get("XDG_CACHE_HOME") or str(Path.home() / ".cache")
    return Path(base) / "ffxi-texture-foundry"


def texconv_wine_prefix() -> Path:
    configured = os.environ.get(TEXCONV_PREFIX_ENV)
    return Path(configured) if configured else tool_cache_root() / "wine-texconv"


def windows_path(path: Path | str) -> str:
    """The name a Windows program under Wine uses for an absolute Linux path.

    Wine maps drive Z: to the Linux root in every prefix by default. Programs such as texconv read a leading '/'
    as an option switch, so a bare Linux path can't be passed to them.
    """
    text = str(path)
    if IS_WINDOWS:
        return text
    posix = PurePosixPath(text)
    if not posix.is_absolute():
        raise ValueError(f"Wine paths must be absolute: {text}")
    return "Z:" + str(posix).replace("/", "\\")


def tool_argument(tool: Path, path: Path) -> str:
    """A path as the tool should see it on its command line."""
    resolved = str(path.resolve())
    return windows_path(resolved) if runs_through_wine(tool) else resolved


def tool_launch(tool: Path) -> list[str]:
    """The start of a command line that runs this tool."""
    resolved = str(tool.resolve())
    return [*wine_command(), resolved] if runs_through_wine(tool) else [resolved]


def tool_environment(tool: Path) -> dict[str, str] | None:
    """Environment for the tool's process: a private, quiet Wine prefix for Windows tools; None means inherit."""
    if not runs_through_wine(tool):
        return None
    prefix = texconv_wine_prefix()
    prefix.mkdir(parents=True, exist_ok=True)
    environment = dict(os.environ)
    environment["WINEPREFIX"] = str(prefix)
    environment.setdefault("WINEDEBUG", "-all")
    # texconv needs neither of the add-ons Wine offers to install into a new prefix (Mono, Gecko).
    environment.setdefault("WINEDLLOVERRIDES", "mscoree,mshtml=")
    return environment


def lock_first_byte(stream: IO[bytes]) -> None:
    """Take a non-blocking exclusive lock that lasts while the stream is open; OSError when someone else holds it.

    Windows locks byte 0 with msvcrt.locking, as the worker always has. Elsewhere flock locks the whole file,
    which serves the same purpose: a live owner's marker file can't be locked by a sweeper.
    """
    if IS_WINDOWS:
        import msvcrt

        msvcrt.locking(stream.fileno(), msvcrt.LK_NBLCK, 1)
    else:
        import fcntl

        fcntl.flock(stream.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)


def existing_output(path: Path) -> Path:
    """The file a tool wrote at `path`, found case-insensitively off Windows.

    The worker names texconv's output the way Windows would find it (STEM.DDS in one place, stem.dds in
    another); Linux filesystems are case-sensitive, so look for whichever spelling the tool actually used.
    Returns `path` itself when nothing matches, so callers' "did not create" checks still fire.
    """
    if IS_WINDOWS or path.exists():
        return path
    for suffix in (path.suffix.upper(), path.suffix.lower()):
        candidate = path.with_suffix(suffix)
        if candidate.exists():
            return candidate
    try:
        wanted = path.name.casefold()
        return next((entry for entry in path.parent.iterdir() if entry.name.casefold() == wanted), path)
    except OSError:
        return path
