using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 6.5 acceptance: estimate waits and choose alternatives — compare a crowded and an empty lift.</summary>
    public class LiftChoiceTests
    {
        const int Seed = MountainSettings.DefaultSeed;

        /// <summary>The ways down from the test hill's top (Green Way, Blue Run, Blue Run with the Black Chute, Cliffs).</summary>
        static List<RunOption> WaysDown(out TrailNetwork net)
        {
            var (n, graph, top) = RunChoiceTests.Hill();
            net = n;
            return RunOptions.From(graph, top, n);
        }

        static List<RunOption> Only(IEnumerable<RunOption> all, TrailNetwork net, params string[] names)
        {
            var list = all.Where(o => o.TrailIds.Select(id => net.Find(id).Name).SequenceEqual(names)).ToList();
            Assert.AreEqual(1, list.Count, string.Join(" → ", names));
            return list;
        }

        /// <summary>A double chair every 6 s (1,200 an hour) with a 5-minute ride unless told otherwise.</summary>
        static LiftCandidate Lift(int id, IReadOnlyList<RunOption> ways, int queued = 0, double walk = 50.0, bool open = true, int seats = 2, double dispatch = 6.0, int heading = 0, double ride = 300.0) =>
            new LiftCandidate(id, "Lift " + id, walk, open, queued, heading, seats, dispatch, ride, ways);

        static IReadOnlyList<Guest> Mixed(int count) => Enumerable.Range(1, count).Select(i => GuestRoster.Create(Seed, i)).ToList();

        static int Picks(IEnumerable<Guest> guests, int liftId, params LiftCandidate[] lifts) =>
            guests.Count(g => LiftChooser.Choose(g, lifts, Seed, 1).Chosen?.Candidate.LiftId == liftId);

        [Test]
        public void Waits_GrowWithTheLine_FallWithSeatsAndWhileWalkingThere()
        {
            Assert.AreEqual(3.0, LiftWaits.Seconds(0, 4, 6.0), 1e-9, "an empty line: half a headway on average");
            Assert.AreEqual(3.0, LiftWaits.Seconds(3, 4, 6.0), 1e-9, "three in front on a quad: the next chair");
            Assert.AreEqual(9.0, LiftWaits.Seconds(4, 4, 6.0), 1e-9, "four in front: the chair after");
            Assert.AreEqual(63.0, LiftWaits.Seconds(40, 4, 6.0), 1e-9);
            Assert.AreEqual(123.0, LiftWaits.Seconds(40, 2, 6.0), 1e-9, "a double boards half as many per chair");
            Assert.AreEqual(33.0, LiftWaits.Seconds(40, 4, 6.0, 30.0), 1e-9, "chairs passing on the way take those in front");
            Assert.AreEqual(3.0, LiftWaits.Seconds(40, 4, 6.0, 500.0), 1e-9, "the line is gone by then: half a headway");
            Assert.AreEqual("~3 s", LiftWaits.Label(3.0));
            Assert.AreEqual("~2 min", LiftWaits.Label(123.0));
            Assert.AreEqual("~1 h 05 min", LiftWaits.Label(3900.0));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => LiftWaits.Seconds(1, 0, 6.0));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => LiftWaits.Seconds(1, 4, 0.0));

            var ways = WaysDown(out _);
            var lift = Lift(1, ways, queued: 40, walk: 39.0, seats: 4, heading: 4);
            Assert.AreEqual(30.0, lift.WalkSeconds, 1e-9, "39 m at 1.3 m/s");
            Assert.AreEqual((44 / 4 + 0.5) * 6.0 - 30.0, lift.WaitSeconds, 1e-9, "those in line and those heading there first, less the chairs passing on the way");
            Assert.IsTrue(double.IsPositiveInfinity(Lift(2, ways, open: false).WaitSeconds), "no wait while not boarding");
        }

        [Test]
        public void ACrowdedAndAnEmptyLift_EveryGuestTakesTheEmptyOne_AndBothEmptySplitTheGuests()
        {
            var ways = WaysDown(out _);
            var guests = Mixed(400);

            int calm1 = Picks(guests, 1, Lift(1, ways), Lift(2, ways));
            int calm2 = Picks(guests, 2, Lift(1, ways), Lift(2, ways));
            TestContext.WriteLine($"both empty: Lift 1 {calm1}, Lift 2 {calm2}");
            Assert.AreEqual(guests.Count, calm1 + calm2, "every guest chose one of two suitable lifts");
            Assert.That(calm1, Is.InRange(140, 260), "identical lifts split the guests by the draw");

            // 100 in line on a double: (50 + ½) × 6 s − the 38 s walk ≈ 4½ min, against ~3 s at the empty lift.
            var crowded = Lift(1, ways, queued: 100);
            int fled = Picks(guests, 2, crowded, Lift(2, ways));
            int fledBack = Picks(guests, 1, Lift(1, ways), Lift(2, ways, queued: 100));
            TestContext.WriteLine($"Lift 1 crowded ({LiftWaits.Label(crowded.WaitSeconds)}): {fled}/{guests.Count} take Lift 2; Lift 2 crowded: {fledBack} take Lift 1");
            Assert.AreEqual(guests.Count, fled, "a wait of 4½ min outweighs any draw for every patience (at most 15 min)");
            Assert.AreEqual(guests.Count, fledBack, "whichever lift is crowded");

            var patient = guests.First(g => g.PatienceSeconds > crowded.WaitSeconds);
            var choice = LiftChooser.Choose(patient, new[] { crowded, Lift(2, ways) }, Seed, 1);
            TestContext.WriteLine(choice.Describe());
            StringAssert.StartsWith("Lift 2: walk 50 m · ~3 s wait · ", choice.Describe());
            StringAssert.EndsWith(" m run (best of 2 lifts)", choice.Describe());
            Assert.IsTrue(choice.Options[0].Suitable, "a patient guest considers the crowded lift too");
            Assert.Greater(choice.Options[0].TimeSeconds, choice.Options[1].TimeSeconds + 200.0);
            Assert.Greater(choice.Options[0].CycleSeconds, choice.Options[1].CycleSeconds + 200.0, "the wait lengthens the whole round");
            Assert.Less(choice.Options[0].Rate, choice.Options[1].Rate * 0.75);

            // An impatient guest does not even consider it; with every line too long it takes the best anyway.
            var hasty = guests.First(g => g.PatienceSeconds < crowded.WaitSeconds);
            var rushed = LiftChooser.Choose(hasty, new[] { crowded, Lift(2, ways) }, Seed, 1);
            StringAssert.StartsWith("too long: ~4 min wait (patience ", rushed.Options[0].Rejected);
            Assert.IsTrue(rushed.Options[0].TooLong);
            var stuck = LiftChooser.Choose(hasty, new[] { crowded, Lift(2, ways, queued: 100) }, Seed, 1);
            Assert.IsNotNull(stuck.Chosen);
            Assert.IsTrue(stuck.Impatient);
            TestContext.WriteLine(stuck.Describe());
            StringAssert.EndsWith("(every line beyond its patience)", stuck.Describe());
        }

        [Test]
        public void StandingAtALift_GuestsStayForAShortLine_AndWalkToAnotherFromALongOne()
        {
            var ways = WaysDown(out _);
            var guests = Mixed(400);

            // Here: no walk. The other lift: 40 m away (31 s on foot).
            int stayShort = Picks(guests, 1, Lift(1, ways, queued: 4, walk: 0.0), Lift(2, ways, walk: 40.0));
            int stayLong = Picks(guests, 1, Lift(1, ways, queued: 60, walk: 0.0), Lift(2, ways, walk: 40.0));
            TestContext.WriteLine($"4 in line here (~15 s): {stayShort}/{guests.Count} stay; 60 in line (~3 min): {stayLong} stay");
            Assert.GreaterOrEqual(stayShort, guests.Count * 3 / 4, "a short line is rarely worth a walk");
            Assert.LessOrEqual(stayLong, guests.Count * 5 / 100, "a long line is");
        }

        [Test]
        public void AFasterRide_IsWorthAWalk_ASlowerOneIsNot()
        {
            var ways = WaysDown(out _);
            var guests = Mixed(400);

            // Here: a 5-minute ride. Over there, 150 m away (2 min on foot): a 1½-minute ride, or the same 5 minutes.
            int walkFast = Picks(guests, 2, Lift(1, ways, walk: 0.0), Lift(2, ways, walk: 150.0, ride: 90.0));
            int walkSlow = Picks(guests, 2, Lift(1, ways, walk: 0.0), Lift(2, ways, walk: 150.0));
            TestContext.WriteLine($"{walkFast}/{guests.Count} walk to the faster lift; {walkSlow} to one as slow as here");
            Assert.AreEqual(guests.Count, walkFast);
            Assert.AreEqual(0, walkSlow);
        }

        [Test]
        public void Lifts_ClosedOrWithoutASuitableWayDown_AreRejectedWithTheReason_ElseNowhereToGo()
        {
            var ways = WaysDown(out var net);
            var cliffs = Only(ways, net, "Cliffs");
            var green = Only(ways, net, "Green Way");
            var beginner = RunChoiceTests.GuestsOf(GuestSkill.Beginner, 1)[0];
            var expert = RunChoiceTests.GuestsOf(GuestSkill.Expert, 1)[0];

            var lifts = new[] { Lift(1, cliffs), Lift(2, green, queued: 30), Lift(3, ways, open: false), Lift(4, new RunOption[0]) };
            var choice = LiftChooser.Choose(beginner, lifts, Seed, 1);
            TestContext.WriteLine(string.Join("; ", choice.Options.Select(o => o.Candidate.Name + " " + (o.Rejected ?? "suitable"))));
            Assert.AreEqual(2, choice.Chosen.Candidate.LiftId, "the only lift with a green way down, despite its line");
            Assert.AreEqual("nothing suitable from the top: black on Cliffs", choice.Options[0].Rejected);
            Assert.AreEqual("closed", choice.Options[2].Rejected);
            Assert.AreEqual("no way down from the top", choice.Options[3].Rejected);
            Assert.AreSame(green[0], choice.Chosen.BestWayDown);
            Assert.AreEqual(1, choice.SuitableCount);

            Assert.AreEqual(1, LiftChooser.Choose(expert, new[] { Lift(1, cliffs), Lift(2, green) }, Seed, 1).Chosen.Candidate.LiftId, "an expert likes the black");

            var stuck = LiftChooser.Choose(beginner, new[] { Lift(1, cliffs), Lift(3, ways, open: false) }, Seed, 1);
            Assert.IsNull(stuck.Chosen);
            Assert.AreEqual("nowhere to go: Lift 1 nothing suitable from the top: black on Cliffs; Lift 3 closed", stuck.Describe());
            Assert.IsNull(LiftChooser.Choose(beginner, new LiftCandidate[0], Seed, 1));

            var history = new GuestHistory();
            history.Record(stuck);
            Assert.AreEqual(0, history.LiftChoices, "a choice with nowhere to go is not a lift choice");
        }

        [Test]
        public void TheRunsFromTheTop_Count_LoyalGuestsKeepTheirFavourite_VarietySeekersMoveToNewRuns()
        {
            var ways = WaysDown(out var net);
            var blue = Only(ways, net, "Blue Run");
            // The green's lift also has a black run (too hard for intermediates), so it is no beginner lift (6.5b).
            var green = Only(ways, net, "Green Way").Concat(Only(ways, net, "Cliffs")).ToList();
            var loyal = RunChoiceTests.GuestsOf(GuestSkill.Intermediate, 300, 0.0, 0.1);
            var seekers = RunChoiceTests.GuestsOf(GuestSkill.Intermediate, 300, 0.9, 1.0);

            int loyalBlue = Picks(loyal, 1, Lift(1, blue), Lift(2, green));
            Assert.AreEqual(loyal.Count, loyalBlue, "intermediates like a blue (1.0) more than a green (0.6)");

            // Everyone skis the Blue Run once.
            foreach (var g in loyal.Concat(seekers)) g.History.Record(RunChooser.Choose(g, blue, Seed, 1));
            int loyalAfter = Picks(loyal, 1, Lift(1, blue), Lift(2, green));
            int seekersAfter = Picks(seekers, 2, Lift(1, blue), Lift(2, green));
            TestContext.WriteLine($"after one Blue Run: {loyalAfter}/{loyal.Count} loyal stay with it; {seekersAfter}/{seekers.Count} variety seekers go to the green they have not skied");
            Assert.AreEqual(loyal.Count, loyalAfter);
            Assert.GreaterOrEqual(seekersAfter, seekers.Count * 85 / 100);
        }

        [Test]
        public void GreenOnlyLifts_AreLeftToBeginners_WhileAnotherLiftSuits()
        {
            var ways = WaysDown(out var net);
            var blue = Only(ways, net, "Blue Run");
            var green = Only(ways, net, "Green Way");
            Assert.IsTrue(LiftChooser.IsBeginnerLift(green));
            Assert.IsFalse(LiftChooser.IsBeginnerLift(blue));
            Assert.IsFalse(LiftChooser.IsBeginnerLift(new List<RunOption>()), "no way down is no beginner lift");

            // Intermediates pass the green-only lift right here for a blue one a walk away; beginners take the green.
            var intermediates = RunChoiceTests.GuestsOf(GuestSkill.Intermediate, 200);
            var beginners = RunChoiceTests.GuestsOf(GuestSkill.Beginner, 200);
            foreach (var g in intermediates)
            {
                var c = LiftChooser.Choose(g, new[] { Lift(1, green, walk: 0.0), Lift(2, blue, walk: 300.0) }, Seed, 1);
                Assert.AreEqual(2, c.Chosen.Candidate.LiftId, c.Describe());
                var bunny = c.Options.Single(o => o.Candidate.LiftId == 1);
                Assert.IsTrue(bunny.BeginnerLift);
                Assert.AreEqual(LiftChooser.BeginnerLiftReason, bunny.Rejected);
            }

            Assert.AreEqual(beginners.Count, Picks(beginners, 1, Lift(1, green, walk: 0.0), Lift(2, blue, walk: 300.0)));

            // With only green lifts, or a line at the blue beyond its patience, an intermediate takes the green after all.
            Assert.AreEqual(intermediates.Count, Picks(intermediates, 1, Lift(1, green), Lift(3, green)) + Picks(intermediates, 3, Lift(1, green), Lift(3, green)));
            var hasty = intermediates.Where(g => g.PatienceSeconds < 1100.0).ToList();
            Assert.Greater(hasty.Count, intermediates.Count / 2);
            Assert.AreEqual(hasty.Count, Picks(hasty, 1, Lift(1, green), Lift(2, blue, queued: 400)), "a 19-minute line beyond their patience sends them to the green lift");
        }

        [Test]
        public void GuestsWhoLikeVariety_GoRoundTheLifts_LoyalGuestsKeepTheirBest()
        {
            var ways = WaysDown(out _);
            var loyal = RunChoiceTests.GuestsOf(GuestSkill.Intermediate, 300, 0.0, 0.1);
            var seekers = RunChoiceTests.GuestsOf(GuestSkill.Intermediate, 300, 0.9, 1.0);
            // Lift 1 is the better lift (no walk); Lift 2 the same lift 200 m away.
            LiftCandidate[] Both() => new[] { Lift(1, ways, walk: 0.0), Lift(2, ways, walk: 200.0) };
            Assert.AreEqual(1.0, LiftChooser.LiftNovelty(loyal[0], 1), "every lift is new before the first choice");
            Assert.AreEqual(loyal.Count, Picks(loyal, 1, Both()));
            Assert.AreEqual(seekers.Count, Picks(seekers, 1, Both()), "a new guest takes the better lift, whatever its variety");

            // Everyone has ridden Lift 1 three times today.
            foreach (var g in loyal.Concat(seekers))
            for (int d = 1; d <= 3; d++)
                g.History.Record(LiftChooser.Choose(g, new[] { Lift(1, ways) }, Seed, d));
            Assert.AreEqual(3, seekers[0].History.ChoicesOf(1));
            Assert.AreEqual(0.0, LiftChooser.LiftNovelty(seekers[0], 1));
            Assert.AreEqual(1.0, LiftChooser.LiftNovelty(seekers[0], 2));
            int loyalStay = Picks(loyal, 1, Both());
            int seekersMove = Picks(seekers, 2, Both());
            TestContext.WriteLine($"after three rides on Lift 1: {loyalStay}/{loyal.Count} loyal stay; {seekersMove}/{seekers.Count} variety seekers walk to Lift 2");
            Assert.AreEqual(loyal.Count, loyalStay);
            Assert.AreEqual(seekers.Count, seekersMove);
        }

        [Test]
        public void Choices_AreRepeatable_AndTheDecisionNumberChangesTheDraw()
        {
            var ways = WaysDown(out _);
            var guest = GuestRoster.Create(Seed, 11);
            var lifts = new[] { Lift(1, ways), Lift(2, ways), Lift(3, ways) };
            var a = LiftChooser.Choose(guest, lifts, Seed, 4);
            var b = LiftChooser.Choose(guest, lifts, Seed, 4);
            CollectionAssert.AreEqual(a.Options.Select(o => o.Score), b.Options.Select(o => o.Score));
            var c = LiftChooser.Choose(guest, lifts, Seed, 5);
            CollectionAssert.AreNotEqual(a.Options.Select(o => o.Score), c.Options.Select(o => o.Score));
        }

        [Test]
        public void DemoResort_MoreGuests_SpreadOverMoreLifts_AsLinesGrow()
        {
            var shares = new List<string>();
            double topShareFew = 0.0, topShareMany = 0.0;
            foreach (int count in new[] { 60, 300 })
            {
                using var demo = new DemoResortFixture(guests: count);
                var traffic = demo.Traffic;
                traffic.DepartureSpacingSeconds = 2f;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                traffic.AdvanceTicks(18000); // half an hour
                var lifts = demo.Lifts.Lifts.Lifts;
                int total = lifts.Sum(l => l.Operation.Queue.TotalBoarded);
                double top = lifts.Max(l => l.Operation.Queue.TotalBoarded) / (double)total;
                if (count == 60) topShareFew = top;
                else topShareMany = top;
                var roster = demo.Guests.Roster;
                TestContext.WriteLine($"{count} guests, 30 min ({watch.ElapsedMilliseconds} ms): " + string.Join(", ", lifts.Select(l =>
                    $"{l.Name} {l.Operation.Queue.TotalBoarded} (mean wait {l.Operation.Queue.MeanWaitSeconds:0} s, longest {l.Operation.Queue.LongestWaitSeconds:0} s)")));
                TestContext.WriteLine("  " + traffic.WaitLine());
                TestContext.WriteLine("  " + traffic.LiftChoiceLine());
                Assert.AreEqual(roster.Count, roster.CountIn(GuestState.Expected) + roster.CountIn(GuestState.Queueing) + roster.CountIn(GuestState.Riding)
                    + roster.CountIn(GuestState.Skiing) + roster.CountIn(GuestState.Walking), "every guest in one place");
                Assert.AreEqual(0, traffic.LeftTheTrails);
            }

            Assert.Less(topShareMany, topShareFew, "with more guests the busiest lift carries a smaller share");
        }

        [Test]
        public void DemoResort_WhoIsOnTheWayToALift_IsCountedTheSameForAllLiftsAtOnce()
        {
            using var demo = new DemoResortFixture(guests: 200);
            var traffic = demo.Traffic;
            var guest = Mixed(1)[0];
            int seen = 0;
            for (int minute = 0; minute < 20; minute++)
            {
                traffic.AdvanceTicks(600);
                foreach (var option in traffic.ChooseLift(guest, traffic.Graph.Base).Options)
                {
                    var c = option.Candidate;
                    double way = traffic.ApproachesFrom(traffic.Graph.Base, guest.Skill)[c.LiftId].Seconds;
                    Assert.AreEqual(traffic.HeadingTo(demo.Lifts.Lifts.Find(c.LiftId), way), c.Heading, $"{c.Name} after {minute + 1} min");
                    seen += c.Heading;
                }
            }

            Assert.Greater(seen, 20, "there was somebody to count");
        }

        [Test]
        public void DemoResort_ACrowdedLift_SendsArrivalsAndSkiersToOtherLifts()
        {
            using var demo = new DemoResortFixture(guests: 0);
            var traffic = demo.Traffic;
            var graph = traffic.Graph;
            var guests = Mixed(300);
            Dictionary<int, int> PicksFrom(ResortNode from) => guests.Select(g => traffic.ChooseLift(g, from)).Where(c => c?.Chosen != null)
                .GroupBy(c => c.Chosen.Candidate.LiftId).ToDictionary(p => p.Key, p => p.Count());
            string Show(Dictionary<int, int> picks) => string.Join(", ", picks.OrderBy(p => p.Key).Select(p => $"Lift {p.Key} {p.Value}"));

            var calm = PicksFrom(graph.Base);
            int busiest = calm.OrderByDescending(p => p.Value).ThenBy(p => p.Key).First().Key;
            var lift = demo.Lifts.Lifts.Find(busiest);
            var queue = lift.Operation.Queue;
            // A line that is still long after the walk from the base (chairs passing meanwhile take those in front).
            // Ten minutes of it, whatever the lift: 400 guests at 2,400 an hour, 480 at the gondola's 2,880.
            int line = (int)System.Math.Round(lift.Capacity.IdealRidersPerHour / 6.0);
            for (int i = 0; i < line; i++) queue.Join(100000 + i, 0.0);
            var crowded = PicksFrom(graph.Base);
            TestContext.WriteLine($"from the base, all lines empty: {Show(calm)}; {lift.Name} with {line} in line: {Show(crowded)}");
            TestContext.WriteLine(traffic.WaitLine());
            Assert.AreEqual(calm.Values.Sum(), crowded.Values.Sum(), "everyone still finds a lift");
            Assert.Less(crowded.TryGetValue(busiest, out int n) ? n : 0, calm[busiest] * 3 / 4, "fewer arrivals take the crowded lift");
            foreach (var g in guests)
            {
                var c = traffic.ChooseLift(g, graph.Base);
                var there = c.Options.First(o => o.Candidate.LiftId == busiest);
                if (there.BestWayDown != null && g.PatienceSeconds < there.Candidate.WaitSeconds)
                {
                    Assert.IsTrue(there.TooLong, $"{g}: a wait beyond its patience is too long");
                    Assert.AreNotEqual(busiest, c.Chosen.Candidate.LiftId, $"{g}: only the patient still take it ({c.Describe()})");
                }
            }

            // Standing at that lift's bottom after a descent.
            var bottom = graph.LiftBottom(busiest);
            var stuck = guests.Select(g => traffic.ChooseLift(g, bottom)).ToList();
            queue.Clear();
            var free = guests.Select(g => traffic.ChooseLift(g, bottom)).ToList();
            int stayFree = free.Count(c => c.Chosen?.Candidate.LiftId == busiest);
            int stayStuck = stuck.Count(c => c.Chosen?.Candidate.LiftId == busiest);
            var left = stuck.First(c => c.LeftTheLiftHere);
            TestContext.WriteLine($"at {bottom.Name}: {stayFree} stay with an empty line, {stayStuck} with {line} in line; e.g. guest {left.GuestId}: {left.Describe()}");
            Assert.Greater(stayFree, 2 * stayStuck);
            StringAssert.Contains("; here ~", left.Describe(), "the wait it walked away from");
            Assert.IsFalse(free.Concat(stuck).Any(c => c.Chosen != null && !SkillComfort.CanSki(guests.First(g => g.Id == c.GuestId).Skill, c.Chosen.BestWayDown.Hardest)),
                "every chosen lift has a way down the guest can ski");
        }
    }
}
