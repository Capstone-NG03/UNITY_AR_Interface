# Copied from Capstone-NG03/ComputerVisionNG03 (branch eng-tests, commit 6e48038), unchanged. See PROVENANCE.md.
"""
orb_core.py - shared building blocks for the Student A visual localization module.

Pipeline (one photo in, one location + confidence out):
    get image -> preprocess -> keypoints/descriptors (ORB by default; AKAZE or SIFT to compare)
    -> match against every place in the reference library (Hamming or L2 + ratio test)
    -> RANSAC geometric check (keep only matches that "line up")
    -> rank places by inliers -> confidence score + status

Works with OpenCV 4.x and 5.x  (pip install opencv-python numpy)
"""
import time
import cv2
import numpy as np

# ----------------------------------------------------------------------
# Settings you will tune in Weeks 8-9 (keep them in one place)
# ----------------------------------------------------------------------
SETTINGS = {
    "img_size": 512,         # resize longest side to this (Frame-style square images are 512-720)
    "use_clahe": False,      # contrast boost for dim corridors - turn on for the lighting test
    "detector": "orb",       # "orb", "akaze" or "sift" - REBUILD the library after changing this
    "n_features": 1000,      # how many keypoints to keep per image (same cap for all detectors)
    "ratio": 0.75,           # Lowe ratio test: best match must be clearly better than 2nd best
    "ransac_px": 5.0,        # RANSAC reprojection threshold in pixels
    "ransac_model": "homography",  # "homography" or "fundamental" (compare both in Week 8)
    # confidence rules (starting values - set these from your test results)
    "min_inliers": 15,       # below this -> LOST
    "min_inlier_ratio": 0.25,
    "min_gap": 0.25,         # (best - 2nd best) / best ; below this -> AMBIGUOUS
}

_cache = {}


class _Detector:
    """Wraps ORB / AKAZE / SIFT so they all keep at most n_features keypoints (fair comparison)."""

    def __init__(self, name, n):
        self.name, self.n = name, n
        if name == "orb":
            self.det = cv2.ORB_create(nfeatures=n)
        elif name == "akaze":
            # OpenCV 4.x: cv2.AKAZE_create ; OpenCV 5.x: moved to cv2.xfeatures2d (pip install opencv-contrib-python)
            make = getattr(cv2, "AKAZE_create", None) or getattr(getattr(cv2, "xfeatures2d", None), "AKAZE_create", None)
            if make is None:
                raise RuntimeError("AKAZE not found in this OpenCV. Run: python -m pip install opencv-contrib-python")
            self.det = make()                      # no built-in cap -> keep the n strongest below
        elif name == "sift":
            self.det = cv2.SIFT_create(nfeatures=n)
        else:
            raise ValueError(f"unknown detector '{name}' (use orb, akaze or sift)")

    def detectAndCompute(self, gray, mask=None):
        if self.name != "akaze":
            return self.det.detectAndCompute(gray, mask)
        kps = self.det.detect(gray, mask)
        kps = sorted(kps, key=lambda k: k.response, reverse=True)[: self.n]
        return self.det.compute(gray, kps)


def orb():
    """The keypoint detector chosen in SETTINGS["detector"] (name kept so older scripts still work)."""
    key = ("det", SETTINGS["detector"], SETTINGS["n_features"])
    if key not in _cache:
        _cache[key] = _Detector(SETTINGS["detector"], SETTINGS["n_features"])
    return _cache[key]


detector = orb


def matcher():
    # ORB and AKAZE descriptors are binary -> Hamming distance; SIFT descriptors are float -> L2
    norm = cv2.NORM_L2 if SETTINGS["detector"] == "sift" else cv2.NORM_HAMMING
    key = ("match", norm)
    if key not in _cache:
        _cache[key] = cv2.BFMatcher(norm, crossCheck=False)
    return _cache[key]


# ----------------------------------------------------------------------
# 1. Get an image  (swap this one function when the glasses camera is ready)
# ----------------------------------------------------------------------
def get_image(path):
    """Today: read a photo from disk. Later: ask the glasses/Frame camera for a photo."""
    img = cv2.imread(str(path))
    if img is None:
        raise FileNotFoundError(path)
    return img


# ----------------------------------------------------------------------
# 2. Preprocess
# ----------------------------------------------------------------------
def preprocess(img):
    gray = cv2.cvtColor(img, cv2.COLOR_BGR2GRAY) if img.ndim == 3 else img
    h, w = gray.shape
    scale = SETTINGS["img_size"] / max(h, w)
    if scale < 1:
        gray = cv2.resize(gray, (int(w * scale), int(h * scale)), interpolation=cv2.INTER_AREA)
    if SETTINGS["use_clahe"]:
        gray = cv2.createCLAHE(clipLimit=2.0, tileGridSize=(8, 8)).apply(gray)
    return gray


# ----------------------------------------------------------------------
# 3. Keypoints and descriptors
# ----------------------------------------------------------------------
def extract(gray):
    """Returns (keypoint xy array N x 2, descriptors N x D)."""
    kps, des = orb().detectAndCompute(gray, None)
    if des is None or len(kps) == 0:
        return np.zeros((0, 2), np.float32), np.zeros((0, 32), np.uint8)
    pts = np.array([k.pt for k in kps], dtype=np.float32)
    return pts, des


# ----------------------------------------------------------------------
# 4. Match one query image against one reference image
# ----------------------------------------------------------------------
def match_pair(q_pts, q_des, r_pts, r_des):
    """Returns (good_matches, inliers)."""
    if len(q_des) < 2 or len(r_des) < 2:
        return 0, 0
    knn = matcher().knnMatch(q_des, r_des, k=2)
    good = [m[0] for m in knn if len(m) == 2 and m[0].distance < SETTINGS["ratio"] * m[1].distance]
    if len(good) < 8:                      # RANSAC needs at least 8 points (fundamental)
        return len(good), 0
    src = q_pts[[m.queryIdx for m in good]]
    dst = r_pts[[m.trainIdx for m in good]]
    if SETTINGS["ransac_model"] == "fundamental":
        _, mask = cv2.findFundamentalMat(src, dst, cv2.FM_RANSAC, SETTINGS["ransac_px"], 0.99)
    else:
        _, mask = cv2.findHomography(src, dst, cv2.RANSAC, SETTINGS["ransac_px"])
    inliers = int(mask.sum()) if mask is not None else 0
    return len(good), inliers


# ----------------------------------------------------------------------
# 5. Recognize: compare against the whole library, rank places, score confidence
# ----------------------------------------------------------------------
def recognize(img, library):
    """
    library = {node_id: [(pts, des), (pts, des), ...]}  (several reference photos per place)
    Returns the output packet that goes to Students B, C and D.
    """
    t0 = time.perf_counter()
    q_pts, q_des = extract(preprocess(img))

    scores = []  # (node_id, inliers, good)
    for node, refs in library.items():
        best = (0, 0)
        for r_pts, r_des in refs:          # best-matching reference photo for this place
            good, inl = match_pair(q_pts, q_des, r_pts, r_des)
            if inl > best[1]:
                best = (good, inl)
        scores.append((node, best[1], best[0]))
    scores.sort(key=lambda s: s[1], reverse=True)

    best_node, best_inl, best_good = scores[0] if scores else (None, 0, 0)
    second_inl = scores[1][1] if len(scores) > 1 else 0
    ratio = best_inl / best_good if best_good else 0.0
    gap = (best_inl - second_inl) / best_inl if best_inl else 0.0

    # --- confidence logic (Figure A.2) ---
    s = SETTINGS
    if best_inl < s["min_inliers"] or ratio < s["min_inlier_ratio"]:
        status = "LOST"
    elif gap < s["min_gap"]:
        status = "AMBIGUOUS"
    else:
        status = "OK"
    # simple 0-1 score: enough evidence x matches agree x clear winner
    conf = min(best_inl / (2 * s["min_inliers"]), 1.0) * 0.4 + min(ratio, 1.0) * 0.3 + gap * 0.3
    if status == "AMBIGUOUS":
        conf = min(conf, 0.79)
    if status == "LOST":
        conf = min(conf, 0.59)
    level = "HIGH" if conf >= 0.80 else "MEDIUM" if conf >= 0.60 else "LOW"

    return {
        "location_id": best_node if status != "LOST" else None,
        "best_guess": best_node,
        "confidence": round(conf, 2),
        "level": level,
        "status": status,
        "inliers": best_inl,
        "good_matches": best_good,
        "top2_gap": round(gap, 2),
        "second_best": scores[1][0] if len(scores) > 1 else None,
        "ms": round((time.perf_counter() - t0) * 1000, 1),
        "timestamp": time.time(),
    }