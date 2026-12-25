"""A pretend site for the tests on the emulator: python3 tools/pretend_server.py <folder> [port]. slow*.mp4 comes at about 200 kB/s."""
import os, sys, time
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer

os.chdir(sys.argv[1])

class H(SimpleHTTPRequestHandler):
    extensions_map = {**SimpleHTTPRequestHandler.extensions_map, ".mpd": "application/dash+xml", ".mp4": "video/mp4"}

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
