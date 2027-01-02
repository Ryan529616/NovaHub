"""Stands in for tailscale.exe in tests: the same commands and sentences, nothing real behind them.

FAKE_TAILSCALE is a folder with status.json, config.json (what the owner set up before), and one file for each address that is
open right now. Windows removes that file when the program ends, however it ends, like Tailscale forgets the address.
"""
import json
import os
import sys
import time
from pathlib import Path

home, args = Path(os.environ["FAKE_TAILSCALE"]), sys.argv[1:]
state = json.loads((home/"status.json").read_text(encoding="utf-8"))
config = json.loads((home/"config.json").read_text(encoding="utf-8"))
live = {int(p.name.split(",")[0]): p.name.split(",") for p in home.glob("*,*,*")}
with (home/"calls.txt").open("a") as calls:
    calls.write(" ".join(args)+"\n")
if args == ["status", "--json"]:
    print(json.dumps(state))
elif args == ["serve", "status", "--json"]:
    host = state["Self"]["DNSName"].rstrip(".")
    for port, (_, kind, target) in live.items():
        part = dict(TCP={str(port): {"HTTPS": True}}, Web={f"{host}:{port}": {"Handlers": {"/": {"Proxy": f"http://127.0.0.1:{target}"}}}})
        config.setdefault("Foreground", {})[f"session{port}"] = part
    print(json.dumps(config))
elif len(args) == 3 and args[0] in ("serve", "funnel") and args[1].startswith("--https=") and args[2].startswith("http://127.0.0.1:"):
    port, say = int(args[1][8:]), lambda text: print(text, flush=True)
    if state["BackendState"] != "Running":
        sys.exit("Tailscale is stopped.")
    if (home/"ask").exists():
        say("\nServe is not enabled on your tailnet.\nTo enable, visit:\n\n         https://login.tailscale.com/f/serve?node=nTEST\n")
        while (home/"ask").exists():
            time.sleep(.02)
        say("Success.")
    if port in live or str(port) in config.get("TCP", {}):
        sys.exit(f"sending serve config: updating config: listener already exists for port {port}")
    held = os.open(home/f"{port},{args[0]},{args[2].rpartition(':')[2]}", os.O_CREAT | os.O_EXCL | os.O_TEMPORARY)
    say(f"Available {'on the internet' if args[0] == 'funnel' else 'within your tailnet'}:\n\nhttps://example/\n\nPress Ctrl+C to exit.")
    time.sleep(600)
else:
    sys.exit("flag provided but not defined: "+" ".join(args))
