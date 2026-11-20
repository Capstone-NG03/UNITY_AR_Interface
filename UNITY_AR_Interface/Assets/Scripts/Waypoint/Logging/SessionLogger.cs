using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using Waypoint.Localization;
using Waypoint.Navigation;

namespace Waypoint.Logging
{
    /// <summary>
    /// One CSV per session, at persistentDataPath/nav_yyyyMMdd_HHmmss.csv, combining:
    ///   - AR pose and tracking (the same columns as unity-ar-test/ARFeatureTest.cs),
    ///   - sensor readings (MotionSensorProvider),
    ///   - CV results (cv_new = 1 on the row where a new result arrived),
    ///   - navigation state and events.
    /// This gives the report one time-aligned record for comparing the three subsystems.
    /// </summary>
    public class SessionLogger : MonoBehaviour
    {
        [SerializeField] float intervalSeconds = 0.2f;
        [SerializeField] Camera arCamera;
        [SerializeField] ARPlaneManager planeManager;
        [SerializeField] MotionSensorProvider sensors;
        [SerializeField] CvLocalizationClient cv;
        [SerializeField] NavigationController nav;

        public string FilePath { get; private set; }

        StreamWriter log;
        float start, next;
        LocalizationResult pendingCv;
        readonly StringBuilder pendingEvents = new();

        void Awake()
        {
            if (!arCamera) arCamera = Camera.main;
            if (!planeManager) planeManager = FindAnyObjectByType<ARPlaneManager>();
            if (!sensors) sensors = FindAnyObjectByType<MotionSensorProvider>();
            if (!cv) cv = FindAnyObjectByType<CvLocalizationClient>();
            if (!nav) nav = FindAnyObjectByType<NavigationController>();
        }

        void OnEnable()
        {
            if (cv) cv.OnResult += OnCvResult;
            if (nav) nav.OnEvent += OnNavEvent;
        }

        void OnDisable()
        {
            if (cv) cv.OnResult -= OnCvResult;
            if (nav) nav.OnEvent -= OnNavEvent;
        }

        void Start()
        {
            start = Time.realtimeSinceStartup;
            FilePath = Path.Combine(Application.persistentDataPath, $"nav_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
            try
            {
                log = new StreamWriter(FilePath, false, Encoding.UTF8);
                log.WriteLine(string.Join(",",
                    "elapsed_s", "utc", "session_state", "not_tracking_reason",
                    "cam_x", "cam_y", "cam_z", "cam_yaw_deg", "planes", "horizontal_planes", "anchor_state",
                    "heading_tilt_deg", "heading_flat_deg", "movement", "turn", "pressure_hpa",
                    "cv_new", "cv_frame", "cv_location", "cv_best_guess", "cv_status", "cv_confidence", "cv_inliers",
                    "cv_server_ms", "cv_round_trip_ms",
                    "nav_state", "current_node", "next_node", "destination", "remaining_m", "yaw_offset_deg",
                    "heading_source", "event"));
            }
            catch (Exception e)
            {
                Debug.LogError("Could not open the session log: " + e.Message);
                log = null;
                FilePath = null;
            }
        }

        void OnCvResult(LocalizationResult r) => pendingCv = r;

        void OnNavEvent(string evt)
        {
            if (pendingEvents.Length > 0) pendingEvents.Append(" | ");
            pendingEvents.Append(evt);
        }

        void Update()
        {
            if (log == null) return;
            float t = Time.realtimeSinceStartup - start;
            if (t < next) return;
            next = t + intervalSeconds;

            Transform cam = arCamera ? arCamera.transform : null;
            Vector3 p = cam ? cam.position : Vector3.zero;
            var r = pendingCv ?? (cv ? cv.LastResult : null);
            var leg = nav ? nav.CurrentLeg : null;

            log.WriteLine(string.Join(",",
                F(t), DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
                ARSession.state, ARSession.notTrackingReason,
                F(p.x), F(p.y), F(p.z), F(cam ? cam.eulerAngles.y : 0f),
                planeManager ? planeManager.trackables.count : 0, HorizontalPlanes(),
                nav && nav.ArrowAnchor ? (nav.ArrowAnchor.enabled ? nav.ArrowAnchor.trackingState.ToString() : "failed") : "none",
                F(sensors ? sensors.TiltCompensatedHeading : -1f), F(sensors ? sensors.HeadingDegrees : -1f),
                Clean(sensors ? sensors.MovementStatus : ""), Clean(sensors ? sensors.TurnDirection : ""),
                F(sensors ? sensors.Pressure : -1f),
                pendingCv != null ? 1 : 0, Clean(r?.frameLabel), Clean(r?.location_id), Clean(r?.best_guess), Clean(r?.status),
                F(r?.confidence ?? 0f), r?.inliers ?? 0, F(r?.ms ?? 0f), F(r?.roundTripMs ?? 0f),
                nav ? nav.State.ToString() : "", Clean(nav ? nav.CurrentNode : null), Clean(leg?.To),
                Clean(nav ? nav.Destination : null), F(nav ? nav.RemainingM : 0f), F(nav ? nav.YawOffsetDeg : 0f),
                Clean(nav ? nav.HeadingSource : null), Clean(pendingEvents.ToString())));

            pendingCv = null;
            pendingEvents.Clear();
            if (Time.frameCount % 30 == 0) log.Flush();
        }

        int HorizontalPlanes()
        {
            if (!planeManager) return 0;
            int n = 0;
            foreach (var plane in planeManager.trackables)
                if (plane.alignment == UnityEngine.XR.ARSubsystems.PlaneAlignment.HorizontalUp) n++;
            return n;
        }

        static string F(float v) => v.ToString("F3", CultureInfo.InvariantCulture);
        static string Clean(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace(',', ';').Replace('\n', ' ');

        void OnApplicationPause(bool paused) { if (paused) log?.Flush(); }

        void OnDestroy()
        {
            log?.Flush();
            log?.Dispose();
            log = null;
        }
    }
}
