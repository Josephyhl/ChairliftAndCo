using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 6.4 acceptance: select suitable runs — beginners reject expert-only descents.</summary>
    public class RunChoiceTests
    {
        const int Seed = MountainSettings.DefaultSeed;

        static MapPoint P(double e, double n) => new MapPoint(e, n);

        static DifficultyRating Rated(DifficultyLevel level) => new DifficultyRating(level, level, DifficultyFactor.Pitch, 20, 30, 16, 0, 0, 0);

        static BuiltTrail Trail(TrailNetwork net, string name, DifficultyLevel level, TrailEnd? start, TrailEnd? end, params MapPoint[] line)
        {
            int id = net.TakeId();
            var t = new BuiltTrail(id, line, line, 16, ExclusionZone.Path(BuiltTrail.ClearingName(id), ExclusionKind.Clearing, line, 16, 0), 0,
                difficulty: Rated(level), name: name, start: start, end: end);
            net.Add(t);
            return t;
        }

        static TrailEnd Top(MapPoint p) => TrailEnd.AtStation(StarterSites.TopStationZone, p);
        static TrailEnd BasePad(MapPoint p) => TrailEnd.AtStation(StarterSites.BasePadZone, p);

        /// <summary>Guests of one skill with variety between the bounds (default profile otherwise).</summary>
        internal static IReadOnlyList<Guest> GuestsOf(GuestSkill skill, int count, double minVariety = 0.0, double maxVariety = 1.0)
        {
            var weights = new double[4];
            weights[(int)skill] = 1.0;
            var roster = new GuestRoster(Seed, new GuestRosterSettings
            {
                Profiles = new[] { new GuestProfile(GuestProfileKind.DayVisitor, 1.0) { SkillWeights = weights, MinBudget = 50, MaxBudget = 50, MinVariety = minVariety, MaxVariety = maxVariety } },
            });
            return roster.Generate(count);
        }

        /// <summary>A top station with a green, a blue, a black shortcut off the blue, a black-only run and a dead end.</summary>
        internal static (TrailNetwork net, ResortGraph graph, ResortNode top) Hill()
        {
            var net = new TrailNetwork();
            Trail(net, "Green Way", DifficultyLevel.Green, Top(P(500, 900)), BasePad(P(500, 300)), P(500, 900), P(250, 600), P(500, 300));
            var blue = Trail(net, "Blue Run", DifficultyLevel.Blue, Top(P(500, 900)), BasePad(P(500, 300)), P(500, 900), P(500, 300));
            Trail(net, "Black Chute", DifficultyLevel.Black, TrailEnd.OnTrail(blue.Id, 100, P(500, 800)), TrailEnd.OnTrail(blue.Id, 400, P(500, 500)), P(500, 800), P(560, 650), P(500, 500));
            Trail(net, "Cliffs", DifficultyLevel.Black, Top(P(500, 900)), BasePad(P(500, 300)), P(500, 900), P(700, 600), P(500, 300));
            Trail(net, "Nowhere", DifficultyLevel.Green, Top(P(500, 900)), null, P(500, 900), P(900, 800));
            var graph = ResortGraph.Build(net, null);
            return (net, graph, graph.PiecesOf(blue.Id)[0].From);
        }

        [Test]
        public void Options_AreEveryWayDown_ToALiftOrTheBase_WithTheirHardestRun()
        {
            var (net, graph, top) = Hill();
            var options = RunOptions.From(graph, top, net);
            foreach (var o in options) TestContext.WriteLine($"{o.Describe(net)} · {o.Hardest} · {o.Meters:0} m");
            CollectionAssert.AreEquivalent(new[]
            {
                "Green Way to Base", "Blue Run to Base", "Blue Run → Black Chute → Blue Run to Base", "Cliffs to Base",
            }, options.Select(o => o.Describe(net)).ToArray(), "the dead end into open terrain is no option");
            var chute = options.Single(o => o.TrailIds.Count == 3);
            Assert.AreEqual(DifficultyLevel.Black, chute.Hardest);
            Assert.AreEqual("Black Chute", chute.HardestTrailName);
            Assert.AreEqual(DifficultyLevel.Green, options.Single(o => o.Describe(net) == "Green Way to Base").Hardest);
            Assert.IsTrue(options.All(o => o.Destination == graph.Base));
            CollectionAssert.AreEqual(options.Select(o => o.Describe(net)), RunOptions.From(graph, top, net).Select(o => o.Describe(net)), "a stable order");
            Assert.IsEmpty(RunOptions.From(graph, graph.Base, net), "no way down from the base");
        }

        [Test]
        public void Beginners_RejectExpertOnlyDescents_AndEverySkillSkisWithinItsComfort()
        {
            var (net, graph, top) = Hill();
            var options = RunOptions.From(graph, top, net);
            var taken = new Dictionary<GuestSkill, Dictionary<string, int>>();
            foreach (GuestSkill skill in System.Enum.GetValues(typeof(GuestSkill)))
            {
                taken[skill] = new Dictionary<string, int>();
                foreach (var guest in GuestsOf(skill, 400))
                for (int decision = 1; decision <= 3; decision++)
                {
                    var choice = RunChooser.Choose(guest, options, Seed, decision, top);
                    Assert.IsFalse(choice.Forced, $"{guest}: a green way down suits everyone");
                    Assert.IsTrue(SkillComfort.CanSki(skill, choice.Chosen.Option.Hardest), $"{guest} took {choice.Chosen.Option.Describe(net)}");
                    foreach (var o in choice.Options)
                        Assert.AreEqual(!SkillComfort.CanSki(skill, o.Option.Hardest), o.Rejected != null, o.Option.Describe(net));
                    string key = choice.Chosen.Option.Describe(net);
                    taken[skill][key] = taken[skill].TryGetValue(key, out int n) ? n + 1 : 1;
                    guest.History.Record(choice);
                }

                TestContext.WriteLine(skill + ": " + string.Join(" · ", taken[skill].OrderByDescending(p => p.Value).Select(p => $"{p.Key} ×{p.Value}")));
            }

            // Beginners: only the green; the expert-only run and the black shortcut are rejected with reasons.
            CollectionAssert.AreEquivalent(new[] { "Green Way to Base" }, taken[GuestSkill.Beginner].Keys);
            var first = RunChooser.Choose(GuestsOf(GuestSkill.Beginner, 1)[0], options, Seed, 1, top);
            CollectionAssert.AreEquivalent(new[] { "too hard: blue on Blue Run", "too hard: black on Black Chute", "too hard: black on Cliffs" },
                first.Options.Where(o => !o.Suitable).Select(o => o.Rejected).ToArray());
            StringAssert.Contains("best of 1 suitable; 3 too hard", first.Describe(net));

            // Intermediates: never black, mostly the blue they like best.
            Assert.IsFalse(taken[GuestSkill.Intermediate].Keys.Any(k => k.Contains("Cliffs") || k.Contains("Chute")));
            Assert.Greater(taken[GuestSkill.Intermediate]["Blue Run to Base"], 0.6 * 1200);

            // Advanced and experts: mostly the black ways down.
            foreach (var skill in new[] { GuestSkill.Advanced, GuestSkill.Expert })
            {
                int black = taken[skill].Where(p => p.Key.Contains("Cliffs") || p.Key.Contains("Chute")).Sum(p => p.Value);
                Assert.Greater(black, 0.6 * 1200, skill.ToString());
            }
        }

        [Test]
        public void TheSnow_MovesGuestsToWhatTheyLikeBetter_ButNeverAboveTheirSkill()
        {
            var (net, graph, top) = Hill();
            var options = RunOptions.From(graph, top, net);
            int Take(GuestSkill skill, string way) => GuestsOf(skill, 300).Count(g => RunChooser.Choose(g, options, Seed, 1, top).Chosen.Option.Describe(net) == way);
            int before = Take(GuestSkill.Intermediate, "Blue Run to Base");
            foreach (var option in options) option.SnowAppeal = option.Hardest == DifficultyLevel.Blue ? new[] { -0.5, -0.5, -0.5, -0.5 } : new double[4];
            int after = Take(GuestSkill.Intermediate, "Blue Run to Base");
            Assert.Less(after, before / 2, "the blue is icy");
            Assert.AreEqual(300, after + Take(GuestSkill.Intermediate, "Green Way to Base"));
            foreach (var option in options) option.SnowAppeal = new[] { -2.0, -2.0, -2.0, -2.0 };
            Assert.AreEqual(300, Take(GuestSkill.Beginner, "Green Way to Base"), "bad snow everywhere: they still ski");
        }

        [Test]
        public void Variety_SpreadsExperts_OverRunsNotYetSkied_AndChoicesRepeatForTheSameDraw()
        {
            var (net, graph, top) = Hill();
            var options = RunOptions.From(graph, top, net);
            var cliffs = options.Single(o => o.Describe(net) == "Cliffs to Base");

            // First choice of every expert: mostly the black-only Cliffs (best liked).
            int ShareOfCliffs(IReadOnlyList<Guest> guests, int decision) =>
                guests.Count(g => RunChooser.Choose(g, options, Seed, decision, top).Chosen.Option == cliffs);

            var keen = GuestsOf(GuestSkill.Expert, 300, 0.8, 1.0);
            var loyal = GuestsOf(GuestSkill.Expert, 300, 0.0, 0.1);
            Assert.Greater(ShareOfCliffs(keen, 1), 200);
            Assert.Greater(ShareOfCliffs(loyal, 1), 200);

            // After skiing Cliffs once, variety seekers mostly try something new; loyal experts mostly stay.
            foreach (var g in keen.Concat(loyal))
                g.History.Record(RunChooser.Choose(g, new[] { cliffs }, Seed, 1, top));
            int keenAgain = ShareOfCliffs(keen, 2), loyalAgain = ShareOfCliffs(loyal, 2);
            TestContext.WriteLine($"after one run on Cliffs: {keenAgain}/300 keen and {loyalAgain}/300 loyal experts ski it again");
            Assert.Less(keenAgain, 120, "variety seekers try another way");
            Assert.Greater(loyalAgain, 200, "loyal experts keep their favourite");
            Assert.IsTrue(keen.All(g => g.History.RunsOn(cliffs.HardestTrailId) == 1 && g.History.Descents == 1));

            // The same guest, decision and seed: the same choice; another seed can differ.
            var g0 = keen[0];
            var a = RunChooser.Choose(g0, options, Seed, 5, top);
            var b = RunChooser.Choose(g0, options, Seed, 5, top);
            Assert.AreSame(a.Chosen.Option, b.Chosen.Option);
            CollectionAssert.AreEqual(a.Options.Select(o => o.Score), b.Options.Select(o => o.Score));
            Assert.IsNull(RunChooser.Choose(g0, new RunOption[0], Seed, 1));
        }

        [Test]
        public void WithNothingSuitable_TheGuestTakesTheEasiestWayDown_MarkedForced()
        {
            var net = new TrailNetwork();
            var cliffs = Trail(net, "Cliffs", DifficultyLevel.Black, Top(P(500, 900)), BasePad(P(500, 300)), P(500, 900), P(700, 600), P(500, 300));
            Trail(net, "Steep Blue", DifficultyLevel.Blue, Top(P(500, 900)), BasePad(P(500, 300)), P(500, 900), P(300, 600), P(500, 300));
            var graph = ResortGraph.Build(net, null);
            var top = graph.PiecesOf(cliffs.Id)[0].From;
            var options = RunOptions.From(graph, top, net);
            var beginner = GuestsOf(GuestSkill.Beginner, 1)[0];
            var choice = RunChooser.Choose(beginner, options, Seed, 1, top);
            Assert.IsTrue(choice.Forced);
            Assert.AreEqual(0, choice.SuitableCount);
            Assert.AreEqual("Steep Blue to Base", choice.Chosen.Option.Describe(net), "the easiest: blue rather than black");
            Assert.AreEqual("Steep Blue to Base (forced: nothing suitable, easiest taken)", choice.Describe(net));
            beginner.History.Record(choice);
            Assert.AreEqual(1, beginner.History.ForcedDescents);
            var intermediate = GuestsOf(GuestSkill.Intermediate, 1)[0];
            Assert.IsFalse(RunChooser.Choose(intermediate, options, Seed, 1, top).Forced);
        }

        [Test]
        public void DemoResort_EachSkillChoosesWithinItsComfort_FromEveryLiftTop()
        {
            using var demo = new DemoResortFixture(guests: 0);
            var trails = demo.Trails.Network;
            var traffic = demo.Traffic;
            var roster = new GuestRoster(Seed);
            roster.Generate(2_000);
            foreach (var lift in demo.Lifts.Lifts.Lifts)
            {
                var options = traffic.OptionsFromTop(lift.Id);
                Assert.Greater(options.Count, 0, lift.Name);
                var easiest = options.Min(o => o.Hardest);
                var bySkill = new Dictionary<GuestSkill, (int forced, Dictionary<DifficultyLevel, int> hardest)>();
                foreach (var g in roster.Guests)
                {
                    var c = RunChooser.Choose(g, options, Seed, 1);
                    if (!bySkill.TryGetValue(g.Skill, out var tally)) tally = (0, new Dictionary<DifficultyLevel, int>());
                    if (c.Forced) tally.forced++;
                    else Assert.IsTrue(SkillComfort.CanSki(g.Skill, c.Chosen.Option.Hardest), $"{lift.Name}: {g} took {c.Chosen.Option.Describe(trails)}");
                    Assert.AreEqual(!SkillComfort.CanSki(g.Skill, easiest), c.Forced, $"{lift.Name}: forced exactly when even the easiest way is too hard");
                    var h = c.Chosen.Option.Hardest;
                    tally.hardest[h] = tally.hardest.TryGetValue(h, out int n) ? n + 1 : 1;
                    bySkill[g.Skill] = tally;
                }

                TestContext.WriteLine($"{lift.Name}: {options.Count} ways down, easiest {easiest}, hardest {options.Max(o => o.Hardest)}");
                foreach (var pair in bySkill.OrderBy(p => p.Key))
                    TestContext.WriteLine($"  {pair.Key}: {pair.Value.forced} forced; hardest run taken " + string.Join(", ", pair.Value.hardest.OrderBy(p => p.Key).Select(p => $"{p.Key} ×{p.Value}")));
            }

            // Beginners find green ways down from the two beginner lifts and, on the long gentle runs, from the summit
            // and the west shoulder (rated by the largest share of their length, D122); the starter double has only blue ones.
            foreach (int id in new[] { 2, 3, 4, 5 }) Assert.AreEqual(DifficultyLevel.Green, traffic.OptionsFromTop(id).Min(o => o.Hardest));
            Assert.AreEqual(DifficultyLevel.Blue, traffic.OptionsFromTop(1).Min(o => o.Hardest));

            // At the summit, experts mostly take a way down with black on it; intermediates never.
            var summit = traffic.OptionsFromTop(2);
            var experts = roster.Guests.Where(g => g.Skill == GuestSkill.Expert).ToArray();
            int black = experts.Count(g => RunChooser.Choose(g, summit, Seed, 1).Chosen.Option.Hardest >= DifficultyLevel.Black);
            Assert.Greater(black, experts.Length / 2, "experts favour the black shortcuts");
            Assert.IsTrue(roster.Guests.Where(g => g.Skill == GuestSkill.Intermediate).All(g => RunChooser.Choose(g, summit, Seed, 1).Chosen.Option.Hardest <= DifficultyLevel.Blue));
        }
    }
}
