# Waypoint in Unity: arrows, directions and objects

A Unity version of the web prototype (Waypoint), in two parts. Part 1 runs in the Editor with no phone, to learn how objects, positions and rotations work. Part 2 is the same route and arrow in AR on a phone.

| Script | What it does |
|---|---|
| `Route.cs` | The six demo route steps (same as `app.js`) and `RouteController` (current step, next/previous, auto-play). Plain C#, no scene objects. |
| `NavArrow.cs` | Builds the green 3D arrow and arrival disc from primitives, and turns the arrow for each maneuver. |
| `RouteHud.cs` | On-screen panel: status at the top, current step and buttons at the bottom. |
| `EditorRouteDemo.cs` | Part 1: builds a floor, marker, X/Y/Z axes and the arrow, with an orbit camera. |
| `ARRouteDemo.cs` | Part 2: AR navigation. It now runs the live route (camera fix from the CV server, compass, AR tracking) instead of the tap-to-place demo. See the repository's top-level README and the folders below. |

New in the merge (see the top-level `README.md` and `PROVENANCE.md`):

| Folder | What it does |
|---|---|
| `Navigation/` | `RouteGraph` (places, distances, bearings from `Resources/eng1_graph.json`, shortest route) and `NavigationController` (fix, compass alignment, arrow on an anchor, distance walked). It feeds `RouteController` with the live route and uses `NavArrow` for the arrow. |
| `Localization/` | `CvLocalizationClient` and the frame sources (AR camera, or saved test photos in the Editor). |
| `Sensors/` | `MotionSensorProvider` from IndoorNavSensorTest, plus a tilt-compensated compass heading. |
| `Logging/`, `UI/` | `SessionLogger` (merged CSV) and `NavigationHUD` (buttons and status over the camera). `RouteHud` is still used by the Editor demo; its Previous/Next buttons don't fit live navigation. |

## Part 1: Editor demo (no phone)

1. **File → New Scene → Basic (URP)**. Save it as `Assets/Scenes/EditorRouteDemo`.
2. **GameObject → Create Empty**, name it `Demo`, then **Add Component → Editor Route Demo**.
3. Press **Play**. In the Game view:
   - drag (left or right mouse) to orbit the camera, scroll to zoom
   - **Space** play/pause the route, **←/→** previous/next step
   - hold **Q/E** to rotate the marker
4. While playing, open the **Hierarchy** and click `Marker (route anchor)` → `NavArrow` to watch its **Transform** values change in the **Inspector**.

## Part 2: AR demo (phone)

1. **File → New Scene → Basic (URP)**, save as `Assets/Scenes/ARRouteDemo`, and delete its **Main Camera**.
2. **GameObject → XR → AR Session**, then **GameObject → XR → XR Origin (Mobile AR)**.
3. Select **XR Origin** → **Add Component**: **AR Plane Manager** (Detection Mode: Horizontal), **AR Raycast Manager**, **AR Route Demo**.
4. Optional, to see detected floors: **GameObject → XR → AR Default Plane**, drag it into the Project window to make a prefab, delete it from the scene, and assign it to **AR Plane Manager → Plane Prefab**.
5. **File → Build Profiles**: add the scene, pick **Android** (or iOS on a Mac), **Switch Platform**, **Build And Run**.
6. On the phone: point at the floor until it is detected, tap to place the arrow, then use **Next step**. Walk around the arrow; it should stay on the same spot.

You can also try Part 2 in the Editor: **Edit → Project Settings → XR Plug-in Management → Windows tab → XR Simulation**, then press Play and click the simulated floor.

## Concepts, with where to see them

**GameObjects and components.** Everything in a scene is a GameObject; behaviour comes from components attached to it. `EditorRouteDemo` is a component (a `MonoBehaviour`). Unity calls its `Start()` once when Play begins and `Update()` every frame. `OnGUI()` draws the panel.

**Transform: position, rotation, scale.** Every GameObject has a Transform. Unity uses metres. The axes are **X = right (red), Y = up (green), Z = forward (blue)**. Unity's coordinate system is left-handed and Y-up. Try: select the arrow during Play and change its Position Y in the Inspector.

**Rotation and direction.** Rotations are stored as quaternions, but you usually think in Euler angles (degrees around X, Y, Z). Turning on the floor is rotation around **Y** (yaw):
- `Quaternion.Euler(0, 90, 0)` turns forward (+Z) to the **right**; `-90` turns it to the **left**. This is how `NavArrow.Show` points the arrow.
- `transform.forward` is the direction an object faces. `Quaternion.LookRotation(direction)` makes an object face a direction, which is how the AR demo makes "straight" match where the camera faced.
- `Quaternion.RotateTowards` turns gradually, which gives the arrow its smooth turn.

**Parent and child (local vs world).** The arrow is a **child** of the marker. Its `localRotation` is relative to the marker, so when you rotate the marker with Q/E the arrow turns with it. That is the same behaviour as the web prototype's arrow following the Hiro marker. The status bar shows both the marker's world yaw and the arrow's relative yaw.

**Anchors (AR).** In Part 2 the marker is replaced by an object with an `ARAnchor` component, which ARKit/ARCore keep fixed to a real spot in the room. Everything parented to it stays put as you walk.

**Keeping logic separate from visuals.** `RouteController` knows nothing about arrows or screens; it just says which step is current. `NavArrow` and `RouteHud` listen and draw. This is the MCR design: later, Student C's route replaces `DemoRoute`, and the Halo glasses become another listener.

## Exercises

1. Change `turnSpeed` on the NavArrow (Inspector, during Play) to 30 and step through the route. What does it look like?
2. In `Route.cs`, add a seventh step with `Maneuver.Left` before arrival. Press Play and step through it.
3. Make the arrow twice as long: in `EditorRouteDemo.BuildScene`, change `NavArrow.Create(marker)` to `NavArrow.Create(marker, 1f)`.
4. Add a `Maneuver.TurnAround` that points the arrow backwards (yaw 180) and a step that uses it.
5. Rotate the marker 90° with E, then press Next. Explain why "Turn left" no longer points left on the screen.
