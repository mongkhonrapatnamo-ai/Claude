"""A pretend site for the tests on the emulator: python3 tools/pretend_server.py <folder> [port]. slow*.mp4 comes at about 200 kB/s.
/private/<file> is only for those who signed in at /login, with any name and the password "cat"; /private/picky/<file> turns a phone's browser away even then."""
import os, sys, time
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer

os.chdir(sys.argv[1])

class H(SimpleHTTPRequestHandler):
    extensions_map = {**SimpleHTTPRequestHandler.extensions_map, ".mpd": "application/dash+xml", ".mp4": "video/mp4"}

    LOGIN = b"""<!DOCTYPE html><meta name="viewport" content="width=device-width"><title>Pretend</title><body style="font:18px sans-serif;padding:24px">
<h2>Pretend site</h2><form method="post" action="/signin"><p><input name="who" placeholder="Name" style="font-size:18px;width:90%"></p>
<p><input name="pass" type="password" placeholder="Password" style="font-size:18px;width:90%"></p><p><button style="font-size:18px">Log in</button></p></form>
<p><a href="intent://open#Intent;scheme=pretend;end">Open the app</a></p>"""

    def page(self, code, body=b"", **more):
        self.send_response(code)
        for name, value in more.items():
            self.send_header(name.replace("_", "-"), value)
        self.send_header("Content-Type", "text/html; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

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
