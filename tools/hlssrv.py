# Test server for stage 3 (0.8.0.0): live HLS streams and playlist addresses.
# Usage: python3 tools/hlssrv.py <fixtures-dir from make_hls_fixtures.sh> <port> <mp3-stream-url> <aac-stream-url>
# Live HLS: /hls/<set>/live.m3u8 for aac_hi, aac_lo, mp3, opus, fmp4, flac, fmp4free (the fmp4
# set with a free box before its initialisation section's ftyp) and packed, a sliding
# window of 3 four-second segments that moves on every 4 seconds, cycling through 6 segments.
# Multi-variant: /hls/master.m3u8 (48k listed before 128k), /hls/master_nocodecs.m3u8,
# /hls/opus_master.m3u8, /hls/fmp4_master.m3u8 (CODECS mp4a.40.2, laid out like SomaFM's AAC
# streams), /hls/flac_master.m3u8 (CODECS fLaC), /hls/mixed_master.m3u8 (FLAC and AAC), /hls/oddcodecs_master.m3u8 (CODECS "aac"). Refused: /hls/drm.m3u8 (SAMPLE-AES). Encrypted: /hls/aes.m3u8.
# Playlists: /pl/station.pls, .m3u, .asx, .xspf, /pl/redirect (302 to the PLS), /pl/empty.pls,
# /pl/page.html, /pl/loop.m3u (lists itself).
import os, sys, time, http.server, socketserver
root, port, mp3, aac = sys.argv[1], int(sys.argv[2]), sys.argv[3], sys.argv[4]
SEGS, DUR, WINDOW = 6, 4, 3
EXT = {'aac_hi': 'ts', 'aac_lo': 'ts', 'mp3': 'ts', 'opus': 'ts', 'fmp4': 'm4s', 'flac': 'm4s', 'fmp4free': 'm4s', 'packed': 'aac'}
DIRS = {'fmp4free': 'fmp4'}
TYPES = {'ts': 'video/mp2t', 'm4s': 'video/mp4', 'mp4': 'video/mp4', 'aac': 'audio/aac'}
START = time.time()

def live(name):
    now = int((time.time() - START) / DUR) + 100
    first = now - WINDOW + 1
    lines = ['#EXTM3U', '#EXT-X-VERSION:7', '#EXT-X-TARGETDURATION:%d' % DUR,
             '#EXT-X-MEDIA-SEQUENCE:%d' % first, '#EXT-X-DISCONTINUITY-SEQUENCE:%d' % (first // SEGS)]
    if EXT[name] == 'm4s':
        lines.append('#EXT-X-MAP:URI="init.mp4"')
    for seq in range(first, now + 1):
        if seq % SEGS == 0 and seq != first:
            lines.append('#EXT-X-DISCONTINUITY')
        lines += ['#EXTINF:%d.0,' % DUR, 'seg%d.%s' % (seq % SEGS, EXT[name])]
    return '\n'.join(lines) + '\n'

def master(codecs):
    c = lambda v: ',CODECS="%s"' % v if v else ''
    return ('#EXTM3U\n#EXT-X-VERSION:3\n'
            '#EXT-X-STREAM-INF:BANDWIDTH=60000%s\naac_lo/live.m3u8\n'
            '#EXT-X-STREAM-INF:BANDWIDTH=140000%s\naac_hi/live.m3u8\n') % (c(codecs), c(codecs))

STATIC = {
    '/hls/master.m3u8': ('application/vnd.apple.mpegurl', lambda: master('mp4a.40.2')),
    '/hls/master_nocodecs.m3u8': ('application/vnd.apple.mpegurl', lambda: master(None)),
    '/hls/opus_master.m3u8': ('application/vnd.apple.mpegurl', lambda: '#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=100000,CODECS="opus"\nopus/live.m3u8\n'),
    '/hls/fmp4_master.m3u8': ('application/vnd.apple.mpegurl', lambda: '#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-INDEPENDENT-SEGMENTS\n#EXT-X-STREAM-INF:BANDWIDTH=104000,AVERAGE-BANDWIDTH=100000,CODECS="mp4a.40.2"\nfmp4/live.m3u8\n'),
    '/hls/mixed_master.m3u8': ('application/vnd.apple.mpegurl', lambda: '#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-STREAM-INF:BANDWIDTH=1100000,CODECS="fLaC"\nflac/live.m3u8\n#EXT-X-STREAM-INF:BANDWIDTH=140000,CODECS="mp4a.40.2"\nfmp4/live.m3u8\n'),
    '/hls/flac_master.m3u8': ('application/vnd.apple.mpegurl', lambda: '#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-STREAM-INF:BANDWIDTH=1100000,CODECS="fLaC"\nflac/live.m3u8\n'),
    '/hls/oddcodecs_master.m3u8': ('application/vnd.apple.mpegurl', lambda: '#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=140000,CODECS="aac"\naac_hi/live.m3u8\n'),
    '/hls/drm.m3u8': ('application/vnd.apple.mpegurl', lambda: live('aac_hi').replace('#EXT-X-MEDIA-SEQUENCE', '#EXT-X-KEY:METHOD=SAMPLE-AES,URI="skd://key",KEYFORMAT="com.apple.streamingkeydelivery"\n#EXT-X-MEDIA-SEQUENCE').replace('seg', 'aac_hi/seg')),
    '/hls/aes.m3u8': ('application/vnd.apple.mpegurl', lambda: live('aac_hi').replace('#EXT-X-MEDIA-SEQUENCE', '#EXT-X-KEY:METHOD=AES-128,URI="key.bin"\n#EXT-X-MEDIA-SEQUENCE').replace('seg', 'aac_hi/seg')),
    '/pl/station.pls': ('audio/x-scpls', lambda: '[playlist]\nNumberOfEntries=2\nFile1=%s\nTitle1=Test\nFile2=%s\nVersion=2\n' % (mp3, aac)),
    '/pl/station.m3u': ('audio/x-mpegurl', lambda: '#EXTM3U\n#EXTINF:-1,Test\n%s\n' % aac),
    '/pl/station.asx': ('video/x-ms-asf', lambda: '<asx version="3.0"><entry><ref href="%s"/></entry></asx>\n' % mp3),
    '/pl/station.xspf': ('application/xspf+xml', lambda: '<?xml version="1.0" encoding="UTF-8"?>\n<playlist version="1" xmlns="http://xspf.org/ns/0/"><trackList><track><location>%s</location></track></trackList></playlist>\n' % aac),
    '/pl/empty.pls': ('audio/x-scpls', lambda: '[playlist]\nNumberOfEntries=0\n'),
    '/pl/page.html': ('text/html', lambda: '<!DOCTYPE html><html><body>Listen live</body></html>\n'),
    '/pl/loop.m3u': ('audio/x-mpegurl', lambda: 'http://127.0.0.1:%d/pl/loop.m3u\n' % port),
}

class H(http.server.BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def send(self, ctype, body):
        self.send_response(200); self.send_header('Content-Type', ctype)
        self.send_header('Content-Length', str(len(body))); self.end_headers()
        if self.command != 'HEAD': self.wfile.write(body)
    def do_HEAD(self): self.do_GET()
    def do_GET(self):
        p = self.path.split('?')[0]
        if p == '/pl/redirect':
            self.send_response(302); self.send_header('Location', '/pl/station.pls'); self.end_headers(); return
        if p in STATIC:
            ctype, make = STATIC[p]; return self.send(ctype, make().encode())
        parts = p.strip('/').split('/')
        if len(parts) == 3 and parts[0] == 'hls' and parts[1] in EXT:
            if parts[2] == 'live.m3u8':
                return self.send('application/vnd.apple.mpegurl', live(parts[1]).encode())
            f = os.path.join(root, DIRS.get(parts[1], parts[1]), os.path.basename(parts[2]))
            if parts[1] == 'fmp4free' and parts[2] == 'init.mp4':
                return self.send('video/mp4', b'\x00\x00\x00\x10free' + bytes(8) + open(f, 'rb').read())
            if os.path.isfile(f):
                return self.send(TYPES.get(f.rsplit('.', 1)[-1], 'application/octet-stream'), open(f, 'rb').read())
        self.send_response(404); self.end_headers()

class S(socketserver.ThreadingMixIn, http.server.HTTPServer): daemon_threads = True
S(('127.0.0.1', port), H).serve_forever()
