// On-screen route panel shared by the Editor demo and the AR demo, styled like the web prototype's
// compact phone layout: status at the top, current step with Previous / Next at the bottom.
// Uses Unity's immediate-mode GUI (OnGUI) so it needs no Canvas setup.
using UnityEngine;

namespace Waypoint
{
    public static class RouteHud
    {
        static readonly Color Panel = new(0.06f, 0.13f, 0.1f, 0.85f);
        static Texture2D panelTexture;

        public static void Draw(RouteController route, string status, bool showPlay)
        {
            float s = Mathf.Max(1f, Screen.height / 900f);
            if (!panelTexture) { panelTexture = new Texture2D(1, 1); panelTexture.SetPixel(0, 0, Panel); panelTexture.Apply(); }
            var box = new GUIStyle(GUI.skin.box) { normal = { background = panelTexture } };
            var title = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(26 * s), fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            var text = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(16 * s), wordWrap = true, normal = { textColor = new Color(0.75f, 0.84f, 0.78f) } };
            var statusStyle = new GUIStyle(text) { fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.88f, 0.63f) } };
            var button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(16 * s) };

            // Status at the top.
            GUI.Box(new Rect(10, 10, Screen.width - 20, 44 * s), GUIContent.none, box);
            GUI.Label(new Rect(22, 18, Screen.width - 44, 30 * s), status, statusStyle);

            // Current step at the bottom.
            var step = route.Current;
            float h = 150 * s, y = Screen.height - h - 10;
            GUI.Box(new Rect(10, y, Screen.width - 20, h), GUIContent.none, box);
            GUILayout.BeginArea(new Rect(24, y + 8, Screen.width - 48, h - 16));
            GUILayout.Label(step.title, title);
            string distance = step.maneuver == Maneuver.Arrive ? "" : $"In {step.distanceM:0} m · ";
            GUILayout.Label($"{distance}{step.detail}", text);
            GUILayout.Label($"Step {route.Index + 1} of {route.Steps.Count}", text);
            GUILayout.BeginHorizontal();
            GUI.enabled = route.Index > 0;
            if (GUILayout.Button("← Previous", button, GUILayout.Height(36 * s))) route.Previous();
            GUI.enabled = !route.AtEnd;
            if (GUILayout.Button("Next step →", button, GUILayout.Height(36 * s))) route.Next();
            GUI.enabled = true;
            if (showPlay && GUILayout.Button(route.Playing ? "Pause" : "Play", button, GUILayout.Height(36 * s))) route.TogglePlay();
            if (GUILayout.Button("Reset", button, GUILayout.Height(36 * s))) route.Reset();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // Height of the bottom panel, so taps on it are not treated as taps on the world.
        public static float BottomPanelHeight => 150 * Mathf.Max(1f, Screen.height / 900f) + 20;
    }
}
