using System;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 7.1 in Core: facility footprints turn about their center in 15° steps, keep their entrance in the middle of the
    /// front side with the approach straight out in front of it, and report how guests would reach the entrance from the base.
    /// </summary>
    public class FacilityFootprintTests
    {
        const double Tol = 1e-9;
        static readonly MapFrame Frame = MapFrame.Default;
        static readonly MapPoint Center = new MapPoint(1000, 500);

        static FacilitySpec Lodge => FacilityCatalog.Get(FacilityKind.Lodge);

        static void Near(MapPoint expected, MapPoint actual, double tol = 1e-6, string message = null)
        {
            Assert.AreEqual(expected.East, actual.East, tol, message);
            Assert.AreEqual(expected.North, actual.North, tol, message);
        }

        static double Distance(MapPoint a, MapPoint b) => Math.Sqrt((a.East - b.East) * (a.East - b.East) + (a.North - b.North) * (a.North - b.North));

        static TerrainQuery Plane(double baseElevation, double gradeNorth)
        {
            var field = HeightField.Flat(Frame, 0f);
            for (int i = 0; i < field.SampleCount; i++)
                field.SetAtIndex(i, (float)(baseElevation + gradeNorth * Frame.FromIndex(i).Row * Frame.SampleSpacingMeters));
            return new TerrainQuery(field);
        }

        // Catalog

        [Test]
        public void Catalog_HasEveryKindOnce_InCycleOrder_WithTheBasePadSizesForLodgeAndLot()
        {
            Assert.AreEqual(Enum.GetValues(typeof(FacilityKind)).Length, FacilityCatalog.Count);
            for (int i = 0; i < FacilityCatalog.Count; i++) Assert.AreEqual((FacilityKind)i, FacilityCatalog.All[i].Kind);
            var site = new BaseSiteSettings();
            Assert.AreEqual(site.LodgeWidthMeters, Lodge.WidthMeters);
            Assert.AreEqual(site.LodgeDepthMeters, Lodge.DepthMeters);
            var lot = FacilityCatalog.Get(FacilityKind.ParkingLot);
            // The lot's gate is in its short side, which looks east toward the lodge: across the map it is as wide as the spec is deep.
            Assert.AreEqual(site.LotWidthMeters, lot.DepthMeters);
            Assert.AreEqual(site.LotDepthMeters, lot.WidthMeters);
            foreach (var spec in FacilityCatalog.All)
            {
                Assert.LessOrEqual(spec.EntranceWidthMeters, spec.WidthMeters, spec.Name);
                Assert.Greater(spec.ApproachMeters, 0.0, spec.Name);
                StringAssert.IsMatch(".+", spec.Services, spec.Name);
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => new FacilitySpec(FacilityKind.Lodge, "Wide door", 10, 10, 12, 4, ""));
            Assert.Throws<ArgumentOutOfRangeException>(() => FacilityCatalog.Get((FacilityKind)99));
        }

        // Geometry

        [Test]
        public void FacingSouth_EntranceOnTheSouthSide_ApproachStraightOutInFront()
        {
            var f = new FacilityFootprint(Lodge, Center, 180);
            Assert.AreEqual(0.0, f.FacingEast, Tol);
            Assert.AreEqual(-1.0, f.FacingNorth, Tol);
            Assert.AreEqual("S", f.FacingCompass);
            // Body 32 m wide (east–west) × 20 m deep (north–south).
            var corners = f.Body.Corners();
            Assert.AreEqual(490.0, corners.Min(c => c.North), 1e-6);
            Assert.AreEqual(510.0, corners.Max(c => c.North), 1e-6);
            Assert.AreEqual(984.0, corners.Min(c => c.East), 1e-6);
            Assert.AreEqual(1016.0, corners.Max(c => c.East), 1e-6);
            Near(new MapPoint(1000, 490), f.Entrance);
            Near(new MapPoint(1000, 482), f.ApproachPoint, 1e-6, "approach 8 m out");
            // Entrance 6 m wide; looking out (south), the right end is to the west.
            Near(new MapPoint(997, 490), f.EntranceEnd(1));
            Near(new MapPoint(1003, 490), f.EntranceEnd(-1));
            // Approach: 8 m deep, the entrance plus 1 m each side.
            Assert.AreEqual(8.0, f.Approach.LengthMeters, Tol);
            Assert.AreEqual(8.0, f.Approach.WidthMeters, Tol);
            Near(new MapPoint(1000, 486), f.Approach.Center);
            Assert.IsTrue(f.Contains(new MapPoint(1015, 509)));
            Assert.IsFalse(f.Contains(f.ApproachPoint));
            Assert.IsFalse(f.Body.Overlaps(f.Approach), "the approach starts where the body ends (touching is not overlap)");
        }

        [Test]
        public void Turning_KeepsTheCenter_MovesTheEntranceRoundIt_In15DegreeSteps()
        {
            var south = new FacilityFootprint(Lodge, Center, 180);
            var west = south.Rotated(6);
            Assert.AreEqual(270.0, west.FacingDegrees, Tol);
            Assert.AreEqual("W", west.FacingCompass);
            Near(Center, west.Center);
            Near(new MapPoint(990, 500), west.Entrance, 1e-6, "entrance 10 m west of the center");
            var tilted = south.Rotated(-3);
            Assert.AreEqual(135.0, tilted.FacingDegrees, Tol);
            Assert.AreEqual("SE", tilted.FacingCompass);
            Assert.AreEqual(10.0, Distance(Center, tilted.Entrance), 1e-9);
            Assert.AreEqual(18.0, Distance(Center, tilted.ApproachPoint), 1e-9);
            Assert.AreEqual(180.0, south.Rotated(24).FacingDegrees, Tol, "a full turn comes back");
            Assert.AreEqual(345.0, new FacilityFootprint(Lodge, Center, -15).FacingDegrees, Tol);
            Assert.AreEqual(0.0, new FacilityFootprint(Lodge, Center, 720).FacingDegrees, Tol);
            Assert.Throws<ArgumentOutOfRangeException>(() => new FacilityFootprint(Lodge, Center, double.NaN));
            // A turned body keeps its size: every corner is half the diagonal from the center.
            double half = Math.Sqrt(32 * 32 + 20 * 20) / 2;
            foreach (var c in tilted.Body.Corners()) Assert.AreEqual(half, Distance(Center, c), 1e-9);
        }

        [Test]
        public void OrientedRects_OverlapBySeparatingAxes_TurnedOrNot()
        {
            var a = new OrientedRect(new MapPoint(0, 0), 0, 1, 10, 10);
            Assert.IsTrue(a.Overlaps(new OrientedRect(new MapPoint(9, 0), 0, 1, 10, 10)));
            Assert.IsFalse(a.Overlaps(new OrientedRect(new MapPoint(10, 0), 0, 1, 10, 10)), "touching edges");
            // A square turned 45° whose corner reaches 0.5 m into the other square.
            double d = 5 + Math.Sqrt(50) - 0.5;
            Assert.IsTrue(a.Overlaps(new OrientedRect(new MapPoint(d, 0), 1, 1, 10, 10)));
            // Bounding boxes overlap but the turned square stops short of the corner (only its own axis separates them).
            Assert.IsFalse(a.Overlaps(new OrientedRect(new MapPoint(9, 9), 1, 1, 10, 10)));
            Assert.IsTrue(a.Overlaps(MapRect.FromCenter(new MapPoint(4, 4), 4, 4)));
            Assert.AreEqual(0.0, a.DistanceTo(new MapPoint(4, -4)), Tol);
            Assert.AreEqual(5.0, a.DistanceTo(new MapPoint(0, 10)), Tol);
            Assert.AreEqual(Math.Sqrt(2), a.DistanceTo(new MapPoint(6, 6)), 1e-9);
            Assert.Throws<ArgumentException>(() => new OrientedRect(new MapPoint(0, 0), 0, 0, 1, 1));
        }

        [Test]
        public void InsideMap_NeedsTheApproachOnTheMapToo()
        {
            var lot = FacilityCatalog.Get(FacilityKind.ParkingLot);
            Assert.IsTrue(new FacilityFootprint(lot, new MapPoint(1000, 1000), 0).InsideMap(Frame));
            // Facing south with its entrance 4 m from the south edge: the approach (6 m) would cross the edge.
            var nearSouth = new FacilityFootprint(lot, new MapPoint(1000, lot.DepthMeters / 2 + 4), 180);
            Assert.IsTrue(nearSouth.Body.InsideMap(Frame));
            Assert.IsFalse(nearSouth.InsideMap(Frame));
            Assert.IsTrue(nearSouth.Rotated(12).InsideMap(Frame), "turned to face north it fits");
            Assert.IsFalse(new FacilityFootprint(lot, new MapPoint(10, 1000), 0).InsideMap(Frame));
        }

        // Plan and draft

        [Test]
        public void Draft_LotOverItsReservedPlace_TakesThatPlace_GateTowardTheLodge()
        {
            var site = MountainGenerator.Generate(Frame, new MountainSettings()).BaseSite;
            var draft = new FacilityDraft(FacilityKind.ParkingLot);
            var corner = new MapPoint(site.ParkingLot.MinEast + 3, site.ParkingLot.MaxNorth - 3);
            var there = draft.At(corner, site);
            Assert.AreEqual(site.ParkingLot.Center, there.Center);
            Assert.AreEqual(90.0, there.FacingDegrees);
            Assert.Less(Math.Abs(there.Entrance.East - site.ParkingLot.MaxEast), 1e-6, "the gate is in the side toward the lodge");
            Assert.Less(Math.Abs(there.Entrance.North - site.ParkingLot.Center.North), 1e-6);
            foreach (int along in new[] { -1, 1 })
            foreach (int across in new[] { -1, 1 })
                Assert.Less(site.ParkingLot.DistanceTo(there.Body.At(along * there.Spec.DepthMeters / 2, across * there.Spec.WidthMeters / 2)), 1e-6, "it fills the reserved place");

            var beside = new MapPoint(site.ParkingLot.MinEast - 5, site.ParkingLot.Center.North);
            Assert.AreEqual(beside, draft.At(beside, site).Center, "elsewhere it follows the pointer");
            Assert.AreEqual(180.0, draft.At(beside, site).FacingDegrees);
            Assert.AreEqual(corner, draft.At(corner, null).Center, "a map without a reserved base");
            draft.SetKind(FacilityKind.Restaurant);
            Assert.AreEqual(corner, draft.At(corner, site).Center, "only the lot has a place there");
        }

        [Test]
        public void Plan_GivesStableIdsAndNamesPerKind_NeverReused_AndRemovesTheLatest()
        {
            var plan = new FacilityPlan();
            int v0 = plan.Version;
            var a = plan.Place(new FacilityFootprint(Lodge, Center, 180));
            var b = plan.Place(new FacilityFootprint(FacilityCatalog.Get(FacilityKind.Restaurant), new MapPoint(1100, 500), 90));
            var c = plan.Place(new FacilityFootprint(Lodge, new MapPoint(900, 500), 0));
            Assert.AreEqual(new[] { 1, 2, 3 }, plan.Sites.Select(s => s.Id).ToArray());
            Assert.AreEqual(new[] { "Lodge 1", "Restaurant 1", "Lodge 2" }, plan.Sites.Select(s => s.Name).ToArray());
            Assert.AreEqual(2, plan.CountOf(FacilityKind.Lodge));
            Assert.AreEqual(v0 + 3, plan.Version);
            Assert.AreSame(b, plan.SiteAt(new MapPoint(1100, 500)));
            Assert.IsNull(plan.SiteAt(new MapPoint(1500, 1500)));
            Assert.AreSame(c, plan.RemoveLast());
            Assert.IsTrue(plan.Remove(a.Id));
            Assert.IsFalse(plan.Remove(a.Id));
            var d = plan.Place(new FacilityFootprint(Lodge, Center, 180));
            Assert.AreEqual(4, d.Id, "ids are not reused");
            Assert.AreEqual("Lodge 3", d.Name, "names are not reused");
            Assert.AreSame(d, plan.Find(4));
            plan.RemoveLast();
            plan.RemoveLast();
            Assert.IsNull(plan.RemoveLast());
            Assert.AreEqual(0, plan.Count);
        }

        [Test]
        public void Draft_CyclesKindsBothWays_AndTurnsIn15DegreeSteps()
        {
            var draft = new FacilityDraft();
            Assert.AreEqual(FacilityKind.Lodge, draft.Kind);
            Assert.AreEqual(180.0, draft.FacingDegrees);
            int v = draft.Version;
            draft.CycleKind();
            Assert.AreEqual(FacilityKind.TicketOffice, draft.Kind);
            draft.CycleKind(-2);
            Assert.AreEqual(FacilityKind.ParkingLot, draft.Kind, "wraps to the end");
            draft.CycleKind();
            Assert.AreEqual(FacilityKind.Lodge, draft.Kind, "wraps to the start");
            draft.Rotate(-13);
            Assert.AreEqual(345.0, draft.FacingDegrees, Tol);
            draft.Rotate(1);
            Assert.AreEqual(0.0, draft.FacingDegrees, Tol);
            Assert.Greater(draft.Version, v);
            int before = draft.Version;
            draft.Rotate(0);
            draft.SetKind(FacilityKind.Lodge);
            Assert.AreEqual(before, draft.Version, "no change, no new version");
            var f = draft.At(Center);
            Assert.AreEqual(FacilityKind.Lodge, f.Kind);
            Assert.AreEqual(0.0, f.FacingDegrees, Tol);
            Near(new MapPoint(1000, 510), f.Entrance);
        }

        // Access

        [Test]
        public void Access_ReadsTheGroundAtEntranceAndApproach_AndTheWayToTheBase()
        {
            var query = Plane(400.0, 0.05); // rises 5 % to the north
            var basePoint = new MapPoint(1000, 300);
            var south = new FacilityFootprint(Lodge, Center, 180);
            var access = FacilityAccess.For(south, query, basePoint);
            Assert.AreEqual(400.0 + 0.05 * 490, access.EntranceElevationMeters, 1e-3);
            Assert.AreEqual(400.0 + 0.05 * 482, access.ApproachElevationMeters, 1e-3);
            Assert.AreEqual(-0.05, access.ApproachGrade, 1e-4, "the ground falls away from a south-facing door");
            Assert.AreEqual(182.0, access.WalkMeters, 1e-9);
            Assert.AreEqual(-0.05 * 190, access.TargetRiseMeters, 1e-3, "the base is lower");
            Assert.AreEqual(0.0, access.FacingOffDegrees, 1e-9);
            Assert.IsTrue(access.FacesTarget);
            Assert.AreEqual("entrance 424.5 m · approach 8 m at -5.0 % · Base 182 m away, 9.5 m lower · entrance faces it (0° off)", access.Describe());

            var north = FacilityAccess.For(south.Rotated(12), query, basePoint);
            Assert.AreEqual(180.0, north.FacingOffDegrees, 1e-9);
            Assert.IsFalse(north.FacesTarget);
            Assert.AreEqual(218.0, north.WalkMeters, 1e-9);
            StringAssert.EndsWith("entrance faces away from it (180° off)", north.Describe());

            var east = FacilityAccess.For(south.Rotated(-6), query, new MapPoint(1010, 300));
            Assert.AreEqual(90.0, east.FacingOffDegrees, 1e-6, "entrance east, base straight south of it");
            Assert.IsTrue(east.FacesTarget, "90° still counts as facing");

            var alone = FacilityAccess.For(south, query, null);
            Assert.IsFalse(alone.HasTarget);
            Assert.AreEqual(0.0, alone.WalkMeters);
            StringAssert.EndsWith("· no base to walk from", alone.Describe());
        }

        [Test]
        public void Access_OffTheMap_ReadsTheNearestEdge()
        {
            var query = Plane(400.0, 0.0);
            var lot = new FacilityFootprint(FacilityCatalog.Get(FacilityKind.ParkingLot), new MapPoint(1000, 10), 180);
            var access = FacilityAccess.For(lot, query, new MapPoint(1000, 1000));
            Assert.AreEqual(400.0, access.EntranceElevationMeters, 1e-6);
            Assert.AreEqual(400.0, access.ApproachElevationMeters, 1e-6);
        }
    }
}
