# Serves an endless, real-time-paced copy of a file, like an Icecast stream.
import sys, time, http.server, socketserver
path, ctype, kbps = sys.argv[1], sys.argv[2], int(sys.argv[3])
data = open(path, 'rb').read()
class H(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        self.send_response(200); self.send_header('Content-Type', ctype); self.send_header('icy-br', str(kbps)); self.end_headers()
        chunk = kbps * 1000 // 8 // 4; pos = 0
        try:
            while True:
                part = data[pos:pos+chunk]; pos += chunk
                if pos >= len(data): pos = 0
                self.wfile.write(part); self.wfile.flush(); time.sleep(0.25)
        except (BrokenPipeError, ConnectionResetError):
            pass
class S(socketserver.ThreadingMixIn, http.server.HTTPServer): daemon_threads = True
S(('127.0.0.1', int(sys.argv[4])), H).serve_forever()
