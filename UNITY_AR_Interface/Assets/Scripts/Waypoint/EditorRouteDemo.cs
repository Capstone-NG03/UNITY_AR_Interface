// Editor learning scene: a Unity version of the web prototype's marker view that runs in Play mode
// without a phone. It builds a floor, a "marker" tile, X/Y/Z axis bars and the NavArrow as a child
// of the marker, then plays the six-step demo route.
//
// Controls (Game view): right-drag or left-drag to orbit the camera, scroll to zoom,
// Space play/pause, Left/Right arrow keys previous/next step, Q/E rotate the marker.
//
// Setup: new scene with a Main Camera, add this component to any empty GameObject, press Play.
using UnityEngine;
using UnityEngine.InputSystem;

namespace Waypoint
{
    public class EditorRouteDemo : MonoBehaviour
    {
        [SerializeField] bool showAxes = true;
        [SerializeField] float markerTurnSpeed = 60f;   // degrees per second while Q or E is held

        RouteController route;
        NavArrow arrow;
        Transform marker;
        Camera cam;
        float orbitYaw = 30f, orbitPitch = 35f, orbitDistance = 2.2f;

        void Start()
        {
            cam = Camera.main;
            BuildScene();
            route = new RouteController(DemoRoute.Create());
            route.StepChanged += step => arrow.Show(step.maneuver);
            route.SetStep(0);
        }

        void BuildScene()
        {
            // Floor, slightly below the marker so they do not flicker.
            Block("Floor", null, new Vector3(0, -0.01f, 0), new Vector3(6, 0.01f, 6), new Color(0.35f, 0.37f, 0.36f));

            // The "marker": a black square with a white centre, like the Hiro marker.
            // Its forward direction (+Z, blue axis) plays the role of the marker's top edge.
            marker = new GameObject("Marker (route anchor)").transform;
            Block("Marker border", marker, new Vector3(0, 0, 0), new Vector3(0.8f, 0.01f, 0.8f), Color.black);
            Block("Marker centre", marker, new Vector3(0, 0.002f, 0), new Vector3(0.5f, 0.01f, 0.5f), Color.white);
            Block("Top edge", marker, new Vector3(0, 0.004f, 0.37f), new Vector3(0.8f, 0.01f, 0.06f), new Color(1f, 0.85f, 0.2f));

            if (showAxes)
            {
                // Unity is Y-up and left-handed: X = right (red), Y = up (green), Z = forward (blue).
                Block("X axis (right)", marker, new Vector3(0.5f, 0.02f, 0), new Vector3(1f, 0.015f, 0.015f), Color.red);
                Block("Y axis (up)", marker, new Vector3(0, 0.5f, 0), new Vector3(0.015f, 1f, 0.015f), Color.green);
                Block("Z axis (forward)", marker, new Vector3(0, 0.02f, 0.5f), new Vector3(0.015f, 0.015f, 1f), Color.blue);
            }

            // The arrow is a child of the marker, so it inherits the marker's position and rotation.
            arrow = NavArrow.Create(marker);
            arrow.transform.localPosition = new Vector3(0, 0.01f, 0);
        }

        static void Block(string name, Transform parent, Vector3 localPos, Vector3 scale, Color color)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = name;
            Destroy(b.GetComponent<Collider>());
            b.transform.SetParent(parent, false);
            b.transform.localPosition = localPos;
            b.transform.localScale = scale;
            b.GetComponent<Renderer>().material.color = color;
        }

        void Update()
        {
            route.Tick(Time.deltaTime);

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.spaceKey.wasPressedThisFrame) route.TogglePlay();
                if (kb.rightArrowKey.wasPressedThisFrame) route.Next();
                if (kb.leftArrowKey.wasPressedThisFrame) route.Previous();
                // Rotating the marker turns the arrow with it: the arrow's direction is relative to its parent.
                if (kb.qKey.isPressed) marker.Rotate(0, -markerTurnSpeed * Time.deltaTime, 0);
                if (kb.eKey.isPressed) marker.Rotate(0, markerTurnSpeed * Time.deltaTime, 0);
            }

            var mouse = Mouse.current;
            if (mouse != null && cam)
            {
                bool dragging = mouse.rightButton.isPressed || (mouse.leftButton.isPressed && mouse.position.ReadValue().y > RouteHud.BottomPanelHeight);
                if (dragging)
                {
                    Vector2 d = mouse.delta.ReadValue();
                    orbitYaw += d.x * 0.3f;
                    orbitPitch = Mathf.Clamp(orbitPitch - d.y * 0.3f, 5f, 85f);
                }
                orbitDistance = Mathf.Clamp(orbitDistance - mouse.scroll.ReadValue().y * 0.002f, 0.8f, 6f);
                // Place the camera on a sphere around the marker and look at it.
                Quaternion orbit = Quaternion.Euler(orbitPitch, orbitYaw, 0);
                cam.transform.position = marker.position + orbit * new Vector3(0, 0, -orbitDistance);
                cam.transform.LookAt(marker.position);
            }
        }

        void OnGUI()
        {
            string status = $"Editor demo · marker yaw {marker.eulerAngles.y:0}° · arrow yaw (relative) {arrow.transform.localEulerAngles.y:0}° · drag to orbit, Q/E rotate marker";
            RouteHud.Draw(route, status, showPlay: true);
        }
    }
}
