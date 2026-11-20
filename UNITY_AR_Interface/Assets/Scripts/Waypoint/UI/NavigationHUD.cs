using System.Linq;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using Waypoint.Localization;
using Waypoint.Logging;
using Waypoint.Navigation;

namespace Waypoint.UI
{
    /// <summary>
    /// Transparent IMGUI overlay over the camera view. It uses the same card layout, wording and #75FFBE
    /// accent as the web prototype (index.html). IMGUI keeps the demo free of prefabs; replace it with a
    /// uGUI canvas when the design settles.
    /// </summary>
    public class NavigationHUD : MonoBehaviour
    {
        [SerializeField] NavigationController nav;
        [SerializeField] CvLocalizationClient cv;
        [SerializeField] MotionSensorProvider sensors;
        [SerializeField] SessionLogger logger;

        static readonly Color Accent = new Color(0.46f, 1f, 0.75f);
        static readonly Color Panel = new Color(0.04f, 0.07f, 0.09f, 0.72f);

        enum Picker { None, Destination, Start, Settings }
        Picker picker;
        Vector2 pickerScroll;
        string urlField;
        string tokenField;
        bool showDetails = true;

        Texture2D panelTex;
        GUIStyle big, title, body, small, button, accentButton, panel;
        float builtForScale = -1f;

        void Awake()
        {
            if (!nav) nav = FindAnyObjectByType<NavigationController>();
            if (!cv) cv = FindAnyObjectByType<CvLocalizationClient>();
            if (!sensors) sensors = FindAnyObjectByType<MotionSensorProvider>();
            if (!logger) logger = FindAnyObjectByType<SessionLogger>();
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }

        void BuildStyles(float s)
        {
            builtForScale = s;
            if (!panelTex)
            {
                panelTex = new Texture2D(1, 1);
                panelTex.SetPixel(0, 0, Panel);
                panelTex.Apply();
            }
            panel = new GUIStyle(GUI.skin.box) { normal = { background = panelTex }, padding = new RectOffset(16, 16, 12, 12) };
            big = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(64 * s), fontStyle = FontStyle.Bold, normal = { textColor = Accent }, alignment = TextAnchor.MiddleCenter };
            title = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(30 * s), fontStyle = FontStyle.Bold, wordWrap = true, normal = { textColor = Color.white } };
            body = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(24 * s), wordWrap = true, normal = { textColor = new Color(0.85f, 0.9f, 0.92f) } };
            small = new GUIStyle(body) { fontSize = Mathf.RoundToInt(20 * s) };
            button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(24 * s), wordWrap = true };
            accentButton = new GUIStyle(button) { fontStyle = FontStyle.Bold, normal = { textColor = Accent }, hover = { textColor = Accent } };
        }

        void OnGUI()
        {
            if (!nav) return;
            float s = Mathf.Min(Screen.width, Screen.height) / 1080f;
            if (!Mathf.Approximately(s, builtForScale)) BuildStyles(s);

            float pad = 16 * s;
            float w = Screen.width - 2 * pad;

            // Instruction card (top).
            float topInset = Screen.height - Screen.safeArea.yMax;   // notch / status bar
            GUILayout.BeginArea(new Rect(pad, pad + topInset, w, Screen.height * 0.5f));
            GUILayout.BeginVertical(panel);
            GUILayout.BeginHorizontal();
            GUILayout.Label(nav.Glyph, big, GUILayout.Width(110 * s), GUILayout.Height(110 * s));
            GUILayout.BeginVertical();
            GUILayout.Label(nav.Instruction, title);
            var leg = nav.CurrentLeg;
            if (leg != null && nav.State != NavigationController.NavState.Arrived)
                GUILayout.Label($"{nav.RemainingM:F0} m to {nav.Graph.Label(leg.To)}   ·   step {nav.LegIndex + 1} of {nav.Route.Count}", body);
            else if (nav.Destination != null)
                GUILayout.Label($"Destination: {nav.Graph?.Label(nav.Destination)}", body);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(nav.Message)) GUILayout.Label(nav.Message, small);

            if (showDetails) DrawStatus();
            GUILayout.EndVertical();
            GUILayout.EndArea();

            if (picker != Picker.None) DrawPicker(s, pad, w);
            DrawButtons(s, pad, w);
        }

        void DrawStatus()
        {
            string where = nav.CurrentNode != null ? nav.Graph.Label(nav.CurrentNode) : "unknown";
            GUILayout.Label($"Position: {where}   ·   {nav.State}", small);

            if (cv)
            {
                var r = cv.LastResult;
                string last = r == null ? "no result yet"
                    : $"{r.status} {(string.IsNullOrEmpty(r.location_id) ? r.best_guess : r.location_id)} ({r.confidence:F2}, {r.roundTripMs:F0} ms)";
                string busy = cv.Busy ? "  · sending…" : "";
                GUILayout.Label($"Camera fix: {cv.ServerMessage}{busy}\nLast: {last}", small);
                if (Application.isEditor && cv.ActiveFrames is FileFrameSource f && f.CurrentTruth != null)
                    GUILayout.Label($"Test photo shows: {f.CurrentTruth}", small);
            }

            string compass = sensors && sensors.TiltCompensatedHeading >= 0
                ? $"{sensors.TiltCompensatedHeading:F0}° {sensors.TiltCompassDirection}"
                : "unavailable";
            GUILayout.Label($"AR: {ARSession.state}   ·   Compass: {compass}   ·   North offset: {nav.YawOffsetDeg:F0}° ({nav.HeadingSource})", small);
            if (sensors) GUILayout.Label($"Motion: {sensors.MotionInterpretation}", small);
            if (logger && logger.FilePath != null) GUILayout.Label($"Log: {System.IO.Path.GetFileName(logger.FilePath)}", small);
        }

        void DrawButtons(float s, float pad, float w)
        {
            float h = 120 * s;
            float bottomInset = Screen.safeArea.yMin;   // Screen.safeArea is measured from the bottom
            float top = Screen.height - bottomInset - pad - 2 * h - pad / 2;
            GUILayout.BeginArea(new Rect(pad, top, w, 2 * h + pad / 2));

            GUILayout.BeginHorizontal();
            GUI.enabled = cv && !cv.Busy;
            if (GUILayout.Button("Where am I?", accentButton, GUILayout.Height(h))) nav.RequestFix();
            GUI.enabled = true;
            string dest = nav.Destination != null ? nav.Graph.Label(nav.Destination) : "choose";
            if (GUILayout.Button($"To: {dest}", button, GUILayout.Height(h))) Toggle(Picker.Destination);
            GUI.enabled = nav.CurrentLeg != null && nav.State != NavigationController.NavState.Arrived;
            if (GUILayout.Button("Confirm here", button, GUILayout.Height(h))) nav.ConfirmNextNode();
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.Space(pad / 2);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("I'm at…", button, GUILayout.Height(h))) Toggle(Picker.Start);
            if (GUILayout.Button(showDetails ? "Hide details" : "Details", button, GUILayout.Height(h))) showDetails = !showDetails;
            if (GUILayout.Button("Server", button, GUILayout.Height(h))) Toggle(Picker.Settings);
            if (GUILayout.Button("Reset", button, GUILayout.Height(h))) { nav.ResetNavigation(); picker = Picker.None; }
            GUILayout.EndHorizontal();

            GUILayout.EndArea();
        }

        void DrawPicker(float s, float pad, float w)
        {
            float height = Screen.height * 0.42f;
            float top = Screen.height * 0.5f - height * 0.35f;
            GUILayout.BeginArea(new Rect(pad, top, w, height), panel);

            if (picker == Picker.Settings)
            {
                GUILayout.Label("CV server address (from the laptop running cv-server/server.py)", body);
                urlField = GUILayout.TextField(urlField ?? cv.ServerUrl, button, GUILayout.Height(90 * s));
                GUILayout.Label("Token (only if the server was started with --token)", small);
                tokenField = GUILayout.TextField(tokenField ?? cv.Token, button, GUILayout.Height(80 * s));
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Save and test", accentButton, GUILayout.Height(100 * s)))
                {
                    cv.ServerUrl = urlField;
                    cv.Token = tokenField;
                    cv.CheckServer();
                }
                if (GUILayout.Button("Close", button, GUILayout.Height(100 * s))) picker = Picker.None;
                GUILayout.EndHorizontal();
                GUILayout.Label(cv.ServerMessage, small);
            }
            else
            {
                GUILayout.Label(picker == Picker.Destination ? "Where do you want to go?" : "Where are you now? (use when the camera can't tell)", body);
                pickerScroll = GUILayout.BeginScrollView(pickerScroll);
                foreach (var node in nav.Graph.Nodes.OrderBy(n => n.label))
                {
                    if (GUILayout.Button(node.label, button, GUILayout.Height(90 * s)))
                    {
                        if (picker == Picker.Destination) nav.SetDestination(node.id);
                        else nav.SetStartManually(node.id);
                        picker = Picker.None;
                    }
                }
                GUILayout.EndScrollView();
                if (GUILayout.Button("Close", button, GUILayout.Height(90 * s))) picker = Picker.None;
            }
            GUILayout.EndArea();
        }

        void Toggle(Picker p)
        {
            picker = picker == p ? Picker.None : p;
            urlField = null;
            tokenField = null;
        }

        void OnDestroy()
        {
            if (panelTex) Destroy(panelTex);
        }
    }
}
