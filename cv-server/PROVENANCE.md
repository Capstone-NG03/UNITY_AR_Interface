# Where this code came from

The AR demo combines three team repositories. This file and the root `PROVENANCE.md` list every copied file and its source commit. Work on the localization algorithm itself should still happen in the source repository, with the files copied here again afterwards.

| File here | Source | Changes |
|---|---|---|
| `orb_core.py`, `localize.py`, `build_library.py`, `test_client.py` | `Capstone-NG03/ComputerVisionNG03`, branch `eng-tests`, commit `6e48038` | Provenance comment only |
| `server.py` | same | 4 MB upload limit; prints LAN addresses at startup; `server_log.csv` written next to the script |
| `library.pkl` | same | None. Built from one reference photo per place |
| `data/test/real_viewpoint/` | same | None. Five query photos, used to test the server and the Unity Editor |
| `CV_README.md` | same, `README.md` | Renamed |
| `requirements.txt`, `places.json`, this file | new | |

## Updating the library
Rebuild `library.pkl` in ComputerVisionNG03 (`python build_library.py data/reference library.pkl`) and copy it here. If you add or rename places, also update `places.json` and `UNITY_AR_Interface/Assets/Resources/eng1_graph.json`. The Unity tests check that every graph node is a known place.
