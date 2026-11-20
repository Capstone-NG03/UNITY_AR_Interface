using System;

namespace Waypoint.Localization
{
    /// <summary>
    /// One /localize response from cv-server/server.py (orb_core.recognize plus t and received).
    /// Field names match the JSON keys so JsonUtility can fill them.
    /// </summary>
    [Serializable]
    public class LocalizationResult
    {
        public string location_id;   // null/empty when status is LOST
        public string best_guess;
        public float confidence;     // 0-1
        public string level;         // HIGH, MEDIUM or LOW
        public string status;        // OK, AMBIGUOUS or LOST
        public int inliers;
        public int good_matches;
        public float top2_gap;
        public string second_best;
        public float ms;             // server processing time
        public double t;             // phone timestamp echoed back (seconds)

        // Filled in by the client, not the server.
        [NonSerialized] public float roundTripMs;
        [NonSerialized] public string frameLabel;   // e.g. the test photo name in the Editor

        public bool IsOk => status == "OK" && !string.IsNullOrEmpty(location_id);
    }

    /// <summary>Outcome of one "Where am I?" request, which may send several frames.</summary>
    public class FixOutcome
    {
        public bool Confirmed;          // the same OK place came back on enough consecutive frames
        public string LocationId;       // confirmed place, or the last best guess if not confirmed
        public LocalizationResult Last;
        public int FramesSent;
        public string Error;            // network or camera problem, if any
    }

    [Serializable]
    public class PingResponse
    {
        public bool ok;
        public string[] places;
    }
}
