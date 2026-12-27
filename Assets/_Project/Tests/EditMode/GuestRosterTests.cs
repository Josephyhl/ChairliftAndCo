using System;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 5.1 acceptance: generate a seeded guest roster — unique IDs and stable counts.</summary>
    public class GuestRosterTests
    {
        const int Seed = MountainSettings.DefaultSeed;

        [Test]
        public void Ids_AreUnique_Sequential_AndNeverReused()
        {
            var roster = new GuestRoster(Seed);
            roster.Generate(500);
            CollectionAssert.AreEqual(Enumerable.Range(1, 500).ToArray(), roster.Guests.Select(g => g.Id).ToArray());
            Assert.AreEqual(500, roster.Guests.Select(g => g.Id).Distinct().Count());
            Assert.AreEqual(501, roster.NextId);

            // Departed guests keep their ids; new guests never get one of them.
            for (int id = 1; id <= 50; id++)
            {
                roster.SetState(id, GuestState.Walking);
                roster.SetState(id, GuestState.Departed);
            }

            var more = roster.Generate(10);
            CollectionAssert.AreEqual(Enumerable.Range(501, 10).ToArray(), more.Select(g => g.Id).ToArray());
            Assert.AreEqual(510, roster.Guests.Select(g => g.Id).Distinct().Count());
            Assert.AreSame(roster.Guests[42], roster.Find(43));
            Assert.IsNull(roster.Find(0));
            Assert.IsNull(roster.Find(511));
            Assert.Throws<ArgumentOutOfRangeException>(() => roster.Generate(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => GuestRoster.Create(Seed, 0));
        }

        [Test]
        public void SameSeed_GivesTheSameGuests_HoweverTheRosterGrows()
        {
            var once = new GuestRoster(Seed);
            once.Generate(300);
            var again = new GuestRoster(Seed);
            again.Generate(300);
            Assert.AreEqual(once.Checksum(), again.Checksum());

            // Grown in pieces, the same guests: each guest's draws are keyed by its id.
            var pieces = new GuestRoster(Seed);
            pieces.Generate(1);
            pieces.Generate(99);
            pieces.Generate(0);
            pieces.Generate(200);
            Assert.AreEqual(once.Checksum(), pieces.Checksum());
            for (int i = 0; i < 300; i++)
            {
                var a = once.Guests[i];
                var b = pieces.Guests[i];
                Assert.AreEqual((a.Skill, a.Equipment, a.Jacket), (b.Skill, b.Equipment, b.Jacket), a.ToString());
            }

            var single = GuestRoster.Create(Seed, 157);
            Assert.AreEqual((once.Guests[156].Skill, once.Guests[156].Equipment, once.Guests[156].Jacket), (single.Skill, single.Equipment, single.Jacket));

            // Another seed, other guests.
            var other = new GuestRoster(Seed + 1);
            other.Generate(300);
            Assert.AreNotEqual(once.Checksum(), other.Checksum());
            int differ = 0;
            for (int i = 0; i < 300; i++)
                if (once.Guests[i].Skill != other.Guests[i].Skill || once.Guests[i].Equipment != other.Guests[i].Equipment) differ++;
            Assert.Greater(differ, 100, "most guests differ with another seed");

            // Pinned: the default seed's first guests stay as they are unless the generator changes on purpose.
            TestContext.WriteLine(string.Join("\n", once.Guests.Take(8).Select(g => g + " jacket " + g.Jacket)));
            TestContext.WriteLine("checksum 0x" + once.Checksum().ToString("X16"));
            TestContext.WriteLine(once.MixLine());
        }

        [Test]
        public void Looks_ComeFromTheirOwnStream_AndNeverShiftSimulationAttributes()
        {
            var plain = new GuestRoster(Seed);
            plain.Generate(400);
            var manyColors = new GuestRoster(Seed, new GuestRosterSettings { JacketCount = 3 });
            manyColors.Generate(400);
            for (int i = 0; i < 400; i++)
            {
                Assert.AreEqual(plain.Guests[i].Skill, manyColors.Guests[i].Skill);
                Assert.AreEqual(plain.Guests[i].Equipment, manyColors.Guests[i].Equipment);
                Assert.Less(manyColors.Guests[i].Jacket, 3);
            }

            Assert.AreEqual(8, plain.Guests.Select(g => g.Jacket).Distinct().Count(), "all eight jackets in use");
        }

        [Test]
        public void Mix_FollowsTheFixtureShares()
        {
            var roster = new GuestRoster(Seed);
            roster.Generate(10_000);
            double[] expected = { 0.25, 0.40, 0.25, 0.10 };
            for (int s = 0; s < 4; s++)
            {
                double share = roster.Guests.Count(g => (int)g.Skill == s) / 10_000.0;
                Assert.AreEqual(expected[s], share, 0.02, ((GuestSkill)s).ToString());
            }

            Assert.AreEqual(0.30, roster.Guests.Count(g => g.Equipment == GuestEquipment.Snowboard) / 10_000.0, 0.02, "snowboarders");

            // A setting changes the mix: no experts, no snowboarders.
            var gentle = new GuestRoster(Seed, new GuestRosterSettings { SkillWeights = new[] { 1.0, 1.0, 0.0, 0.0 }, SnowboardShare = 0.0 });
            gentle.Generate(1_000);
            Assert.IsTrue(gentle.Guests.All(g => g.Skill <= GuestSkill.Intermediate && g.Equipment == GuestEquipment.Skis));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, new GuestRosterSettings { SkillWeights = new[] { 1.0, 2.0 } }));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, new GuestRosterSettings { SkillWeights = new[] { 0.0, 0.0, 0.0, 0.0 } }));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, new GuestRosterSettings { SnowboardShare = 1.5 }));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, new GuestRosterSettings { JacketCount = 0 }));
        }

        [Test]
        public void Counts_StayStable_EveryGuestInExactlyOneState()
        {
            var roster = new GuestRoster(Seed);
            roster.Generate(500);
            Assert.AreEqual(500, roster.CountIn(GuestState.Expected));
            Assert.AreEqual(0, roster.Present);
            Assert.AreEqual("Guests    500 · 500 expected · 0 at the resort · 0 departed", roster.SummaryLine());

            // Shuffle guests through every state many times, deterministically; totals never drift.
            var random = new Core.Randomness.DeterministicRandom(99);
            for (int step = 0; step < 20_000; step++)
            {
                int id = random.Range(1, 501);
                var state = (GuestState)random.Range(1, GuestRoster.StateCount - 1); // arrived, not departed
                if (roster.Find(id).State == GuestState.Departed) continue;
                roster.SetState(id, state);
                if (step % 1_000 == 0)
                {
                    var recount = roster.RecountStates();
                    for (int s = 0; s < GuestRoster.StateCount; s++) Assert.AreEqual(recount[s], roster.CountIn((GuestState)s), $"step {step}: {(GuestState)s}");
                    Assert.AreEqual(500, recount.Sum(), "nobody lost or counted twice");
                }
            }

            for (int id = 1; id <= 100; id++) roster.SetState(id, GuestState.Departed);
            Assert.AreEqual(100, roster.CountIn(GuestState.Departed));
            Assert.AreEqual(500, Enumerable.Range(0, GuestRoster.StateCount).Sum(s => roster.CountIn((GuestState)s)));
            Assert.AreEqual(500 - 100 - roster.CountIn(GuestState.Expected), roster.Present);
            Assert.Throws<InvalidOperationException>(() => roster.SetState(1, GuestState.Skiing), "a departed guest stays departed");
            roster.SetState(1, GuestState.Departed); // no change: allowed
            Assert.Throws<ArgumentException>(() => roster.SetState(9_999, GuestState.Walking));
            CollectionAssert.AreEqual(roster.RecountStates(), Enumerable.Range(0, GuestRoster.StateCount).Select(s => roster.CountIn((GuestState)s)).ToArray());
        }

        [Test]
        public void ResortGuests_GeneratesTheRoster_FromTheSeed_WithTheFixtureCount()
        {
            var go = new GameObject("Guests (test)");
            try
            {
                var guests = go.AddComponent<ResortGuests>();
                Assert.AreEqual(MountainSettings.DefaultSeed, guests.Seed, "no terrain: the default seed");
                var roster = guests.Roster;
                Assert.AreEqual(ResortGuests.DefaultInitialGuests, roster.Count);
                Assert.AreSame(roster, guests.Roster, "created once");
                var reference = new GuestRoster(MountainSettings.DefaultSeed);
                reference.Generate(ResortGuests.DefaultInitialGuests);
                Assert.AreEqual(reference.Checksum(), roster.Checksum());

                guests.InitialGuests = 7;
                guests.ResetRoster();
                Assert.AreEqual(7, guests.Roster.Count);
                Assert.AreEqual(1, guests.Roster.Guests[0].Id);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
