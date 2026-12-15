#!/usr/bin/env python3
"""Adds a release to manifest.json, the plugin repository file that Jellyfin servers read.

Usage: tools/update_manifest.py <zip> <download-url> <owner/repo>

Reads the plugin's details and the newest changelog line from build.yaml, works out the zip's
MD5 checksum (the checksum Jellyfin checks when it installs a plugin), and puts the version first
in manifest.json, replacing an entry for the same version if there is one.
"""
import datetime
import hashlib
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent


def main():
    if len(sys.argv) != 4:
        sys.exit(__doc__)
    zip_path, url, repo = pathlib.Path(sys.argv[1]), sys.argv[2], sys.argv[3]
    y = (ROOT / "build.yaml").read_text(encoding="utf-8")

    def one(key):
        return re.search(r'^%s: "(.*)"' % key, y, re.M).group(1)

    description = " ".join(re.search(r"^description: >\n((?:  .*\n)+)", y, re.M).group(1).split())
    changelog = re.search(r"^changelog: >\n  (.*)$", y, re.M).group(1)
    version = one("version")
    if zip_path.name != "InternetRadio_%s.zip" % version:
        sys.exit("zip name %s doesn't match version %s in build.yaml" % (zip_path.name, version))

    entry = {
        "version": version,
        "changelog": changelog,
        "targetAbi": one("targetAbi"),
        "sourceUrl": url,
        "checksum": hashlib.md5(zip_path.read_bytes()).hexdigest(),
        "timestamp": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    }

    manifest_path = ROOT / "manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8")) if manifest_path.exists() else []
    package = next((p for p in manifest if p.get("guid") == one("guid")), None)
    if package is None:
        package = {"versions": []}
        manifest.append(package)
    package.update({
        "guid": one("guid"),
        "name": one("name"),
        "overview": one("overview"),
        "description": description,
        "owner": one("owner"),
        "category": one("category"),
        "imageUrl": "https://raw.githubusercontent.com/%s/main/Jellyfin.Plugin.InternetRadio/Images/channel.png" % repo,
    })
    package["versions"] = [entry] + [v for v in package.get("versions", []) if v.get("version") != version]
    manifest_path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print("manifest.json: %s %s %s" % (version, entry["checksum"], url))


if __name__ == "__main__":
    main()
