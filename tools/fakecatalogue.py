#!/usr/bin/env python3
"""A stand-in for the Radio Browser catalogue, for testing the Find a station search.

Usage: fakecatalogue.py <port> <mp3-stream-url> <aac-stream-url>

Answers /json/stations/search and /json/countries the way Radio Browser does (field names and
types as in its API), with a few stations that cover the cases the plugin handles: plain MP3 and
AAC stations pointing at local test streams, an AAC+ station whose address doesn't show its
format, an HLS station, a FLAC station, one whose last catalogue check failed, one with only a
playlist address, and one with unsafe addresses. GET /requests lists what was asked so far.
Point the plugin at it with INTERNETRADIO_CATALOGUE_URL=http://127.0.0.1:<port>.
"""
import http.server
import json
import socketserver
import sys
import urllib.parse

PORT, MP3, AAC = int(sys.argv[1]), sys.argv[2], sys.argv[3]
REQUESTS = []


def st(uuid, name, url, codec, bitrate, tags, country="United States Of America", cc="US", **kw):
    s = {
        "changeuuid": "c-" + uuid, "stationuuid": uuid, "serveruuid": None, "name": name,
        "url": url, "url_resolved": url, "homepage": "http://example.com/" + uuid,
        "favicon": "http://127.0.0.1:%d/logo/%s.png" % (PORT, uuid), "tags": tags,
        "country": country, "countrycode": cc, "iso_3166_2": None, "state": "", "language": "english",
        "languagecodes": "en", "votes": 100, "lastchangetime": "2026-11-01 10:00:00",
        "lastchangetime_iso8601": "2026-11-01T10:00:00Z", "codec": codec, "bitrate": bitrate,
        "hls": 0, "lastcheckok": 1, "lastchecktime": "2026-12-12 08:00:00",
        "lastchecktime_iso8601": "2026-12-12T08:00:00Z", "lastcheckoktime": "2026-12-12 08:00:00",
        "lastcheckoktime_iso8601": "2026-12-12T08:00:00Z", "lastlocalchecktime": "",
        "lastlocalchecktime_iso8601": None, "clicktimestamp": "", "clicktimestamp_iso8601": None,
        "clickcount": 10, "clicktrend": 0, "ssl_error": 0, "geo_lat": None, "geo_long": None,
        "has_extended_info": False,
    }
    s.update(kw)
    return s


STATIONS = [
    st("11111111-1111-1111-1111-111111111111", "Test Jazz FM", MP3, "MP3", 128,
       "jazz,smooth jazz,JAZZ,  soul ,blues,funk,lounge,extra", votes=900),
    st("22222222-2222-2222-2222-222222222222", "Test Classical AAC", AAC, "AAC", 96,
       "classical", country="France", cc="FR", votes=800),
    # The address hides the format; the catalogue's codec is all there is to go on.
    st("33333333-3333-3333-3333-333333333333", "Test Talk AAC+", AAC.rsplit("/", 1)[0] + "/live", "AAC+", 48,
       "news,talk", votes=700),
    st("44444444-4444-4444-4444-444444444444", "Test HLS Radio", "http://127.0.0.1:9/hls/master.m3u8", "AAC", 128,
       "pop", hls=1, votes=600),
    st("44444444-4444-4444-4444-444444444445", "Test HLS MP4 Radio", "http://127.0.0.1:9/hls/fmp4_master.m3u8", "MP4", 320,
       "pop", hls=1, votes=590),
    st("44444444-4444-4444-4444-444444444446", "Test HLS FLAC Radio", "http://127.0.0.1:9/hls/flac_master.m3u8", "FLAC", 1100,
       "pop", hls=1, votes=580),
    st("55555555-5555-5555-5555-555555555555", "Test FLAC Radio", "http://127.0.0.1:9/flac", "FLAC", 1000,
       "audiophile", votes=500),
    st("66666666-6666-6666-6666-666666666666", "Test Broken Jazz", "http://127.0.0.1:9/broken.mp3", "MP3", 64,
       "jazz", lastcheckok=0, votes=400),
    # Only a playlist address: url_resolved empty, so the plugin falls back to url.
    st("77777777-7777-7777-7777-777777777777", "Test Playlist Only", "http://127.0.0.1:9/listen.pls", "UNKNOWN", 0,
       "", url_resolved="", votes=300),
    # Unsafe addresses must not reach the page.
    st("88888888-8888-8888-8888-888888888888", "Test <b>Unsafe</b>\nName", MP3, "MP3", 128, "jazz",
       favicon="javascript:alert(1)", homepage="file:///etc/passwd", votes=200),
    # No usable stream address at all: left out.
    st("99999999-9999-9999-9999-999999999999", "Test No Stream", "ftp://127.0.0.1/x", "MP3", 128, "jazz",
       url_resolved="", votes=100),
]

COUNTRIES = [
    {"name": "France", "iso_3166_1": "FR", "stationcount": 3000},
    {"name": "United States Of America", "iso_3166_1": "US", "stationcount": 7000},
    {"name": "The United States Of America", "iso_3166_1": "US", "stationcount": 5},
    {"name": "Nowhere", "iso_3166_1": "", "stationcount": 5},
    {"name": "Empty", "iso_3166_1": "EE", "stationcount": 0},
]


def matches(s, q):
    name = q.get("name", [""])[0].lower()
    tag = q.get("tag", [""])[0].lower()
    cc = q.get("countrycode", [""])[0].upper()
    if name and name not in s["name"].lower():
        return False
    if tag and not any(tag in t.strip().lower() for t in s["tags"].split(",")):
        return False
    if cc and s["countrycode"] != cc:
        return False
    return True


class H(http.server.BaseHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def send_json(self, body, code=200):
        raw = json.dumps(body).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(raw)))
        self.end_headers()
        self.wfile.write(raw)

    def do_GET(self):
        u = urllib.parse.urlsplit(self.path)
        q = urllib.parse.parse_qs(u.query)
        if u.path == "/requests":
            return self.send_json(REQUESTS)
        REQUESTS.append({"path": u.path, "query": q, "agent": self.headers.get("User-Agent", "")})
        if u.path == "/json/stations/search":
            if q.get("name", [""])[0] == "fail":
                return self.send_json({"error": "boom"}, 500)
            limit = int(q.get("limit", ["100000"])[0])
            found = sorted([s for s in STATIONS if matches(s, q)], key=lambda s: -s["votes"])
            return self.send_json(found[:limit])
        if u.path == "/json/countries":
            return self.send_json(COUNTRIES)
        if u.path.startswith("/logo/"):
            self.send_response(404)
            self.end_headers()
            return
        self.send_json({"error": "not found"}, 404)


class S(socketserver.ThreadingMixIn, http.server.HTTPServer):
    daemon_threads = True


S(("127.0.0.1", PORT), H).serve_forever()
