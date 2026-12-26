"""Just enough of each picture format to accept a still image and refuse anything else.

Pictures are shown by the browser and passed on whole. They are never decoded here.
"""
import struct

LIMIT_SIDE, LIMIT_PIXELS = 16000, 24_000_000


def png(b):
    if b[:8] != b"\x89PNG\r\n\x1a\n" or b[12:16] != b"IHDR":
        raise ValueError
    at = 8
    while at+8 <= len(b):
        size, kind = struct.unpack_from(">I4s", b, at)
        if kind == b"acTL":
            raise ValueError
        if kind == b"IEND":
            return struct.unpack_from(">II", b, 16)
        at += size+12
    raise ValueError


def jpeg(b):
    if b[:3] != b"\xff\xd8\xff":
        raise ValueError
    at = 2
    while at+9 < len(b):
        if b[at] != 0xFF:
            raise ValueError
        kind = b[at+1]
        if kind == 0xFF:
            at += 1
        elif 0xC0 <= kind <= 0xCF and kind not in (0xC4, 0xC8, 0xCC):
            height, width = struct.unpack_from(">HH", b, at+5)
            return width, height
        elif kind in (0x01, *range(0xD0, 0xD9)):
            at += 2
        else:
            at += 2+struct.unpack_from(">H", b, at+2)[0]
    raise ValueError


def gif(b):
    if b[:6] not in (b"GIF87a", b"GIF89a"):
        raise ValueError
    width, height, flags = struct.unpack_from("<HHB", b, 6)
    at, frames = 13+(3*2**((flags & 7)+1) if flags & 0x80 else 0), 0

    def skip(at):
        while b[at]:
            at += b[at]+1
        return at+1
    while b[at] != 0x3B:
        if b[at] == 0x21:
            at = skip(at+2)
        elif b[at] == 0x2C and not frames:
            frames, flags = 1, b[at+9]
            at = skip(at+11+(3*2**((flags & 7)+1) if flags & 0x80 else 0))
        else:
            raise ValueError
    return width, height


def webp(b):
    if b[:4] != b"RIFF" or b[8:12] != b"WEBP" or struct.unpack_from("<I", b, 4)[0]+8 > len(b)+1:
        raise ValueError
    kind = b[12:16]
    if kind == b"VP8X":
        if b[20] & 2:
            raise ValueError
        return int.from_bytes(b[24:27], "little")+1, int.from_bytes(b[27:30], "little")+1
    if kind == b"VP8L" and b[20] == 0x2F:
        bits = struct.unpack_from("<I", b, 21)[0]
        return (bits & 0x3FFF)+1, (bits >> 14 & 0x3FFF)+1
    if kind == b"VP8 " and b[23:26] == b"\x9d\x01\x2a":
        width, height = struct.unpack_from("<HH", b, 26)
        return width & 0x3FFF, height & 0x3FFF
    raise ValueError


def check(kind, b):
    try:
        width, height = {"PNG": png, "JPEG": jpeg, "GIF": gif, "WEBP": webp}[kind](b)
    except (ValueError, IndexError, struct.error):
        raise ValueError("無法讀取圖片，請用靜態的 PNG、JPG、WebP 或 GIF") from None
    if not (0 < width <= LIMIT_SIDE and 0 < height <= LIMIT_SIDE and width*height <= LIMIT_PIXELS):
        raise ValueError("圖片太大，請縮小到 2,400 萬像素以內")
