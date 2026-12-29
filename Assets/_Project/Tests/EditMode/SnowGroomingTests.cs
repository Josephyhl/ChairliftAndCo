using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>The snowcats: who grooms what, on which way, and what it does and costs (Step 10.7).</summary>
    public sealed class SnowGroomingTests
    {
        static readonly SnowPack Bumpy = new SnowPack { NaturalCm = 60, Bumps = 1 };

        /// <summary>A trail of 600 × 24 m has 15,034 m²: a used snowcat manages almost four of them in a night.</summary>
        static TrailSnow Trail(SnowLab lab, double east, SnowPack snow, GroomingPolicy policy = GroomingPolicy.Automatic, CarePriority priority = CarePriority.Normal)
        {
            var trail = lab.Snow.Of(lab.Trail(east).Id);
            for (int i = 0; i < trail.Segments.Count; i++) trail.Put(i, snow);
            trail.Care.Grooming = policy;
            trail.Care.Groomers = priority;
            return trail;
        }

        static SnowLab Lab(params GroomerKind[] fleet)
        {
            var economy = new EconomySettings();
            economy.Grooming.FleetAtStart = fleet;
            var lab = new SnowLab(economy: economy);
            lab.Mountain.StartSeason(1);
            return lab;
        }

        static bool IsGroomed(SnowLab lab, TrailSnow trail) => trail.Segments.All(s => trail.ConditionOf(s.Index, lab.Snow.Settings) == SnowCondition.Groomed);

        [Test]
        public void TheFleetStartsWithAUsedOne_AndOthersAreBought()
        {
            var lab = new SnowLab(cash: 300_000);
            var grooming = lab.Mountain.Grooming;
            Assert.AreEqual(new[] { GroomerKind.Used }, grooming.Fleet.Select(cat => cat.Kind));
            Assert.AreEqual(new[] { (40_000L, 60_000.0, 300L), (100_000L, 120_000.0, 500L), (200_000L, 200_000.0, 750L) }, grooming.Settings.Kinds.Select(k => (k.Dollars, k.SquareMetersPerNight, k.NightDollars)));
            Assert.IsTrue(grooming.Buy(GroomerKind.Advanced, lab.Funds));
            Assert.IsTrue(grooming.Buy(GroomerKind.Standard, lab.Funds));
            Assert.IsFalse(grooming.Buy(GroomerKind.Used, lab.Funds), "no cash left");
            Assert.AreEqual(0, lab.Funds.Balance);
            Assert.AreEqual(new[] { 1, 2, 3 }, grooming.Fleet.Select(cat => cat.Id));
            Assert.AreEqual(380_000.0, grooming.SquareMetersPerNight);
            Assert.IsTrue(lab.Funds.Entries.All(e => e.Category == LedgerCategory.Construction && e.Source.Kind == LedgerSourceKind.Snowcat));
            lab.Funds.Unlimited = true;
            for (int i = 3; i < grooming.Settings.MostSnowcats; i++) Assert.IsTrue(grooming.Buy(GroomerKind.Used, lab.Funds));
            Assert.IsFalse(grooming.Buy(GroomerKind.Used, lab.Funds), "the garage is full");
        }

        [Test]
        public void ANightsWork_TakesMogulsAndIceAway_PacksPowder_AndMakesNoSnow()
        {
            var lab = Lab(GroomerKind.Advanced);
            var trails = new[]
            {
                Trail(lab, 300, Bumpy), Trail(lab, 400, new SnowPack { NaturalCm = 60, Ice = 1 }), Trail(lab, 600, new SnowPack { NaturalCm = 40, LooseCm = 30 }),
                Trail(lab, 700, new SnowPack { NaturalCm = 9 }, GroomingPolicy.Daily), Trail(lab, 800, new SnowPack { NaturalCm = 5 }, GroomingPolicy.Daily),
            };
            double water = trails.Sum(t => t.WaterCubicMeters(lab.Snow.Settings));
            lab.Mountain.RunTo(33.0);
            foreach (var trail in trails.Take(3)) Assert.IsTrue(IsGroomed(lab, trail), "trail " + trail.Trail.Id);
            Assert.Less(trails[2][0].DepthCm, 70.0, "fresh snow is packed");
            Assert.AreEqual(SnowCondition.ThinCover, trails[3].MainCondition(lab.Snow.Settings), "groomed, and still too little of it");
            Assert.Greater(trails[3].LastGroomed(0), 0.0);
            Assert.AreEqual(TrailSnow.Never, trails[4].LastGroomed(0), "it would tear the ground up");
            Assert.AreEqual(water, trails.Sum(t => t.WaterCubicMeters(lab.Snow.Settings)) + lab.Snow.MeltedCubicMeters, 0.01, "not a flake more or less");
            CollectionAssert.AreEquivalent(trails.Take(4).Select(t => t.Trail.Id), lab.Mountain.Night.Groomed);
        }

        [Test]
        public void EachTrail_IsGroomedAsOftenAsThePlayerWants_AutomaticallyWhenItHelps()
        {
            var lab = Lab(GroomerKind.Advanced);
            var policies = new[] { GroomingPolicy.Daily, GroomingPolicy.EverySecondDay, GroomingPolicy.EveryThirdDay, GroomingPolicy.Never, GroomingPolicy.Automatic };
            var trails = policies.Select((policy, i) => Trail(lab, 300 + 100 * i, Bumpy, policy)).ToArray();
            var nights = trails.Select(_ => 0).ToArray();
            for (int day = 2; day <= 7; day++)
            {
                lab.Mountain.RunTo(lab.Mountain.OpeningOf(day));
                for (int i = 0; i < trails.Length; i++) if (lab.Mountain.Night.Groomed.Contains(trails[i].Trail.Id)) nights[i]++;
            }

            Assert.AreEqual(new[] { 6, 3, 2, 0, 1 }, nights, "nobody skied: the automatic one stays good after the first night");
            foreach (var s in trails[4].Segments) trails[4].Put(s.Index, Bumpy);
            lab.Days(1);
            Assert.IsTrue(IsGroomed(lab, trails[4]));

            // Skill decides: experts like their moguls on a double black.
            var expert = lab.Snow.Of(lab.Trail(200, level: DifficultyLevel.DoubleBlack).Id);
            foreach (var s in expert.Segments) expert.Put(s.Index, Bumpy);
            lab.Days(1);
            CollectionAssert.DoesNotContain(lab.Mountain.Night.Groomed, expert.Trail.Id);
        }

        [Test]
        public void WhenTheNightIsTooShort_ThoseWithPriorityAreDone_AndTheRestIsNamed()
        {
            var lab = Lab(GroomerKind.Used);
            var trails = Enumerable.Range(0, 6).Select(i => Trail(lab, 200 + 100 * i, Bumpy, GroomingPolicy.Daily, i == 4 ? CarePriority.High : i == 0 ? CarePriority.Low : CarePriority.Normal)).ToArray();
            lab.Mountain.RunTo(33.0);
            var grooming = lab.Mountain.Grooming;
            Assert.IsTrue(IsGroomed(lab, trails[4]), "the first in line");
            Assert.IsFalse(IsGroomed(lab, trails[0]), "the last");
            double done = trails.Sum(t => t.Segments.Where(s => t.LastGroomed(s.Index) > 0.0).Sum(s => s.AreaSquareMeters)), all = trails.Sum(t => t.AreaSquareMeters);
            Assert.That(done, Is.InRange(58_000.0, 60_000.0), "a full night");
            Assert.AreEqual(all - done, grooming.LeftOverSquareMeters, 1.0);
            CollectionAssert.Contains(grooming.LeftOver, trails[0].Trail.Id);
            CollectionAssert.DoesNotContain(grooming.LeftOver, trails[4].Trail.Id);
            lab.Days(1);
            Assert.IsTrue(IsGroomed(lab, trails[5]), "who was left out is more urgent the next night");
        }

        [Test]
        public void ACrewThatManagesTheGroundTogether_LeavesNoStretchOver()
        {
            var lab = Lab(GroomerKind.Used, GroomerKind.Used);
            var trails = Enumerable.Range(0, 6).Select(i => Trail(lab, 200 + 100 * i, Bumpy, GroomingPolicy.Daily)).ToList();
            var grooming = lab.Mountain.Grooming;
            grooming.Settings.Kinds[(int)GroomerKind.Used].SquareMetersPerNight = trails.Sum(t => t.AreaSquareMeters) / 2.0 + 1.0; // hardly more than there is to do
            Assert.IsEmpty(lab.Mountain.GroomingAhead().LeftOver);
            lab.Mountain.RunTo(33.0);
            Assert.IsEmpty(grooming.LeftOver);
            foreach (var trail in trails) Assert.IsTrue(IsGroomed(lab, trail), trail.Trail.Name);
        }

        [Test]
        public void OnlyAsManyGoOutAsTheWorkNeeds_TheCheapestThatManage()
        {
            var grooming = Lab(GroomerKind.Used, GroomerKind.Standard, GroomerKind.Advanced, GroomerKind.Used).Mountain.Grooming;
            GroomerKind[] Crew(double area) => grooming.CrewFor(area).Select(cat => cat.Kind).ToArray();
            Assert.IsEmpty(Crew(0));
            Assert.AreEqual(new[] { GroomerKind.Used }, Crew(60_000));
            Assert.AreEqual(new[] { GroomerKind.Standard }, Crew(61_000), "$500 instead of $600 for two used ones");
            Assert.AreEqual(new[] { GroomerKind.Advanced }, Crew(200_000));
            Assert.AreEqual(4, Crew(1_000_000).Length);
        }

        [Test]
        public void SnowcatsArePaidByTheNightTheyGoOut_Once()
        {
            var lab = Lab(GroomerKind.Used, GroomerKind.Used);
            var trail = Trail(lab, 500, Bumpy, GroomingPolicy.EverySecondDay);
            lab.Mountain.RunTo(33.0);
            lab.Mountain.Pay("night", 0.0);
            lab.Mountain.Pay("night", 0.0);
            Assert.AreEqual(300_00, lab.Funds.Entries.Single().Cents, "one of the two was enough");
            Assert.AreEqual((LedgerCategory.Grooming, LedgerSourceKind.Resort), (lab.Funds.Entries[0].Category, lab.Funds.Entries[0].Source.Kind));
            lab.Funds.Ledger.StartDay(2);
            lab.Days(1);
            lab.Mountain.Pay("night", 0.0);
            Assert.AreEqual(1, lab.Funds.Entries.Count, "it stayed in tonight");
            trail.Care.Grooming = GroomingPolicy.Never;
            lab.Days(5);
            Assert.AreEqual(0.0, lab.Mountain.Grooming.OwedCents);
            Assert.AreEqual(300_00, FinancialReport.Of(lab.Funds.Ledger, 1, 2).Segments[0].ExpenseCents, "part of the skiing");
        }

        [Test]
        public void ASnowcat_DrivesARealWay_UpAndDownTheTrailAndHomeBeforeTheMorning()
        {
            var lab = Lab(GroomerKind.Used);
            var trails = new[] { Trail(lab, 500, Bumpy), Trail(lab, 620, Bumpy) };
            Assert.AreEqual(GroomerActivity.Parked, lab.Mountain.Groomers.Single().Activity);
            var parked = lab.Mountain.Groomers.Single().Position;
            GroomerView before = lab.Mountain.Groomers.Single();
            var seen = new HashSet<GroomerActivity>();
            double share = 0.0;
            const double step = 0.01;
            for (double hour = 9.0; hour <= 33.0; hour += step)
            {
                lab.Mountain.RunTo(hour);
                var now = lab.Mountain.Groomers.Single();
                double meters = Math.Sqrt(Math.Pow(now.Position.East - before.Position.East, 2) + Math.Pow(now.Position.North - before.Position.North, 2));
                Assert.LessOrEqual(meters, 4.0 * 3600.0 * step + 7.0, "it never jumps, " + hour);
                seen.Add(now.Activity);
                if (now.Activity == GroomerActivity.Grooming)
                {
                    var on = trails.Single(t => t.Trail.Id == now.TrailId).Trail;
                    Assert.LessOrEqual(Math.Abs(now.Position.East - on.Centerline[0].East), 12.0, "on the trail");
                    Assert.That(now.HeadingDegrees, Is.EqualTo(0.0).Within(1.0).Or.EqualTo(180.0).Within(1.0).Or.EqualTo(360.0).Within(1.0));
                }

                double done = lab.Mountain.SegmentsOf(trails[0].Trail.Id).Average(s => s.GroomedTonight);
                Assert.GreaterOrEqual(done, share - (hour < 20.0 ? 1.0 : 0.0));
                share = done;
                if (now.Activity != GroomerActivity.Parked && before.Activity != GroomerActivity.Parked) Assert.GreaterOrEqual(now.Progress, before.Progress);
                before = now;
            }

            Assert.AreEqual(3, seen.Count);
            Assert.AreEqual((GroomerActivity.Parked, parked.East, parked.North), (before.Activity, before.Position.East, before.Position.North));
            Assert.AreEqual(1.0, share);
            Assert.AreEqual(1.0, before.Progress);
            var shift = lab.Mountain.Grooming.Fleet[0].Shift.Value;
            Assert.AreEqual(19.0, shift.Out);
            Assert.That(shift.Back, Is.InRange(23.0, 25.5), "half a night's work");
        }

        [Test]
        public void TheSameNights_ComeToTheSame_HoweverTimeIsCut()
        {
            DayWeather Changing(int day) => new DayWeather(-13 + (day + 30) % 11, -5 + (day + 30) % 11, snowCm: day % 3 == 0 ? 14 : 0);
            var labs = new[] { new SnowLab(Changing), new SnowLab(Changing) };
            foreach (var lab in labs)
            {
                foreach (double east in new[] { 300.0, 500.0, 700.0 }) lab.Trail(east, 40);
                lab.Mountain.StartSeason(1);
            }

            labs[0].Days(20);
            for (int i = 1; i <= 20 * 24 * 6; i++) labs[1].Mountain.RunTo(labs[1].Mountain.OpeningOf(1) + i / 6.0);
            Assert.Greater(labs[0].Mountain.Grooming.OwedCents, 300_00.0);
            Assert.AreEqual(labs[0].Mountain.Grooming.OwedCents, labs[1].Mountain.Grooming.OwedCents);
            foreach (var trail in labs[0].Snow.Trails)
                foreach (var s in trail.Segments)
                {
                    var other = labs[1].Snow.Of(trail.Trail.Id);
                    Assert.AreEqual((trail[s.Index], trail.LastGroomed(s.Index)), (other[s.Index], other.LastGroomed(s.Index)));
                }
        }
    }
}
