"""Pictures in the chat list: the owner's own choice, then the provider's official one, then the drawn face.

Agent Hub carries no provider artwork. The icons of Duet and Muse are read from their own page when it is opened
(DotBackground.cs), and Dot's from the ChatGPT app when that is installed on this computer.
"""
import base64
import binascii
import contextlib
import json
import os
import struct
import time
import winreg
from pathlib import Path

import imagesize
from settings import HOME

WHO = ("me", "claude", "codex", "neon", "dot", "duet", "muse")
OFFICIAL = dict(dot="Dot", duet="Duet", muse="Muse")
KEEP = 30*86400  # seconds before an official picture is looked up again
APPS = r"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"
# The characters ChatGPT offers for a new Dot, in its own order. The first one is Dot's official picture here.
LOOKS = dict(blossie="Blossie", alfred="Alfred", purple_heart="Jojo", coral_monocle="Iris", lime_frog="Todd",
             lime_headphones="Iggy", studio_felipe_hexagon="Felipe", gus="Thelma")


def kind(data):
    return "image/png" if data[:4] == b"\x89PNG" else "image/webp" if data[:4] == b"RIFF" else "image/jpeg"


def replace(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    draft = path.with_suffix(".new")
    draft.write_bytes(data)
    os.replace(draft, path)


class Faces:
    def __init__(self, folder, home=HOME):
        self.own, self.agents = Path(folder)/"faces", Path(home)/"agents"

    def path(self, who):
        """The file to show, and whether the owner chose it."""
        if who in WHO:
            for path, own in ((self.own/who, True), (self.agents/OFFICIAL.get(who, "-")/"picture.png", False)):
                if path.is_file():
                    return path, own
        return None, False

    def view(self):
        found = {}
        for who in WHO:
            path, own = self.path(who)
            if path:
                found[who] = dict(at=str(path.stat().st_mtime_ns), own=own)
        return found

    def look(self, name):
        """One of ChatGPT's own characters for Dot, once it was read from the app."""
        path = self.agents/"Dot"/"looks"/f"{name}.png"
        return path if name in LOOKS and path.is_file() else None

    def looks(self):
        return [dict(id=name, title=title) for name, title in LOOKS.items() if self.look(name)]

    def change(self, who, data=None, look=None):
        if who not in WHO:
            raise ValueError("無效的頭像")
        if look is not None:
            path = self.look(look) if who == "dot" and isinstance(look, str) else None
            if not path:
                raise ValueError("找不到這個造型")
            replace(self.own/who, path.read_bytes())
            return
        if data is None:
            (self.own/who).unlink(missing_ok=True)
            return
        try:
            picture = base64.b64decode(data, validate=True)
            size = {b"\x89PNG": imagesize.png, b"RIFF": imagesize.webp}.get(picture[:4], imagesize.jpeg)(picture)
            if not 0 < min(size) <= max(size) <= 512:
                raise ValueError
        except (binascii.Error, TypeError, ValueError, struct.error, IndexError):
            raise ValueError("這張圖片打不開，請換一張 JPG、PNG 或 WebP") from None
        replace(self.own/who, picture)

    def fetch_dot(self):
        """True when pictures were saved. Everyone shapes their own Dot, and only OpenAI's page can draw that one."""
        folder = self.agents/"Dot"
        with contextlib.suppress(OSError, ValueError, LookupError, TypeError, struct.error):
            path = folder/"picture.png"
            if path.is_file() and time.time()-path.stat().st_mtime < KEEP:
                return False
            for archive in chatgpt_app():
                found = characters(archive)
                for name, picture in found.items():
                    replace(folder/"looks"/f"{name}.png", picture)
                if found:
                    replace(path, next(iter(found.values())))
                    return True
        return False


def chatgpt_app():
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, APPS) as key:
        names = [winreg.EnumKey(key, i) for i in range(winreg.QueryInfoKey(key)[0])]
        for name in sorted((n for n in names if n.startswith("OpenAI.Codex_")), reverse=True):
            with winreg.OpenKey(key, name) as app:
                archive = Path(winreg.QueryValueEx(app, "PackageRootFolder")[0])/"app/resources/webview.asar"
            if archive.is_file():
                yield archive


def characters(archive):
    """The pictures of LOOKS out of an Electron archive. They sit together in one folder called characters."""
    with archive.open("rb") as f:
        _, size, _, length = struct.unpack("<4I", f.read(16))
        if length > 2**25:
            return {}
        folders = [json.loads(f.read(length))]
        while folders:
            for key, item in folders.pop()["files"].items():
                files = item.get("files")
                if files is None:
                    continue
                folders.append(item)
                if key == "characters" and "blossie.png" in files:
                    found = {}
                    for name in LOOKS:
                        entry = files.get(name+".png")
                        if entry and entry["size"] < 2**20:
                            f.seek(8+size+int(entry["offset"]))
                            found[name] = f.read(entry["size"])
                            imagesize.png(found[name])
                    return found
    return {}
