using System;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 6.1 acceptance: define guest profiles — inspect skill and budget distributions.</summary>
    public class GuestProfileTests
    {
        const int Seed = MountainSettings.DefaultSeed;
        const int Many = 20_000;

        [Test]
        public void Distributions_FollowEachProfile()
        {
            var roster = new GuestRoster(Seed);
            roster.Generate(Many);
            var mix = roster.Mix();
            TestContext.WriteLine(mix.Table());
            var profiles = GuestProfile.Defaults();
            double totalWeight = profiles.Sum(p => p.Weight);
            Assert.AreEqual(Many, mix.Count);

            foreach (var profile in profiles)
            {
                string name = GuestProfile.PluralName(profile.Kind);
                var guests = roster.Guests.Where(g => g.Profile == profile.Kind).ToArray();
                Assert.AreEqual(profile.Weight / totalWeight, guests.Length / (double)Many, 0.015, name + " share");
                Assert.AreEqual(guests.Length, mix.CountOf(profile.Kind));

                double skillTotal = profile.SkillWeights.Sum();
                for (int s = 0; s < 4; s++)
                {
                    int count = guests.Count(g => (int)g.Skill == s);
                    Assert.AreEqual(count, mix.CountOf(profile.Kind, (GuestSkill)s));
                    Assert.AreEqual(profile.SkillWeights[s] / skillTotal, count / (double)guests.Length, 0.03, $"{name}: {(GuestSkill)s}");
                    if (profile.SkillWeights[s] == 0.0) Assert.AreEqual(0, count, $"{name}: no {(GuestSkill)s}");
                }

                Assert.AreEqual(profile.SnowboardShare, guests.Count(g => g.Equipment == GuestEquipment.Snowboard) / (double)guests.Length, 0.03, name + " snowboarders");
                Assert.AreEqual(profile.SeasonPassShare, guests.Count(g => g.Admission == GuestAdmission.SeasonPass) / (double)guests.Length, 0.03, name + " passes");
                Assert.AreEqual(profile.OwnGearShare, guests.Count(g => g.OwnsGear) / (double)guests.Length, 0.03, name + " own gear");

                // Budgets: whole $5 steps inside the bounds, centred on the middle (triangular), both ends reached.
                Assert.IsTrue(guests.All(g => g.Budget >= profile.MinBudget && g.Budget <= profile.MaxBudget), name + " budget bounds");
                Assert.IsTrue(guests.All(g => g.Budget % GuestProfile.BudgetStepDollars == 0), name + " budget steps");
                double middle = 0.5 * (profile.MinBudget + profile.MaxBudget);
                double spread = profile.MaxBudget - profile.MinBudget;
                Assert.AreEqual(middle, guests.Average(g => (double)g.Budget), 0.02 * spread, name + " mean budget");
                double nearMiddle = guests.Count(g => Math.Abs(g.Budget - middle) <= 0.25 * spread) / (double)guests.Length;
                // Triangular: about three quarters within a quarter of the range of the middle (rounding to $5 adds a
                // little on narrow ranges); evenly spread budgets would give one half.
                Assert.That(nearMiddle, Is.InRange(0.70, 0.90), name + " budgets near the middle");
                Assert.AreEqual(profile.MinBudget, guests.Min(g => g.Budget), 10, name + " lowest budget");
                Assert.AreEqual(profile.MaxBudget, guests.Max(g => g.Budget), 10, name + " highest budget");

                Assert.IsTrue(guests.All(g => g.PatienceSeconds >= profile.MinPatienceSeconds && g.PatienceSeconds <= profile.MaxPatienceSeconds && g.PatienceSeconds == Math.Round(g.PatienceSeconds)), name + " patience");
                Assert.AreEqual(0.5 * (profile.MinPatienceSeconds + profile.MaxPatienceSeconds), guests.Average(g => g.PatienceSeconds), 0.03 * (profile.MaxPatienceSeconds - profile.MinPatienceSeconds), name + " mean patience");
                Assert.IsTrue(guests.All(g => g.Variety >= profile.MinVariety && g.Variety <= profile.MaxVariety), name + " variety");
            }

            // The panel's counts agree with the guests themselves.
            Assert.AreEqual(roster.Guests.Count(g => g.Admission == GuestAdmission.SeasonPass), mix.SeasonPasses);
            Assert.AreEqual(roster.Guests.Count(g => g.NeedsRental), mix.Renting);
            Assert.AreEqual(roster.Guests.Sum(g => g.Budget), mix.TotalBudget);
            var sorted = roster.Guests.Select(g => g.Budget).OrderBy(b => b).ToArray();
            Assert.AreEqual(sorted[Many / 2 - 1], mix.BudgetQuantile(0.5));
            Assert.AreEqual(sorted[0], mix.MinBudget);
            Assert.AreEqual(sorted[Many - 1], mix.MaxBudget);
            for (int band = 0; band < GuestMix.BudgetBands; band++)
                Assert.AreEqual(roster.Guests.Count(g => GuestMix.BandOf(g.Budget) == band), mix.InBand(band), "band " + band);
            Assert.AreEqual(Many, Enumerable.Range(0, GuestMix.BudgetBands).Sum(mix.InBand));
        }

        [Test]
        public void TheResortMix_IsPlausible_BeginnersLearn_ExpertsSeekVariety_PassholdersStillSpend()
        {
            var roster = new GuestRoster(Seed);
            roster.Generate(Many);
            var guests = roster.Guests;
            var mix = roster.Mix();

            // Overall skill mix of a small resort: about a quarter beginners, few experts.
            Assert.AreEqual(0.24, mix.CountOf(GuestSkill.Beginner) / (double)Many, 0.02, "beginners");
            Assert.AreEqual(0.36, mix.CountOf(GuestSkill.Intermediate) / (double)Many, 0.02, "intermediates");
            Assert.AreEqual(0.28, mix.CountOf(GuestSkill.Advanced) / (double)Many, 0.02, "advanced");
            Assert.AreEqual(0.12, mix.CountOf(GuestSkill.Expert) / (double)Many, 0.02, "experts");

            // Most beginners are first-timers, and nearly all first-timers rent.
            Assert.Greater(mix.CountOf(GuestProfileKind.FirstTimer, GuestSkill.Beginner) / (double)mix.CountOf(GuestSkill.Beginner), 0.65);
            var firstTimers = guests.Where(g => g.Profile == GuestProfileKind.FirstTimer).ToArray();
            Assert.Greater(firstTimers.Count(g => g.NeedsRental) / (double)firstTimers.Length, 0.9);
            Assert.IsTrue(firstTimers.All(g => g.Admission == GuestAdmission.DayTicket));

            // Experts value variety more than beginners do.
            double expertVariety = guests.Where(g => g.Skill == GuestSkill.Expert).Average(g => g.Variety);
            double beginnerVariety = guests.Where(g => g.Skill == GuestSkill.Beginner).Average(g => g.Variety);
            Assert.Greater(expertVariety, beginnerVariety + 0.4, $"experts {expertVariety:0.00}, beginners {beginnerVariety:0.00}");

            // Passholders may still buy lunch or rent equipment.
            var passholders = guests.Where(g => g.Admission == GuestAdmission.SeasonPass).ToArray();
            Assert.IsTrue(passholders.All(g => g.Budget > 0), "every passholder has money to spend");
            Assert.Greater(passholders.Count(g => g.NeedsRental), 50, "some passholders rent");

            // Day-ticket guests have more to spend than passholders, whose pass is already paid.
            Assert.Greater(guests.Where(g => g.Admission == GuestAdmission.DayTicket).Average(g => g.Budget),
                passholders.Average(g => g.Budget) + 40);
        }

        [Test]
        public void TheRosterLines_ShowTheDistributions()
        {
            var roster = new GuestRoster(Seed);
            roster.Generate(100);
            var mix = roster.Mix();
            TestContext.WriteLine(mix.ProfileLine());
            TestContext.WriteLine(roster.MixLine());
            TestContext.WriteLine(mix.BudgetLine());
            TestContext.WriteLine(mix.BudgetBandsLine());
            StringAssert.StartsWith("Profiles  ", mix.ProfileLine());
            StringAssert.StartsWith("Budget    median $", mix.BudgetLine());
            StringAssert.StartsWith("Budgets   ", mix.BudgetBandsLine());
            Assert.AreEqual(100, Enumerable.Range(0, GuestMix.ProfileCount).Sum(p => mix.CountOf((GuestProfileKind)p)));

            // Exact lines from a set whose draws are fixed: one profile, every range a single value.
            var fixedSet = new GuestRosterSettings
            {
                Profiles = new[]
                {
                    new GuestProfile(GuestProfileKind.Passholder, 1.0)
                    {
                        SkillWeights = new[] { 0.0, 1.0, 0.0, 0.0 }, SnowboardShare = 0.0, SeasonPassShare = 1.0, OwnGearShare = 0.0,
                        MinBudget = 40, MaxBudget = 40, MinPatienceSeconds = 300, MaxPatienceSeconds = 300, MinVariety = 0.5, MaxVariety = 0.5,
                    },
                },
            };
            var fixedRoster = new GuestRoster(Seed, fixedSet);
            fixedRoster.Generate(3);
            var fixedMix = fixedRoster.Mix();
            Assert.AreEqual("Profiles  0 first-timers · 0 day visitors · 3 passholders · 0 enthusiasts", fixedMix.ProfileLine());
            Assert.AreEqual("Budget    median $40 · middle half $40–$40 · $40–$40 · 3 passes · 3 renting", fixedMix.BudgetLine());
            Assert.AreEqual("Budgets   3 under $50 · 0 $50–99 · 0 $100–149 · 0 $150+", fixedMix.BudgetBandsLine());
            Assert.AreEqual("Mix       0 beginner · 3 intermediate · 0 advanced · 0 expert · 0 on snowboards", fixedRoster.MixLine());
            Assert.AreEqual(300.0, fixedRoster.Guests[2].PatienceSeconds);
            Assert.AreEqual(0.5, fixedRoster.Guests[2].Variety);

            var empty = GuestMix.Of(Array.Empty<Guest>());
            Assert.AreEqual("Budget    median $0 · middle half $0–$0 · $0–$0 · 0 passes · 0 renting", empty.BudgetLine());
            Assert.AreEqual(0, GuestMix.BandOf(49));
            Assert.AreEqual(1, GuestMix.BandOf(50));
            Assert.AreEqual(3, GuestMix.BandOf(150));
            Assert.AreEqual(3, GuestMix.BandOf(10_000));
        }

        [Test]
        public void Profiles_ChangeTheGuests_OnlyThroughTheirSettings_AndInvalidSetsAreRefused()
        {
            // Only first-timers: all on day tickets, beginners or intermediates.
            var learners = GuestProfile.Defaults().Where(p => p.Kind == GuestProfileKind.FirstTimer).ToArray();
            var roster = new GuestRoster(Seed, new GuestRosterSettings { Profiles = learners });
            roster.Generate(2_000);
            Assert.IsTrue(roster.Guests.All(g => g.Profile == GuestProfileKind.FirstTimer && g.Skill <= GuestSkill.Intermediate && g.Admission == GuestAdmission.DayTicket));

            // A zero weight removes a kind.
            var noEnthusiasts = GuestProfile.Defaults();
            noEnthusiasts.Single(p => p.Kind == GuestProfileKind.Enthusiast).Weight = 0.0;
            var without = new GuestRoster(Seed, new GuestRosterSettings { Profiles = noEnthusiasts });
            without.Generate(2_000);
            Assert.AreEqual(0, without.Mix().CountOf(GuestProfileKind.Enthusiast));

            // Every guest still comes from its own sequence: the same seed and settings, the same guests.
            var again = new GuestRoster(Seed, new GuestRosterSettings { Profiles = GuestProfile.Defaults() });
            again.Generate(500);
            var reference = new GuestRoster(Seed);
            reference.Generate(500);
            Assert.AreEqual(reference.Checksum(), again.Checksum());
            Assert.AreEqual(reference.Guests.Select(GuestRosterTests.Attributes).ToArray(), again.Guests.Select(GuestRosterTests.Attributes).ToArray());

            GuestRosterSettings With(Action<GuestProfile> change)
            {
                var set = GuestProfile.Defaults();
                change(set[1]);
                return new GuestRosterSettings { Profiles = set };
            }

            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, new GuestRosterSettings { Profiles = Array.Empty<GuestProfile>() }));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, new GuestRosterSettings { Profiles = null }));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, new GuestRosterSettings { Profiles = GuestProfile.Defaults().Select(p => { p.Weight = 0.0; return p; }).ToArray() }));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, new GuestRosterSettings
            {
                Profiles = new[] { new GuestProfile(GuestProfileKind.DayVisitor, 1.0), new GuestProfile(GuestProfileKind.DayVisitor, 1.0) },
            }), "a kind twice");
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, With(p => p.Weight = -1.0)));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, With(p => p.SkillWeights = new[] { 1.0, 2.0 })));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, With(p => p.SkillWeights = new[] { 0.0, 0.0, 0.0, 0.0 })));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, With(p => p.SnowboardShare = 1.5)));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, With(p => p.SeasonPassShare = -0.1)));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, With(p => p.OwnGearShare = double.NaN)));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, With(p => { p.MinBudget = 100; p.MaxBudget = 50; })));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, With(p => p.MinBudget = -5)));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, With(p => { p.MinPatienceSeconds = 600; p.MaxPatienceSeconds = 300; })));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, With(p => p.MaxVariety = 1.5)));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, new GuestRosterSettings { JacketCount = 0 }));
        }
    }
}
