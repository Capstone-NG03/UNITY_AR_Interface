# Copied from Capstone-NG03/ComputerVisionNG03 (branch eng-tests, commit 6e48038), unchanged. See PROVENANCE.md.
"""
localize.py - STEP 2 (online / "while walking"): recognize where a photo was taken.

Usage:
    python localize.py library.pkl path/to/photo.jpg        # one photo
    python localize.py library.pkl path/to/folder/          # every photo in a folder (fake "live" stream)
"""
import sys
import json
import pickle
from pathlib import Path
import orb_core as oc


def load_library(path):
    with open(path, "rb") as f:
        data = pickle.load(f)
    oc.SETTINGS.update(data["settings"])   # use the same settings the library was built with
    return data["library"]


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    lib = load_library(sys.argv[1])
    target = Path(sys.argv[2])
    files = sorted(target.glob("*")) if target.is_dir() else [target]
    for f in files:
        if f.suffix.lower() not in {".jpg", ".jpeg", ".png", ".bmp"}:
            continue
        packet = oc.recognize(oc.get_image(f), lib)
        print(f.name, json.dumps(packet))
