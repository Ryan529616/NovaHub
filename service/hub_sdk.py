"""NovaHub extension SDK v1.2. Only the standard library is required."""
import json
import sys


class MessagingConnector:
    def sync(self):
        """Return the current account, direct conversations and recent messages."""
        raise NotImplementedError

    def send_text(self, *, accountId, chatId, requestId, text):
        """Verify both endpoints. Acknowledge only after the network accepts the message."""
        raise NotImplementedError

    def send_rich(self, *, accountId, chatId, requestId, text, replyTo=None, image=None, file=None):
        """Use sendRich for photos and quotes. sendFiles also allows a file dict with name and base64 data."""
        raise NotImplementedError


class AgentProvider:
    def reply(self, *, text, history):
        """A private turn, with only this agent's recent history."""
        raise NotImplementedError


def serve(worker):
    request = json.loads(sys.stdin.buffer.readline(1048576))
    methods = ({"messaging.sync": worker.sync, "messaging.sendText": worker.send_text,
                "messaging.sendRich": worker.send_rich}
               if isinstance(worker, MessagingConnector) else {"agent.reply": worker.reply})
    call = methods[request["method"]]
    result = call(**request["params"])
    payload = {"jsonrpc": "2.0", "id": request["id"], "result": result}
    sys.stdout.buffer.write(json.dumps(payload, ensure_ascii=False).encode("utf-8") + b"\n")


def init_package(folder, slug, kind):
    """Create an offline starter in a new directory. Do not execute user code."""
    import re
    from pathlib import Path
    if not re.fullmatch(r"[a-z][a-z0-9.-]{1,60}", slug) or kind not in {"agent", "messaging"}:
        raise ValueError("Invalid extension id or kind")
    target = Path(folder)
    target.mkdir()
    caps = ["sync"] if kind == "messaging" else ["reply"]
    spec = dict(schema=1, id=slug, name=slug[:48], kind=kind, runtime="python", version="1.0.0",
                description="Offline starter. Replace the example with your platform adapter.", capabilities=caps)
    source = '''from hub_sdk import MessagingConnector, serve


class Inbox(MessagingConnector):
    def sync(self):
        return dict(accountId="local", account="Demo", chats=[
            dict(id="test-1", title="Sam", direct=True, messages=[
                dict(id="a", text="Hello", mine=False, at=1798414200000)])])


serve(Inbox())
''' if kind == "messaging" else '''from hub_sdk import AgentProvider, serve


class Echo(AgentProvider):
    def reply(self, *, text, history):
        return dict(text=text)


serve(Echo())
'''
    (target / "manifest.json").write_text(json.dumps(spec, indent=2) + "\n", encoding="utf8")
    (target / "main.py").write_text(source, encoding="utf8")


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser(description="Create a local NovaHub starter")
    parser.add_argument("command", choices=["init"])
    parser.add_argument("folder")
    parser.add_argument("--id", required=True)
    parser.add_argument("--kind", choices=["agent", "messaging"], default="messaging")
    args = parser.parse_args()
    init_package(args.folder, args.id, args.kind)
