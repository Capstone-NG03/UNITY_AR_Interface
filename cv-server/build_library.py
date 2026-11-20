# Copied from Capstone-NG03/ComputerVisionNG03 (branch eng-tests, commit 6e48038), unchanged. See PROVENANCE.md.
"""
build_library.py - STEP 1 (offline / "before use"): build the reference library.

Folder layout (one folder per place, named with Student C's TRSM node ID):
    data/reference/
        F3_HALL_A/      img1.jpg img2.jpg ...   (3-6 photos: straight on, a bit left/right, different light)
        F3_RM_3-154/    ...
        F3_STAIRS_E/    ...

Usage:
    python build_library.py data/reference library.pkl
"""
import sys
import pickle
from pathlib import Path
import orb_core as oc

EXTS = {".jpg", ".jpeg", ".png", ".bmp"}


def build(ref_dir, out_file):
    ref_dir = Path(ref_dir)
    library, report = {}, []
    for node_dir in sorted(p for p in ref_dir.iterdir() if p.is_dir()):
        refs = []
        for img_path in sorted(node_dir.iterdir()):
            if img_path.suffix.lower() not in EXTS:
                continue
            pts, des = oc.extract(oc.preprocess(oc.get_image(img_path)))
            refs.append((pts, des))
            report.append((node_dir.name, img_path.name, len(pts)))
        if refs:
            library[node_dir.name] = refs
    with open(out_file, "wb") as f:
        pickle.dump({"settings": dict(oc.SETTINGS), "library": library}, f)

    print(f"Saved {out_file}: {len(library)} places, {len(report)} reference photos\n")
    print(f"{'place':<18}{'photo':<22}{'keypoints':>9}")
    for node, name, n in report:
        flag = "  <- low texture, add a sign/landmark photo" if n < 150 else ""
        print(f"{node:<18}{name:<22}{n:>9}{flag}")
    # per-place average keypoints = the 'visual distinctiveness' score for Student C
    print("\nDistinctiveness (avg keypoints per place) -> share with Student C:")
    for node, refs in library.items():
        print(f"  {node:<18}{sum(len(p) for p, _ in refs) / len(refs):7.0f}")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    build(sys.argv[1], sys.argv[2])
