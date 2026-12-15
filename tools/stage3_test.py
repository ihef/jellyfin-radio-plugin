#!/usr/bin/env python3
"""Stage 3 checks for test builds 0.8.0.0 to 0.8.3.0 on a running Jellyfin test server: the Test button's
endpoint, HLS stations, playlist addresses, the daily check task and Hide unavailable stations.

Usage: stage3_test.py <base-url> <admin-token> <user-id> <hlssrv-url> <spare-port>

<hlssrv-url> is tools/hlssrv.py (for example http://127.0.0.1:8103), serving the fixtures from
tools/make_hls_fixtures.sh, with its playlists pointing at the two livesrv.py streams.
<spare-port> is a free local port: a station there fails its checks until this script starts a
livesrv.py stream on it. Leaves the station list as it found it.
"""
import json
import os
import subprocess
import sys
import time
import urllib.error
import urllib.request

BASE, TOKEN, USER, HLS, SPARE = sys.argv[1:6]
AUTH = f'MediaBrowser Client="t", Device="t", DeviceId="t1", Version="1", Token="{TOKEN}"'
FAILS = []
HERE = os.path.dirname(os.path.abspath(__file__))


def call(method, path, body=None, timeout=60):
    data = None if body is None else json.dumps(body).encode()
    req = urllib.request.Request(BASE + path, data=data, method=method)
    req.add_header("Authorization", AUTH)
    if data is not None:
        req.add_header("Content-Type", "application/json")
    try:
        with urllib.request.urlopen(req, timeout=timeout) as r:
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


def station(name, url, fmt="", through=False):
    return {"Id": "", "Name": name, "StreamUrl": url, "Format": fmt, "GroupId": "", "Genres": [],
            "LogoUrl": "", "HomepageUrl": "", "Description": "", "Enabled": True,
            "PlayThroughServer": through, "UserAgent": "", "Source": "Manual", "SourceRef": ""}


def get_list():
    st, d = call("GET", "/InternetRadio/Stations")
    assert st == 200, d
    return d


def save(d, stations, **extra):
    body = {"Revision": d["Revision"], "Stations": stations, "Groups": d["Groups"]}
    body.update(extra)
    return call("PUT", "/InternetRadio/Stations", body, timeout=120)


def channel_items():
    st, chans = call("GET", f"/Channels?userId={USER}")
    cid = [c for c in chans["Items"] if c["Name"] == "Internet Radio"][0]["Id"]
    fields = "fields=MediaSources"
    st, top = call("GET", f"/Channels/{cid}/Items?userId={USER}&{fields}")
    every = [i for i in top["Items"] if i["Name"] == "All stations"]
    if not every:
        return [i for i in top["Items"] if i.get("Type") != "Folder"]
    st, items = call("GET", f"/Channels/{cid}/Items?userId={USER}&folderId={every[0]['Id']}&{fields}")
    return items["Items"]


def wait_for_channel(names, present=True, seconds=40):
    for _ in range(seconds):
        have = {i["Name"] for i in channel_items()}
        if all((n in have) == present for n in names):
            return True
        time.sleep(1)
    return False


def refresh_and_wait():
    st, _ = call("POST", "/InternetRadio/Refresh")
    if st != 204:
        return st
    time.sleep(1)
    for _ in range(120):
        if not get_list().get("Refreshing"):
            return 204
        time.sleep(1)
    return "still running"


start = get_list()
check("list starts empty (run on a test server)", len(start["Stations"]) == 0, len(start["Stations"]))
check("Hide unavailable stations is on by default", start.get("HideUnavailableStations") is True, start.get("HideUnavailableStations"))

# 1. The Test button's endpoint (SL-8).
TESTS = [
    ("multi-variant HLS picks the 128k variant", "/hls/master.m3u8", True, "hls", "/hls/aac_hi/live.m3u8"),
    ("multi-variant HLS without CODECS", "/hls/master_nocodecs.m3u8", True, "hls", "/hls/aac_hi/live.m3u8"),
    ("HLS with AAC in MPEG-TS", "/hls/aac_hi/live.m3u8", True, "hls", ""),
    ("HLS with MP3 in MPEG-TS", "/hls/mp3/live.m3u8", True, "hls", ""),
    ("HLS with AAC in fMP4", "/hls/fmp4/live.m3u8", True, "hls", ""),
    ("HLS with packed AAC", "/hls/packed/live.m3u8", True, "hls", ""),
    ("multi-variant HLS of AAC in fMP4 (like SomaFM's)", "/hls/fmp4_master.m3u8", True, "hls", "/hls/fmp4/live.m3u8"),
    ("fMP4 with a free box before ftyp", "/hls/fmp4free/live.m3u8", True, "hls", ""),
    ("multi-variant HLS with CODECS written as aac", "/hls/oddcodecs_master.m3u8", True, "hls", "/hls/aac_hi/live.m3u8"),
    ("HLS with FLAC in fMP4 (0.8.3.0)", "/hls/flac/live.m3u8", True, "hls", ""),
    ("multi-variant HLS with only FLAC (0.8.3.0)", "/hls/flac_master.m3u8", True, "hls", "/hls/flac/live.m3u8"),
    ("multi-variant HLS with FLAC and AAC picks AAC", "/hls/mixed_master.m3u8", True, "hls", "/hls/fmp4/live.m3u8"),
    ("HLS with AES-128 segments", "/hls/aes.m3u8", True, "hls", ""),
    ("HLS with Opus refused", "/hls/opus/live.m3u8", False, "", ""),
    ("multi-variant HLS with only Opus refused", "/hls/opus_master.m3u8", False, "", ""),
    ("DRM-protected HLS refused", "/hls/drm.m3u8", False, "", ""),
    ("PLS playlist", "/pl/station.pls", True, "mp3", "stream.mp3"),
    ("M3U playlist", "/pl/station.m3u", True, "aac", "stream.aac"),
    ("ASX playlist", "/pl/station.asx", True, "mp3", "stream.mp3"),
    ("XSPF playlist", "/pl/station.xspf", True, "aac", "stream.aac"),
    ("redirect to a playlist", "/pl/redirect", True, "mp3", "stream.mp3"),
    ("empty playlist", "/pl/empty.pls", False, "", ""),
    ("web page", "/pl/page.html", False, "", ""),
    ("playlist that lists itself", "/pl/loop.m3u", False, "", ""),
]
for name, path, ok, fmt, resolved in TESTS:
    st, r = call("POST", "/InternetRadio/Stations/Test", {"StreamUrl": HLS + path, "UserAgent": ""})
    good = st == 200 and r["Ok"] == ok and r["Format"] == fmt and (r["ResolvedUrl"].endswith(resolved) if resolved else r["ResolvedUrl"] == "")
    check(f"Test: {name}", good and (ok or r["Problem"]), r)
st, r = call("POST", "/InternetRadio/Stations/Test", {"StreamUrl": "not an address"})
check("Test: a bad address is a 400 with a message", st == 400 and "http://" in r.get("Message", ""), r)
st, r = call("POST", "/InternetRadio/Stations/Test", {"StreamUrl": HLS + "/hls/master.m3u8"})
check("Test: sample rate and channels from the segments", r.get("SampleRate") == 44100 and r.get("Channels") == 2, r)
for path, codec in (("/hls/aac_hi/live.m3u8", "aac"), ("/hls/mp3/live.m3u8", "mp3"), ("/hls/flac/live.m3u8", "flac"),
                    ("/hls/flac_master.m3u8", "flac"), ("/hls/fmp4_master.m3u8", "aac")):
    st, r = call("POST", "/InternetRadio/Stations/Test", {"StreamUrl": HLS + path})
    check(f"Test: {path} names its HLS codec as {codec}", r.get("HlsCodec") == codec, r)
check("Test saves nothing", len(get_list()["Stations"]) == 0)

# 2. Saving HLS and playlist stations.
d = get_list()
st, r = save(d, [station("DRM", HLS + "/hls/drm.m3u8")])
errs = r.get("Errors", []) if isinstance(r, dict) else []
check("save refuses DRM-protected HLS on its address", st == 400 and errs and errs[0]["Field"] == "StreamUrl" and "DRM" in errs[0]["Message"], r)
st, r = save(d, [station("Opus", HLS + "/hls/opus_master.m3u8")])
check("save refuses HLS that isn't AAC, MP3 or FLAC", st == 400 and "AAC, MP3 or FLAC" in json.dumps(r), r)

mine = [
    station("HLS master", HLS + "/hls/master.m3u8"),
    station("HLS fMP4", HLS + "/hls/fmp4/live.m3u8"),
    station("HLS packed", HLS + "/hls/packed/live.m3u8"),
    station("HLS MP3", HLS + "/hls/mp3/live.m3u8"),
    station("HLS FLAC", HLS + "/hls/flac_master.m3u8"),
    station("PLS station", HLS + "/pl/station.pls"),
    station("ASX station", HLS + "/pl/station.asx", through=True),
    station("Redirect station", HLS + "/pl/redirect"),
    station("Spare", f"http://127.0.0.1:{SPARE}/stream.mp3"),
]
st, d = save(get_list(), mine)
check("saved 9 stations", st == 200 and len(d["Stations"]) == 9, d)
by = {s["Name"]: s for s in d["Stations"]}
check("HLS master: format HLS, best variant kept", by["HLS master"]["CheckedFormat"] == "hls"
      and by["HLS master"]["ResolvedUrl"].endswith("/hls/aac_hi/live.m3u8") and by["HLS master"]["Bitrate"] == 140000, by["HLS master"])
check("HLS media playlist keeps its own address", by["HLS fMP4"]["ResolvedUrl"] == "" and by["HLS fMP4"]["CheckedFormat"] == "hls", by["HLS fMP4"])
check("HLS FLAC: saved with its FLAC variant and codec", by["HLS FLAC"]["CheckedFormat"] == "hls" and by["HLS FLAC"]["HlsCodec"] == "flac"
      and by["HLS FLAC"]["ResolvedUrl"].endswith("/hls/flac/live.m3u8"), by["HLS FLAC"])
check("HLS master: codec AAC", by["HLS master"]["HlsCodec"] == "aac", by["HLS master"])
check("PLS: MP3 found, stream address kept", by["PLS station"]["CheckedFormat"] == "mp3"
      and by["PLS station"]["ResolvedUrl"].endswith("/stream.mp3") and by["PLS station"]["SampleRate"] == 44100, by["PLS station"])
check("redirect to a PLS: resolved", by["Redirect station"]["ResolvedUrl"].endswith("/stream.mp3"), by["Redirect station"])
check("unreachable station saved with its check problem", by["Spare"]["CheckProblem"] != "" and by["Spare"]["FailedChecks"] == 0, by["Spare"])

names = [s["Name"] for s in mine]
check("all 9 in the channel", wait_for_channel(names), [i["Name"] for i in channel_items()])
items = {i["Name"]: i for i in channel_items()}

for name in ("HLS master", "HLS fMP4", "HLS packed", "HLS MP3", "HLS FLAC"):
    st, pi = call("POST", f"/Items/{items[name]['Id']}/PlaybackInfo?userId={USER}", {})
    ms = pi["MediaSources"][0] if st == 200 else {}
    check(f"{name}: no direct play or pass-through; the server converts it",
          ms.get("SupportsDirectPlay") is False and ms.get("SupportsDirectStream") is False and ms.get("SupportsTranscoding") is True
          and ms.get("Container") == "hls", {k: ms.get(k) for k in ("SupportsDirectPlay", "SupportsDirectStream", "Container")})
st, pi = call("POST", f"/Items/{items['HLS FLAC']['Id']}/PlaybackInfo?userId={USER}", {})
check("HLS FLAC: the saved stream says FLAC", pi["MediaSources"][0]["MediaStreams"][0]["Codec"] == "flac", pi["MediaSources"][0]["MediaStreams"])
check("HLS master: the saved stream is the best variant", (ms := call("POST", f"/Items/{items['HLS master']['Id']}/PlaybackInfo?userId={USER}", {})[1]["MediaSources"][0]).get("Path", "").endswith("/hls/aac_hi/live.m3u8"), ms.get("Path"))
st, pi = call("POST", f"/Items/{items['PLS station']['Id']}/PlaybackInfo?userId={USER}", {})
ms = pi["MediaSources"][0]
check("PLS: direct play of the stream the playlist lists", ms.get("SupportsDirectPlay") is True and ms.get("Path", "").endswith("/stream.mp3")
      and ms.get("Container") == "mp3", {k: ms.get(k) for k in ("SupportsDirectPlay", "Path", "Container")})
st, pi = call("POST", f"/Items/{items['ASX station']['Id']}/PlaybackInfo?userId={USER}", {})
ms = pi["MediaSources"][0]
check("ASX through server: plays the stream it lists", ms.get("SupportsDirectPlay") is False and ms.get("Path", "").endswith("/stream.mp3"), ms.get("Path"))

# The apps: the web client starts audio with Audio/{id}/universal and asks for HLS; the plugin
# keeps that on plain HTTP AAC, which the server converts from the station's HLS.
for name in ("HLS master", "HLS fMP4", "HLS packed", "HLS MP3", "HLS FLAC"):
    url = (f"{BASE}/Audio/{items[name]['Id']}/universal?UserId={USER}&DeviceId=t1&MaxStreamingBitrate=120000000"
           "&Container=mp3,aac,m4a%7Caac,flac,webma,webm%7Cwebma,wav,ogg&TranscodingContainer=mp4"
           f"&TranscodingProtocol=hls&AudioCodec=aac&ApiKey={TOKEN}&PlaySessionId=s3{name[-3:]}&StartTimeTicks=0"
           "&EnableRedirection=true&EnableRemoteMedia=true&EnableAudioVbrEncoding=true")
    got, status, ctype, first = b"", None, "", None
    t0 = time.time()
    try:
        with urllib.request.urlopen(url, timeout=40) as r:
            status, ctype = r.status, r.headers.get("Content-Type", "")
            while len(got) < 32768:
                part = r.read(4096)
                if first is None and part:
                    first = time.time() - t0
                if not part:
                    break
                got += part
    except (urllib.error.URLError, TimeoutError) as e:
        status = str(e)
    probe = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "stream=codec_name", "-of", "csv=p=0", "-"],
                           input=got, capture_output=True).stdout.decode().strip()
    check(f"{name}: the app gets AAC from the server (first sound {first and round(first, 1)} s)",
          status == 200 and ctype.startswith("audio/") and "aac" in probe and b"#EXTM3U" not in got[:16], f"{status} {ctype} {probe} {len(got)}")
time.sleep(2)

# A Sonos-like profile, as the DLNA plugin asks: MP3 and AAC played as they are, anything else
# converted to FLAC over plain HTTP. HLS must come back converted, never passed through.
SONOS = {"MaxStreamingBitrate": 120000000,
         "DirectPlayProfiles": [{"Container": "mp3", "AudioCodec": "mp3", "Type": "Audio"}, {"Container": "aac", "AudioCodec": "aac", "Type": "Audio"}],
         "TranscodingProfiles": [{"Container": "flac", "Type": "Audio", "AudioCodec": "flac", "Context": "Streaming", "Protocol": "http"}],
         "ContainerProfiles": [], "CodecProfiles": [], "SubtitleProfiles": []}
for name in ("HLS master", "HLS packed", "HLS FLAC"):
    st, pi = call("POST", f"/Items/{items[name]['Id']}/PlaybackInfo?userId={USER}",
                  {"UserId": USER, "DeviceProfile": SONOS, "EnableDirectPlay": True, "EnableDirectStream": True,
                   "EnableTranscoding": True, "AllowAudioStreamCopy": True, "AutoOpenLiveStream": False})
    ms = pi["MediaSources"][0] if st == 200 else {}
    url = ms.get("TranscodingUrl") or ""
    got = b""
    try:
        with urllib.request.urlopen(BASE + url, timeout=40) as r:
            while len(got) < 32768:
                part = r.read(4096)
                if not part:
                    break
                got += part
    except (urllib.error.URLError, TimeoutError, ValueError) as e:
        got = str(e).encode()
    probe = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "stream=codec_name", "-of", "csv=p=0", "-"],
                           input=got, capture_output=True).stdout.decode().strip()
    check(f"{name}: a Sonos-like speaker gets FLAC from the server", "flac" in probe and ms.get("SupportsDirectStream") is False, f"{url} {probe}")
time.sleep(2)

# 3. The daily check task, three failures and Hide unavailable (RF-1 to RF-6).
for run in (1, 2, 3):
    check(f"refresh run {run} finishes", refresh_and_wait() == 204)
    spare = [s for s in get_list()["Stations"] if s["Name"] == "Spare"][0]
    check(f"after run {run}: Spare has {run} failed checks", spare["FailedChecks"] == run, spare["FailedChecks"])
others = [s for s in get_list()["Stations"] if s["Name"] != "Spare"]
check("good stations have no failed checks", all(s["FailedChecks"] == 0 for s in others), [(s["Name"], s["FailedChecks"]) for s in others])
check("unavailable station left out of the channel", wait_for_channel(["Spare"], present=False))
check("the others stay", wait_for_channel([n for n in names if n != "Spare"]))
d = get_list()
st, d = save(d, d["Stations"], HideUnavailableStations=False)
check("Hide unavailable off saves", st == 200 and d["HideUnavailableStations"] is False, d)
check("with it off the unavailable station is back", wait_for_channel(["Spare"]))
st, d = save(d, d["Stations"], HideUnavailableStations=True)
check("Hide unavailable on again", st == 200 and d["HideUnavailableStations"] is True and wait_for_channel(["Spare"], present=False))
spare = [s for s in d["Stations"] if s["Name"] == "Spare"][0]
check("saving the list keeps the failed checks", spare["FailedChecks"] == 3, spare["FailedChecks"])

fx = os.environ.get("FX", "/home/user/fx")
live = subprocess.Popen([sys.executable, os.path.join(HERE, "livesrv.py"), "t.mp3", "audio/mpeg", "128", SPARE], cwd=fx)
try:
    time.sleep(1)
    check("refresh with the station back finishes", refresh_and_wait() == 204)
    spare = [s for s in get_list()["Stations"] if s["Name"] == "Spare"][0]
    check("a good check makes it available", spare["FailedChecks"] == 0 and spare["CheckedFormat"] == "mp3" and spare["CheckProblem"] == "", spare)
    check("and it is back in the channel", wait_for_channel(["Spare"]))
finally:
    live.terminate()

# A failed check keeps what an earlier check found.
check("refresh with it gone again finishes", refresh_and_wait() == 204)
spare = [s for s in get_list()["Stations"] if s["Name"] == "Spare"][0]
check("one failure keeps the last good format and rates", spare["FailedChecks"] == 1 and spare["CheckedFormat"] == "mp3"
      and spare["SampleRate"] == 44100 and spare["CheckProblem"] != "", spare)
check("one failure leaves it in the channel", wait_for_channel(["Spare"]))

# Changing the address starts its count again.
d = get_list()
for s in d["Stations"]:
    if s["Name"] == "Spare":
        s["StreamUrl"] = HLS + "/pl/station.m3u"
st, d = save(d, d["Stations"])
spare = [s for s in d["Stations"] if s["Name"] == "Spare"][0]
check("a new address clears the failed checks", st == 200 and spare["FailedChecks"] == 0 and spare["CheckedFormat"] == "aac", spare)

# Leave the list as it was.
st, _ = save(get_list(), [])
check("list emptied again", st == 200 and len(get_list()["Stations"]) == 0)
print(f"\n{len(FAILS)} failed" if FAILS else "\nAll passed")
sys.exit(1 if FAILS else 0)
