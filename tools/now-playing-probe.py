#!/usr/bin/env python3
"""Check which stations send song titles inside the stream (ICY).

Run at home:  python3 now-playing-probe.py [stations.json]
With no argument it reads starter-stations.json from the same folder as
this script (or, in the repo, the plugin's starter list). For each station it
asks for ICY titles, reads until a block holds a title (at most 20 seconds),
and prints each different block it saw on the way, ads included. Standard library only. Needs nothing else installed.
"""
import json
import socket
import ssl
import sys
from pathlib import Path
from urllib.parse import urljoin, urlsplit

HERE = Path(__file__).resolve().parent
# starter-stations.json next to this script; in the repo, the plugin's own copy.
DEFAULT = HERE / "starter-stations.json"
if not DEFAULT.exists():
    DEFAULT = HERE.parent / "Jellyfin.Plugin.InternetRadio" / "Defaults" / "starter-stations.json"
TIMEOUT = 10


def stations(node):
    if isinstance(node, dict):
        url = node.get("streamUrl") or node.get("url")
        if url and node.get("name"):
            yield node["name"], url
        for value in node.values():
            yield from stations(value)
    elif isinstance(node, list):
        for value in node:
            yield from stations(value)


def open_stream(url, hops=5):
    for _ in range(hops):
        parts = urlsplit(url)
        port = parts.port or (443 if parts.scheme == "https" else 80)
        sock = socket.create_connection((parts.hostname, port), timeout=TIMEOUT)
        if parts.scheme == "https":
            sock = ssl.create_default_context().wrap_socket(sock, server_hostname=parts.hostname)
        path = (parts.path or "/") + ("?" + parts.query if parts.query else "")
        request = (f"GET {path} HTTP/1.0\r\nHost: {parts.hostname}\r\n"
                   "User-Agent: now-playing-probe/1.0\r\nIcy-MetaData: 1\r\nAccept: */*\r\n\r\n")
        sock.sendall(request.encode())
        head = b""
        while b"\r\n\r\n" not in head and len(head) < 16384:
            chunk = sock.recv(4096)
            if not chunk:
                break
            head += chunk
        header_text, _, rest = head.partition(b"\r\n\r\n")
        lines = header_text.decode("latin-1").split("\r\n")
        status = lines[0]
        headers = {}
        for line in lines[1:]:
            if ":" in line:
                key, value = line.split(":", 1)
                headers[key.strip().lower()] = value.strip()
        code = status.split()[1] if len(status.split()) > 1 else ""
        if code in ("301", "302", "303", "307", "308") and "location" in headers:
            sock.close()
            url = urljoin(url, headers["location"])
            continue
        return sock, status, headers, rest, url
    raise RuntimeError("too many redirects")


def decode(raw):
    try:
        return raw.decode("utf-8")
    except UnicodeDecodeError:
        return raw.decode("latin-1")


def titles(sock, metaint, data, seconds=20):
    """Read ICY blocks until one has a title, or for `seconds`; return each distinct block."""
    import time
    found = []
    deadline = time.monotonic() + seconds
    position = 0  # start of the current audio interval within `data`
    while time.monotonic() < deadline:
        block_at = position + metaint
        if len(data) > block_at:
            length = data[block_at] * 16
            end = block_at + 1 + length
            if len(data) >= end:
                if length:
                    text = decode(data[block_at + 1:end].rstrip(b"\0"))
                    if text not in found:
                        found.append(text)
                    if "StreamTitle=''" not in text:
                        return found
                data = data[end:]
                position = 0
                continue
        try:
            chunk = sock.recv(16384)
        except socket.timeout:
            break
        if not chunk:
            break
        data += chunk
    return found


def probe(name, url):
    try:
        sock, status, headers, data, final = open_stream(url)
    except Exception as error:  # noqa: BLE001 - report and move on
        return f"{name}\n  error: {error}"
    out = [name, f"  status: {status}", f"  type: {headers.get('content-type', '?')}"]
    if final != url:
        out.append(f"  redirected to: {final}")
    for key in ("icy-name", "icy-br", "icy-metaint"):
        if key in headers:
            out.append(f"  {key}: {headers[key]}")
    ctype = headers.get("content-type", "")
    if "mpegurl" in ctype or "scpls" in ctype:
        out.append("  playlist or HLS: check with the plugin's resolved address or a station API")
    elif "icy-metaint" in headers:
        try:
            found = titles(sock, int(headers["icy-metaint"]), data)
            if not found:
                out.append("  ICY title: (none in 20 seconds)")
            for text in found:
                out.append(f"  ICY title: {text}")
        except Exception as error:  # noqa: BLE001
            out.append(f"  ICY read error: {error}")
    else:
        out.append("  no ICY titles offered")
    sock.close()
    return "\n".join(out)


def main():
    path = Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT
    for name, url in stations(json.loads(path.read_text(encoding="utf-8"))):
        print(probe(name, url), flush=True)


if __name__ == "__main__":
    main()
