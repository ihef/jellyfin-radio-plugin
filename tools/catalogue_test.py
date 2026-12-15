#!/usr/bin/env python3
"""Checks the Find a station search (D18) on a running Jellyfin test server.

Usage: catalogue_test.py <base-url> <admin-token> <non-admin-token> <stand-in-url>

The server must run with INTERNETRADIO_CATALOGUE_URL pointing at tools/fakecatalogue.py
(the stand-in-url). Checks who may search, the search's own checks, what a result holds
(addresses, tags, format, HLS and unplayable codecs, failed catalogue checks), the user agent
and parameters sent to the catalogue, caching, the country list, and what happens when the
catalogue fails. Then adds a result through the station list as the settings page would,
checks that the stream check ran and the station keeps its Radio Browser ID, and removes it.
"""
import json
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

BASE, TOKEN, BOB, FAKE = sys.argv[1:5]
FAILS = []


def call(method, path, body=None, token=TOKEN):
    data = None if body is None else json.dumps(body).encode()
    req = urllib.request.Request(BASE + path, data=data, method=method)
    if token is not None:
        req.add_header("Authorization", f'MediaBrowser Client="t", Device="t", DeviceId="t1", Version="1", Token="{token}"')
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
    print(("PASS " if ok else "FAIL ") + name + (f"  [{detail}]" if detail != "" and not ok else ""))
    if not ok:
        FAILS.append(name)


def requests():
    with urllib.request.urlopen(FAKE + "/requests", timeout=10) as r:
        return json.loads(r.read())


def search(**params):
    return call("GET", "/InternetRadio/Catalogue/Search?" + urllib.parse.urlencode(params))


# Who may search
st, _ = call("GET", "/InternetRadio/Catalogue/Search?tag=jazz", token=None)
check("search needs sign-in", st == 401, st)
st, _ = call("GET", "/InternetRadio/Catalogue/Search?tag=jazz", token=BOB)
check("search is for admins only", st == 403, st)
st, _ = call("GET", "/InternetRadio/Catalogue/Countries", token=BOB)
check("country list is for admins only", st == 403, st)

# The search's own checks
st, body = search()
check("empty search refused", st == 400 and "name" in body.get("Message", ""), (st, body))
st, body = search(countryCode="USA")
check("bad country code refused", st == 400, (st, body))
st, body = search(name="x" * 101)
check("long name refused", st == 400, (st, body))
st, body = search(name="a\nb")
check("line break refused", st == 400, (st, body))

# A search and what a result holds
before = len(requests())
st, jazz = search(tag="jazz")
check("tag search answers", st == 200 and isinstance(jazz, list), (st, jazz))
names = [s["Name"] for s in jazz]
check("most-voted first", names[:2] == ["Test Jazz FM", "Test Broken Jazz"], names)
# A rerun within the hour is answered from the cache, so look at the last such request.
sent = [r for r in requests() if r["path"] == "/json/stations/search" and r["query"].get("tag") == ["jazz"]][-1:]
check("at most one catalogue request", len(requests()) - before <= 1, requests()[before:])
check("catalogue was asked", len(sent) == 1, sent)
if sent:
    q = sent[0]["query"]
    check("plugin names itself to the catalogue", sent[0]["agent"].startswith("Jellyfin-InternetRadio/0."), sent[0]["agent"])
    check("asks for 50, by votes, broken ones included",
          q.get("limit") == ["50"] and q.get("order") == ["votes"] and q.get("reverse") == ["true"] and q.get("hidebroken") == ["false"], q)
    check("sends the tag", q.get("tag") == ["jazz"] and "name" not in q and "countrycode" not in q, q)

fm = next(s for s in jazz if s["Name"] == "Test Jazz FM")
check("stream address", fm["StreamUrl"].endswith(":8101/test.mp3"), fm)
check("logo and homepage kept", fm["LogoUrl"].endswith(".png") and fm["HomepageUrl"].startswith("http://example.com/"), fm)
check("tags tidied: trimmed, no repeats, at most 5", fm["Tags"] == ["jazz", "smooth jazz", "soul", "blues", "funk"], fm["Tags"])
check("MP3 codec gives mp3 format", fm["Format"] == "mp3" and fm["Bitrate"] == 128 and fm["CountryCode"] == "US", fm)
broken = next(s for s in jazz if s["Name"] == "Test Broken Jazz")
check("failed catalogue check is marked", broken["LastCheckOk"] is False and broken["NotPlayable"] == "", broken)
unsafe = next((s for s in jazz if "Unsafe" in s["Name"]), None)
check("unsafe logo and homepage dropped", unsafe and unsafe["LogoUrl"] == "" and unsafe["HomepageUrl"] == "", unsafe)
check("line break in a name made a space", unsafe and "\n" not in unsafe["Name"], unsafe and unsafe["Name"])
check("station without a stream address left out", "Test No Stream" not in names, names)

st, alls = search(name="test")
by = {s["Name"]: s for s in alls}
check("name search answers", st == 200 and len(alls) == 10, [s["Name"] for s in alls])
# From 0.8.0.0 an AAC HLS station can be added, with format HLS and its own address.
check("HLS marked, playable, format HLS", by["Test HLS Radio"]["Hls"] and by["Test HLS Radio"]["NotPlayable"] == ""
      and by["Test HLS Radio"]["Format"] == "hls" and by["Test HLS Radio"]["StreamUrl"].endswith("/hls/master.m3u8"), by["Test HLS Radio"])
# From 0.8.1.0 an HLS station listed with the codec MP4 (SomaFM's AAC streams) can be added too.
check("HLS listed as MP4 is playable", by["Test HLS MP4 Radio"]["NotPlayable"] == "" and by["Test HLS MP4 Radio"]["Format"] == "hls", by["Test HLS MP4 Radio"])
check("HLS listed as FLAC is playable (0.8.3.0)", by["Test HLS FLAC Radio"]["NotPlayable"] == "" and by["Test HLS FLAC Radio"]["Format"] == "hls", by["Test HLS FLAC Radio"])
check("FLAC not playable", "FLAC" in by["Test FLAC Radio"]["NotPlayable"] and by["Test FLAC Radio"]["Format"] == "", by["Test FLAC Radio"])
check("AAC+ gives aac format", by["Test Talk AAC+"]["Format"] == "aac", by["Test Talk AAC+"])
pl = by["Test Playlist Only"]
check("falls back to url when url_resolved is empty", pl["StreamUrl"].endswith("/listen.pls") and pl["Format"] == "" and pl["NotPlayable"] == "", pl)

st, fr = search(countryCode="fr")
check("country search sends the code in capitals", st == 200 and [s["Name"] for s in fr] == ["Test Classical AAC"], fr)
check("country code reached the catalogue", any(r["query"].get("countrycode") == ["FR"] for r in requests()), requests()[-3:])

before = len(requests())
search(tag="JAZZ")
check("repeat search answered from the cache", len(requests()) == before, requests()[before:])

st, body = search(name="fail")
check("catalogue failure gives a clear message", st == 502 and "couldn't be reached" in body.get("Message", ""), (st, body))

# Country list
st, countries = call("GET", "/InternetRadio/Catalogue/Countries")
check("country list answers", st == 200, (st, countries))
codes = [c["Code"] for c in countries]
check("countries by name, with codes, empty ones and blanks left out", codes == ["FR", "US"], countries)
us = next(c for c in countries if c["Code"] == "US")
check("a country listed twice counts once", us["StationCount"] == 7005 and us["Name"] == "United States Of America", us)

# Add a result the way the settings page does
st, start = call("GET", "/InternetRadio/Stations")
aac = by["Test Talk AAC+"]
new = {"Id": "", "Name": aac["Name"], "StreamUrl": aac["StreamUrl"], "Format": aac["Format"], "GroupId": "",
       "Genres": aac["Tags"], "LogoUrl": aac["LogoUrl"], "HomepageUrl": aac["HomepageUrl"], "Description": "",
       "Enabled": True, "PlayThroughServer": False, "UserAgent": "", "Source": "RadioBrowser", "SourceRef": aac["Uuid"]}
st, saved = call("PUT", "/InternetRadio/Stations", {"Revision": start["Revision"], "Stations": start["Stations"] + [new]})
check("result saves as a station", st == 200, (st, saved))
if st == 200:
    s = saved["Stations"][-1]
    check("keeps its Radio Browser ID", s["Source"] == "RadioBrowser" and s["SourceRef"] == aac["Uuid"], s)
    check("genres from the tags", s["Genres"] == ["news", "talk"], s["Genres"])
    check("stream check ran on save", s["CheckedFormat"] == "aac" and s["SampleRate"] == 48000 and s["CheckProblem"] == "", s)
    time.sleep(3)
    st, back = call("PUT", "/InternetRadio/Stations", {"Revision": saved["Revision"], "Stations": start["Stations"]})
    check("list put back", st == 200 and len(back["Stations"]) == len(start["Stations"]), st)

print(f"{len(FAILS)} failed: {', '.join(FAILS)}" if FAILS else "All passed")
sys.exit(1 if FAILS else 0)
