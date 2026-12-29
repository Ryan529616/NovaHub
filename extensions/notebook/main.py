"""An offline, deterministic agent, not a model."""
import re
from hub_sdk import AgentProvider, serve


class Notebook(AgentProvider):
    def reply(self, *, text, history):
        if text.strip() == "/last":
            previous = next((m["text"] for m in reversed(history) if m["mine"]), "尚無上一筆")
            return dict(text=previous)
        lines = [piece.strip() for piece in re.split(r"[\n，、。；;]+", text) if piece.strip()]
        result = "\n".join("☐ " + line for line in dict.fromkeys(lines))
        return dict(text=result[:4000] or "請輸入想整理的項目")


if __name__ == "__main__":
    serve(Notebook())
