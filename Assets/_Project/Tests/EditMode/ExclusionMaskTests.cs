using System;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Inspection;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 2.5: exclusion zones measure distance correctly and turn it into a tree factor.</summary>
    public class ExclusionMaskTests
    {
        static readonly MapRect Square = new MapRect(100, 100, 200, 200);

        [Test]
        public void Rect_DistanceIsZeroInsideAndEuclideanOutside()
        {
            var zone = ExclusionZone.Rect("square", ExclusionKind.Protected, Square, 10);
            Assert.AreEqual(0.0, zone.DistanceTo(new MapPoint(150, 150)));
            Assert.AreEqual(0.0, zone.DistanceTo(new MapPoint(200, 120)), "edge counts as inside");
            Assert.AreEqual(30.0, zone.DistanceTo(new MapPoint(230, 150)), 1e-12);
            Assert.AreEqual(5.0, zone.DistanceTo(new MapPoint(203, 204)), 1e-12, "corner");
            Assert.IsTrue(zone.Contains(new MapPoint(100, 100)));
            Assert.IsFalse(zone.Contains(new MapPoint(99.9, 100)));
        }

        [Test]
        public void Corridor_DistanceIsMeasuredFromItsEdgeWithRoundEnds()
        {
            var zone = ExclusionZone.Corridor("line", ExclusionKind.Clearing, new MapPoint(0, 0), new MapPoint(0, 100), 20, 5);
            Assert.AreEqual(20.0, zone.WidthMeters);
            Assert.AreEqual(0.0, zone.DistanceTo(new MapPoint(10, 50)), "half width is inside");
            Assert.AreEqual(5.0, zone.DistanceTo(new MapPoint(-15, 50)), 1e-12, "beside the line");
            Assert.AreEqual(10.0, zone.DistanceTo(new MapPoint(0, 120)), 1e-12, "beyond the top end");
            Assert.AreEqual(15.0, zone.DistanceTo(new MapPoint(-15, -20)), 1e-12, "round bottom end: 25 − 10");

            var diagonal = ExclusionZone.Corridor("diagonal", ExclusionKind.Clearing, new MapPoint(0, 0), new MapPoint(100, 100), 2, 0);
            Assert.AreEqual(Math.Sqrt(50.0) - 1.0, diagonal.DistanceTo(new MapPoint(50, 60)), 1e-12);

            var dot = ExclusionZone.Corridor("dot", ExclusionKind.Clearing, new MapPoint(5, 5), new MapPoint(5, 5), 10, 0);
            Assert.AreEqual(5.0, dot.DistanceTo(new MapPoint(5, 15)), 1e-12, "a zero-length corridor is a disc");
        }

        [Test]
        public void TreeFactor_IsZeroWithinClearanceAndRisesSmoothlyAcrossTheFeather()
        {
            var mask = new ExclusionMask();
            mask.Add(ExclusionZone.Rect("square", ExclusionKind.Protected, Square, 10));
            const double clearance = 4;

            Assert.AreEqual(0.0, mask.TreeFactorAt(new MapPoint(150, 150), clearance));
            Assert.AreEqual(0.0, mask.TreeFactorAt(new MapPoint(204, 150), clearance), "at the clearance");
            Assert.AreEqual(0.5, mask.TreeFactorAt(new MapPoint(209, 150), clearance), 1e-12, "half way through the feather");
            Assert.AreEqual(1.0, mask.TreeFactorAt(new MapPoint(214, 150), clearance), "past the feather");

            double previous = 0;
            for (double east = 200; east <= 220; east += 0.5)
            {
                double f = mask.TreeFactorAt(new MapPoint(east, 150), clearance);
                Assert.That(f, Is.InRange(previous, 1.0), "never falls moving away");
                previous = f;
            }

            Assert.AreEqual(1.0, new ExclusionMask().TreeFactorAt(new MapPoint(150, 150), clearance), "empty mask keeps every tree");
        }

        [Test]
        public void TreeFactor_TakesTheStrictestZoneAndZeroFeatherIsASharpEdge()
        {
            var mask = new ExclusionMask(new[]
            {
                ExclusionZone.Rect("soft", ExclusionKind.Clearing, Square, 40),
                ExclusionZone.Rect("sharp", ExclusionKind.Clearing, new MapRect(250, 100, 300, 200), 0),
            });

            Assert.AreEqual(0.0, mask.TreeFactorAt(new MapPoint(250, 150), 0));
            Assert.AreEqual(1.0, mask.TreeFactorAt(new MapPoint(310, 150), 0), "sharp edge, far from the soft zone");
            double soft = mask.TreeFactorAt(new MapPoint(225, 150), 0);
            Assert.That(soft, Is.GreaterThan(0.0).And.LessThan(1.0), "inside the soft feather, outside the sharp one");
            Assert.AreEqual(soft, new ExclusionMask(new[] { mask.Zones[0] }).TreeFactorAt(new MapPoint(225, 150), 0));
        }

        [Test]
        public void TryFindZone_PrefersProtectedZonesAndRemoveDropsByName()
        {
            var mask = new ExclusionMask();
            mask.Add(ExclusionZone.Rect("cut", ExclusionKind.Clearing, Square, 0));
            mask.Add(ExclusionZone.Rect("pad", ExclusionKind.Protected, new MapRect(150, 150, 250, 250), 0));

            Assert.IsTrue(mask.TryFindZone(new MapPoint(175, 175), out var zone));
            Assert.AreEqual("pad", zone.Name, "overlap reports the protected zone");
            Assert.IsTrue(mask.IsProtected(new MapPoint(175, 175)));
            Assert.IsTrue(mask.TryFindZone(new MapPoint(120, 120), out zone));
            Assert.AreEqual("cut", zone.Name);
            Assert.IsFalse(mask.IsProtected(new MapPoint(120, 120)));
            Assert.IsFalse(mask.TryFindZone(new MapPoint(500, 500), out _));

            Assert.AreEqual(1, mask.Remove("cut"));
            Assert.AreEqual(0, mask.Remove("cut"));
            Assert.IsFalse(mask.TryFindZone(new MapPoint(120, 120), out _));
        }

        [Test]
        public void InspectionPanel_NamesTheZoneUnderThePointer()
        {
            var mask = new ExclusionMask();
            mask.Add(ExclusionZone.Rect("Base pad", ExclusionKind.Protected, Square, 0));
            mask.Add(ExclusionZone.Rect("Meadow", ExclusionKind.Clearing, new MapRect(300, 300, 400, 400), 0));
            Assert.AreEqual("Land      protected — Base pad", TerrainInspectionPanel.DescribeLand(mask, new MapPoint(150, 150)));
            Assert.AreEqual("Land      cleared — Meadow", TerrainInspectionPanel.DescribeLand(mask, new MapPoint(350, 350)));
            Assert.AreEqual("Land      open", TerrainInspectionPanel.DescribeLand(mask, new MapPoint(250, 250)));
            Assert.AreEqual("Land      open", TerrainInspectionPanel.DescribeLand(null, new MapPoint(150, 150)));
        }

        [Test]
        public void InvalidZones_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => ExclusionZone.Corridor("x", ExclusionKind.Clearing, default, new MapPoint(1, 1), 0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => ExclusionZone.Rect("x", ExclusionKind.Clearing, Square, -1));
            Assert.Throws<ArgumentNullException>(() => ExclusionZone.Rect(null, ExclusionKind.Clearing, Square, 0));
        }
    }
}
