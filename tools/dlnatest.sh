#!/bin/bash
# Usage: dlnatest.sh <server-id> <channel-item-id>   (server on 127.0.0.1:8096)
# Browse the Internet Radio channel over DLNA as a Sonos would, then fetch each station's stream for a few seconds.
W=$(mktemp -d); S=$1; C=$2; J=http://127.0.0.1:8096; UA='Linux UPnP/1.0 Sonos/63.2-89270 (ZPS9)'
curl -s -X POST "$J/dlna/$S/ContentDirectory/Control" -H 'Content-Type: text/xml; charset="utf-8"' -H 'SOAPACTION: "urn:schemas-upnp-org:service:ContentDirectory:1#Browse"' -H "User-Agent: $UA" --data "<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:Browse xmlns:u=\"urn:schemas-upnp-org:service:ContentDirectory:1\"><ObjectID>$C</ObjectID><BrowseFlag>BrowseDirectChildren</BrowseFlag><Filter>*</Filter><StartingIndex>0</StartingIndex><RequestedCount>50</RequestedCount><SortCriteria></SortCriteria></u:Browse></s:Body></s:Envelope>" | python3 -c "import sys,html;print(html.unescape(sys.stdin.read()))" > $W/browse.xml
python3 - "$W/browse.xml" <<'PY' > $W/urls.txt
import re, sys
x=open(sys.argv[1]).read()
for item in re.findall(r'<item .*?</item>', x, re.S):
    t=re.search(r'<dc:title>([^<]*)', item).group(1)
    for r in re.findall(r'<res ([^>]*)>([^<]*)', item):
        if 'audio' in r[0]:
            print(t.replace(' ','_')+'\t'+r[1].replace('&amp;','&'))
PY
while IFS=$'\t' read -r name url; do
  rm -f $W/s.out
  res=$(curl -s -m 20 -H "User-Agent: $UA" -D $W/s.h -o $W/s.out "$url" -w "%{http_code} %{size_download} first=%{time_starttransfer}s")
  codec=$(ffprobe -v error -show_entries stream=codec_name -of csv=p=0 $W/s.out 2>/dev/null | head -1)
  ct=$(grep -i '^content-type' $W/s.h | tr -d '\r')
  echo "$name | $res | $ct | codec=$codec | ${url#*/dlna/audio/}" | cut -c1-260
done < $W/urls.txt
