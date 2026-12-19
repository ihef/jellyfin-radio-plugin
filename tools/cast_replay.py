# Plays a phone or tablet's part in casting: sends play, pause and stop to the DLNA speaker's session the way the
# Jellyfin app's remote player does, and prints what the server says the speaker plays (what the app's player shows)
# twice a second, marking anything that differs from what was last cast.
# Usage: cast_replay.py <base-url> <admin-token> <user-id> <steps>
#   steps: comma-separated, each <step>[:<seconds to wait after>]; a step is a station's name, "flac" (the first
#   library song), "disconnect" (sends nothing, like the app's Disconnect), or a playstate command (PlayPause, Stop).
#   Example: "Station1:15,Station2:2,Station3:15,PlayPause:10,disconnect:2,flac:20,Stop:2"
import json, urllib.request, time, sys, threading
B, T, U = sys.argv[1], sys.argv[2], sys.argv[3]
H = f'MediaBrowser Client="castreplay", Device="castreplay", DeviceId="castreplay1", Version="1", Token="{T}"'
def call(method, path, body=None):
    data = None if body is None else json.dumps(body).encode()
    r = urllib.request.Request(B + path, data=data, method=method); r.add_header('Authorization', H)
    if data is not None: r.add_header('Content-Type', 'application/json')
    with urllib.request.urlopen(r, timeout=60) as x:
        raw = x.read(); return json.loads(raw) if raw else None
T0 = time.time()
def log(*a): print('%6.1f' % (time.time() - T0), *a, flush=True)
ch = [c for c in call('GET', f'/Channels?userId={U}')['Items'] if c['Name'] == 'Internet Radio'][0]
top = call('GET', f"/Channels/{ch['Id']}/Items?userId={U}")['Items']
allf = [i for i in top if i['IsFolder']][0]
st = {i['Name']: i['Id'] for i in call('GET', f"/Channels/{ch['Id']}/Items?userId={U}&folderId={allf['Id']}")['Items']}
flac = [i for i in call('GET', f'/Items?userId={U}&recursive=true&includeItemTypes=Audio')['Items'] if not i.get('ChannelId')][0]
names = {v: k for k, v in st.items()}; names[flac['Id']] = 'FLAC song'
def dlna():
    return [s for s in call('GET', '/Sessions') if s['Client'] == 'DLNA'][0]
S = dlna()['Id']
expected = [None]
last = [None]
def watch():
    while True:
        try:
            s = dlna(); n = s.get('NowPlayingItem'); p = s.get('PlayState', {})
            cur = (names.get(n['Id'], n['Id']) if n else None, n and n.get('Name'), n and tuple(n.get('Artists') or []), n and n.get('Album'), p.get('IsPaused'))
            if cur != last[0]:
                flag = '' if expected[0] is None or cur[0] == expected[0] else '   <-- expected %s' % expected[0]
                log('server: item=%s name=%r artists=%r album=%r paused=%s%s' % (cur + (flag,)))
                last[0] = cur
        except Exception as e:
            log('watch error', e)
        time.sleep(0.5)
threading.Thread(target=watch, daemon=True).start()
def play(name, iid):
    expected[0] = name; log('>>> cast', name)
    call('POST', f'/Sessions/{S}/Playing?playCommand=PlayNow&itemIds={iid}&controllingUserId={U}')
def cmd(c):
    log('>>>', c); call('POST', f'/Sessions/{S}/Playing/{c}')
steps = sys.argv[4].split(',')
for stp in steps:
    k, _, wait = stp.partition(':'); wait = float(wait or 15)
    if k in st: play(k, st[k])
    elif k == 'flac': play('FLAC song', flac['Id'])
    elif k == 'disconnect': log('>>> disconnect (nothing sent to the speaker)')
    else: cmd(k)
    time.sleep(wait)
