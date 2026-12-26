"""Call an ASGI app from a test without opening a port. Only what the tests use."""
import asyncio
import json as js
from urllib.parse import urlencode, urlsplit


class Response:
    def __init__(self, status, headers, content):
        self.status_code, self.content = status, content
        self.headers = {k.decode().lower(): v.decode("latin-1") for k, v in headers}

    @property
    def text(self):
        return self.content.decode("utf-8", "replace")

    def json(self):
        return js.loads(self.content)

    def raise_for_status(self):
        assert self.status_code < 400, (self.status_code, self.text[:300])
        return self


class ASGITransport:
    def __init__(self, app):
        self.app = app


class AsyncClient:
    def __init__(self, transport, base_url, headers=None, timeout=60):
        self.app, self.base, self.timeout = transport.app, base_url.rstrip("/"), timeout
        self.headers = dict(headers or {})

    async def __aenter__(self):
        return self

    async def __aexit__(self, *_):
        return None

    async def request(self, method, url, json=None, content=b"", headers=None, params=None):
        at = urlsplit(url if "://" in url else self.base+url)
        query = "&".join(q for q in (at.query, urlencode(params or {})) if q)
        merged = {"host": at.netloc, **{k.lower(): v for k, v in {**self.headers, **(headers or {})}.items()}}
        if json is not None:
            content = js.dumps(json).encode()
            merged.setdefault("content-type", "application/json")
        merged.setdefault("content-length", str(len(content)))
        scope = dict(type="http", asgi={"version": "3.0"}, http_version="1.1", method=method, scheme=at.scheme,
                     path=at.path or "/", raw_path=(at.path or "/").encode(), query_string=query.encode(),
                     root_path="", headers=[(k.encode(), v.encode("latin-1")) for k, v in merged.items()],
                     client=("127.0.0.1", 1), server=(at.hostname, at.port or 443))
        sent, start, body, done = False, {}, bytearray(), asyncio.Event()

        async def receive():
            nonlocal sent
            if not sent:
                sent = True
                return {"type": "http.request", "body": content, "more_body": False}
            await done.wait()
            return {"type": "http.disconnect"}

        async def send(message):
            if message["type"] == "http.response.start":
                start.update(message)
            else:
                body.extend(message.get("body", b""))
                if not message.get("more_body"):
                    done.set()
        await asyncio.wait_for(self.app(scope, receive, send), self.timeout)
        return Response(start["status"], start["headers"], bytes(body))

    async def get(self, url, **kw):
        return await self.request("GET", url, **kw)

    async def post(self, url, **kw):
        return await self.request("POST", url, **kw)
