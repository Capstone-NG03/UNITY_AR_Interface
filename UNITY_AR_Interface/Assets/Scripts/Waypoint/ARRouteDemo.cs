// AR version of the route demo: tap the floor to place a route anchor, and the NavArrow sits on it.
// This replaces the web prototype's printed Hiro marker: the anchor's forward direction is the
// direction the camera faced when you tapped, and the arrow turns relative to it for each step.
//
// Setup: add this component to the XR Origin, which also needs ARPlaneManager and ARRaycastManager.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Waypoint
{
    public class ARRouteDemo : MonoBehaviour
    {
        [SerializeField] ARRaycastManager raycastManager;
        [SerializeField] Camera arCamera;

        static readonly List<ARRaycastHit> Hits = new();
        RouteController route;
        NavArrow arrow;
        GameObject routeAnchor;

        void Awake()
        {
            if (!raycastManager) raycastManager = GetComponent<ARRaycastManager>();
            if (!arCamera) arCamera = Camera.main;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            route = new RouteController(DemoRoute.Create());
            route.StepChanged += step => { if (arrow) arrow.Show(step.maneuver); };
        }

        void Update()
        {
            route.Tick(Time.deltaTime);

            Vector2 pos;
            var touch = Touchscreen.current?.primaryTouch;
            if (touch != null && touch.press.wasPressedThisFrame) pos = touch.position.ReadValue();
            else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) pos = Mouse.current.position.ReadValue(); // XR Simulation
            else return;
            if (pos.y < RouteHud.BottomPanelHeight) return;   // tap was on the step panel (input y is measured from the bottom)

            if (!raycastManager.Raycast(pos, Hits, TrackableType.PlaneWithinPolygon)) return;
            foreach (var hit in Hits)
                if (hit.trackable is ARPlane plane && plane.alignment == PlaneAlignment.HorizontalUp) { Place(hit.pose); return; }
        }

        void Place(Pose floorPose)
        {
            if (routeAnchor) Destroy(routeAnchor);
            // "Straight ahead" is the camera's forward direction, flattened onto the floor.
            Vector3 forward = Vector3.ProjectOnPlane(arCamera.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            routeAnchor = new GameObject("Route anchor");
            routeAnchor.transform.SetPositionAndRotation(floorPose.position, Quaternion.LookRotation(forward.normalized, Vector3.up));
            routeAnchor.AddComponent<ARAnchor>();   // keeps it fixed to this spot in the room
            arrow = NavArrow.Create(routeAnchor.transform);
            arrow.Show(route.Current.maneuver);
        }

        void OnGUI()
        {
            string status = ARSession.state == ARSessionState.SessionTracking
                ? (routeAnchor ? "Tracking · arrow anchored" : "Tracking · tap the floor to place the arrow")
                : $"{ARSession.state} · {ARSession.notTrackingReason}";
            RouteHud.Draw(route, status, showPlay: false);
        }
    }
}
