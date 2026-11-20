using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Waypoint.Navigation;

namespace Waypoint.Tests
{
    public class RouteGraphTests
    {
        // A -(10, east)- B -(5, south)- C, plus a long detour A -(40)- C.
        const string SmallGraph = @"{
          ""nodes"": [ {""id"":""A"",""label"":""Alpha""}, {""id"":""B"",""label"":""Bravo""}, {""id"":""C"",""label"":""Charlie""}, {""id"":""D"",""label"":""Island""} ],
          ""edges"": [
            {""from"":""A"",""to"":""B"",""distance_m"":10,""bearing_deg"":90,""instruction"":""A to B"",""measured"":true},
            {""from"":""B"",""to"":""C"",""distance_m"":5,""bearing_deg"":180,""measured"":true},
            {""from"":""A"",""to"":""C"",""distance_m"":40,""bearing_deg"":135,""measured"":true}
          ] }";

        [Test]
        public void ShortestPathPrefersShorterTotalDistance()
        {
            var g = RouteGraph.FromJson(SmallGraph);
            var path = g.ShortestPath("A", "C");
            Assert.AreEqual(new[] { "B", "C" }, path.Select(l => l.To).ToArray());
            Assert.AreEqual("A to B", path[0].Instruction);
            Assert.AreEqual("Walk to Charlie", path[1].Instruction, "missing instructions fall back to the node label");
        }

        [Test]
        public void ReverseDirectionIsGeneratedWithOppositeBearing()
        {
            var g = RouteGraph.FromJson(SmallGraph);
            var path = g.ShortestPath("C", "A");
            Assert.AreEqual(new[] { "B", "A" }, path.Select(l => l.To).ToArray());
            Assert.AreEqual(0f, path[0].BearingDeg, 0.01f);    // reverse of 180
            Assert.AreEqual(270f, path[1].BearingDeg, 0.01f);  // reverse of 90
        }

        [Test]
        public void SameNodeGivesEmptyRouteAndUnknownOrUnreachableGivesNull()
        {
            var g = RouteGraph.FromJson(SmallGraph);
            Assert.AreEqual(0, g.ShortestPath("B", "B").Count);
            Assert.IsNull(g.ShortestPath("A", "NOPE"));
            Assert.IsNull(g.ShortestPath("A", "D"));
        }

        [Test]
        public void AdjacencyWorksBothWays()
        {
            var g = RouteGraph.FromJson(SmallGraph);
            Assert.IsTrue(g.AreAdjacent("A", "B"));
            Assert.IsTrue(g.AreAdjacent("B", "A"));
            Assert.IsFalse(g.AreAdjacent("A", "D"));
        }

        [TestCase(0f, 10f, TurnKind.Straight)]
        [TestCase(350f, 20f, TurnKind.Straight)]
        [TestCase(0f, 90f, TurnKind.Right)]
        [TestCase(90f, 0f, TurnKind.Left)]
        [TestCase(10f, 280f, TurnKind.Left)]
        [TestCase(0f, 180f, TurnKind.UTurn)]
        [TestCase(270f, 100f, TurnKind.UTurn)]
        public void ClassifiesTurns(float from, float to, TurnKind expected)
        {
            Assert.AreEqual(expected, RouteGraph.ClassifyTurn(from, to));
        }

        [Test]
        public void ValidateFlagsBrokenEdges()
        {
            var g = RouteGraph.FromJson(@"{""nodes"":[{""id"":""A""},{""id"":""A""}],
                ""edges"":[{""from"":""A"",""to"":""Z"",""distance_m"":0,""bearing_deg"":400}]}");
            var problems = g.Validate();
            Assert.That(problems, Has.Some.Contains("Duplicate node id A"));
            Assert.That(problems, Has.Some.Contains("unknown node Z"));
            Assert.That(problems, Has.Some.Contains("distance 0"));
            Assert.That(problems, Has.Some.Contains("bearing 400"));
        }

        // ---- The shipped ENG1 graph ----

        [Test]
        public void Eng1GraphLoadsAndIsValid()
        {
            var g = RouteGraph.LoadDefault();
            Assert.IsEmpty(g.Validate());
            Assert.AreEqual(13, g.Nodes.Count());
        }

        [Test]
        public void Eng1GraphNodesAreAllKnownToTheCvLibrary()
        {
            string placesPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "cv-server", "places.json"));
            Assume.That(File.Exists(placesPath), "cv-server/places.json not found next to the Unity project");
            var places = JsonUtility.FromJson<Places>(File.ReadAllText(placesPath)).places;
            var g = RouteGraph.LoadDefault();
            CollectionAssert.IsSubsetOf(g.Nodes.Select(n => n.id).ToArray(), places,
                "Every graph node must be a CV place ID, or the camera can never confirm it");
        }

        [Test]
        public void Eng1GraphConnectsEveryNode()
        {
            var g = RouteGraph.LoadDefault();
            foreach (var n in g.Nodes)
                Assert.IsNotNull(g.ShortestPath("ENG1_ENTRANCE_DOORS", n.id), $"{n.id} can't be reached from the entrance");
        }

        [Test]
        public void Eng1DemoRouteIsContinuous()
        {
            var g = RouteGraph.LoadDefault();
            var path = g.ShortestPath("ENG1_ENTRANCE_DOORS", "ENG1_RM103_LECTURE");
            Assert.IsNotNull(path);
            Assert.AreEqual("ENG1_ENTRANCE_DOORS", path[0].From);
            Assert.AreEqual("ENG1_RM103_LECTURE", path[path.Count - 1].To);
            for (int i = 1; i < path.Count; i++) Assert.AreEqual(path[i - 1].To, path[i].From);
        }

        [System.Serializable]
        class Places { public string[] places; }
    }
}
