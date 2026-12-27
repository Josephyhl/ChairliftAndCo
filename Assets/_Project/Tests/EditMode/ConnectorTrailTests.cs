using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 6.5a: connector trails between lifts. A trail may start at a lift's bottom station and glide down to
    /// another lift's; guests reach a lift on foot and along the connectors they can ski, and only lifts right
    /// beside the base pad are walks from it.
    /// </summary>
    public class ConnectorTrailTests
    {
        const int Seed = MountainSettings.DefaultSeed;

        static MapPoint P(double e, double n) => new MapPoint(e, n);

        static DifficultyRating Rated(DifficultyLevel level) => new DifficultyRating(level, level, DifficultyFactor.Pitch, 2, 3, 10, 0, 0, 0);

        static BuiltTrail Trail(TrailNetwork net, string name, DifficultyLevel level, TrailEnd start, TrailEnd end, params MapPoint[] line)
        {
            int id = net.TakeId();
            var t = new BuiltTrail(id, line, line, 10, ExclusionZone.Path(BuiltTrail.ClearingName(id), ExclusionKind.Clearing, line, 10, 0), 0,
                difficulty: Rated(level), name: name, start: start, end: end);
            net.Add(t);
            return t;
        }

        static TrailEnd Bottom(BuiltLift lift) => TrailEnd.AtLift(lift.Id, false, LiftStationReach.StationName(lift, false), lift.Lower.Center);
        static TrailEnd Top(BuiltLift lift) => TrailEnd.AtLift(lift.Id, true, LiftStationReach.StationName(lift, true), lift.Upper.Center);

        [Test]
        public void Connectors_LeaveABottomStation_AndGuestsReachLiftsAlongTheOnesTheyCanSki()
        {
            // Three lifts 100 m apart (too far to walk between); the base pad beside the first only.
            var lifts = new LiftNetwork();
            var one = LiftLoopTests.BuildLift(lifts, P(1000, 500), P(1000, 1000));
            var two = LiftLoopTests.BuildLift(lifts, P(1100, 500), P(1100, 1000));
            var three = LiftLoopTests.BuildLift(lifts, P(1200, 500), P(1200, 1000));
            var net = new TrailNetwork();
            var run = Trail(net, "Home Run", DifficultyLevel.Green, Top(one), Bottom(one), one.Upper.Center, one.Lower.Center);
            var green = Trail(net, "Green Link", DifficultyLevel.Green, Bottom(one), Bottom(two), one.Lower.Center, two.Lower.Center);
            var blue = Trail(net, "Blue Link", DifficultyLevel.Blue, Bottom(two), Bottom(three), two.Lower.Center, three.Lower.Center);
            Assert.IsFalse(run.IsConnector);
            Assert.IsTrue(green.IsConnector && blue.IsConnector);

            var pad = new MapRect(900, 470, 960, 530);
            var g = ResortGraph.Build(net, lifts, pad);
            TestContext.WriteLine(g.SummaryLine());

            // The connector is a trail edge out of the first bottom station into the second; only lift 1 is a walk from the base.
            Assert.AreSame(g.LiftBottom(one.Id), g.PiecesOf(green.Id)[0].From);
            Assert.AreSame(g.LiftBottom(two.Id), g.PiecesOf(green.Id).Last().To);
            Assert.IsTrue(g.OutOf(g.Base).Any(e => e.Kind == ResortEdgeKind.Walk && e.To == g.LiftBottom(one.Id)));
            Assert.IsFalse(g.OutOf(g.Base).Any(e => e.Kind == ResortEdgeKind.Walk && e.To == g.LiftBottom(two.Id)), "100 m past the base walk");
            Assert.AreEqual(100.0, new ResortGraphSettings().BaseWalkMeters);

            // Beginners: lift 1 on foot, lift 2 on foot and along the green connector; not lift 3 (a blue connector).
            var beginner = LiftApproaches.From(g, g.Base, net, GuestSkill.Beginner);
            CollectionAssert.AreEqual(new[] { one.Id, two.Id }, beginner.Keys.ToArray());
            var walkOnly = beginner[one.Id];
            Assert.AreEqual(0.0, walkOnly.SkiMeters);
            CollectionAssert.IsEmpty(walkOnly.TrailIds);
            Assert.AreEqual(string.Format(System.Globalization.CultureInfo.InvariantCulture, "walk {0:0} m", walkOnly.WalkMeters), walkOnly.Note);
            var viaGreen = beginner[two.Id];
            CollectionAssert.AreEqual(new[] { green.Id }, viaGreen.TrailIds.ToArray());
            Assert.AreEqual(walkOnly.WalkMeters, viaGreen.WalkMeters, 1e-9);
            Assert.AreEqual(100.0, viaGreen.SkiMeters, 1e-6);
            Assert.AreEqual(100.0 / LiftChooser.SkiSpeed(GuestSkill.Beginner, green), viaGreen.SkiSeconds, 1e-6);
            Assert.AreEqual(viaGreen.WalkSeconds + viaGreen.SkiSeconds, viaGreen.Seconds, 1e-9);
            StringAssert.EndsWith(", ski Green Link 100 m", viaGreen.Note);

            // Intermediates ski the blue connector too, so all three lifts are within reach.
            var intermediate = LiftApproaches.From(g, g.Base, net, GuestSkill.Intermediate);
            CollectionAssert.AreEqual(new[] { one.Id, two.Id, three.Id }, intermediate.Keys.ToArray());
            CollectionAssert.AreEqual(new[] { green.Id, blue.Id }, intermediate[three.Id].TrailIds.ToArray());
            StringAssert.EndsWith(", ski Green Link → Blue Link 200 m", intermediate[three.Id].Note);
            Assert.Less(intermediate[two.Id].SkiSeconds, viaGreen.SkiSeconds, "intermediates glide faster than beginners");

            // Standing at a bottom station: its own lift needs no way at all; connectors only lead on, never back.
            var atOne = LiftApproaches.From(g, g.LiftBottom(one.Id), net, GuestSkill.Intermediate);
            Assert.AreEqual(0, atOne[one.Id].Path.Edges.Count);
            Assert.IsNull(atOne[one.Id].Note);
            Assert.AreEqual(0.0, atOne[one.Id].Seconds);
            var atThree = LiftApproaches.From(g, g.LiftBottom(three.Id), net, GuestSkill.Expert);
            CollectionAssert.AreEqual(new[] { three.Id }, atThree.Keys.ToArray(), "connectors run one way downhill and nothing walks back");
        }

        [Test]
        public void SkiingAConnector_CountsAsTimeToTheQueue_AndTheChoiceSaysHowItGetsThere()
        {
            var (net, graph, top) = RunChoiceTests.Hill();
            var ways = RunOptions.From(graph, top, net);
            var walking = new LiftCandidate(1, "Lift 1", 0.0, true, 40, 0, 2, 6.0, 300.0, ways);
            var skiing = new LiftCandidate(2, "Lift 2", 0.0, true, 40, 0, 2, 6.0, 300.0, ways, null, 60.0, "walk 0 m, ski Link 60 m");
            Assert.AreEqual(0.0, walking.ApproachSeconds);
            Assert.AreEqual(60.0, skiing.ApproachSeconds);
            Assert.AreEqual(walking.WaitSeconds - 60.0, skiing.WaitSeconds, 1e-9, "ten chairs leave while it skis there");
            Assert.AreEqual(123.0, walking.WaitSeconds, 1e-9, "40 ahead, two to a chair every 6 s");

            var guest = RunChoiceTests.GuestsOf(GuestSkill.Intermediate, 1)[0];
            var choice = LiftChooser.Choose(guest, new[] { skiing }, Seed, 1);
            StringAssert.Contains("walk 0 m, ski Link 60 m", choice.Describe());
        }

        [Test]
        public void DemoResort_TheWesternLifts_AreReachedFromTheBaseByConnectors()
        {
            using var demo = new DemoResortFixture(guests: 0);
            var traffic = demo.Traffic;
            var graph = traffic.Graph;
            var net = demo.Trails.Network;
            var express = net.FindByName("Express Link");
            var ridge = net.FindByName("Ridge Link");
            foreach (GuestSkill skill in System.Enum.GetValues(typeof(GuestSkill)))
            {
                var ways = traffic.ApproachesFrom(graph.Base, skill);
                TestContext.WriteLine(skill + ": " + string.Join("; ", ways.Select(p => $"Lift {p.Key} {p.Value.Note} ({p.Value.Seconds:0} s)")));
                CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, ways.Keys.ToArray(), "the connectors are green: every guest reaches every lift");
                CollectionAssert.IsEmpty(ways[4].TrailIds);
                CollectionAssert.AreEqual(new[] { express.Id }, ways[2].TrailIds.ToArray(), "the Summit Express by the Express Link");
                CollectionAssert.AreEqual(new[] { express.Id, ridge.Id }, ways[3].TrailIds.ToArray(), "West Ridge Quad by the Express and Ridge Links");
                Assert.AreEqual(ways[4].WalkMeters, ways[2].WalkMeters, 1e-9, "the walk is to the Schoolhouse Double");
                StringAssert.EndsWith("ski Express Link " + ways[2].SkiMeters.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " m", ways[2].Note);
            }

            var guest = RunChoiceTests.GuestsOf(GuestSkill.Advanced, 1)[0];
            var choice = traffic.ChooseLift(guest, graph.Base);
            var summit = choice.Options.Single(o => o.Candidate.LiftId == 2).Candidate;
            Assert.Greater(summit.SkiSeconds, 0.0);
            Assert.AreSame(traffic.ApproachesFrom(graph.Base, guest.Skill)[2].Path, summit.Path);
            StringAssert.Contains("Express Link", summit.ApproachNote);

            // Without the Express Link the Summit Express and West Ridge Quad are out of reach from the base.
            Assert.IsTrue(net.Remove(express.Id));
            var cut = traffic.ApproachesFrom(traffic.Graph.Base, GuestSkill.Expert);
            CollectionAssert.AreEqual(new[] { 1, 4, 5 }, cut.Keys.ToArray());
        }

        [Test]
        public void DemoResort_TheTrailTool_StartsAConnectorAtABottomStation_ButNotBackToTheSameLift()
        {
            using var demo = new DemoResortFixture(guests: 0);
            var tool = demo.Trails;
            tool.Activate();
            tool.Step(default);
            try
            {
                // From beside the West Ridge Quad's bottom station back down to the same station: refused.
                tool.Draft.Clear();
                tool.Draft.SetWidth(10);
                tool.Draft.Add(P(786, 421));
                tool.Draft.Add(P(760, 392));
                StringAssert.Contains("starts at the Lift 3 bottom station", tool.EndsLine());
                StringAssert.Contains("ends at the Lift 3 bottom station", tool.EndsLine());
                int count = tool.Network.Count;
                Assert.IsNull(tool.TryConfirm());
                Assert.AreEqual("can't build: a connector leads to another lift — end it at a different lift's bottom station", tool.LastConfirmMessage);
                Assert.AreEqual(count, tool.Network.Count);
            }
            finally
            {
                tool.Draft.Clear();
                tool.Deactivate();
            }

            // The demo's connectors were drawn with the same tool from one bottom station to another.
            foreach (var c in tool.Network.Trails.Where(t => t.IsConnector))
            {
                Assert.AreEqual(TrailEndKind.Lift, c.End.Kind, c.Name);
                Assert.AreNotEqual(c.Start.LiftId, c.End.LiftId, c.Name);
                StringAssert.EndsWith("bottom station", TrailDrawingToolEnds(c.Start, tool), c.Name);
            }
        }

        static string TrailDrawingToolEnds(TrailEnd end, Runtime.Construction.TrailDrawingTool tool) =>
            Runtime.Construction.TrailDrawingTool.DescribeEnd(end, true, tool.Network);
    }
}
