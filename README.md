# UNITY_AR_Interface

Waypoint's Unity AR interface for indoor navigation, with the sensor and visual-localization prototypes merged in.

| Folder | What it is |
|---|---|
| `UNITY_AR_Interface/` | The Unity 6 project (6000.6.7f1). The navigation code is in `Assets/Scripts/Waypoint/`. |
| `cv-server/` | Python server that recognises which place a camera photo shows (from ComputerVisionNG03). The phone sends it frames over the network. |

## How the AR demo works

| Part | Source | Job |
|---|---|---|
| Camera fix | `cv-server/` (ComputerVisionNG03) | Says which ENG1 place the camera sees. A fix only counts when the same place comes back twice in a row. |
| Compass | `MotionSensorProvider` (IndoorNavSensorTest) | Sampled for 1.5 s at each fix to line the AR world up with magnetic north. |
| AR tracking | AR Foundation (ARCore / ARKit) | Measures how far you walk from the fix and keeps the `NavArrow` fixed to the floor on an `ARAnchor`. |
| Route | `Assets/Resources/eng1_graph.json` | Places, distances and compass bearings. The shortest route is worked out on the phone and fed into `RouteController`. |

Every place in the route graph uses the same ID as the CV library, for example `ENG1_MAIN_LOBBY`. Near the end of each leg the app asks the CV server again, which corrects AR drift. If the camera can't confirm the place, the app moves on once you've walked the leg's distance. **Confirm here** moves on by hand.

`ARRouteDemo` (on the XR Origin of the `ARRouteDemo` scene) creates all of this at startup, so the scene needs no extra setup. `EditorRouteDemo` and the six-step `DemoRoute` still work as before.

## 1. Start the CV server (on the laptop)

```
pip install -r cv-server/requirements.txt
python cv-server/server.py cv-server/library.pkl
```

It prints the addresses the phone can use, such as `http://192.168.137.1:5000`.
- Put the phone and laptop on the same network. Campus Wi-Fi often blocks device-to-device traffic, so a Windows mobile hotspot on the laptop is the reliable option.
- Allow Python through the Windows firewall when asked.

Check it without a phone:
```
python cv-server/test_client.py http://127.0.0.1:5000 cv-server/data/test/real_viewpoint
```

## 2. Run it

**In the Editor (no phone):** open the `ARRouteDemo` scene and press Play with XR Simulation (Project Settings > XR Plug-in Management > Windows tab). In the Game view:
1. Tap **Server**, enter `http://127.0.0.1:5000`, tap **Save and test**. It should say "Connected, 13 places".
2. Tap **Where am I?**. In the Editor it sends one saved test photo from `cv-server/data/test/real_viewpoint` per tap instead of the camera. The details panel shows which place that photo really shows.
3. Tap **To:** and pick a destination. A route appears. Walk with WASD while holding the right mouse button.
4. Near each place the app asks the server again. Tap **Confirm here**, or keep walking until you've covered the leg.

**On a phone:** build for Android (or iOS) as usual. In the app, tap **Server** and enter the laptop address the server printed. The rest is the same, using the real camera and compass.

Each session writes `nav_<time>.csv` to the app's data folder, combining AR pose, sensor readings, CV results and navigation events.

## Tests
Window > General > Test Runner > EditMode. They cover route finding, turn detection, the compass maths, camera-image rotation, and a check that every route-graph place is a known CV place.

## Before a real demo
- **Measure the route graph.** `eng1_graph.json` is a draft: its connections, distances and bearings are placeholders. For each corridor, pace or laser the distance, read the bearing from the app's compass (details panel) while facing down the corridor, and set `"measured": true`.
- **Improve the CV library.** It has one reference photo per place, and off-angle test photos were mostly missed or misidentified. Take 3–6 photos per place from the directions people approach it, rebuild `library.pkl` in ComputerVisionNG03, and copy it to `cv-server/` (see `cv-server/PROVENANCE.md`).
- **Check the compass on your phone.** If it reads east as west, untick **Gravity Points Down** on `MotionSensorProvider`.
- **HTTP to the server.** Player Settings now allow plain HTTP (the CV server has no TLS). Tighten this if the app ever ships outside the lab.
