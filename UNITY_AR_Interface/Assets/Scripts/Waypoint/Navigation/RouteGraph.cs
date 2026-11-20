using System;
using System.Collections.Generic;
using UnityEngine;

namespace Waypoint.Navigation
{
    [Serializable]
    public class GraphNode
    {
        public string id;      // must match a CV place ID (a folder name in the CV reference library)
        public string label;   // what the user sees
    }

    [Serializable]
    public class GraphEdge
    {
        public string from;
        public string to;
        public float distance_m;
        public float bearing_deg;          // magnetic heading of the walking direction from -> to
        public string instruction;         // shown while walking from -> to
        public string reverse_instruction; // shown while walking to -> from (optional)
        public bool measured;              // false until distance and bearing are measured on site
    }

    [Serializable]
    public class GraphData
    {
        public string building;
        public string floor;
        public GraphNode[] nodes;
        public GraphEdge[] edges;
    }

    /// <summary>One directed step along a route.</summary>
    public class Leg
    {
        public string From;
        public string To;
        public float DistanceM;
        public float BearingDeg;
        public string Instruction;
        public bool Measured;
    }

    public enum TurnKind { Straight, Left, Right, UTurn, Arrive }

    /// <summary>
    /// Walkable graph of CV places. Each edge is walkable both ways: the reverse direction uses
    /// bearing + 180 unless the JSON lists that direction as its own edge.
    /// </summary>
    public class RouteGraph
    {
        public const string DefaultResource = "eng1_graph";

        readonly Dictionary<string, GraphNode> nodes = new();
        readonly Dictionary<string, List<Leg>> adjacency = new();

        public GraphData Data { get; }
        public IEnumerable<GraphNode> Nodes => Data.nodes;
        public bool AllMeasured { get; }

        RouteGraph(GraphData data)
        {
            Data = data;
            data.nodes ??= Array.Empty<GraphNode>();
            data.edges ??= Array.Empty<GraphEdge>();
            foreach (var n in data.nodes)
            {
                if (string.IsNullOrEmpty(n.id) || nodes.ContainsKey(n.id)) continue;
                nodes[n.id] = n;
                adjacency[n.id] = new List<Leg>();
            }

            AllMeasured = true;
            // Explicit edges first, so they win over the generated reverse directions.
            foreach (var e in data.edges)
            {
                AllMeasured &= e.measured;
                AddLeg(e.from, e.to, e.distance_m, e.bearing_deg, e.instruction, e.measured);
            }
            foreach (var e in data.edges)
            {
                AddLeg(e.to, e.from, e.distance_m, Wrap(e.bearing_deg + 180f),
                       string.IsNullOrEmpty(e.reverse_instruction) ? null : e.reverse_instruction, e.measured);
            }
        }

        void AddLeg(string from, string to, float distance, float bearing, string instruction, bool measured)
        {
            if (!adjacency.TryGetValue(from, out var list) || !nodes.ContainsKey(to)) return;
            if (list.Exists(l => l.To == to)) return;
            list.Add(new Leg
            {
                From = from,
                To = to,
                DistanceM = distance,
                BearingDeg = Wrap(bearing),
                Instruction = string.IsNullOrEmpty(instruction) ? $"Walk to {Label(to)}" : instruction,
                Measured = measured
            });
        }

        public static RouteGraph FromJson(string json) => new RouteGraph(JsonUtility.FromJson<GraphData>(json));

        public static RouteGraph LoadDefault()
        {
            var asset = Resources.Load<TextAsset>(DefaultResource);
            if (!asset) throw new InvalidOperationException($"Resources/{DefaultResource}.json not found");
            return FromJson(asset.text);
        }

        public bool HasNode(string id) => id != null && nodes.ContainsKey(id);

        public string Label(string id) =>
            id != null && nodes.TryGetValue(id, out var n) && !string.IsNullOrEmpty(n.label) ? n.label : id ?? "?";

        public IReadOnlyList<Leg> Neighbours(string id) =>
            id != null && adjacency.TryGetValue(id, out var list) ? list : (IReadOnlyList<Leg>)Array.Empty<Leg>();

        public bool AreAdjacent(string a, string b)
        {
            foreach (var leg in Neighbours(a)) if (leg.To == b) return true;
            return false;
        }

        /// <summary>
        /// Shortest route by distance (Dijkstra). Returns an empty list when from == to,
        /// and null when either node is unknown or there is no route.
        /// </summary>
        public List<Leg> ShortestPath(string from, string to)
        {
            if (!HasNode(from) || !HasNode(to)) return null;
            if (from == to) return new List<Leg>();

            var dist = new Dictionary<string, float> { [from] = 0f };
            var via = new Dictionary<string, Leg>();
            var done = new HashSet<string>();
            while (true)
            {
                string current = null;
                float best = float.PositiveInfinity;
                foreach (var kv in dist)
                {
                    if (!done.Contains(kv.Key) && kv.Value < best) { best = kv.Value; current = kv.Key; }
                }
                if (current == null) return null;   // nothing left to visit: unreachable
                if (current == to) break;
                done.Add(current);

                foreach (var leg in adjacency[current])
                {
                    float d = best + Mathf.Max(leg.DistanceM, 0.01f);
                    if (!dist.TryGetValue(leg.To, out float old) || d < old)
                    {
                        dist[leg.To] = d;
                        via[leg.To] = leg;
                    }
                }
            }

            var path = new List<Leg>();
            for (string at = to; at != from; at = via[at].From) path.Add(via[at]);
            path.Reverse();
            return path;
        }

        /// <summary>Problems that would break navigation: duplicate or unknown IDs, bad distances.</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            var seen = new HashSet<string>();
            foreach (var n in Data.nodes)
            {
                if (string.IsNullOrEmpty(n.id)) problems.Add("A node has no id");
                else if (!seen.Add(n.id)) problems.Add($"Duplicate node id {n.id}");
            }
            foreach (var e in Data.edges)
            {
                if (!HasNode(e.from)) problems.Add($"Edge from unknown node {e.from}");
                if (!HasNode(e.to)) problems.Add($"Edge to unknown node {e.to}");
                if (e.from == e.to) problems.Add($"Edge from {e.from} to itself");
                if (e.distance_m <= 0f) problems.Add($"Edge {e.from} -> {e.to} has distance {e.distance_m}");
                if (e.bearing_deg < 0f || e.bearing_deg >= 360f)
                    problems.Add($"Edge {e.from} -> {e.to} has bearing {e.bearing_deg} (use 0-359)");
            }
            return problems;
        }

        /// <summary>
        /// What turn the user makes between walking along <paramref name="previousBearing"/> and
        /// <paramref name="nextBearing"/>. Within 30° is straight on; 150° or more is a U-turn.
        /// </summary>
        public static TurnKind ClassifyTurn(float previousBearing, float nextBearing)
        {
            float delta = Mathf.DeltaAngle(previousBearing, nextBearing);   // + is clockwise = right
            if (Mathf.Abs(delta) <= 30f) return TurnKind.Straight;
            if (Mathf.Abs(delta) >= 150f) return TurnKind.UTurn;
            return delta > 0f ? TurnKind.Right : TurnKind.Left;
        }

        /// <summary>Same arrow vocabulary as the web prototype's ROUTE (app.js).</summary>
        public static string Glyph(TurnKind turn) => turn switch
        {
            TurnKind.Left => "←",
            TurnKind.Right => "→",
            TurnKind.UTurn => "↓",
            TurnKind.Arrive => "✓",
            _ => "↑"
        };

        public static float Wrap(float degrees) => (degrees % 360f + 360f) % 360f;
    }
}
