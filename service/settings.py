"""What belongs to this copy: its folder, its port, the owner's name and what the owner switched on."""
import json
import os
import re
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
# The installer puts these files beside HubDesktop, dist and extensions. In the source tree they are one folder below.
ROOT = HERE.parent if HERE.name == "service" and (HERE.parent/"HubDesktop").is_dir() else HERE
HOME = Path(os.getenv("AGENT_HUB_HOME") or Path(os.getenv("LOCALAPPDATA") or Path.home())/"AgentHub").absolute()
os.environ["AGENT_HUB_HOME"] = str(HOME)  # the hidden pages keep their sign-ins below the same folder
DATA = HOME/"data"
WORK = HOME/"work"  # empty folders the command line agents are started in
PORT = int(os.getenv("AGENT_HUB_PORT") or 8780)
GUEST_PORT, PHONE_PORT = PORT+1, PORT+2  # opened only for what the owner switches on
# Both features drive other companies' apps for the owner. They stay off until the owner has read what that means.
CONSENTS = ("direct", "social")


def clean_name(value):
    if not isinstance(value, str) or len(value.strip()) > 24 or re.search(
            r"[\x00-\x1f\x7f\u202a-\u202e\u2066-\u2069\ud800-\udfff@＠]", value):
        raise ValueError("稱呼最多 24 個字，不能有 @")
    return value.strip()


class Settings:
    def __init__(self, folder):
        self.path = Path(folder)/"settings.json"
        self.version = 0
        try:
            self.data = json.loads(self.path.read_text(encoding="utf-8"))
            if not isinstance(self.data, dict):
                raise ValueError
        except (OSError, ValueError):
            self.data = {}

    def write(self):
        self.path.parent.mkdir(parents=True, exist_ok=True)
        draft = self.path.with_suffix(".new")
        draft.write_text(json.dumps(self.data, ensure_ascii=False, indent=1), encoding="utf-8")
        os.replace(draft, self.path)
        self.version += 1

    @property
    def name(self):
        return self.data.get("name") or "我"

    def mentioned(self, body):
        text = (body or "").casefold()
        return any(mark+self.name.casefold() in text for mark in "@＠")

    def agreed(self, what):
        return bool((self.data.get("agreed") or {}).get(what))

    def view(self):
        return dict(name=self.data.get("name") or "", ready=bool(self.data.get("ready")),
                    agreed={k: self.agreed(k) for k in CONSENTS})

    def keep(self, kind, value):
        """How the owner's phone or invited friends get in. Checked by outside.py."""
        self.data[kind] = value
        self.write()

    def change(self, data):
        """One owner action from the page: a name, a finished setup, or a switch with its notice."""
        if not isinstance(data, dict) or not data or not set(data) <= {"name", "ready", "agree", "withdraw"}:
            raise ValueError("無效的設定")
        if "name" in data:
            self.data["name"] = clean_name(data["name"])
        if "ready" in data:
            if data["ready"] is not True:
                raise ValueError("無效的設定")
            self.data["ready"] = True
        for key in ("agree", "withdraw"):
            if key in data:
                if data[key] not in CONSENTS:
                    raise ValueError("無效的設定")
                agreed = dict(self.data.get("agreed") or {})
                agreed.pop(data[key], None)
                if key == "agree":
                    agreed[data[key]] = int(time.time())
                self.data["agreed"] = agreed
        self.write()
        return self.view()
