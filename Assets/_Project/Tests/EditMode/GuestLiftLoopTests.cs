using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using NUnit.Framework;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Steps 5.7–5.9 in the game, on the demo resort: guests queue at the lifts in arrival order, board one
    /// per seat, ride, unload and ski runs from the top station back to a lift's queue (or walk on to another
    /// lift they choose, Step 6.5) — at least three loops each with no guest lost, counts conserved at every
    /// tick (the M5 gate, checked in batch), and the same arrivals whatever the frame rate.
    /// </summary>
    public class GuestLiftLoopTests
    {
        DemoResortFixture _demo;

        [TearDown]
        public void TearDown()
        {
            _demo?.Dispose();
            _demo = null;
        }

        [Test]
        public void Descents_FromEveryLift_RunOverJoinedTrails_ToALiftQueue_AndCoverEveryTrail()
        {
            _demo = new DemoResortFixture();
            var trails = _demo.Trails.Network;
            var lifts = _demo.Lifts.Lifts;
            var traffic = _demo.Traffic;
            var used = new HashSet<int>();
            var ends = new Dictionary<string, int>();
            foreach (var lift in lifts.Lifts)
            {
                var unload = lift.Report.UpperStation.Value.Find(StationAnchorKind.Unload).Value.Point;
                var options = traffic.OptionsFromTop(lift.Id);
                for (int guest = 1; guest <= 200; guest++)
                for (var (ride, who) = (1, GuestRoster.Create(7, guest)); ride <= 3; ride++)
                {
                    var choice = RunChooser.Choose(who, options, 7, ride);
                    Assert.IsNotNull(choice, $"{lift.Name} has ways down from its top");
                    Assert.AreEqual(choice.Forced, choice.SuitableCount == 0, "forced only when nothing suits");
                    if (!choice.Forced) Assert.IsTrue(SkillComfort.CanSki(who.Skill, choice.Chosen.Option.Hardest), $"{who}: suitable");
                    var d = GuestDescents.FromOption(lift, choice.Chosen.Option, trails, lifts, _demo.View.Query);
                    Assert.IsNotNull(d, $"{lift.Name} has runs from its top");
                    Assert.IsNotNull(d.ToLift, $"{lift.Name} guest {guest} ride {ride}: every demo run leads to a lift ({string.Join(" → ", d.Legs.Select(l => l.Trail.Name))})");
                    var again = GuestDescents.FromOption(lift, RunChooser.Choose(who, options, 7, ride).Chosen.Option, trails, lifts, _demo.View.Query);
                    CollectionAssert.AreEqual(d.Legs.Select(l => (l.Trail.Id, l.FromMeters, l.ToMeters)), again.Legs.Select(l => (l.Trail.Id, l.FromMeters, l.ToMeters)), "the same draw gives the same descent");

                    // Starts at the unload point, ends at the next lift's queue entry, with no jumps on the way.
                    var route = d.Route;
                    Assert.Less(Distance(route.Start, unload), 1e-6);
                    var entry = d.ToLift.Report.LowerStation.Value.Find(StationAnchorKind.Entry).Value.Point;
                    Assert.Less(Distance(route.End, entry), 1e-6);
                    for (int i = 1; i < route.Points.Count; i++)
                        Assert.Less(Distance(route.Points[i - 1], route.Points[i]), 40.0, $"{lift.Name} guest {guest}: continuous route");
                    Assert.IsTrue(route.HasElevation);
                    Assert.AreEqual(d.Legs.Min(l => l.Trail.WidthMeters), route.WidthMeters, 1e-9, "turns bounded by the narrowest trail");

                    // Each leg is entered where the one before joins or forks from it.
                    for (int i = 1; i < d.Legs.Count; i++)
                    {
                        var prev = d.Legs[i - 1];
                        var leg = d.Legs[i];
                        bool merge = prev.Trail.End.Kind == TrailEndKind.Trail && prev.Trail.End.TrailId == leg.Trail.Id && System.Math.Abs(prev.Trail.End.DistanceMeters - leg.FromMeters) < 1e-6;
                        bool fork = leg.Trail.Start.Kind == TrailEndKind.Trail && leg.Trail.Start.TrailId == prev.Trail.Id && leg.FromMeters == 0.0 && System.Math.Abs(leg.Trail.Start.DistanceMeters - prev.ToMeters) < 1e-6;
                        Assert.IsTrue(merge || fork, $"{prev.Trail.Name} → {leg.Trail.Name} is a recorded merge or fork");
                    }

                    var first = d.Legs[0].Trail;
                    Assert.IsTrue(first.Start.Kind == TrailEndKind.Lift && first.Start.IsUpperStation && first.Start.LiftId == lift.Id, "the first run starts at the lift's top station");
                    var last = d.Legs[d.Legs.Count - 1].Trail;
                    Assert.IsTrue(last.End.Kind == TrailEndKind.Lift && !last.End.IsUpperStation && last.End.LiftId == d.ToLift.Id, "the last run ends at the lift whose queue it joins");
                    foreach (var leg in d.Legs) used.Add(leg.Trail.Id);
                    string key = lift.Name + " → " + d.ToLift.Name;
                    ends[key] = ends.TryGetValue(key, out int n) ? n + 1 : 1;
                    who.History.Record(choice); // as in the game: those who like variety look for a run they have not skied today
                }
            }

            TestContext.WriteLine(string.Join("; ", ends.OrderBy(e => e.Key).Select(e => $"{e.Key} ×{e.Value}")));
            var missing = trails.Trails.Where(t => !t.IsConnector && !used.Contains(t.Id)).Select(t => t.Name).ToList();
            Assert.IsEmpty(missing, "every run is skied by some descent");
            Assert.IsFalse(trails.Trails.Any(t => t.IsConnector && used.Contains(t.Id)), "descents ski runs from a top; connectors are skied on the way to a lift");
            Assert.Greater(ends.Count, lifts.Count, "descents from a lift end at different lifts");
        }

        [Test]
        public void Guests_QueueRideAndSkiThreeLoops_WithoutLostGuests_CountsConservedEveryTick()
        {
            _demo = new DemoResortFixture(guests: 60);
            var traffic = _demo.Traffic;
            traffic.DepartureSpacingSeconds = 2f;
            var roster = _demo.Guests.Roster;
            var lifts = _demo.Lifts.Lifts.Lifts;
            var previous = lifts.ToDictionary(l => l, l => new List<int>());
            int maxQueue = 0, maxRiding = 0, maxSkiing = 0, maxWalking = 0;
            const int ticks = 54000; // an hour and a half (walks between lifts and the long summit runs make loops longer since 6.5)
            for (int t = 1; t <= ticks; t++)
            {
                traffic.AdvanceTicks(1);
                int queued = 0, riding = 0;
                foreach (var lift in lifts)
                {
                    var op = lift.Operation;
                    queued += op.Queue.Count;
                    riding += op.RidersAboard;

                    // First in, first out: what is left of the queue is the old queue minus its front, then newcomers.
                    var now = Enumerable.Range(0, op.Queue.Count).Select(i => op.Queue[i].GuestId).ToList();
                    var before = previous[lift];
                    int boarded = before.Count - now.TakeWhile(id => before.Contains(id)).Count();
                    if (t % 10 == 0 || boarded > 0)
                        CollectionAssert.AreEqual(before.Skip(boarded), now.Take(before.Count - boarded), $"tick {t} {lift.Name}: only the front boards");
                    previous[lift] = now;
                }

                Assert.AreEqual(roster.CountIn(GuestState.Queueing), queued, $"tick {t}: queueing = in the lift queues");
                Assert.AreEqual(roster.CountIn(GuestState.Riding), riding, $"tick {t}: riding = on chairs");
                Assert.AreEqual(roster.CountIn(GuestState.Walking), traffic.WalkingCount, $"tick {t}: walking = on a walk to a lift");
                Assert.AreEqual(roster.CountIn(GuestState.Skiing) + traffic.WalkingCount, traffic.Movement.MovingCount, $"tick {t}: skiing (runs and connectors) + walking = moving");
                maxWalking = Mathf.Max(maxWalking, traffic.WalkingCount);
                Assert.AreEqual(roster.Count, roster.CountIn(GuestState.Expected) + queued + riding + traffic.Movement.MovingCount, $"tick {t}: every guest in one place");
                maxQueue = Mathf.Max(maxQueue, queued);
                maxRiding = Mathf.Max(maxRiding, riding);
                maxSkiing = Mathf.Max(maxSkiing, traffic.Movement.MovingCount);

                if (t % 600 == 0) AssertNobodyInTwoPlaces(t);
            }

            var loops = roster.Guests.Select(g => traffic.LoopsOf(g.Id)).ToList();
            TestContext.WriteLine($"1.5 h, {roster.Count} guests: {traffic.CompletedLoops} loops (each {loops.Min()}–{loops.Max()}), at most {maxQueue} queueing, {maxRiding} riding, {maxSkiing} skiing or walking, {maxWalking} walking; {traffic.LiftStatusLine()}");
            foreach (var lift in lifts)
                TestContext.WriteLine($"  {lift.Name} ({lift.Preset.Name}): {lift.Operation.Queue.TotalBoarded} boarded, mean wait {lift.Operation.Queue.MeanWaitSeconds:0} s, longest {lift.Operation.Queue.LongestWaitSeconds:0} s");

            Assert.AreEqual(0, roster.CountIn(GuestState.Expected), "everyone arrived and nobody left the trails");
            Assert.AreEqual(0, traffic.LeftTheTrails, "no descent ended away from a lift");
            Assert.AreEqual(0, traffic.NoWayDown);

            // Step 6.4 in the game: every descent was suitable, and nobody skied a run beyond their skill.
            Assert.AreEqual(0, traffic.ForcedDescents, "arrivals send guests only up lifts with a way down they can ski");
            Assert.AreEqual(traffic.ChosenDescents, roster.Guests.Sum(g => g.History.Descents));
            foreach (var g in roster.Guests)
            foreach (var trail in _demo.Trails.Network.Trails)
                if (g.History.RunsOn(trail.Id) > 0)
                    Assert.IsTrue(SkillComfort.CanSki(g.Skill, trail.Difficulty.Level), $"{g} skied {trail.Name} ({trail.Difficulty.Level})");
            TestContext.WriteLine(traffic.ChoiceLine());

            // Step 6.5 in the game: every queue join followed a lift choice, and some guests left a lift for another.
            Assert.AreEqual(traffic.LiftChoices, roster.Guests.Sum(g => g.History.LiftChoices));
            Assert.AreEqual(traffic.LeftForAnotherLift, roster.Guests.Sum(g => g.History.LeftForAnotherLift));
            Assert.AreEqual(roster.Count + traffic.CompletedLoops + traffic.TripCount, traffic.LiftChoices, "one choice per arrival and per descent (those on their way chose but have not joined yet)");
            Assert.Greater(traffic.ConnectorTrips, 0, "guests ski the connectors to the lifts too far to walk to (Step 6.5a)");
            Assert.Greater(traffic.LeftForAnotherLift, 0, "guests walk on from where a descent ends to another lift");
            TestContext.WriteLine(traffic.WaitLine());
            TestContext.WriteLine(traffic.LiftChoiceLine());
            StringAssert.StartsWith("Waits     ", traffic.WaitLine());
            StringAssert.StartsWith("Lift picks ", traffic.LiftChoiceLine());
            Assert.GreaterOrEqual(loops.Min(), 3, "every guest completed at least three loops");
            // Even with short lines guests go round the lifts (Step 6.5b): guests who like variety try the lifts they
            // have not ridden today, so the Starter Double carries guests too, not just the summit express; the West
            // Ridge Quad is fed by the Ridge Link connector and the runs that end there (6.5a). Beginners ski the long
            // green runs of those two lifts since one steep stretch does not decide a rating (D118, D122), which leaves the two short
            // beginner lifts without guests while lines are short, and the summit express with more than half of them.
            foreach (var lift in lifts.Where(l => l.Id <= 3)) Assert.Greater(lift.Operation.Queue.TotalBoarded, 0, $"{lift.Name} carried guests");
            Assert.Less(lifts.Max(l => l.Operation.Queue.TotalBoarded), lifts.Sum(l => l.Operation.Queue.TotalBoarded) * 2 / 3, "no lift carries two thirds of the riders");
            StringAssert.StartsWith("Lifts     ", traffic.LiftStatusLine());

            // Drawn: skiing and queueing guests as figures (riders sit on the chairs as the lift's rider meshes).
            traffic.DrawFrame(0.5);
            Assert.AreEqual(traffic.Movement.MovingCount + roster.CountIn(GuestState.Queueing), traffic.View.ShownCount);
            foreach (var lift in lifts)
            {
                var op = lift.Operation;
                if (op.Queue.Count == 0 || lift.Preset.Carrier == LiftCarrier.Cabin) continue; // the next cabinful of a gondola waits on its deck (CabinTests)
                var entry = lift.Report.LowerStation.Value.Find(StationAnchorKind.Entry).Value;
                var front = traffic.View.Figure(op.Queue[0].GuestId).transform.position;
                var at = MapFrame.Default.MapToWorld(entry.Point, 0);
                Assert.Less(new Vector2(front.x - (float)at.X, front.z - (float)at.Z).magnitude, 0.01f, $"{lift.Name}: the front of the queue stands at the entry");
                if (op.Queue.Count > 1)
                {
                    var second = traffic.View.Figure(op.Queue[1].GuestId).transform.position;
                    Assert.AreEqual((float)ChairliftCo.Runtime.Guests.GuestTraffic.QueuePitchMeters, Vector3.ProjectOnPlane(second - front, Vector3.up).magnitude, 0.01f, "lined up behind");
                }
            }

            void AssertNobodyInTwoPlaces(int tick)
            {
                var places = new Dictionary<int, string>();
                void Put(int id, string where)
                {
                    Assert.IsFalse(places.TryGetValue(id, out var other), $"tick {tick}: guest {id} both {other} and {where}");
                    places[id] = where;
                }

                foreach (var lift in lifts)
                {
                    var op = lift.Operation;
                    for (int i = 0; i < op.Queue.Count; i++) Put(op.Queue[i].GuestId, lift.Name + " queue");
                    for (int c = 0; c < op.Chairs.Count; c++)
                    for (int s = 0; s < op.SeatsPerChair; s++)
                        if (op.GuestOnSeat(c, s) > 0) Put(op.GuestOnSeat(c, s), $"{lift.Name} chair {c} seat {s}");
                }

                foreach (var p in traffic.Movement.Moving) Put(p.GuestId, traffic.TripTo(p.Route) != null ? "on the way to a lift" : "skiing");
            }
        }

        /// <summary>D120: the drawn chairs run on between two ticks, the lift itself does not. A rope moved in parts ends a hair's breadth elsewhere, and sooner or later a guest misses a chair.</summary>
        [Test]
        public void DrawingTheLifts_ChangesNothing_NotEvenTheLastDigit()
        {
            _demo = new DemoResortFixture(guests: 40);
            var clock = _demo.Clock;
            var lifts = _demo.Lifts.Lifts.Lifts.Select(l => l.Operation).ToArray();
            (double, double, int)[] State() => lifts.Select(l => (l.Seconds, l.TravelMeters, l.TotalUnloaded)).ToArray();
            for (int frame = 0; frame < 3000; frame++)
            {
                clock.Step(0.187);
                _demo.Traffic.AdvanceTicks(clock.LastStepTicks);
                var before = State();
                _demo.Lifts.AdvanceLifts();
                CollectionAssert.AreEqual(before, State());
                foreach (var lift in lifts)
                    Assert.That(lift.MetersIn(_demo.Lifts.CirculationSeconds - lift.Seconds), Is.InRange(0.0, 0.1 * lift.Chairs.LineSpeedMetersPerSecond + 1e-9), "but it is drawn on its way");
            }

            Assert.Greater(lifts.Sum(l => l.TotalUnloaded), 0);

            // In the evening the clock may be ahead of the lifts; it stands still, and so do they.
            clock.Step(60.0);
            clock.Pause();
            var evening = State();
            _demo.Lifts.AdvanceLifts();
            CollectionAssert.AreEqual(evening, State());
        }

        [Test]
        public void Arrivals_AreTheSame_At30And144FramesPerSecond_WithLiftsAdvancedEveryFrame()
        {
            _demo = new DemoResortFixture(guests: 40);
            var at30 = Record(1.0 / 30);
            Object.DestroyImmediate(_demo.Traffic);
            _demo.Dispose();
            _demo = new DemoResortFixture(guests: 40);
            var at144 = Record(1.0 / 144);

            TestContext.WriteLine($"{at30.Count} arrivals in 900 s; first {at30.First()}; last {at30.Last()}");
            Assert.Greater(at30.Count, 20);
            Assert.Greater(_demo.Traffic.CompletedLoops, 5, "guests rode and came back to the lifts");
            CollectionAssert.AreEqual(at30.Where(a => a.tick <= 8900).ToList(), at144.Where(a => a.tick <= 8900).ToList(), "same guests arrive in the same ticks at the same times");
        }

        List<(int guest, long tick, double seconds)> Record(double frameSeconds)
        {
            var arrivals = new List<(int, long, double)>();
            var clock = _demo.Clock;
            for (double fed = 0; fed < 900.0; fed += frameSeconds)
            {
                clock.Step(frameSeconds);
                _demo.Traffic.AdvanceTicks(clock.LastStepTicks);
                foreach (var a in _demo.Traffic.LastArrivals) arrivals.Add((a.GuestId, a.Tick, a.ArrivalSeconds));
                _demo.Lifts.AdvanceLifts(); // what the lift tool does every frame
            }

            return arrivals;
        }

        static double Distance(MapPoint a, MapPoint b) => System.Math.Sqrt((a.East - b.East) * (a.East - b.East) + (a.North - b.North) * (a.North - b.North));
    }
}
