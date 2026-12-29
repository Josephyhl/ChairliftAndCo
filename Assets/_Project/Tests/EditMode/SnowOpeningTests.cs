using System.Linq;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Which trails are open (Step 10.9): the thinnest stretch decides, and the player.</summary>
    public sealed class SnowOpeningTests
    {
        static void Lay(TrailSnow trail, double cm, double thinnestCm)
        {
            for (int i = 0; i < trail.Segments.Count; i++) trail.Put(i, new SnowPack { MadeCm = i == 3 ? thinnestCm : cm });
        }

        [Test]
        public void EachDifficulty_NeedsItsDepths()
        {
            var settings = new SnowSettings();
            foreach (var (level, minimum, fair, good) in new[] { (DifficultyLevel.Green, 10, 20, 30), (DifficultyLevel.Blue, 15, 25, 35), (DifficultyLevel.Black, 20, 30, 40), (DifficultyLevel.DoubleBlack, 25, 35, 45) })
            {
                var need = settings.NeedOf(level);
                Assert.AreEqual((minimum, fair, good), ((int)need.MinimumCm, (int)need.FairCm, (int)need.GoodCm), level.ToString());
            }
        }

        [Test]
        public void ATrail_ClosesAndOpensByItself_AtItsThinnestStretch()
        {
            var lab = new SnowLab(_ => new DayWeather(-9, -4));
            lab.Mountain.StartSeason(1);
            var mountain = lab.Mountain;
            var trail = lab.Snow.Of(lab.Trail(500).Id);
            trail.Care.Grooming = GroomingPolicy.Never;
            double least = trail.Need.MinimumCm;
            Assert.IsFalse(trail.IsOpen, "bare");
            int version = mountain.OpenVersion;

            Lay(trail, 60, least - 0.1);
            mountain.Assess();
            Assert.IsFalse(mountain.IsOpen(trail.Trail.Id), "one thin stretch is enough");
            Assert.AreEqual(version, mountain.OpenVersion);
            Lay(trail, 60, least);
            mountain.RunTo(10.0);
            Assert.IsTrue(mountain.IsOpen(trail.Trail.Id), "an hour later, by itself");
            Assert.AreNotEqual(version, version = mountain.OpenVersion);
            CollectionAssert.AreEqual(new[] { trail.Trail.Id }, mountain.Night.Gained);
            Lay(trail, 60, least - 0.1);
            Assert.IsTrue(trail.IsOpen, "not between two looks");
            mountain.RunTo(11.0);
            Assert.IsFalse(trail.IsOpen);
            Assert.IsEmpty(mountain.Night.Gained.Concat(mountain.Night.Lost), "as it was before");

            // With guests about it does not open and close every other hour.
            mountain.GuestsHere = true;
            Assert.AreEqual(least + 2.0, mountain.LeastToOpenCm(trail));
            Lay(trail, 60, least + 1.0);
            mountain.Assess();
            Assert.IsFalse(trail.IsOpen);
            Lay(trail, 60, least + 2.0);
            mountain.Assess();
            Assert.IsTrue(trail.IsOpen);
            Lay(trail, 60, least);
            mountain.Assess();
            Assert.IsTrue(trail.IsOpen, "enough is enough");
            Assert.AreEqual(least, mountain.LeastToOpenCm(trail));
        }

        [Test]
        public void WhatThePlayerCloses_StaysClosed_UntilTheySaySo_AndIsSeenAtOnce()
        {
            var lab = new SnowLab(_ => new DayWeather(-9, -4));
            lab.Mountain.StartSeason(1);
            var mountain = lab.Mountain;
            var trail = lab.Snow.Of(lab.Trail(500).Id);
            Lay(trail, 60, 60);
            mountain.Assess();
            int version = mountain.OpenVersion;
            trail.Care.Closed = true;
            Assert.IsFalse(mountain.IsOpen(trail.Trail.Id));
            Assert.AreNotEqual(version, version = mountain.OpenVersion);
            mountain.RunTo(60.0);
            Assert.IsFalse(trail.IsOpen, "snow or not");
            Assert.AreEqual(version, mountain.OpenVersion);
            trail.Care.Closed = false;
            Assert.IsTrue(trail.IsOpen);
            Assert.AreNotEqual(version, mountain.OpenVersion);
            Assert.IsTrue(mountain.IsOpen(12345), "what is not known here is not kept closed");
        }

        [Test]
        public void TheOpenGraph_SharesItsPlaces_WithoutTheClosedTrails()
        {
            var lab = new SnowLab(_ => new DayWeather(-9, -4));
            int kept = lab.Trail(500).Id, shut = lab.Trail(560).Id;
            var all = ResortGraph.Build(lab.Trails, null);
            var open = all.Without(id => id == shut);
            Assert.AreEqual(all.Nodes, open.Nodes);
            Assert.IsEmpty(open.PiecesOf(shut));
            CollectionAssert.AreEqual(all.PiecesOf(kept), open.PiecesOf(kept));
            Assert.AreEqual(all.Edges.Count - all.PiecesOf(shut).Count, open.Edges.Count);
            foreach (var node in all.Nodes) Assert.IsFalse(open.OutOf(node).Concat(open.Into(node)).Any(e => e.TrailId == shut));
        }
    }
}
