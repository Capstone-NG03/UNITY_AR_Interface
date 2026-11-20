using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Waypoint.Localization;

namespace Waypoint.Navigation
{
    /// <summary>
    /// Combines the three subsystems:
    ///   - CV (CvLocalizationClient) says which graph node you are standing at: the absolute fix.
    ///   - The compass (MotionSensorProvider) is sampled for ~1.5 s at each fix to line the AR world up
    ///     with magnetic north (yawOffset). AR yaw is much steadier indoors than the magnetometer, so the
    ///     compass is not used between fixes.
    ///   - AR Foundation tracks how far you have walked since the fix and keeps the arrow on the floor.
    /// Near the end of each leg it asks CV again, which corrects AR drift.
    /// </summary>
    public class NavigationController : MonoBehaviour
    {
        public enum NavState { Unlocalized, Localized, Navigating, Approaching, Arrived, TrackingLost }

        [SerializeField] Camera arCamera;
        [SerializeField] ARRaycastManager raycastManager;
        [SerializeField] CvLocalizationClient cv;
        [SerializeField] MotionSensorProvider sensors;

        [Header("Tuning")]
        [SerializeField] float headingSampleSeconds = 1.5f;
        [SerializeField] float arrowAheadM = 1.5f;
        [Tooltip("Length of the floor arrow in metres (NavArrow's default is 0.5).")]
        [SerializeField] float arrowLengthM = 0.75f;
        [SerializeField] float leapfrogWithinM = 1f;
        [SerializeField] float approachRadiusM = 2f;
        [SerializeField] float assumedCameraHeightM = 1.4f;
        [Tooltip("Ask the CV server automatically when you get close to the next node.")]
        [SerializeField] bool autoFixNearNode = true;
        [Tooltip("If CV can't confirm the next node, advance once AR says you've walked the full leg.")]
        [SerializeField] bool advanceWithoutCv = true;

        public RouteGraph Graph { get; private set; }
        public NavState State { get; private set; } = NavState.Unlocalized;
        public string CurrentNode { get; private set; }
        public string Destination { get; private set; }
        public IReadOnlyList<Leg> Route => route;
        public int LegIndex { get; private set; }
        public Leg CurrentLeg => route != null && LegIndex < route.Count ? route[LegIndex] : null;
        public float RemainingM { get; private set; }
        public string Instruction { get; private set; } = "Point the camera around you and tap Where am I?";
        public string Glyph { get; private set; } = "?";
        public string Message { get; private set; } = "";
        public float YawOffsetDeg { get; private set; }
        public string HeadingSource { get; private set; } = "none";
        public bool Calibrating { get; private set; }
        public string LastEvent { get; private set; } = "";
        public ARAnchor ArrowAnchor => arrowAnchor;

        /// <summary>
        /// The current route as Waypoint's RouteController (one RouteStep per leg, plus a final arrival step),
        /// kept in step with the live navigation. Listen to its StepChanged event, as the Editor demo does,
        /// to drive other outputs such as spoken instructions or the glasses.
        /// </summary>
        public RouteController Steps { get; private set; }

        /// <summary>Raised for things worth a line in the log: fixes, leg changes, tracking loss.</summary>
        public event Action<string> OnEvent;

        static readonly List<ARRaycastHit> Hits = new();

        List<Leg> route;
        GameObject arrow;        // the route anchor: carries the ARAnchor, faces the walking direction
        NavArrow navArrow;       // Waypoint's arrow, a child of the anchor
        ARAnchor arrowAnchor;
        bool haveAnchorManager;
        Vector3 fixPos;
        float? floorY;
        NavState stateBeforeLoss;
        bool approachFixDone;

        void Awake()
        {
            if (!arCamera) arCamera = Camera.main;
            if (!raycastManager) raycastManager = FindAnyObjectByType<ARRaycastManager>();
            if (!cv) cv = FindAnyObjectByType<CvLocalizationClient>();
            if (!sensors) sensors = FindAnyObjectByType<MotionSensorProvider>();
            haveAnchorManager = FindAnyObjectByType<ARAnchorManager>() != null;
            try
            {
                Graph = RouteGraph.LoadDefault();
                var problems = Graph.Validate();
                if (problems.Count > 0) Message = "Route map problem: " + problems[0];
                else if (!Graph.AllMeasured) Message = "Route map is a draft: distances and bearings not measured yet";
            }
            catch (Exception e)
            {
                Message = "Could not load the route map: " + e.Message;
                Debug.LogException(e);
            }
        }

        void OnEnable() { if (cv) cv.OnFixFinished += HandleFix; }
        void OnDisable() { if (cv) cv.OnFixFinished -= HandleFix; }

        void Update()
        {
            // None / Unsupported mean there is no AR session to lose (desktop play mode without XR,
            // or a scene whose session has not started), so they must not block navigation.
            bool tracking = ARSession.state == ARSessionState.SessionTracking
                         || ARSession.state == ARSessionState.Unsupported
                         || ARSession.state == ARSessionState.None;

            if (!tracking && (State == NavState.Navigating || State == NavState.Approaching))
            {
                stateBeforeLoss = State;
                State = NavState.TrackingLost;
                if (arrow) arrow.SetActive(false);
                Message = "AR tracking lost: move the phone slowly and point it at textured surfaces";
                Emit("tracking lost");
            }
            else if (tracking && State == NavState.TrackingLost)
            {
                State = stateBeforeLoss;
                if (arrow) arrow.SetActive(true);
                Message = "Tracking back: checking where you are";
                Emit("tracking recovered");
                if (cv && cv.Server == CvLocalizationClient.ServerState.Reachable) cv.RequestFix();
            }

            if (State == NavState.Navigating || State == NavState.Approaching) UpdateProgress();
        }

        // ---- Commands from the HUD ----

        public void RequestFix()
        {
            if (cv && cv.RequestFix()) Message = "Looking around ...";
        }

        public void SetDestination(string id)
        {
            if (Graph == null || !Graph.HasNode(id)) return;
            Destination = id;
            Emit($"destination {id}");
            if (CurrentNode != null) StartRoute();
            else Instruction = $"Going to {Graph.Label(id)}. Tap Where am I? to find your start.";
        }

        /// <summary>Demo fallback when CV can't recognise the start: the user says where they are.</summary>
        public void SetStartManually(string id)
        {
            if (Graph == null || !Graph.HasNode(id)) return;
            SetPosition(id, "manual");
            if (Destination != null) StartRoute();
        }

        /// <summary>"Confirm here": the user says they've reached the next node.</summary>
        public void ConfirmNextNode()
        {
            var leg = CurrentLeg;
            // Works in every route state, including TrackingLost: it is the manual override.
            if (leg != null && State != NavState.Arrived && State != NavState.Unlocalized && State != NavState.Localized)
                ArriveAtNode(leg.To, "manual", recalibrate: true);
        }

        public void ResetNavigation()
        {
            RemoveArrow();
            route = null;
            Steps = null;
            LegIndex = 0;
            CurrentNode = null;
            Destination = null;
            HeadingSource = "none";
            State = NavState.Unlocalized;
            Glyph = "?";
            Instruction = "Point the camera around you and tap Where am I?";
            Message = "";
            Emit("reset");
        }

        // ---- CV results ----

        void HandleFix(FixOutcome o)
        {
            if (!o.Confirmed)
            {
                if (State == NavState.Approaching) approachFixDone = true;
                Message = o.Error != null
                    ? "Camera fix failed: " + o.Error
                    : $"Not sure where you are (best guess {Graph?.Label(o.LocationId) ?? o.LocationId}, {o.Last?.status})";
                Emit($"fix unconfirmed {o.LocationId}");
                return;
            }

            string id = o.LocationId;
            if (Graph == null || !Graph.HasNode(id))
            {
                if (State == NavState.Approaching) approachFixDone = true;
                Message = $"Recognised {id}, but it is not on the route map";
                return;
            }

            switch (State)
            {
                case NavState.Unlocalized:
                case NavState.Localized:
                case NavState.Arrived:
                    SetPosition(id, "camera");
                    if (Destination != null) StartRoute();
                    break;

                default:
                    var leg = CurrentLeg;
                    if (leg == null) break;
                    if (id == leg.To)
                    {
                        ArriveAtNode(id, "camera", recalibrate: true);
                    }
                    else if (id == leg.From)
                    {
                        // The camera says we have not left the start yet: count distance from here again
                        // and drop back from "approaching" to "navigating".
                        fixPos = Flat(arCamera.transform.position);
                        State = NavState.Navigating;
                        approachFixDone = false;
                        Message = $"Still at {Graph.Label(id)}";
                        StartCoroutine(CalibrateHeading());
                        Emit($"refix {id}");
                    }
                    else if (Graph.AreAdjacent(id, leg.From) || Graph.AreAdjacent(id, leg.To) || route.Exists(l => l.To == id))
                    {
                        SetPosition(id, "camera");
                        Message = $"Recognised {Graph.Label(id)}: rerouting";
                        StartRoute();
                    }
                    else
                    {
                        // Far from where AR says we are: more likely a wrong CV match than a teleport.
                        // The camera check is finished, so walking the full leg may still move us on.
                        if (State == NavState.Approaching) approachFixDone = true;
                        Message = $"Camera says {Graph.Label(id)}, which is not near the route. Ignored.";
                        Emit($"fix rejected {id}");
                    }
                    break;
            }
        }

        // ---- Route handling ----

        void SetPosition(string id, string source)
        {
            CurrentNode = id;
            fixPos = Flat(arCamera.transform.position);
            State = NavState.Localized;
            RemoveArrow();
            Instruction = $"You are at {Graph.Label(id)}. Choose a destination.";
            Message = source == "camera" ? $"Recognised {Graph.Label(id)}" : $"Start set to {Graph.Label(id)}";
            Emit($"fix {id} via {source}");
            StartCoroutine(CalibrateHeading());
        }

        void StartRoute()
        {
            route = Graph.ShortestPath(CurrentNode, Destination);
            LegIndex = 0;
            if (route == null)
            {
                State = NavState.Localized;
                Instruction = $"No route from {Graph.Label(CurrentNode)} to {Graph.Label(Destination)}";
                return;
            }
            if (route.Count == 0)
            {
                Arrive();
                return;
            }
            Steps = BuildSteps(route);
            Emit($"route {CurrentNode} -> {Destination}, {route.Count} legs");
            BeginLeg(null);
        }

        // One RouteStep per leg plus a final arrival step, so Waypoint's RouteController (and anything
        // listening to its StepChanged) follows the live route instead of the six hard-coded demo steps.
        RouteController BuildSteps(List<Leg> legs)
        {
            var steps = new List<RouteStep>();
            for (int i = 0; i < legs.Count; i++)
            {
                var leg = legs[i];
                var turn = i == 0 ? TurnKind.Straight : RouteGraph.ClassifyTurn(legs[i - 1].BearingDeg, leg.BearingDeg);
                var maneuver = turn == TurnKind.Left ? Maneuver.Left : turn == TurnKind.Right ? Maneuver.Right : Maneuver.Straight;
                string title = turn switch
                {
                    TurnKind.Left => "Turn left",
                    TurnKind.Right => "Turn right",
                    TurnKind.UTurn => "Turn around",
                    _ => "Continue straight"
                };
                steps.Add(new RouteStep(Graph.Label(leg.To), maneuver, title, leg.Instruction, leg.DistanceM,
                                        $"{title}. {leg.Instruction}. About {leg.DistanceM:0} metres."));
            }
            string dest = Graph.Label(Destination);
            steps.Add(new RouteStep(dest, Maneuver.Arrive, "You have arrived", dest, 0, $"You have arrived at {dest}."));
            return new RouteController(steps);
        }

        void BeginLeg(float? previousBearing)
        {
            var leg = CurrentLeg;
            State = NavState.Navigating;
            approachFixDone = false;
            RemainingM = leg.DistanceM;

            var turn = previousBearing.HasValue ? RouteGraph.ClassifyTurn(previousBearing.Value, leg.BearingDeg) : TurnKind.Straight;
            Glyph = RouteGraph.Glyph(turn);
            string prefix = turn switch
            {
                TurnKind.Left => "Turn left. ",
                TurnKind.Right => "Turn right. ",
                TurnKind.UTurn => "Turn around. ",
                _ => ""
            };
            Instruction = prefix + leg.Instruction;

            if (HeadingSource == "none")
            {
                // No compass reading: assume the user is facing the way the first leg goes.
                YawOffsetDeg = CameraYaw() - leg.BearingDeg;
                HeadingSource = "assumed facing route";
            }
            Steps?.SetStep(LegIndex);
            Emit($"leg {LegIndex + 1}/{route.Count} {leg.From} -> {leg.To}");
            RefreshArrow();
        }

        void ArriveAtNode(string id, string source, bool recalibrate)
        {
            var finished = CurrentLeg;
            CurrentNode = id;
            fixPos = Flat(arCamera.transform.position);
            Message = source == "dead reckoning"
                ? $"Reached {Graph.Label(id)} (estimated from walked distance)"
                : $"Reached {Graph.Label(id)}";
            Emit($"arrived {id} via {source}");
            LegIndex++;
            if (recalibrate) StartCoroutine(CalibrateHeading());
            if (LegIndex >= route.Count) Arrive();
            else BeginLeg(finished?.BearingDeg);
        }

        void Arrive()
        {
            State = NavState.Arrived;
            Glyph = RouteGraph.Glyph(TurnKind.Arrive);
            Instruction = $"You have arrived at {Graph.Label(Destination)}";
            RemainingM = 0f;
            Steps?.SetStep(int.MaxValue);   // clamps to the arrival step
            // Show NavArrow's arrival disc on the floor just ahead of the user.
            Vector3 ahead = Vector3.ProjectOnPlane(arCamera.transform.forward, Vector3.up);
            if (ahead.sqrMagnitude < 1e-4f) ahead = Vector3.forward;
            PlaceArrow(ahead.normalized, Flat(arCamera.transform.position) + ahead.normalized * arrowAheadM, Maneuver.Arrive);
            Emit($"arrived at destination {Destination}");
        }

        void UpdateProgress()
        {
            var leg = CurrentLeg;
            if (leg == null) return;
            Vector3 cam = Flat(arCamera.transform.position);
            Vector3 dir = LegDirection(leg);
            float progress = Vector3.Dot(cam - fixPos, dir);
            float remaining = leg.DistanceM - progress;
            RemainingM = Mathf.Max(0f, remaining);

            // Keep the arrow a step ahead while walking down the corridor.
            if (arrow && !Calibrating && remaining > approachRadiusM + arrowAheadM
                && Vector3.Distance(cam, Flat(arrow.transform.position)) < leapfrogWithinM)
            {
                PlaceArrow(dir, cam + dir * arrowAheadM * 2f);
            }

            if (State == NavState.Navigating && remaining <= approachRadiusM)
            {
                State = NavState.Approaching;
                Message = $"{Graph.Label(leg.To)} should be close: checking with the camera";
                Emit($"approaching {leg.To}");
                if (autoFixNearNode && cv && cv.Server == CvLocalizationClient.ServerState.Reachable) cv.RequestFix();
                else approachFixDone = true;
            }

            if (State == NavState.Approaching && advanceWithoutCv && remaining <= 0f
                && (!cv || !cv.Busy) && approachFixDone)
            {
                ArriveAtNode(leg.To, "dead reckoning", recalibrate: false);
            }
        }

        // Samples (camera yaw - compass heading) on the circle, so the AR world can be turned to magnetic north.
        IEnumerator CalibrateHeading()
        {
            if (Calibrating) yield break;
            Calibrating = true;
            float sumSin = 0f, sumCos = 0f;
            int samples = 0;
            float end = Time.time + headingSampleSeconds;
            while (Time.time < end)
            {
                if (sensors && sensors.TiltCompensatedHeading >= 0f)
                {
                    float delta = (CameraYaw() - sensors.TiltCompensatedHeading) * Mathf.Deg2Rad;
                    sumSin += Mathf.Sin(delta);
                    sumCos += Mathf.Cos(delta);
                    samples++;
                }
                yield return null;
            }

            if (samples >= 5)
            {
                YawOffsetDeg = Mathf.Atan2(sumSin, sumCos) * Mathf.Rad2Deg;
                HeadingSource = "compass";
                Emit($"heading offset {YawOffsetDeg:F1} from {samples} samples");
            }
            Calibrating = false;
            RefreshArrow();
        }

        // ---- Arrow ----

        Vector3 LegDirection(Leg leg) => Quaternion.Euler(0f, leg.BearingDeg + YawOffsetDeg, 0f) * Vector3.forward;

        void RefreshArrow()
        {
            var leg = CurrentLeg;
            if (leg == null || Calibrating || (State != NavState.Navigating && State != NavState.Approaching)) return;
            Vector3 dir = LegDirection(leg);
            PlaceArrow(dir, Flat(arCamera.transform.position) + dir * arrowAheadM);
        }

        // The anchor faces the walking direction, so NavArrow only has to point "straight" (its Show(Straight)
        // is local yaw 0). The turn itself is shown by the HUD glyph and the route step.
        void PlaceArrow(Vector3 dir, Vector3 flatPosition, Maneuver maneuver = Maneuver.Straight)
        {
            RemoveArrow();
            flatPosition.y = FloorHeight(flatPosition);
            arrow = new GameObject("Route anchor");
            arrow.transform.SetPositionAndRotation(flatPosition, Quaternion.LookRotation(dir, Vector3.up));
            // The anchor keeps the arrow fixed as tracking refines. It is skipped in the Editor: XR Simulation's
            // anchor provider throws an assertion inside AR Foundation when anchors are replaced, and the
            // simulated world does not drift anyway.
            if (haveAnchorManager && !Application.isEditor && ARSession.state == ARSessionState.SessionTracking)
                arrowAnchor = arrow.AddComponent<ARAnchor>();
            navArrow = NavArrow.Create(arrow.transform, arrowLengthM);
            navArrow.Show(maneuver);
        }

        void RemoveArrow()
        {
            if (arrow)
            {
                // Destroy only takes effect at the end of the frame. Deactivating first runs ARAnchor.OnDisable
                // now, so the old anchor is unregistered before a new one is created in the same frame.
                arrow.SetActive(false);
                Destroy(arrow);
            }
            arrow = null;
            navArrow = null;
            arrowAnchor = null;
        }

        float FloorHeight(Vector3 at)
        {
            Vector3 cam = arCamera.transform.position;
            if (raycastManager && raycastManager.Raycast(new Ray(new Vector3(at.x, cam.y + 0.2f, at.z), Vector3.down),
                                                         Hits, TrackableType.PlaneWithinPolygon))
            {
                foreach (var hit in Hits)
                {
                    if (hit.trackable is ARPlane plane && plane.alignment == PlaneAlignment.HorizontalUp
                        && hit.pose.position.y < cam.y - 0.5f)
                    {
                        floorY = hit.pose.position.y;
                        return floorY.Value;
                    }
                }
            }
            return floorY ?? cam.y - assumedCameraHeightM;
        }

        // ---- Helpers ----

        float CameraYaw()
        {
            Vector3 f = Vector3.ProjectOnPlane(arCamera.transform.forward, Vector3.up);
            return f.sqrMagnitude < 1e-4f ? arCamera.transform.eulerAngles.y : Quaternion.LookRotation(f).eulerAngles.y;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void Emit(string evt)
        {
            LastEvent = evt;
            OnEvent?.Invoke(evt);
            Debug.Log("[Navigation] " + evt);
        }
    }
}
