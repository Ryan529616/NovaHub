"""The owner's own Tailscale, for reaching Agent Hub from outside this computer.

An address is opened in Tailscale's foreground mode. It exists only while the program started here runs, and Tailscale
refuses a port that is already in use, so nothing the owner set up there is ever changed or replaced.
"""
import asyncio
import contextlib
import ctypes
import json
import logging
import os
import re
import subprocess
from ctypes import wintypes
from pathlib import Path

import cli

PHONES = {"iOS": "iPhone 或 iPad", "android": "Android"}
FUNNEL = (443, 8443, 10000)     # the only ports Tailscale lets the internet reach
PRIVATE = range(9443, 9500)     # for the owner's phone, away from those three
RETRY = 60


class TailnetError(ValueError):
    """A sentence for the owner."""


def program():
    return cli.find("tailscale.exe", [Path(os.getenv("PROGRAMFILES") or r"C:\Program Files")/"Tailscale"])


async def ask(*args):
    exe = program()
    if exe is None:
        raise TailnetError("這台電腦還沒有 Tailscale")
    p = await asyncio.create_subprocess_exec(str(exe), *args, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                                             stderr=subprocess.DEVNULL, limit=16*1024*1024, creationflags=cli.NO_WINDOW)
    try:
        out, _ = await asyncio.wait_for(p.communicate(), 10)
        value = json.loads(out or b"{}")
        if p.returncode or not isinstance(value, dict | None):
            raise ValueError
        return value or {}
    except (TimeoutError, ValueError):
        raise TailnetError("Tailscale 沒有在執行，請先打開它") from None
    finally:
        await cli.stop(p, 0)


def me(state):
    """This computer as one person's own device: its id, its address and whose it is."""
    try:
        own = state["Self"]
        host = own["DNSName"].rstrip(".").lower()
        login = state["User"][str(own["UserID"])]["LoginName"]
        fine = (state["BackendState"] == "Running" and own["ID"] and own["UserID"] and login and not own.get("Tags")
                and not own.get("Expired") and re.fullmatch(r"[a-z0-9-]+\.[a-z0-9-]+\.ts\.net", host))
    except (KeyError, TypeError, AttributeError):
        fine = False
    if not fine:
        raise TailnetError("Tailscale 還沒連線，請先在這台電腦登入")
    return dict(id=own["ID"], user=own["UserID"], login=login, host=host)


def phones(state):
    """The owner's own phones and tablets. Shared devices of other people are never listed."""
    user = me(state)["user"]
    return [dict(id=p["ID"], name=str(p.get("DNSName") or p.get("HostName") or "").split(".")[0] or PHONES[p["OS"]], os=PHONES[p["OS"]],
                 online=bool(p.get("Online")), ips=list(p.get("TailscaleIPs") or []))
            for p in (state.get("Peer") or {}).values()
            if p.get("OS") in PHONES and p.get("UserID") == user and p.get("ID") and not p.get("Tags") and not p.get("Expired")
            and not p.get("ShareeNode")]


async def ports():
    """Ports of this computer's address that are already in use, and what is behind them."""
    config, seen = await ask("serve", "status", "--json"), {}
    for part in (config, *(config.get("Foreground") or {}).values()):
        for port in part.get("TCP") or {}:
            seen.setdefault(int(port), "")
        for name, site in (part.get("Web") or {}).items():
            targets = [str(h.get("Proxy") or "") for h in (site.get("Handlers") or {}).values() if isinstance(h, dict)]
            seen[int(name.rpartition(":")[2])] = next((t for t in targets if t), "")
    return seen


# A program that ends when this one ends -------------------------------------------------------------------------------

class _Limits(ctypes.Structure):
    _fields_ = [("times", ctypes.c_int64*2), ("flags", wintypes.DWORD), ("sizes", ctypes.c_size_t*2), ("count", wintypes.DWORD),
                ("affinity", ctypes.c_size_t), ("classes", wintypes.DWORD*2), ("io", ctypes.c_uint64*6), ("memory", ctypes.c_size_t*4)]


_job = None


def tie(pid):
    """Windows ends the program together with this service, also after a crash. An open address must not outlive the Hub."""
    global _job
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.CreateJobObjectW.restype = kernel.OpenProcess.restype = wintypes.HANDLE
    kernel.SetInformationJobObject.argtypes = (wintypes.HANDLE, ctypes.c_int, ctypes.c_void_p, wintypes.DWORD)
    kernel.AssignProcessToJobObject.argtypes = (wintypes.HANDLE, wintypes.HANDLE)
    kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
    if _job is None:
        limits = _Limits(flags=0x2000)  # kill when the last handle, ours, is closed
        job = kernel.CreateJobObjectW(None, None)
        if not job or not kernel.SetInformationJobObject(job, 9, ctypes.byref(limits), ctypes.sizeof(limits)):
            raise ctypes.WinError(ctypes.get_last_error())
        _job = job
    process = kernel.OpenProcess(0x0101, False, pid)
    try:
        if not process or not kernel.AssignProcessToJobObject(_job, process):
            raise ctypes.WinError(ctypes.get_last_error())
    finally:
        if process:
            kernel.CloseHandle(process)


class Door:
    """One address that Tailscale keeps open: \"serve\" for the owner's own devices, \"funnel\" for the internet."""

    def __init__(self, kind, port, local, changed):
        self.kind, self.port, self.local, self.changed = kind, port, local, changed
        self.state, self.link, self.note = "opening", "", ""
        self.task = asyncio.create_task(self.run())

    def view(self):
        return dict(state=self.state, link=self.link, note=self.note)

    def tell(self, state, link="", note=""):
        if (state, link, note) != (self.state, self.link, self.note):
            self.state, self.link, self.note = state, link, note
            self.changed()

    async def run(self):
        wait = 2
        while True:
            said = []
            try:
                await self.once(said)
            except (OSError, ValueError) as exc:
                logging.warning("Tailscale address could not be opened (%s)", type(exc).__name__)
                said.append(str(exc) if isinstance(exc, TailnetError) else "")
            if self.state == "open":
                wait = 2
            self.tell("problem", note=why("\n".join(said)))
            await asyncio.sleep(wait)
            wait = min(RETRY, wait*2)

    async def once(self, said):
        exe = program()
        if exe is None:
            raise TailnetError("這台電腦還沒有 Tailscale")
        p = await asyncio.create_subprocess_exec(str(exe), self.kind, f"--https={self.port}", f"http://127.0.0.1:{self.local}",
            stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, creationflags=cli.NO_WINDOW)
        try:
            tie(p.pid)
            while line := await p.stdout.readline():
                text = line.decode("utf-8", "replace").strip()
                said.append(text)
                if found := re.search(r"https://login\.tailscale\.com/[\w./?=&%-]+", text):
                    self.tell("ask", link=found[0])
                elif text == "Success.":
                    self.tell("opening")
                elif text.startswith("Press Ctrl+C"):
                    self.tell("open")
            await p.wait()
        finally:
            with contextlib.suppress(ProcessLookupError):
                p.kill()
            await p.wait()

    async def close(self):
        self.task.cancel()
        await asyncio.gather(self.task, return_exceptions=True)


def why(text):
    if "already exists for port" in text or "already serving" in text:
        return "這個網址的連接埠被 Tailscale 的其他設定用掉了。先關閉再開啟，會換一個。"
    if "Funnel not available" in text or "not allowed for funnel" in text:
        return "你的 Tailscale 還沒開放 Funnel，請到 Tailscale 的管理頁開啟。"
    if "還沒有 Tailscale" in text:
        return "這台電腦還沒有 Tailscale。"
    return "Tailscale 沒有連線，會自動再試。"
