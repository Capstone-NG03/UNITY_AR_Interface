// Route data and step logic for the Waypoint demo. Plain C# with no Unity scene objects,
// so the same route logic can drive the Editor demo, the AR view and (later) the glasses.
using System;
using System.Collections.Generic;

namespace Waypoint
{
    public enum Maneuver { Straight, Left, Right, Arrive }

    [Serializable]
    public class RouteStep
    {
        public string label;      // short name shown in the step list
        public Maneuver maneuver; // which way the arrow points
        public string title;      // main instruction, e.g. "Turn left"
        public string detail;     // one-line description
        public float distanceM;   // distance to the maneuver, in metres
        public string spoken;     // text for a future spoken instruction

        public RouteStep(string label, Maneuver maneuver, string title, string detail, float distanceM, string spoken)
        {
            this.label = label; this.maneuver = maneuver; this.title = title;
            this.detail = detail; this.distanceM = distanceM; this.spoken = spoken;
        }
    }

    public static class DemoRoute
    {
        // Same six pre-set steps as the web prototype's ROUTE list (app.js).
        // Student C's route output will replace this list later.
        public static List<RouteStep> Create() => new()
        {
            new("Continue from entrance", Maneuver.Straight, "Continue straight", "Follow the main hallway toward the reception desk.", 20, "Continue straight for 20 metres toward reception."),
            new("Left at reception", Maneuver.Left, "Turn left", "At reception, enter the east corridor.", 5, "In 5 metres, turn left at reception into the east corridor."),
            new("Along the east corridor", Maneuver.Straight, "Continue straight", "Keep going past the study rooms.", 30, "Continue straight for 30 metres, past the study rooms."),
            new("Right at the junction", Maneuver.Right, "Turn right", "Take the corridor marked Rooms 200–210.", 3, "In 3 metres, turn right toward rooms 200 to 210."),
            new("Approach Room 204", Maneuver.Straight, "Almost there", "Room 204 is ahead on your left.", 8, "Continue for 8 metres. Room 204 is on your left."),
            new("Arrive at Room 204", Maneuver.Arrive, "You have arrived", "Room 204. Your route is complete.", 0, "You have arrived at Room 204. Your route is complete."),
        };
    }

    // Tracks the current step and optional auto-play, like the web prototype's play/pause demo.
    public class RouteController
    {
        public readonly List<RouteStep> Steps;
        public int Index { get; private set; }
        public bool Playing { get; private set; }
        public float SecondsPerStep = 4f;
        public event Action<RouteStep> StepChanged;

        float timer;

        public RouteController(List<RouteStep> steps) { Steps = steps; }

        public RouteStep Current => Steps[Index];
        public bool AtEnd => Index == Steps.Count - 1;

        public void Next() => SetStep(Index + 1);
        public void Previous() => SetStep(Index - 1);
        public void Reset() { Playing = false; SetStep(0); }
        public void TogglePlay() { Playing = !Playing; timer = 0; if (Playing && AtEnd) SetStep(0); }

        public void SetStep(int index)
        {
            Index = Math.Clamp(index, 0, Steps.Count - 1);
            if (AtEnd) Playing = false;
            timer = 0;
            StepChanged?.Invoke(Current);
        }

        // Call once per frame with the frame time to advance automatically while playing.
        public void Tick(float deltaSeconds)
        {
            if (!Playing) return;
            timer += deltaSeconds;
            if (timer >= SecondsPerStep) Next();
        }
    }
}
