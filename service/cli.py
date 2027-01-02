"""The owner's own command line agents: where they are and how they are started.

Their logins are never opened, copied or passed on. Each program uses its own.
"""
import asyncio
import contextlib
import os
import re
import shutil
import subprocess
from pathlib import Path

from settings import WORK

NO_WINDOW = getattr(subprocess, "CREATE_NO_WINDOW", 0)
LOCAL = Path(os.getenv("LOCALAPPDATA") or Path.home()/"AppData/Local")
NPM = Path(os.getenv("APPDATA") or Path.home()/"AppData/Roaming")/"npm"


class AgentError(Exception):
    """A sentence for the owner. Never raw provider output."""


def find(name, folders=(), packages=()):
    """First on PATH, then where the installers put it, then inside the npm package next to its script."""
    seen = [Path(p.strip('"')) for p in os.getenv("PATH", "").split(os.pathsep) if p.strip('"')]
    places = [*seen, *folders, *(root/"node_modules"/p for root in (NPM, *seen) for p in packages)]
    for folder in places:
        path = folder/name
        try:
            path.stat()  # also true for the app execution aliases winget creates
            return path
        except OSError:
            continue
    return None


def claude_exe():
    packages = LOCAL/"Microsoft/WinGet/Packages"
    winget = sorted(packages.glob("Anthropic.ClaudeCode*")) if packages.is_dir() else []
    return find("claude.exe", [Path.home()/".local/bin", LOCAL/"Microsoft/WinGet/Links", *winget],
                ["@anthropic-ai/claude-code/bin"])


def codex_exe():
    arm = os.getenv("PROCESSOR_ARCHITECTURE", "").upper() == "ARM64"
    own = "@openai/"+("codex-win32-arm64/vendor/aarch64-pc-windows-msvc/bin" if arm else
                      "codex-win32-x64/vendor/x86_64-pc-windows-msvc/bin")
    return find("codex.exe", [LOCAL/"Programs/OpenAI/Codex/bin"],
                ["@openai/codex/node_modules/"+own, own])


def agy_exe():
    return find("agy.exe", [LOCAL/"agy/bin"])


def environment(drop, **extra):
    """The owner's environment without API keys and without anything a surrounding agent session set."""
    pattern = re.compile(drop, re.I)
    return {k: v for k, v in os.environ.items() if not pattern.match(k)} | extra


def claude_env():
    return environment(r"ANTHROPIC_|CLAUDE(?!_CONFIG_DIR$)|PYTHON", DISABLE_AUTOUPDATER="1",
                       CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC="1", CLAUDE_CODE_DISABLE_AUTO_MEMORY="1")


def codex_env():
    return environment(r"OPENAI_|CODEX_(?!HOME$)|ANTHROPIC_|CLAUDE|PYTHON")


def workdir(name):
    folder = WORK/name
    folder.mkdir(parents=True, exist_ok=True)
    return folder


async def start(exe, args, env, cwd, *, limit=8*1024*1024):
    if exe is None:
        raise AgentError("找不到程式")
    return await asyncio.create_subprocess_exec(str(exe), *args, env=env, cwd=str(cwd), limit=limit,
        stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.DEVNULL,
        creationflags=NO_WINDOW)


async def capture(exe, args, env, seconds=15):
    """What a short status command prints, on either stream."""
    if exe is None:
        return None
    p = await asyncio.create_subprocess_exec(str(exe), *args, env=env, cwd=str(workdir("status")),
        stdin=asyncio.subprocess.DEVNULL, stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.STDOUT,
        limit=8*1024*1024, creationflags=NO_WINDOW)
    try:
        out, _ = await asyncio.wait_for(p.communicate(), seconds)
        return out.decode("utf-8", "replace")
    except TimeoutError:
        return ""
    finally:
        await stop(p, 0)


async def stop(p, grace=1.5):
    if p is None or p.returncode is not None:
        return
    if p.stdin:
        p.stdin.close()
    try:
        await asyncio.wait_for(p.wait(), grace)
    except TimeoutError:
        with contextlib.suppress(ProcessLookupError):
            p.kill()
        await p.wait()


def open_login(kind):
    """The provider's own sign-in, in a window the owner can see. Nothing is typed or read for them."""
    exe, args, env = {"claude": (claude_exe(), "auth login --claudeai", claude_env()),
                      "codex": (codex_exe(), "login", codex_env())}[kind]
    if exe is None:
        raise ValueError("找不到這個程式，請先安裝")
    # The program is started by its name in its own folder, so no folder name needs quoting.
    shell = shutil.which("cmd.exe") or "cmd.exe"
    line = f'{shell} /d /c ".\\{exe.name} {args} & echo. & pause"'
    subprocess.Popen(line, cwd=str(exe.parent), env=env, creationflags=getattr(subprocess, "CREATE_NEW_CONSOLE", 0))
