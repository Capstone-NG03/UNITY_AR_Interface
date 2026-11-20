# ORB Visual Localization Starter Kit (Student A)

Python + OpenCV code for the two stages of the vision module, plus the robustness tests.

```
pip install opencv-python numpy
```

| File | What it does | Stage |
|---|---|---|
| `orb_core.py` | All the logic: preprocess → ORB → match → RANSAC → confidence. **All settings live in `SETTINGS` at the top.** | both |
| `build_library.py` | Builds the reference library ("fingerprints") from your photos | Step 1 (before use) |
| `localize.py` | Recognizes where a photo was taken and prints the output packet for B/C/D | Step 2 (while walking) |
| `show_matches.py` | Draws keypoints / matches for your report figures | Week 7 |
| `run_tests.py` | Angle + lighting robustness tests, saves CSV tables | Weeks 8–10 |
| `make_demo_data.py` | Fake places to check everything runs before you have real photos | setup |

---

## 0. Check it works (5 minutes)

```
python make_demo_data.py demo_data
python build_library.py demo_data/reference library.pkl
python localize.py library.pkl demo_data/test/normal/PLACE_A
python run_tests.py sim library.pkl demo_data/test/normal
```

`PLACE_C` and `PLACE_C2` look alike on purpose, so you'll see some `AMBIGUOUS` results. That's the look-alike-hallway flag working.

---

## 1. Collect photos (Week 7)

**Folder layout:** one folder per place, named with **Student C's TRSM node ID**.

```
data/
  reference/                 <- the library (Step 1)
    F3_HALL_A/  ref1.jpg ref2.jpg ref3.jpg ...
    F3_RM_3-154/ ...
  test/                      <- photos to test with: NEVER the same photos as reference
    normal/   F3_HALL_A/ q1.jpg q2.jpg ...
    left15/   F3_HALL_A/ ...
    left30/   ...
    right30/  ...
    dim/      ...
    bright/   ...
```

**Where photos come from:**
- **Now:** phone photos at eye level around TRSM. Crop them square if you want to mimic the glasses camera. You can also use frames from one public dataset recording (e.g. ADVIO), grouped into zones.
- **Later:** the same thing, using photos from the team's glasses camera. Only `get_image()` in `orb_core.py` changes.

**Reference photos (3–6 per place):** straight on, a bit left, a bit right, and under different lighting if you can. Include **signs, room numbers and door frames**, because ORB finds most of its keypoints there.

**Test photos:** taken on a different day or walk from the reference photos, from the same spots, changing **one thing at a time** (angle *or* lighting).

---

## 2. Build the library and try it

```
python build_library.py data/reference library.pkl
python localize.py library.pkl data/test/normal/F3_HALL_A
```

`build_library.py` warns about photos with few keypoints (blank walls) and prints a per-place **distinctiveness score** for Student C's landmark-rich routing.

Each result is the packet from your report:

```json
{"location_id": "F3_HALL_A", "confidence": 0.91, "level": "HIGH", "status": "OK",
 "inliers": 112, "good_matches": 145, "top2_gap": 0.58, "second_best": "F3_HALL_B", "ms": 38.2}
```

`status` is `OK`, `AMBIGUOUS` (two places too close) or `LOST` (not enough evidence; `location_id` is null).

**Report figures:**
```
python show_matches.py keypoints data/reference/F3_HALL_A/ref1.jpg kp_hallA.png
python show_matches.py matches data/test/normal/F3_HALL_A/q1.jpg data/reference/F3_HALL_A/ref1.jpg match_hallA.png
```

---

## 3. Run the tests (Weeks 8–10)

**A. Real photos** (the main evidence for your report):
```
python run_tests.py real library.pkl data/test
```

**B. Simulated changes** (quick and repeatable; also runs everything with and without CLAHE):
```
python run_tests.py sim library.pkl data/test/normal
```
This turns each photo by 15/30/45°, tilts it 10°, moves it 1.3× closer, makes it dim (×0.4, ×0.2) or bright (×1.6), and blurs it.

**Output:** `summary_*.csv` is your results table (Table A.5). `results_*.csv` has one row per photo.

| Column | Meaning |
|---|---|
| `top1_accuracy_%` | % of photos where the best guess was the right place → **main result** |
| `precision_when_OK_%` | when the system says OK, how often it's right → shows the confidence flag is trustworthy |
| `lost_%`, `ambiguous_%` | how often it admits it isn't sure |
| `avg_inliers`, `avg_confidence` | strength of the evidence; watch these drop as angle and lighting get worse |
| `avg_ms` | time per photo → can it keep up in real time? |

---

## 4. Tune (Week 9), one change at a time, re-running the tests after each

All in `SETTINGS` (`orb_core.py`):

| Setting | Try | Effect |
|---|---|---|
| `ratio` | 0.7 / 0.75 / 0.8 | lower = stricter matches, fewer false matches |
| `n_features` | 500 / 1000 / 2000 | more keypoints = more robust but slower |
| `img_size` | 512 / 720 | bigger = more detail, slower (and slower to send from the glasses) |
| `use_clahe` | False / True | helps dim corridors; compare in the `sim` output |
| `ransac_model` | homography / fundamental | flat walls vs 3-D hallways (from your report) |
| `min_inliers`, `min_gap` | set from the data | pick values where `precision_when_OK_%` stays high |

To compare against **SIFT**, swap `cv2.ORB_create(...)` for `cv2.SIFT_create()` and `cv2.NORM_HAMMING` for `cv2.NORM_L2`, then re-run the same tests.

**Rebuild the library after changing `img_size`, `n_features` or `use_clahe`**, because the library stores the settings it was built with.

---

## 6. ENG building tests (MCR III)

`data/reference/` has one photo for each of the 13 ENG first-floor locations, and `data/test/real_viewpoint/` has 5 extra photos taken from other positions.

```
python build_library.py data/reference library.pkl
python run_tests.py sim  library.pkl data/reference        # Table A.1, CLAHE off  -> summary_sim.csv
python run_tests.py real library.pkl data/test             # Table A.2, 1 reference -> summary_real.csv
python leave_one_out.py data/reference data/test           # Table A.2, 2 references
```

For CLAHE on, set `use_clahe = True` in `orb_core.py`, run `python build_library.py data/reference library_clahe.pkl`, and repeat the two `run_tests.py` commands with `library_clahe.pkl`. The results save as `summary_sim_clahe.csv` and `summary_real_clahe.csv`. Set it back to `False` afterwards.

Figures:
```
python show_matches.py matches data/test/real_viewpoint/ENG1_RM103_LECTURE/q1.jpg data/reference/ENG1_RM140_WASHROOMS/ref1.jpg fig_A2.png
python show_matches.py keypoints data/reference/ENG1_RM103_LECTURE/ref1.jpg kp_103.png
```

Timings (`ms`) depend on your laptop, so yours will differ from the report. The locations and statuses should match.
