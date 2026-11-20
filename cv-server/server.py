"""
server.py - Flask server so the Unity phone app can use the ORB visual localization.

Copied from Capstone-NG03/ComputerVisionNG03 (branch eng-tests, commit 6e48038); see PROVENANCE.md.
Changes here: 4 MB upload limit, LAN addresses printed at startup, log file kept next to this script.

Run (from the repository root or this folder):
    python cv-server/server.py cv-server/library.pkl
    python cv-server/server.py cv-server/library.pkl --port 5000 --token mysecret     # optional secret token

Routes
    GET  /ping       -> {"ok": true, "places": [...]}          check the connection first
    POST /localize   -> body = JPEG/PNG bytes (Content-Type: image/jpeg)
                        or multipart form field "image"
                        optional header X-Timestamp (phone time, seconds)
                     <- {"t", "location_id", "confidence", "level", "status", "inliers", ...}
    POST /route      -> placeholder for Student C's routing (returns 501 until plugged in)

Every /localize result is also appended to server_log.csv (useful for testing reports).
"""
import argparse
import csv
import os
import socket
import time

import cv2
import numpy as np
from flask import Flask, jsonify, request

import orb_core as oc
from localize import load_library

app = Flask(__name__)
app.config["MAX_CONTENT_LENGTH"] = 4 * 1024 * 1024   # phone frames are ~100 KB; reject anything huge
LIB = {}
TOKEN = None
LOG_FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "server_log.csv")


def lan_addresses():
    """IPv4 addresses the phone could use to reach this laptop."""
    try:
        infos = socket.getaddrinfo(socket.gethostname(), None, socket.AF_INET)
    except socket.gaierror:
        return []
    return sorted({i[4][0] for i in infos if not i[4][0].startswith("127.")})
LOG_FIELDS = ["t", "received", "location_id", "best_guess", "confidence", "level", "status",
              "inliers", "good_matches", "top2_gap", "second_best", "ms"]


def check_token():
    """If the server was started with --token, every request must send header X-Token."""
    return TOKEN is None or request.headers.get("X-Token") == TOKEN


def read_image():
    """Accept the image either as the raw request body or as a form upload named 'image'."""
    data = request.files["image"].read() if "image" in request.files else request.get_data()
    if not data:
        return None
    return cv2.imdecode(np.frombuffer(data, np.uint8), cv2.IMREAD_COLOR)


def log(packet):
    new = not os.path.exists(LOG_FILE)
    with open(LOG_FILE, "a", newline="") as f:
        w = csv.DictWriter(f, fieldnames=LOG_FIELDS, extrasaction="ignore")
        if new:
            w.writeheader()
        w.writerow(packet)


@app.get("/ping")
def ping():
    if not check_token():
        return jsonify(error="bad token"), 401
    return jsonify(ok=True, places=sorted(LIB))


@app.post("/localize")
def localize():
    if not check_token():
        return jsonify(error="bad token"), 401
    img = read_image()
    if img is None:
        return jsonify(error="no image received, or it could not be decoded"), 400
    packet = oc.recognize(img, LIB)
    packet["t"] = float(request.headers.get("X-Timestamp", packet["timestamp"]))  # phone clock if sent
    packet["received"] = time.time()
    packet.pop("timestamp", None)
    log(packet)
    return jsonify(packet)


@app.post("/route")
def route():
    # Student C: replace this with a call to the routing function, e.g.
    #   body = request.get_json(); return jsonify(plan_route(body["start"], body["goal"]))
    return jsonify(error="routing not connected yet"), 501


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("library", help="library.pkl built with build_library.py")
    ap.add_argument("--port", type=int, default=5000)
    ap.add_argument("--token", default=None, help="optional secret; phone must send header X-Token")
    args = ap.parse_args()
    LIB = load_library(args.library)
    TOKEN = args.token
    print(f"Loaded {len(LIB)} places: {', '.join(sorted(LIB))}")
    print(f"Server on port {args.port}. Enter one of these in the app's server URL field:")
    for ip in lan_addresses() or ["<this-laptop-IP>"]:
        print(f"    http://{ip}:{args.port}")
    app.run(host="0.0.0.0", port=args.port, threaded=True)
