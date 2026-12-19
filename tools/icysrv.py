# Endless real-time MP3 stream with ICY song titles that change every 20 s, for song-display tests.
import sys, time, http.server, socketserver
path, port, name = sys.argv[1], int(sys.argv[2]), sys.argv[3]
data = open(path, 'rb').read(); METAINT = 8000
def title():
    n = int(time.time() // 20) % 100
    return "Artist %d - Song %d on %s" % (n, n, name)
class H(http.server.BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.0'
    def do_GET(self):
        icy = self.headers.get('Icy-MetaData') == '1'
        self.send_response(200); self.send_header('Content-Type', 'audio/mpeg'); self.send_header('icy-br', '128'); self.send_header('icy-name', name)
        if icy: self.send_header('icy-metaint', str(METAINT))
        self.end_headers()
        pos = 0; since = 0; chunk = 4000
        try:
            while True:
                part = data[pos:pos+chunk]; pos = (pos + chunk) % (len(data) - chunk)
                if icy:
                    out = b''
                    while part:
                        take = min(len(part), METAINT - since)
                        out += part[:take]; part = part[take:]; since += take
                        if since == METAINT:
                            m = ("StreamTitle='%s';" % title()).encode()
                            m += b'\0' * ((16 - len(m) % 16) % 16)
                            out += bytes([len(m)//16]) + m; since = 0
                    part = out
                self.wfile.write(part); self.wfile.flush(); time.sleep(0.25)
        except (BrokenPipeError, ConnectionResetError):
            pass
    def log_message(self, *a): pass
class S(socketserver.ThreadingMixIn, http.server.HTTPServer): daemon_threads = True
S(('0.0.0.0', port), H).serve_forever()
