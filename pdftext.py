"""Text of the first pages of a PDF, in a process of its own so a broken file cannot stall the Hub.

Run as a program: the file comes in on stdin and the text goes out on stdout.
"""
import io
import sys
from pathlib import Path

PAGES, CHARS = 8, 6000


def main():
    sys.path.insert(0, str(Path(sys.argv[1])))
    from pypdf import PdfReader
    out = []
    reader = PdfReader(io.BytesIO(sys.stdin.buffer.read()))
    for page in reader.pages[:PAGES]:
        out.append(page.extract_text() or "")
        if sum(map(len, out)) > CHARS:
            break
    sys.stdout.buffer.write("\n".join(out).encode("utf-8", "replace"))


if __name__ == "__main__":
    main()
