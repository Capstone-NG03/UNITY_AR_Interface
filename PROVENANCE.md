# Where the merged code came from

The AR demo combines three team repositories. The CV server's copied files are listed in `cv-server/PROVENANCE.md`.

| File | Source | Changes |
|---|---|---|
| `UNITY_AR_Interface/Assets/Scripts/Waypoint/Sensors/MotionSensorProvider.cs` | `Capstone-NG03/IndoorNavSensorTest`, `Assets/MotionSensorProvider.cs`, commit `6913061` | CSV recording off by default (`autoRecord`); added `TiltCompensatedHeading` and `ComputeTiltCompensatedHeading`; removed the legacy `Input.compass` call. Movement and turn logic unchanged. |
| `.../Waypoint/Localization/`, `Navigation/`, `Logging/`, `UI/` | New in this merge | CV client, route graph, navigation controller, HUD, merged CSV logger |
| `.../Waypoint/ARRouteDemo.cs` | This repo | Rewritten: it now creates the pieces above at startup instead of the tap-to-place demo. `Route.cs`, `NavArrow.cs`, `RouteHud.cs` and `EditorRouteDemo.cs` are unchanged. |
| `UNITY_AR_Interface/Assets/Resources/eng1_graph.json` | Node IDs from the `data/reference` folder names in `Capstone-NG03/ComputerVisionNG03` | New. Connections, distances and bearings are placeholders until measured |
| `UNITY_AR_Interface/ProjectSettings/ProjectSettings.asset` | This repo | `insecureHttpOption` 0 -> 2 (always allow HTTP) so the app can reach the CV server |

`MotionDashboard.cs` from the sensor project was not copied: it is a full-screen opaque debug panel that would cover the camera. `NavigationHUD` shows the same sensor status over the AR view instead. All Waypoint scripts now sit in one assembly (`Waypoint.asmdef`) so the tests can reference them.
