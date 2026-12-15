#!/bin/bash
# Usage: castresume_test.sh <base-url> <admin-token> <station-item-id> [pause-seconds] [Unpause|PlayPause]
# With tools/fakesonos.py running and found by the DLNA plugin: casts a station to it, pauses it,
# presses play the way the app's bottom player does, then reports what the server says is playing.
J=$1; T=$2; ITEM=$3; P=${4:-15}; R=${5:-PlayPause}
A="Authorization: MediaBrowser Client=\"t\", Device=\"t\", DeviceId=\"t1\", Version=\"1\", Token=\"$T\""
S=$(curl -s "$J/Sessions" -H "$A" | python3 -c "import sys,json;print([s['Id'] for s in json.load(sys.stdin) if s['Client']=='DLNA'][0])")
np() { curl -s "$J/Sessions" -H "$A" | python3 -c "import sys,json;s=[s for s in json.load(sys.stdin) if s['Id']=='$S'][0];n=s.get('NowPlayingItem');print('  now playing:', n and n['Name'], '| paused:', s['PlayState'].get('IsPaused'))"; }
echo "$(date +%T) cast"; curl -s -o /dev/null -X POST "$J/Sessions/$S/Playing?playCommand=PlayNow&itemIds=$ITEM" -H "$A"; sleep 20; np
echo "$(date +%T) pause"; curl -s -o /dev/null -X POST "$J/Sessions/$S/Playing/PlayPause" -H "$A"; sleep "$P"; np
echo "$(date +%T) play ($R)"; curl -s -o /dev/null -X POST "$J/Sessions/$S/Playing/$R" -H "$A"
OK=1; for i in 1 2 3 4 5 6; do sleep 5; out=$(np); echo "$out"; [[ $out == *"now playing: None"* ]] && OK=0; done
curl -s -o /dev/null -X POST "$J/Sessions/$S/Playing/Stop" -H "$A"
[ $OK = 1 ] && echo "PASS still playing after play" || echo "FAIL the speaker stopped after play"
