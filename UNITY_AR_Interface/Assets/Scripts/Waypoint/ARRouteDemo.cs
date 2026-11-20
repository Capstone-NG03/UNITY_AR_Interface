// AR navigation demo. This used to be "tap the floor to place the arrow, then press Next step".
// It now runs the real pieces, so the existing ARRouteDemo scene needs no changes:
//   - CvLocalizationClient   asks the CV server (cv-server/) which place the camera sees
//   - MotionSensorProvider   gives a tilt-compensated compass heading to line the AR world up with north
//   - NavigationController   shortest route over Resources/eng1_graph.json, NavArrow on an ARAnchor,
//                            distance walked from AR tracking, and a fresh camera fix near each place
//   - NavigationHUD          buttons and status over the camera view
//   - SessionLogger          one CSV of AR pose, sensors, CV results and navigation events
// The old six-step DemoRoute is still used by EditorRouteDemo.
//
// Setup (as before): this component sits on the XR Origin, which also needs ARPlaneManager and
// ARRaycastManager. The ARAnchorManager that anchors need is added here if the scene lacks one.
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using Waypoint.Localization;
using Waypoint.Logging;
using Waypoint.Navigation;
using Waypoint.UI;

namespace Waypoint
{
    public class ARRouteDemo : MonoBehaviour
    {
        [SerializeField] ARRaycastManager raycastManager;
        [SerializeField] Camera arCamera;
        [Tooltip("Write nav_<time>.csv to the app's data folder.")]
        [SerializeField] bool logSession = true;

        public NavigationController Navigation { get; private set; }

        void Awake()
        {
            if (!raycastManager) raycastManager = GetComponent<ARRaycastManager>();
            if (!arCamera) arCamera = Camera.main;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            // Anchors only work with an ARAnchorManager in the scene.
            if (!GetComponent<ARAnchorManager>()) gameObject.AddComponent<ARAnchorManager>();

            // Order matters: each component finds the ones before it in its own Awake.
            var go = new GameObject("NavigationSystem");
            go.AddComponent<MotionSensorProvider>();
            go.AddComponent<ArCameraFrameSource>();
            go.AddComponent<FileFrameSource>();      // used instead of the camera in the Editor
            go.AddComponent<CvLocalizationClient>();
            Navigation = go.AddComponent<NavigationController>();
            if (logSession) go.AddComponent<SessionLogger>();
            go.AddComponent<NavigationHUD>();
        }
    }
}
