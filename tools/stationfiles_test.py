#!/usr/bin/env python3
"""Stage 3 (0.7.0.0) check of station files on a running Jellyfin test server.

Usage: stationfiles_test.py <base-url> <admin-token> <user-id> <mp3-stream-base> <aac-stream-base>

The stream bases are local fake streams (tools/livesrv.py), such as http://127.0.0.1:8101.
Starts from an empty list: loads the starter stations, an M3U, a station file with Replace,
exports and loads the export back, and checks the errors. Leaves the list empty.
"""
import json
import sys
import time
import urllib.error
import urllib.request

BASE, TOKEN, USER, MP3, AAC = sys.argv[1:6]
AUTH = f'MediaBrowser Client="t", Device="t", DeviceId="t1", Version="1", Token="{TOKEN}"'
FAILS = []


def call(method, path, body=None, raw=False):
    data = None if body is None else json.dumps(body).encode()
    req = urllib.request.Request(BASE + path, data=data, method=method)
    req.add_header("Authorization", AUTH)
    if data is not None:
        req.add_header("Content-Type", "application/json")
    try:
        with urllib.request.urlopen(req, timeout=120) as r:
            got = r.read()
            if raw:
                return r.status, got.decode(), r.headers
            return r.status, (json.loads(got) if got else None)
    except urllib.error.HTTPError as e:
        got = e.read()
        try:
            return e.code, json.loads(got)
        except ValueError:
            return e.code, got.decode(errors="replace")


def check(name, ok, detail=""):
    print(("PASS " if ok else "FAIL ") + name + (f"  [{detail}]" if detail and not ok else ""))
    if not ok:
        FAILS.append(name)


def preview(text, mode="add"):
    return call("POST", "/InternetRadio/Import", {"Text": text, "Mode": mode})


def apply(text, mode, rev):
    return call("POST", "/InternetRadio/Import/Apply", {"Text": text, "Mode": mode, "Revision": rev})


def stations():
    return call("GET", "/InternetRadio/Stations")[1]


def wait_checks(ids, seconds=60):
    end = time.time() + seconds
    while time.time() < end:
        now = stations()
        if not set(ids) & set(now.get("CheckingIds") or []):
            return now
        time.sleep(2)
    return stations()


def channel_items():
    time.sleep(3)
    st, chans = call("GET", f"/Channels?userId={USER}")
    cid = [c for c in chans["Items"] if c["Name"] == "Internet Radio"][0]["Id"]
    st, items = call("GET", f"/Channels/{cid}/Items?userId={USER}")
    top = items["Items"]
    every = [i for i in top if i["Name"] == "All stations" and i.get("IsFolder")]
    if not every:
        return top
    st, items = call("GET", f"/Channels/{cid}/Items?userId={USER}&folderId={every[0]['Id']}")
    return items["Items"]


start = stations()
check("starts empty", start["Stations"] == [], len(start["Stations"]))
if start["Stations"]:
    sys.exit("Empty the station list first.")

# The starter file
st, text, headers = call("GET", "/InternetRadio/StarterStations", raw=True)
starter = json.loads(text)
check("starter file is served", st == 200 and starter["format"] == "jellyfin-internet-radio-stations", st)
check("starter file has 26 stations in 7 folders", len(starter["stations"]) == 26 and len(starter["folders"]) == 7,
      (len(starter["stations"]), len(starter["folders"])))

st, p = preview(text)
check("starter preview", st == 200 and len(p["Added"]) == 26 and len(p["NewFolders"]) == 7 and not p["Skipped"]
      and not p["Duplicates"] and p["Kind"] == "Station file" and p["Name"] == "Starter stations", p if st != 200 else "")
check("preview saves nothing", stations()["Revision"] == start["Revision"])
check("apply with an old revision is refused", apply(text, "add", start["Revision"] - 1)[0] == 409)

st, after = apply(text, "add", p["Revision"])
check("starter load saves", st == 200 and len(after["Stations"]) == 26 and len(after["Groups"]) == 7
      and after["Revision"] == start["Revision"] + 1, st)
check("loaded stations are queued for checks", len(after.get("CheckingIds") or []) > 0, after.get("CheckingIds"))
fip = [s for s in after["Stations"] if s["Name"] == "FIP"][0]
check("FIP stays AAC played direct", fip["Format"] == "aac" and fip["PlayThroughServer"] is False
      and fip["StreamUrl"] == "https://icecast.radiofrance.fr/fip-hifi.aac", fip)
names = [g["Name"] for g in after["Groups"]]
check("folders in the file's order", names == [f["name"] for f in starter["folders"]], names)
check("radioBrowserId kept as the source", all((s["Source"] == "RadioBrowser") == bool(t.get("radioBrowserId"))
      for s, t in zip(after["Stations"], starter["stations"])))
wers = [s for s in after["Stations"] if s["Name"].startswith("WERS")]
check("WERS plays through the server", wers and wers[0]["PlayThroughServer"] is True, wers)

st, p = preview(text)
check("loading the starter list again adds nothing", st == 200 and not p["Added"] and len(p["Duplicates"]) == 26, p)

# An M3U playlist with local streams, a duplicate and entries that can't load
m3u = f"""#EXTM3U
#EXTINF:-1 tvg-logo="https://example.com/logo.png" group-title="Local",Local MP3 with no format in the address
{MP3}/live
#EXTINF:-1 group-title="Local",Local AAC
{AAC}/stream.aac
#EXTINF:-1,FIP again
HTTPS://ICECAST.RADIOFRANCE.FR:443/fip-hifi.aac/
#EXTINF:-1,An FTP station
ftp://example.com/radio.mp3
#EXTINF:-1,An HLS station
https://example.com/live/master.m3u8
#EXTINF:-1,A playlist address
https://example.com/listen.pls
"""
st, p = preview(m3u)
check("m3u preview", st == 200 and p["Kind"] == "M3U playlist" and [a["Name"] for a in p["Added"]]
      == ["Local MP3 with no format in the address", "Local AAC", "An HLS station", "A playlist address"] and p["NewFolders"] == ["Local"], p)
check("m3u duplicate found after normalising", len(p.get("Duplicates", [])) == 1 and "FIP" in p["Duplicates"][0]["Reason"], p.get("Duplicates"))
reasons = [s["Reason"] for s in p.get("Skipped", [])]
# From 0.8.0.0 HLS and playlist addresses load like any station; only the FTP one is skipped.
check("m3u skips the ftp address with a reason", len(reasons) == 1 and "http" in reasons[0], reasons)
check("skipped entries name their line", all(s["Place"].startswith("line ") for s in p.get("Skipped", [])), p.get("Skipped"))
st, after = apply(m3u, "add", p["Revision"])
check("m3u load saves", st == 200 and len(after["Stations"]) == 30 and len(after["Groups"]) == 8, st)
local = [s for s in after["Stations"] if s["StreamUrl"] == f"{MP3}/live"][0]
check("m3u logo and folder kept", local["LogoUrl"] == "https://example.com/logo.png"
      and [g for g in after["Groups"] if g["Id"] == local["GroupId"]][0]["Name"] == "Local", local)
check("m3u station has Source Import and no format", local["Source"] == "Import" and local["Format"] == "", local)
now = wait_checks([local["Id"]])
local = [s for s in now["Stations"] if s["Id"] == local["Id"]][0]
check("background check found the format", local["CheckedFormat"] == "mp3" and local["CheckProblem"] == ""
      and local["SampleRate"] == 44100, local)
check("background check kept the revision", now["Revision"] == after["Revision"], (now["Revision"], after["Revision"]))
items = channel_items()
check("station with a found format is in the channel",
      any(i["Name"] == "Local MP3 with no format in the address" for i in items), [i["Name"] for i in items])

# Exports
st, exported, h = call("GET", "/InternetRadio/Export?format=stations", raw=True)
ex = json.loads(exported)
check("station file export", st == 200 and len(ex["stations"]) == 30 and len(ex["folders"]) == 8
      and "internet-radio-stations.json" in h.get("Content-Disposition", ""), st)
check("export leaves out IDs and check results", all("id" not in s and "checkedFormat" not in s for s in ex["stations"]))
st, m3uout, h = call("GET", "/InternetRadio/Export?format=m3u", raw=True)
check("m3u export", st == 200 and m3uout.startswith("#EXTM3U") and 'group-title="Local"' in m3uout
      and m3uout.count("#EXTINF") == 30, m3uout[:200])
check("bad export format refused", call("GET", "/InternetRadio/Export?format=xml")[0] == 400)

# The export loads back with nothing lost
before = stations()
st, p = preview(exported, "replace")
check("export loads back with nothing to change", st == 200 and not p["Added"] and not p["Changed"]
      and not p["Removed"] and p["Unchanged"] == 30 and p.get("ShowAllStationsFolder") is None, p)
st, after = apply(exported, "replace", p["Revision"])
same = all(a["Id"] == b["Id"] and a["Name"] == b["Name"] and a["GroupId"] == b["GroupId"] and a["CheckedFor"] == b["CheckedFor"]
           for a, b in zip(before["Stations"], after["Stations"]))
check("replace with the export keeps every ID, folder and check", st == 200 and same and len(after["Stations"]) == 30, st)

# Replace with a small file
small = {
    "format": "jellyfin-internet-radio-stations", "version": 1, "name": "Small",
    "settings": {"showAllStationsFolder": False, "somethingNew": 1},
    "folders": [{"name": "local"}, {"name": "Talk"}],
    "futureField": True,
    "stations": [
        {"name": "Local AAC renamed", "streamUrl": f"{AAC}/stream.aac", "folder": "Local"},
        {"name": "Local MP3 two", "streamUrl": f"{MP3}/two.mp3", "folder": "Talk", "enabled": False, "x": 1},
        {"name": "", "streamUrl": f"{MP3}/three.mp3"},
        {"name": "Bad format", "streamUrl": f"{MP3}/four", "format": "flac"},
    ],
}
aac_id = [s for s in after["Stations"] if s["StreamUrl"] == f"{AAC}/stream.aac"][0]["Id"]
local_group = [g for g in after["Groups"] if g["Name"] == "Local"][0]["Id"]
st, p = preview(json.dumps(small), "replace")
check("replace preview", st == 200 and [c["Name"] for c in p["Changed"]] == ["Local AAC renamed"]
      and [a["Name"] for a in p["Added"]] == ["Local MP3 two"] and len(p["Removed"]) == 29
      and p["NewFolders"] == ["Talk"] and len(p["RemovedFolders"]) == 7 and p.get("ShowAllStationsFolder") is False, p)
check("station file skips a missing name and an unknown format", [s["Place"] for s in p.get("Skipped", [])] == ["station 3", "station 4"], p.get("Skipped"))
st, after = apply(json.dumps(small), "replace", p["Revision"])
renamed = [s for s in after["Stations"] if s["Name"] == "Local AAC renamed"]
check("replace keeps the matched station's ID and folder", renamed and renamed[0]["Id"] == aac_id and renamed[0]["GroupId"] == local_group, renamed)
check("replace takes the file's folders and setting", [g["Name"] for g in after["Groups"]] == ["Local", "Talk"]
      and after["ShowAllStationsFolder"] is False and len(after["Stations"]) == 2, after["Groups"])
check("hidden flag loaded", [s for s in after["Stations"] if s["Name"] == "Local MP3 two"][0]["Enabled"] is False)

# Add into a non-empty list keeps the All stations setting
st, p = preview(text)
check("add keeps the All stations setting on a list with stations", p.get("ShowAllStationsFolder") is None, p.get("ShowAllStationsFolder"))

# Files that can't be read
for name, body, mode in [
    ("empty file refused", "", "add"),
    ("other JSON refused", '{"stations": []}', "add"),
    ("higher version refused", json.dumps({"format": "jellyfin-internet-radio-stations", "version": 2, "stations": []}), "add"),
    ("broken JSON refused", '{"format": "jellyfin-internet-radio-stations", ', "add"),
    ("HLS stream playlist refused", "#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-STREAM-INF:BANDWIDTH=1\nchunk.m3u8\n", "add"),
    ("text that isn't a list refused", "hello there\nthis is not a playlist\n", "add"),
    ("unknown mode refused", m3u, "merge"),
    ("file over 1 MB refused", "#EXTM3U\n" + ("#" + "x" * 1000 + "\n") * 1100, "add"),
]:
    st, body2 = preview(body, mode)
    check(name, st == 400 and isinstance(body2, dict) and body2.get("Message"), (st, body2 if not isinstance(body2, str) else body2[:100]))
    if st == 400 and isinstance(body2, dict):
        print("      ", body2.get("Message"))

pls = f"[playlist]\nNumberOfEntries=2\nFile1={MP3}/pls-one.mp3\nTitle1=PLS one\nFile2={AAC}/pls-two.aac\nLength2=-1\nVersion=2\n"
st, p = preview(pls)
check("pls preview", st == 200 and p["Kind"] == "PLS playlist" and [a["Name"] for a in p["Added"]] == ["PLS one", "127.0.0.1"], p)

# Saving from the page: a new address that shows no format
cur = stations()
def st_(name, url, fmt=""):
    return {"Id": "", "Name": name, "StreamUrl": url, "Format": fmt, "GroupId": "", "Genres": [], "LogoUrl": "",
            "HomepageUrl": "", "Description": "", "Enabled": True, "PlayThroughServer": False, "UserAgent": "",
            "Source": "Manual", "SourceRef": ""}
st, body = call("PUT", "/InternetRadio/Stations", {"Revision": cur["Revision"], "Stations": cur["Stations"] + [st_("Nowhere", "http://127.0.0.1:9/live")]})
check("unreachable address with no format asks for one", st == 400 and body["Errors"][0]["Field"] == "Format", body)
st, body = call("PUT", "/InternetRadio/Stations", {"Revision": cur["Revision"], "Stations": cur["Stations"] + [st_("Live", f"{MP3}/live2")]})
check("address with no format saves when the check finds it", st == 200 and body["Stations"][-1]["CheckedFormat"] == "mp3", body if st != 200 else "")

# Leave the list empty
cur = stations()
st, _ = call("PUT", "/InternetRadio/Stations", {"Revision": cur["Revision"], "Stations": [], "Groups": [], "ShowAllStationsFolder": True})
check("list emptied again", st == 200)

print()
print("All passed" if not FAILS else f"{len(FAILS)} failed: {FAILS}")
sys.exit(1 if FAILS else 0)
