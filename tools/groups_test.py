#!/usr/bin/env python3
"""Stage 2 check of the Internet Radio groups, folders and Latest row on a running Jellyfin
test server.

Usage: groups_test.py <base-url> <admin-token> <user-id> <stream-url-mp3> <stream-url-aac>

Adds three groups (one left empty) and three test stations that point at local fake
streams, then checks group validation, the channel's folders and their order, the copies in
group folders, the Latest row, renaming and reordering groups, hiding the All stations
folder (favourites must stay), the stock configuration endpoint, and removing a group.
It leaves the station list as it found it.
"""
import json
import sys
import time
import urllib.error
import urllib.request

BASE, TOKEN, USER, MP3, AAC = sys.argv[1:6]
AUTH = f'MediaBrowser Client="t", Device="t", DeviceId="t1", Version="1", Token="{TOKEN}"'
PLUGIN_ID = "96564202-29e6-4535-9347-54ca73347e36"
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


def station(name, url, fmt="", group="", **kw):
    s = {"Id": "", "Name": name, "StreamUrl": url, "Format": fmt, "GroupId": group, "Genres": [],
         "LogoUrl": "", "HomepageUrl": "", "Description": "", "Enabled": True,
         "PlayThroughServer": False, "UserAgent": "", "Source": "Manual", "SourceRef": ""}
    s.update(kw)
    return s


def save(rev, stations, groups=None, show_all=None):
    body = {"Revision": rev, "Stations": stations}
    if groups is not None:
        body["Groups"] = groups
    if show_all is not None:
        body["ShowAllStationsFolder"] = show_all
    return call("PUT", "/InternetRadio/Stations", body)


def channel_id():
    st, chans = call("GET", f"/Channels?userId={USER}")
    return [c for c in chans["Items"] if c["Name"] == "Internet Radio"][0]["Id"]


def folder(folder_id=None, wait=True):
    if wait:
        time.sleep(3)  # the sync worker waits a second after a save
    q = f"&folderId={folder_id}" if folder_id else ""
    st, items = call("GET", f"/Channels/{channel_id()}/Items?userId={USER}{q}"
                     "&fields=SortName,DateCreated,ExternalUrls,MediaSources,ExternalId&sortBy=SortName")
    return items["Items"]


def names(items):
    return [i["Name"] for i in items]


st, start = call("GET", "/InternetRadio/Stations")
check("list carries groups and the All stations setting",
      st == 200 and "Groups" in start and start.get("ShowAllStationsFolder") is True, start)
rev, orig, orig_groups = start["Revision"], start["Stations"], start["Groups"]

# Group validation
for name, groups, stations, key in (
    ("nameless group refused", orig_groups + [{"Id": "new-1", "Name": "  "}], orig, "GroupErrors"),
    ("two groups with one name refused", orig_groups + [{"Id": "new-1", "Name": "Jazz T"}, {"Id": "new-2", "Name": "jazz t"}], orig, "GroupErrors"),
    ("station in an unknown group refused", orig_groups, orig + [station("Bad", MP3, group="no-such-group")], "Errors"),
):
    st, body = save(rev, stations, groups)
    check(name, st == 400 and isinstance(body, dict) and len(body.get(key, [])) > 0, f"{st} {body}")

# Add groups and stations, using the page's temporary IDs for the new groups
groups = orig_groups + [{"Id": "new-1", "Name": "Jazz T"}, {"Id": "new-2", "Name": "News T"},
                        {"Id": "new-3", "Name": "Empty T"}]
added = [station("T Jazz One", MP3, group="new-1", HomepageUrl="https://example.org/jazz"),
         station("T News One", AAC, "aac", group="new-2"),
         station("T Loose", MP3)]
st, body = save(rev, orig + added, groups)
check("add groups and stations", st == 200, f"{st} {body}")
rev, saved, saved_groups = body["Revision"], body["Stations"], body["Groups"]
gid = {g["Name"]: g["Id"] for g in saved_groups}
sid = {s["Name"]: s for s in saved}
check("new groups get GUIDs", all(len(gid.get(n, "")) == 36 for n in ("Jazz T", "News T", "Empty T")), gid)
check("stations follow their group's new ID",
      sid["T Jazz One"]["GroupId"] == gid["Jazz T"] and sid["T News One"]["GroupId"] == gid["News T"]
      and sid["T Loose"]["GroupId"] == "", {n: sid[n]["GroupId"] for n in ("T Jazz One", "T News One", "T Loose")})

top = folder()
check("All stations comes first", top and top[0]["Name"] == "All stations", names(top))
check("group folders follow in order; the empty group has none",
      [n for n in names(top) if n.endswith(" T")] == ["Jazz T", "News T"], names(top))
check("only folders at the top", all(i.get("IsFolder") for i in top), [(i["Name"], i.get("IsFolder")) for i in top])
fid = {i["Name"]: i["Id"] for i in top}

everything = folder(fid["All stations"], wait=False)
check("All stations holds every station", sorted(names(everything)) == sorted([s["Name"] for s in orig] + names(added)),
      names(everything))
mains = {i["Name"]: i for i in everything}
jazz = folder(fid["Jazz T"], wait=False)
check("group folder holds its station", names(jazz) == ["T Jazz One"], names(jazz))
copy = jazz[0] if jazz else {}
main = mains.get("T Jazz One", {})
check("the group's station is a second item", copy.get("Id") and copy.get("Id") != main.get("Id"), (copy.get("Id"), main.get("Id")))
check("the copy sorts last on Latest (date added 2000)", copy.get("DateCreated", "").startswith("2000-01-01"), copy.get("DateCreated"))
check("the main item keeps the real date added", main.get("DateCreated", "")[:4] >= "2026", main.get("DateCreated"))
check("the copy plays: it has the station's stream", (copy.get("MediaSources") or [{}])[0].get("Path") == MP3, copy.get("MediaSources"))
st, detail = call("GET", f"/Items/{copy.get('Id')}?userId={USER}")
check("the copy shows the homepage link", any(u.get("Url") == "https://example.org/jazz" for u in detail.get("ExternalUrls", [])),
      detail.get("ExternalUrls"))
st, pi = call("POST", f"/Items/{copy.get('Id')}/PlaybackInfo?userId={USER}", {})
check("playback info on the copy", st == 200 and pi["MediaSources"][0].get("SupportsDirectPlay") is True, st)

# Latest row
st, latest = call("GET", f"/Items/Latest?userId={USER}&parentId={channel_id()}&limit=50&fields=DateCreated")
lnames = [i["Name"] for i in latest] if st == 200 else []
newest = sorted([s for s in saved], key=lambda s: s["AddedUtc"])[-1]["Name"]
check("Latest row lists the channel's stations", st == 200 and len(lnames) >= len(saved), f"{st} {lnames}")
check("Latest row starts with the newest station", lnames and lnames[0] in names(added), lnames)
first_copy = next((n for n, i in enumerate(latest) if i.get("DateCreated", "").startswith("2000")), len(latest))
check("main items come before the copies on Latest",
      all(not i.get("DateCreated", "").startswith("2000") for i in latest[:first_copy])
      and all(i.get("DateCreated", "").startswith("2000") for i in latest[first_copy:]), lnames)

# Rename and reorder groups
saved_groups = [g for g in saved_groups if g["Name"] != "News T"] + [g for g in saved_groups if g["Name"] == "News T"]
saved_groups = [dict(g, Name="Jazz T2") if g["Name"] == "Jazz T" else g for g in saved_groups]
news = [g for g in saved_groups if g["Name"] == "News T"][0]
saved_groups.remove(news)
at = [g["Name"] for g in saved_groups].index("Jazz T2")
saved_groups.insert(at, news)
st, body = save(rev, saved, saved_groups)
check("rename and reorder groups", st == 200, f"{st} {body}")
rev, saved, saved_groups = body["Revision"], body["Stations"], body["Groups"]
top = folder()
check("folders follow the new group order", [n for n in names(top) if n.startswith(("Jazz T", "News T"))] == ["News T", "Jazz T2"], names(top))
check("renamed folder keeps its item", {i["Name"]: i["Id"] for i in top}.get("Jazz T2") == fid["Jazz T"], names(top))

# Favourite the main item, then hide All stations: the main item moves into its group folder
st, _ = call("POST", f"/UserFavoriteItems/{main['Id']}?userId={USER}")
check("mark the station a favourite", st == 200, st)
st, body = save(rev, saved, None, False)
check("hide the All stations folder", st == 200 and body.get("ShowAllStationsFolder") is False, f"{st} {body}")
rev, saved = body["Revision"], body["Stations"]
top = folder()
check("no All stations folder", "All stations" not in names(top), names(top))
check("ungrouped stations sit at the top after the folders",
      "T Loose" in names(top) and names(top).index("T Loose") > names(top).index("Jazz T2"), names(top))
jazz = folder(fid["Jazz T"], wait=False)
check("group folder now holds the main item", [i["Id"] for i in jazz] == [main["Id"]], [(i["Name"], i["Id"]) for i in jazz])
st, detail = call("GET", f"/Items/{main['Id']}?userId={USER}")
check("favourite kept after the move", detail.get("UserData", {}).get("IsFavorite") is True, detail.get("UserData"))

st, body = save(rev, saved, None, True)
rev, saved = body["Revision"], body["Stations"]
top = folder()
check("All stations back first", top and top[0]["Name"] == "All stations", names(top))
everything = folder(fid["All stations"], wait=False)
back = [i for i in everything if i["Name"] == "T Jazz One"]
check("main item back in All stations", back and back[0]["Id"] == main["Id"], back)
st, detail = call("GET", f"/Items/{main['Id']}?userId={USER}")
check("favourite still kept", detail.get("UserData", {}).get("IsFavorite") is True, detail.get("UserData"))
call("DELETE", f"/UserFavoriteItems/{main['Id']}?userId={USER}")

# The stock configuration endpoint drops a group ID it doesn't know
st, conf = call("GET", f"/Plugins/{PLUGIN_ID}/Configuration")
for s in conf["Stations"]:
    if s["Name"] == "T Loose":
        s["GroupId"] = "11111111-2222-3333-4444-555555555555"
st, _ = call("POST", f"/Plugins/{PLUGIN_ID}/Configuration", conf)
st, body = call("GET", "/InternetRadio/Stations")
loose = [s for s in body["Stations"] if s["Name"] == "T Loose"]
check("stock endpoint: unknown group cleared", loose and loose[0]["GroupId"] == "", loose)
rev, saved, saved_groups = body["Revision"], body["Stations"], body["Groups"]

# Remove a group: the page clears its stations' group first
jazz_id = gid["Jazz T"]
for s in saved:
    if s["GroupId"] == jazz_id:
        s["GroupId"] = ""
st, body = save(rev, saved, [g for g in saved_groups if g["Id"] != jazz_id])
check("remove a group", st == 200, f"{st} {body}")
rev, saved = body["Revision"], body["Stations"]
top = folder()
check("removed group's folder leaves the channel", "Jazz T2" not in names(top), names(top))
st, gone = call("GET", f"/Items/{copy.get('Id')}?userId={USER}")
check("the copy is gone", st == 404, st)

# Back to how it was
saved = [s for s in saved if s["Name"] not in names(added)]
st, body = save(rev, saved, orig_groups, start["ShowAllStationsFolder"])
check("put the list back", st == 200, f"{st} {body}")
top = folder()
check("test folders gone", not [n for n in names(top) if n.endswith(("T", "T2"))], names(top))

print()
print("All passed" if not FAILS else f"{len(FAILS)} failed: {FAILS}")
sys.exit(1 if FAILS else 0)
