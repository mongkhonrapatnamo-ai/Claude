"""A pretend site for the tests on the emulator: python3 tools/pretend_server.py <folder> [port]. slow*.mp4 comes at about 200 kB/s.
/private/<file> is only for those who signed in at /login, with any name and the password "cat"; /private/picky/<file> turns a phone's browser away even then.
For the picture engine it speaks like Mastodon, which the debug app knows: /@cat/1 = three pictures and a clip, /@cat/2 = words only, /@cat/3 = 70 pictures,
/@cat/4 = only for those signed in, /@cat/5 = gone, /@cat/6 = five pictures that come slowly. /m/<number>.png and /m?<number> are pictures, /page a page with a main picture, /empty one without.
/pypi/<version> is the picture engine's page on PyPI; its file is gallery_dl.whl of the folder, made to say that it is that version. /pypi/9.9.9 names a wrong checksum."""
import functools, hashlib, io, json, os, re, struct, sys, time, zipfile, zlib
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer

os.chdir(sys.argv[1])

def png(n):
    """A picture that looks different for every number."""
    w, h = 240 + n % 7 * 40, 320
    row = lambda y: b"\0" + b"".join(bytes(((n * 53 + x) % 256, (n * 97 + y) % 256, 120 + (x // 30 + y // 30) % 2 * 90)) for x in range(w))
    chunk = lambda t, d: struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(b"".join(map(row, range(h))))) + chunk(b"IEND", b"")

@functools.lru_cache
def engine(version):
    out = io.BytesIO()
    with zipfile.ZipFile("gallery_dl.whl") as old, zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as new:
        for name in old.namelist():
            data = old.read(name)
            new.writestr(name, re.sub(rb'(__version__ = ")[^"]+', rb"\g<1>" + version.encode(), data) if name == "gallery_dl/version.py" else data)
    return out.getvalue()

class H(SimpleHTTPRequestHandler):
    extensions_map = {**SimpleHTTPRequestHandler.extensions_map, ".mpd": "application/dash+xml", ".mp4": "video/mp4"}

    LOGIN = b"""<!DOCTYPE html><meta name="viewport" content="width=device-width"><title>Pretend</title><body style="font:18px sans-serif;padding:24px">
<h2>Pretend site</h2><form method="post" action="/signin"><p><input name="who" placeholder="Name" style="font-size:18px;width:90%"></p>
<p><input name="pass" type="password" placeholder="Password" style="font-size:18px;width:90%"></p><p><button style="font-size:18px">Log in</button></p></form>
<p><a href="intent://open#Intent;scheme=pretend;end">Open the app</a></p>"""

    def page(self, code, body=b"", kind="text/html; charset=utf-8", **more):
        self.send_response(code)
        for name, value in more.items():
            self.send_header(name.replace("_", "-"), value)
        self.send_header("Content-Type", kind)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def post(self, i):
        root = "http://" + self.headers["Host"]
        media = lambda n, kind="image", file="{}.png": {"id": str(n), "type": kind, "url": f"{root}/m/" + file.format(n), "preview_url": None, "remote_url": None, "meta": {}, "description": None}
        what = {"1": [media(11), media(12), media(13, "video", "{}.mp4"), media(14)], "2": [], "3": [media(100 + k) for k in range(70)], "6": [media(200 + k, file="slow{}.png") for k in range(5)]}.get(i)
        if what is None:
            return self.page(401 if i == "4" else 404, b'{"error": "The access token is invalid"}' if i == "4" else b'{"error": "Record not found"}')
        self.page(200, json.dumps({"id": i, "created_at": "2026-12-29T01:02:03.000Z", "content": "<p>แมวสามสี &amp; ลูกบอล</p>\nบรรทัดสอง", "tags": [], "card": None, "reblog": None,
            "account": {"id": "7", "username": "cat", "acct": "cat", "display_name": "Cat"}, "media_attachments": what}).encode())

    def do_GET(self):
        if self.path.startswith("/login"):
            return self.page(200, self.LOGIN)
        if self.path.startswith("/private/"):
            if "sessionid=yes" not in self.headers.get("Cookie", ""):
                return self.page(401, b"Log in first")
            self.path = self.path.removeprefix("/private")
            if self.path.startswith("/picky/"):
                if "Mobile" in self.headers.get("User-Agent", ""):
                    return self.page(400, b"Not this way")
                self.path = self.path.removeprefix("/picky")
        path = self.path.split("?")[0]
        if path.startswith("/api/v1/statuses/"):
            return self.post(path.split("/")[4])
        if self.path.startswith(("/m/", "/m?")):
            if "slow" in path:
                time.sleep(3)
            return self.page(200, png(int("".join(c for c in self.path if c.isdigit()))), "image/png")
        if path == "/page":
            return self.page(200, b'<html><head><title>A page</title><meta content="/m/5.png?a=1&amp;b=2" property="og:image"></head></html>')
        if path in ("/empty", "/@cat/1", "/@cat/2", "/@cat/3", "/@cat/4", "/@cat/5", "/@cat/6"):
            return self.page(200, b"<html><head><title>A page</title></head><body>No clip here</body></html>")
        if path.startswith("/pypi/"):
            version, root = path.split("/")[2], "http://" + self.headers["Host"]
            if path.endswith(".whl"):
                return self.page(200, engine(version), "application/zip")
            right = hashlib.sha256(engine(version)).hexdigest()
            return self.page(200, json.dumps({"info": {"version": version}, "urls": [
                {"filename": f"gallery_dl-{version}.tar.gz", "url": root + "/empty", "digests": {"sha256": "1" * 64}},
                {"filename": f"gallery_dl-{version}-py3-none-any.whl", "url": f"{root}/pypi/{version}/gallery_dl.whl", "digests": {"sha256": "0" * 64 if version == "9.9.9" else right}}]}).encode())
        super().do_GET()

    def do_POST(self):
        sent = self.rfile.read(int(self.headers.get("Content-Length", 0)))
        if self.path == "/signin" and b"pass=cat" in sent:
            return self.page(302, Location="/", Set_Cookie="sessionid=yes; Path=/; HttpOnly")
        self.page(302, Location="/login")

    def copyfile(self, source, out):
        if "/slow" not in self.path:
            return super().copyfile(source, out)
        try:
            while part := source.read(20000):
                out.write(part)
                time.sleep(0.1)
        except OSError:
            pass

ThreadingHTTPServer(("127.0.0.1", int(sys.argv[2]) if len(sys.argv) > 2 else 8000), H).serve_forever()
