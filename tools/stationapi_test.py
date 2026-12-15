#!/usr/bin/env python3
"""Stage 1 check (still valid from stage 2, reading the All stations folder) of the Internet Radio station list on a running Jellyfin test server.

Usage: stationapi_test.py <base-url> <admin-token> <user-id> <stream-url-mp3> <stream-url-aac>

Adds two test stations that point at local fake streams, then checks validation,
the stream check on save,
the stale-page guard, editing, ordering, hiding, removing and what the channel shows.
It leaves the station list as it found it.
"""
import json
import sys
import time
import urllib.error
import urllib.request

BASE, TOKEN, USER, MP3, AAC = sys.argv[1:6]
AUTH = f'MediaBrowser Client="t", Device="t", DeviceId="t1", Version="1", Token="{TOKEN}"'
FAILS = []


def call(method, path, body=None):
    data = None if body is None else json.dumps(body).encode()
    req = urllib.request.Request(BASE + path, data=data, method=method)
    req.add_header("Authorization", AUTH)
    if data is not None:
        req.add_header("Content-Type", "application/json")
    try:
        with urllib.request.urlopen(req, timeout=60) as r:
            raw = r.read()
            return r.status, (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as e:
        raw = e.read()
        try:
            return e.code, json.loads(raw)
        except ValueError:
            return e.code, raw.decode(errors="replace")


def check(name, ok, detail=""):
    print(("PASS " if ok else "FAIL ") + name + (f"  [{detail}]" if detail and not ok else ""))
    if not ok:
        FAILS.append(name)


def station(name, url, fmt="", through=False, **kw):
    s = {"Id": "", "Name": name, "StreamUrl": url, "Format": fmt, "GroupId": "", "Genres": [],
         "LogoUrl": "", "HomepageUrl": "", "Description": "", "Enabled": True,
         "PlayThroughServer": through, "UserAgent": "", "Source": "Manual", "SourceRef": ""}
    s.update(kw)
    return s


def save(rev, stations):
    return call("PUT", "/InternetRadio/Stations", {"Revision": rev, "Stations": stations})


def channel_items():
    time.sleep(3)  # the sync worker waits a second after a save
    st, chans = call("GET", f"/Channels?userId={USER}")
    cid = [c for c in chans["Items"] if c["Name"] == "Internet Radio"][0]["Id"]
    fields = "fields=Genres,Overview,SortName,ExternalUrls,MediaSources"
    st, items = call("GET", f"/Channels/{cid}/Items?userId={USER}&{fields}")
    # Since stage 2 the stations are in the All stations folder, unless the setting hides it
    top = items["Items"]
    every = [i for i in top if i["Name"] == "All stations" and i.get("IsFolder")]
    if not every:
        return [i for i in top if not i.get("IsFolder")]
    st, items = call("GET", f"/Channels/{cid}/Items?userId={USER}&folderId={every[0]['Id']}&{fields}")
    return items["Items"]


st, start = call("GET", "/InternetRadio/Stations")
check("read the list", st == 200 and "Revision" in start, st)
rev, orig = start["Revision"], start["Stations"]

# Validation
bad = [
    ("file address refused", station("Bad", "file:///etc/passwd", "mp3"), "StreamUrl"),
    ("rtsp address refused", station("Bad", "rtsp://example.com/live", "mp3"), "StreamUrl"),
    ("data address refused", station("Bad", "data:audio/mpeg;base64,AAAA", "mp3"), "StreamUrl"),
    ("missing name refused", station("  ", MP3, "mp3"), "Name"),
    ("unknown format refused", station("Bad", MP3, "flac"), "Format"),
    ("unguessable format of an unreachable stream asks for one", station("Bad", "http://127.0.0.1:9/live", ""), "Format"),
    ("script logo refused", station("Bad", MP3, "mp3", LogoUrl="javascript:alert(1)"), "LogoUrl"),
    ("line break in user agent refused", station("Bad", MP3, "mp3", UserAgent="a\r\nX-Evil: 1"), "UserAgent"),
]
for name, s, field in bad:
    st, body = save(rev, orig + [s])
    fields = [e["Field"] for e in body.get("Errors", [])] if isinstance(body, dict) else []
    check(name, st == 400 and field in fields, f"{st} {body}")

st, body = save(rev - 1, orig)
check("stale page gets a conflict", st == 409, f"{st} {body}")

# Add two stations
mp3 = station("Test MP3", MP3, "", Genres=["Jazz", "Test"], HomepageUrl="https://example.org/",
              Description="Local MP3 test stream.")
aac = station("Test AAC", AAC, "aac", through=True, UserAgent="RadioTest/1.0")
st, body = save(rev, orig + [mp3, aac])
check("add two stations", st == 200, f"{st} {body}")
rev = body["Revision"]
saved = body["Stations"]
ids = {s["Name"]: s["Id"] for s in saved}
check("new stations get ids", ids.get("Test MP3") and ids.get("Test AAC"))
check("revision goes up", rev == start["Revision"] + 1, rev)

items = channel_items()
by_name = {i["Name"]: i for i in items}
check("channel shows six stations", len(items) == len(orig) + 2, [i["Name"] for i in items])
m = by_name.get("Test MP3", {})
check("item id follows the station", bool(m) and m["Id"] == m["MediaSources"][0]["Id"])
check("format guessed from address", saved[-2]["Format"] == "" and m.get("MediaSources", [{}])[0].get("Container") == "mp3",
      m.get("MediaSources", [{}])[0].get("Container"))
check("stream checked on save", saved[-2]["CheckedFormat"] == "mp3" and saved[-2]["SampleRate"] > 0
      and saved[-2]["Bitrate"] > 0 and saved[-2]["CheckProblem"] == "",
      {k: saved[-2][k] for k in ("CheckedFormat", "SampleRate", "Bitrate", "CheckProblem")})
audio = (m.get("MediaSources", [{}])[0].get("MediaStreams") or [{}])[0]
check("checked values in the saved stream", audio.get("SampleRate") == saved[-2]["SampleRate"]
      and audio.get("BitRate") == saved[-2]["Bitrate"], audio)
check("genres shown", m.get("Genres") == ["Jazz", "Test"], m.get("Genres"))
check("description shown", m.get("Overview") == "Local MP3 test stream.", m.get("Overview"))
st, detail = call("GET", f"/Items/{m.get('Id')}?userId={USER}")
check("homepage shown as a link", any(u.get("Url") == "https://example.org/" for u in detail.get("ExternalUrls", [])),
      detail.get("ExternalUrls"))
mp3_item_id = m.get("Id")

# Edit
saved[-2]["Name"] = "Test MP3 renamed"
saved[-2]["Genres"] = ["Ambient"]
saved[-2]["Description"] = "Changed."
st, body = save(rev, saved)
check("edit a station", st == 200, f"{st} {body}")
rev, saved = body["Revision"], body["Stations"]
items = channel_items()
r = [i for i in items if i["Id"] == mp3_item_id]
check("rename shows on the same item", r and r[0]["Name"] == "Test MP3 renamed", [i["Name"] for i in items])
check("new genres and description show", r and r[0].get("Genres") == ["Ambient"] and r[0].get("Overview") == "Changed.",
      r and (r[0].get("Genres"), r[0].get("Overview")))

# Reorder: last station first
saved = [saved[-1]] + saved[:-1]
st, body = save(rev, saved)
check("reorder", st == 200, f"{st} {body}")
rev, saved = body["Revision"], body["Stations"]
items = channel_items()
order = [i["Name"] for i in sorted(items, key=lambda i: i.get("SortName", ""))]
check("channel follows the new order", order and order[0] == "Test AAC", order)

# Hide, show again
aac_id = [s for s in saved if s["Name"] == "Test AAC"][0]["Id"]
for s in saved:
    if s["Id"] == aac_id:
        s["Enabled"] = False
st, body = save(rev, saved)
rev, saved = body["Revision"], body["Stations"]
items = channel_items()
check("hidden station leaves the channel", "Test AAC" not in [i["Name"] for i in items])
for s in saved:
    if s["Id"] == aac_id:
        s["Enabled"] = True
st, body = save(rev, saved)
rev, saved = body["Revision"], body["Stations"]
items = channel_items()
back = [i for i in items if i["Name"] == "Test AAC"]
check("shown again", bool(back))

# Playback info: direct and through the server
for name, through in (("Test MP3 renamed", False), ("Test AAC", True)):
    item = [i for i in items if i["Name"] == name][0]
    st, pi = call("POST", f"/Items/{item['Id']}/PlaybackInfo?userId={USER}", {})
    ms = pi["MediaSources"][0] if st == 200 else {}
    check(f"{name}: direct play {'off' if through else 'on'}", ms.get("SupportsDirectPlay") == (not through), ms.get("SupportsDirectPlay"))
    check(f"{name}: server can pass it on", ms.get("SupportsDirectStream") is True, ms.get("SupportsDirectStream"))

# Playback info as the web and Android apps ask for it: their profile lists HLS first for
# audio. Jellyfin 12.4 can't serve HLS for a live audio stream, so a station that goes
# through the server must come back as a plain HTTP stream (fixed in 0.4.1.0).
WEB_PROFILE = {
    "MaxStreamingBitrate": 120000000,
    "DirectPlayProfiles": [{"Container": "mp3", "Type": "Audio"}, {"Container": "aac", "Type": "Audio"}],
    "TranscodingProfiles": [
        {"Container": "mp4", "Type": "Audio", "AudioCodec": "aac", "Context": "Streaming", "Protocol": "hls",
         "MaxAudioChannels": "2", "MinSegments": "1", "BreakOnNonKeyFrames": True},
        {"Container": "aac", "Type": "Audio", "AudioCodec": "aac", "Context": "Streaming", "Protocol": "http",
         "MaxAudioChannels": "2"},
        {"Container": "mp3", "Type": "Audio", "AudioCodec": "mp3", "Context": "Streaming", "Protocol": "http",
         "MaxAudioChannels": "2"}],
    "ContainerProfiles": [], "CodecProfiles": [], "SubtitleProfiles": []}
for name, through in (("Test MP3 renamed", False), ("Test AAC", True)):
    item = [i for i in items if i["Name"] == name][0]
    st, pi = call("POST", f"/Items/{item['Id']}/PlaybackInfo?userId={USER}",
                  {"UserId": USER, "DeviceProfile": WEB_PROFILE, "EnableDirectPlay": True,
                   "EnableDirectStream": True, "EnableTranscoding": True, "AllowAudioStreamCopy": True})
    ms = pi["MediaSources"][0] if st == 200 else {}
    if not through:
        check(f"{name}: app plays it straight from the station", ms.get("SupportsDirectPlay") is True, ms)
        continue
    url = ms.get("TranscodingUrl") or ""
    check(f"{name}: app gets a plain HTTP stream, not HLS",
          ms.get("TranscodingSubProtocol") == "http" and "/stream." in url and "m3u8" not in url, url)
    got = b""
    try:
        req = urllib.request.Request(BASE + url)
        with urllib.request.urlopen(req, timeout=30) as r:
            status, ctype = r.status, r.headers.get("Content-Type", "")
            got = r.read(32768)
    except (urllib.error.URLError, TimeoutError) as e:
        status, ctype = str(e), ""
    check(f"{name}: the server streams audio to the app", status == 200 and ctype.startswith("audio/") and len(got) > 0,
          f"{status} {ctype} {len(got)} bytes")

# The web client, which the Android app runs, doesn't use playback info for audio: it
# starts it with Audio/{id}/universal and asks for HLS (fixed in 0.4.2.0). A station played
# straight from the station is redirected there; one through the server must come back as
# a plain audio stream, not an HLS playlist.
for name, through in (("Test MP3 renamed", False), ("Test AAC", True)):
    item = [i for i in items if i["Name"] == name][0]
    url = (f"{BASE}/Audio/{item['Id']}/universal?UserId={USER}&DeviceId=t1&MaxStreamingBitrate=120000000"
           "&Container=mp3,aac,m4a%7Caac,flac,webma,webm%7Cwebma,wav,ogg&TranscodingContainer=mp4"
           f"&TranscodingProtocol=hls&AudioCodec=aac&ApiKey={TOKEN}&PlaySessionId=1&StartTimeTicks=0"
           "&EnableRedirection=true&EnableRemoteMedia=true&EnableAudioVbrEncoding=true")

    class NoRedirect(urllib.request.HTTPRedirectHandler):
        def redirect_request(self, *args, **kwargs):
            return None

    got, status, ctype, where = b"", None, "", ""
    try:
        with urllib.request.build_opener(NoRedirect).open(url, timeout=40) as r:
            status, ctype = r.status, r.headers.get("Content-Type", "")
            got = r.read(32768)
    except urllib.error.HTTPError as e:
        status, where = e.code, e.headers.get("Location", "")
    except (urllib.error.URLError, TimeoutError) as e:
        status = str(e)
    if not through:
        check(f"{name}: app is sent straight to the station", status == 302 and where == MP3, f"{status} {where}")
    else:
        check(f"{name}: app's audio request gets a plain stream, not HLS",
              status == 200 and ctype.startswith("audio/") and not got.startswith(b"#EXTM3U") and len(got) > 0,
              f"{status} {ctype} {got[:20]!r}")

# Remove both test stations; the list goes back to how it was
saved = [s for s in saved if s["Name"] not in ("Test MP3 renamed", "Test AAC")]
saved.sort(key=lambda s: [o["Id"] for o in orig].index(s["Id"]))
st, body = save(rev, saved)
check("remove", st == 200, f"{st} {body}")
items = channel_items()
check("removed stations leave the channel", sorted(i["Name"] for i in items) == sorted(s["Name"] for s in orig),
      [i["Name"] for i in items])

print()
print("All passed" if not FAILS else f"{len(FAILS)} failed: {FAILS}")
sys.exit(1 if FAILS else 0)
