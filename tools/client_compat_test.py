#!/usr/bin/env python3
"""Checks for test build 0.8.4.4 (Api/ClientCompatFilter.cs) on a Jellyfin test server, not the project owner's.

Usage: client_compat_test.py <base-url> <admin-token> <user-id>
Needs two tools/livesrv.py streams: MP3 on 127.0.0.1:8201 and AAC on 127.0.0.1:8202.
Replaces the station list with three test stations. Prints what it finds: the Roku-style
recursive request on the channel's top level should list only All stations and the folders, and
playback info for the Android TV app should mark station streams as Protocol File, not remote.
"""
import json, sys, time, urllib.request, urllib.error
BASE, T, U = sys.argv[1:4]
def auth(client="t"): return f'MediaBrowser Client="{client}", Device="d", DeviceId="dev-{client}", Version="1", Token="{T}"'
def call(m,p,b=None,client="t",raw=False):
    d=None if b is None else json.dumps(b).encode()
    r=urllib.request.Request(BASE+p,data=d,method=m); r.add_header("Authorization",auth(client))
    if d is not None: r.add_header("Content-Type","application/json")
    try:
        with urllib.request.urlopen(r,timeout=60) as x:
            if raw: return x.status, x.headers.get("Content-Type"), x.read(20000)
            s=x.read(); return x.status, (json.loads(s) if s else None)
    except urllib.error.HTTPError as e: return e.code, e.read()[:300]
def st(name,url,fmt="",through=False,group=""):
    return {"Id":"","Name":name,"StreamUrl":url,"Format":fmt,"GroupId":group,"Genres":[],"LogoUrl":"","HomepageUrl":"","Description":"","Enabled":True,"PlayThroughServer":through,"UserAgent":"","Source":"Manual","SourceRef":""}
s,d=call("GET","/InternetRadio/Stations")
groups=[{"Id":"g1","Name":"Jazz","SortIndex":0}]
body={"Revision":d["Revision"],"Groups":groups,"Stations":[st("MP3 direct","http://127.0.0.1:8201/s.mp3",group="g1"),st("AAC direct","http://127.0.0.1:8202/s.aac",group="g1"),st("MP3 server","http://127.0.0.1:8201/s.mp3",through=True)]}
s,d=call("PUT","/InternetRadio/Stations",body); print("save",s, [x.get("CheckedFormat") for x in d["Stations"]] if s==200 else d)
time.sleep(5)
s,ch=call("GET",f"/Channels?userId={U}"); cid=[c for c in ch["Items"] if c["Name"]=="Internet Radio"][0]["Id"]
for _ in range(30):
    s,top=call("GET",f"/Items?userId={U}&parentId={cid}&recursive=true&sortBy=SortName",client="Roku")
    if len(top["Items"])>1: break
    time.sleep(1)
print("Roku root recursive:", [(i["Name"],i["Type"]) for i in top["Items"]])
s,a=call("GET",f"/Items?userId={U}&parentId={cid}&recursive=true&includeItemTypes=Audio")
print("recursive + IncludeItemTypes=Audio:", sorted(i["Name"] for i in a["Items"]))
s,b=call("GET",f"/Items?userId={U}&parentId={cid}&recursive=true&searchTerm=MP3")
print("recursive + searchTerm=MP3:", sorted(i["Name"] for i in b["Items"]))
s,c=call("GET",f"/Users/{U}/Items?parentId={cid}&recursive=true")
print("/Users/{id}/Items recursive:", [i["Name"] for i in c["Items"]])
s,ch2=call("GET",f"/Channels/{cid}/Items?userId={U}")
print("channel items api:", [i["Name"] for i in ch2["Items"]])
allf=[i for i in top["Items"] if i["Name"]=="All stations"][0]["Id"]
s,al=call("GET",f"/Items?userId={U}&parentId={allf}&recursive=true",client="Roku")
print("All stations folder (Roku recursive):", [i["Name"] for i in al["Items"]])
stations={i["Name"]:i["Id"] for i in al["Items"]}
for name,iid in stations.items():
    for client in ["t","Jellyfin for Android TV"]:
        s,pi=call("POST",f"/Items/{iid}/PlaybackInfo?userId={U}",{"UserId":U,"MaxStreamingBitrate":140000000,"AutoOpenLiveStream":True},client=client)
        ms=pi["MediaSources"][0]
        print(f"  {name:12} {client[:10]:10} protocol={ms['Protocol']} remote={ms['IsRemote']} dp={ms['SupportsDirectPlay']} ds={ms['SupportsDirectStream']} path={ms.get('Path','')[:35]} trans={bool(ms.get('TranscodingUrl'))}")
    s,ct,data=call("GET",f"/Audio/{iid}/stream?static=true&mediaSourceId={ms['Id']}&api_key={T}",client="Jellyfin for Android TV",raw=True)
    print(f"  {name} static stream:",s,ct,len(data),"bytes")
