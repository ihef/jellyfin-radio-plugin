#!/bin/bash
# Usage: tools/package.sh <output-dir>
# Builds the plugin in Release and writes InternetRadio_<version>.zip (DLL, meta.json and thumb.png,
# the picture on the plugin's card in Dashboard > Plugins) to <output-dir>.
set -e
cd "$(dirname "$0")/.."
mkdir -p "${1:-.}"
OUT=$(realpath "${1:-.}")
VER=$(sed -n 's/^version: "\(.*\)"/\1/p' build.yaml)
dotnet build Jellyfin.Plugin.InternetRadio/Jellyfin.Plugin.InternetRadio.csproj -c Release -o /tmp/ir-build > /tmp/ir-build.log 2>&1 || { grep -E "error|warn" /tmp/ir-build.log | sort -u; exit 1; }
W=$(mktemp -d)
cp /tmp/ir-build/Jellyfin.Plugin.InternetRadio.dll "$W/"
cp Jellyfin.Plugin.InternetRadio/Images/channel.png "$W/thumb.png"
python3 - "$VER" "$W/meta.json" <<'PY'
import sys, json, re, datetime
ver, out = sys.argv[1], sys.argv[2]
y = open('build.yaml').read()
def one(k): return re.search(r'^%s: "(.*)"' % k, y, re.M).group(1)
first_change = re.search(r'^changelog: >\n  (.*)$', y, re.M).group(1)
json.dump({
  "category": one('category'), "changelog": first_change,
  "description": " ".join(re.search(r'^description: >\n((?:  .*\n)+)', y, re.M).group(1).split()),
  "guid": one('guid'), "name": one('name'), "overview": one('overview'),
  "owner": one('owner'), "targetAbi": one('targetAbi'),
  "timestamp": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.0000000Z"), "version": ver,
  "status": "Active", "autoUpdate": False, "assemblies": [],
  "imagePath": "thumb.png"
}, open(out, 'w'), indent=2)
PY
rm -f "$OUT/InternetRadio_$VER.zip"
(cd "$W" && zip -q "$OUT/InternetRadio_$VER.zip" Jellyfin.Plugin.InternetRadio.dll meta.json thumb.png)
echo "$OUT/InternetRadio_$VER.zip"
