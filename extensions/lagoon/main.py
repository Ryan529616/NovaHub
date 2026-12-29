"""Offline v1.1 connector. This example does not use any login or network."""
import base64
import struct
import zlib
from hub_sdk import MessagingConnector, serve


def postcard():
    def chunk(tag, body):
        return struct.pack(">I", len(body)) + tag + body + struct.pack(">I", zlib.crc32(tag + body))
    def pixel(x, y):
        if (x-163)**2 + (y-44)**2 < 310:
            return b"\xff\xef\xba"
        if y > 98 + abs(x-116)//6:
            return b"\x25\x57\x68"
        if y > 88:
            return b"\x69\xbc\xb7"
        if y > 40 + abs(x-42)//2 or y > 62 + abs(x-198)//3:
            return b"\x50\x70\x85"
        return bytes((255, 161+y, 128+y))
    raw = b"".join(b"\0" + b"".join(pixel(x, y) for x in range(224)) for y in range(134))
    data = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">2I5B",224,134,8,2,0,0,0))
    data += chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b"")
    return "data:image/png;base64," + base64.b64encode(data).decode("ascii")


class Lagoon(MessagingConnector):
    def sync(self):
        return dict(accountId="demo", account="Demo · Lagoon", chats=[
            dict(id="sam", title="Sam", direct=True, messages=[
                dict(id="photo", at=1798416200000, text="這裡就是上次說的海灣。", image=postcard(), mine=False),
                dict(id="out", at=1798416240000, text="傍晚去看夕陽好嗎？", mine=True, replyTo="photo", delivery="read"),
                dict(id="answer", at=1798416290000, text="好啊！我帶相機。", mine=False, replyTo="out")])])

    def send_rich(self, *, accountId, chatId, requestId, text, replyTo=None, image=None):
        if accountId != "demo" or chatId != "sam" or not (text.strip() or image):
            raise ValueError("Invalid destination")
        return dict(accountId=accountId, chatId=chatId, requestId=requestId,
                    messageId="simulation-" + requestId, status="accepted")

    send_text = send_rich


if __name__ == "__main__":
    serve(Lagoon())
