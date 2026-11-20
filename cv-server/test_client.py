# Copied from Capstone-NG03/ComputerVisionNG03 (branch eng-tests, commit 6e48038), unchanged. See PROVENANCE.md.
"""
test_client.py - pretend to be the phone: check the server and send photos to it.

    python test_client.py http://localhost:5000 path/to/photo.jpg
    python test_client.py http://localhost:5000 path/to/folder/
    python test_client.py http://192.168.43.20:5000 photo.jpg --token mysecret

Uses only the Python standard library (no extra install).
"""
import argparse
import json
import time
import urllib.request
from pathlib import Path

EXTS = {".jpg", ".jpeg", ".png", ".bmp"}


def call(url, data=None, headers=None):
    req = urllib.request.Request(url, data=data, headers=headers or {}, method="POST" if data else "GET")
    try:
        with urllib.request.urlopen(req, timeout=15) as r:
            return r.status, json.loads(r.read())
    except urllib.error.HTTPError as e:
        return e.code, json.loads(e.read() or b"{}")


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("server", help="e.g. http://localhost:5000")
    ap.add_argument("target", help="photo or folder of photos")
    ap.add_argument("--token", default=None)
    a = ap.parse_args()
    base = a.server.rstrip("/")
    auth = {"X-Token": a.token} if a.token else {}

    status, body = call(f"{base}/ping", headers=auth)
    print("ping:", status, body)
    if status != 200:
        raise SystemExit("Server not reachable / token wrong - check URL, firewall and network.")

    t = Path(a.target)
    files = sorted(p for p in t.rglob("*") if p.suffix.lower() in EXTS) if t.is_dir() else [t]
    for f in files:
        start = time.perf_counter()
        status, pk = call(f"{base}/localize", f.read_bytes(),
                          {"Content-Type": "image/jpeg", "X-Timestamp": str(time.time()), **auth})
        rtt = (time.perf_counter() - start) * 1000
        if status == 200:
            print(f"{f.name:<28} {str(pk['location_id']):<22} {pk['status']:<10} conf {pk['confidence']:.2f}  "
                  f"inliers {pk['inliers']:<4} server {pk['ms']:.0f} ms  round trip {rtt:.0f} ms")
        else:
            print(f"{f.name:<28} error {status}: {pk}")
