using System;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 7.3 in Core: the inherited base lodge stands on its reserved place and is never removed; built facilities get
    /// walking paths to the base and nearby lift stations; dining rooms have seats that are taken and given back without
    /// loss; new trails and lifts may not run into a building.
    /// </summary>
    public class FacilityLodgeTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        static GeneratedMountain _mountain;
        static StarterSites _starter;
        static TerrainQuery _flat;

        static GeneratedMountain Mountain => _mountain ??= MountainGenerator.Generate(Frame, new MountainSettings());
        static StarterSites Starter => _starter ??= StarterSites.Plan(Mountain);
        static TerrainQuery Flat => _flat ??= new TerrainQuery(HeightField.Flat(Frame, 500f));

        static MapPoint P(double e, double n) => new MapPoint(e, n);

        static FacilityFootprint F(FacilityKind kind, double east, double north, double facing) => new FacilityFootprint(FacilityCatalog.Get(kind), P(east, north), facing);

        static double Distance(MapPoint a, MapPoint b) => Math.Sqrt((a.East - b.East) * (a.East - b.East) + (a.North - b.North) * (a.North - b.North));

        // Catalog

        [Test]
        public void TheLodgeIsTheLargestBuilding_CostsAndSeatsTheMost_OnlyLodgeAndRestaurantSeatGuests()
        {
            var lodge = FacilityCatalog.Get(FacilityKind.Lodge);
            foreach (var spec in FacilityCatalog.All)
            {
                Assert.Greater(spec.BuildDollars, 0, spec.Name);
                if (spec.Kind == FacilityKind.ParkingLot || spec.Kind == FacilityKind.Lodge) continue;
                Assert.Greater(lodge.AreaSquareMeters, spec.AreaSquareMeters, spec.Name);
                Assert.Greater(lodge.BuildDollars, spec.BuildDollars, spec.Name);
                Assert.GreaterOrEqual(lodge.Seats, spec.Seats, spec.Name);
            }

            CollectionAssert.AreEquivalent(new[] { FacilityKind.Lodge, FacilityKind.Restaurant }, FacilityCatalog.All.Where(s => s.HasDiningRoom).Select(s => s.Kind).ToArray());
            Assert.Throws<ArgumentOutOfRangeException>(() => new FacilitySpec(FacilityKind.Restaurant, "Negative", 10, 10, 4, 4, "", -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new FacilitySpec(FacilityKind.Restaurant, "Negative", 10, 10, 4, 4, "", 1, -1));
        }

        // Starter lodge

        [Test]
        public void TheStarterLodge_StandsOnItsReservedPlace_FacingTheBasePad_AndIsNeverRemoved()
        {
            var plan = new FacilityPlan();
            var lodge = StarterFacilities.AddTo(plan, Starter);
            Assert.AreEqual(StarterFacilities.LodgeName, lodge.Name);
            Assert.IsTrue(lodge.Starter);
            Assert.AreEqual(FacilityKind.Lodge, lodge.Kind);
            Assert.AreEqual(Starter.Base.Lodge.Center.East, lodge.Footprint.Center.East, 1e-9);
            Assert.AreEqual(Starter.Base.Lodge.Center.North, lodge.Footprint.Center.North, 1e-9);
            Assert.AreEqual(180.0, lodge.Footprint.FacingDegrees);
            Assert.IsTrue(Starter.Base.Pad.Contains(lodge.Footprint.ApproachPoint), "its entrance opens onto the pad");
            Assert.Throws<InvalidOperationException>(() => StarterFacilities.AddTo(plan, Starter));

            var check = FacilityPlacementCheck.Check(lodge.Footprint, new TerrainQuery(Mountain.Field), Starter.Base.Pad.Center, null, null, null, Starter.ToMask(), Starter);
            Assert.IsFalse(check.HasErrors, string.Join("; ", check.Issues));
            Assert.IsTrue(check.OnBasePad);

            // Step 7.7: the inherited lot takes the place reserved for it, gate toward the lodge, and fits there.
            var lot = plan.Sites[1];
            Assert.AreEqual(StarterFacilities.LotName, lot.Name);
            Assert.IsTrue(lot.Starter);
            Assert.AreEqual(FacilityKind.ParkingLot, lot.Kind);
            Assert.AreEqual(Starter.Base.ParkingLot.Center.East, lot.Footprint.Center.East, 1e-9);
            Assert.AreEqual(Starter.Base.ParkingLot.Center.North, lot.Footprint.Center.North, 1e-9);
            Assert.AreEqual(FacilityDraft.ReservedLotFacingDegrees, lot.Footprint.FacingDegrees);
            var lotCheck = FacilityPlacementCheck.Check(lot.Footprint, new TerrainQuery(Mountain.Field), Starter.Base.Pad.Center, null, null, null, Starter.ToMask(), Starter);
            Assert.IsFalse(lotCheck.HasErrors, string.Join("; ", lotCheck.Issues));
            Assert.IsFalse(plan.Remove(lot.Id), "it stays too");

            // Player buildings are counted apart from it and are the only ones Backspace removes.
            var built = plan.Place(F(FacilityKind.Lodge, 1000, 900, 180));
            Assert.AreEqual("Lodge 1", built.Name);
            Assert.IsFalse(built.Starter);
            Assert.IsFalse(plan.Remove(lodge.Id));
            Assert.AreSame(built, plan.RemoveLast());
            Assert.IsNull(plan.RemoveLast());
            Assert.AreEqual(2, plan.Count, "the lodge and, since 7.7, the Base Lot");
            plan.Clear();
            Assert.AreEqual(0, plan.Count, "a new map clears everything");

            Assert.AreEqual("Facility " + lodge.Id + " site", lodge.Clearing.Name);
            Assert.AreEqual(ExclusionKind.Clearing, lodge.Clearing.Kind);
            Assert.IsTrue(lodge.Clearing.Contains(lodge.Footprint.Center) && lodge.Clearing.Contains(lodge.Footprint.ApproachPoint), "clears body and approach");
        }

        // Paths

        [Test]
        public void WalkingPaths_ReachTheBaseAndLiftStationsNearby_AndAFarBuildingGetsAWarning()
        {
            var pad = new MapRect(900, 400, 1100, 480);
            var lifts = new LiftNetwork();
            var lift = LiftLoopTests.BuildLift(lifts, P(1200, 500), P(1200, 1000));

            // South of the pad facing it: a path to the base (to the pad's center) and none to the lift 100 m+ away.
            var nearBase = F(FacilityKind.Restaurant, 1000, 360, 0);
            var paths = FacilityPaths.For(nearBase, pad, lifts);
            Assert.AreEqual(1, paths.Count, FacilityPaths.Describe(paths));
            Assert.IsTrue(paths[0].ToBase);
            Assert.AreEqual(FacilityPaths.BaseName, paths[0].ToName);
            Assert.AreEqual(nearBase.ApproachPoint.North, paths[0].From.North, 1e-9);
            Assert.AreEqual(Distance(nearBase.ApproachPoint, pad.Center), paths[0].LengthMeters, 1e-9);

            // Beside the lift's top station: a path to it, not to the base.
            var nearTop = F(FacilityKind.Restaurant, 1240, 1000, 270);
            paths = FacilityPaths.For(nearTop, pad, lifts);
            Assert.AreEqual(1, paths.Count, FacilityPaths.Describe(paths));
            Assert.AreEqual(lift.Id, paths[0].LiftId);
            Assert.IsTrue(paths[0].Upper);
            Assert.AreEqual(LiftStationReach.StationName(lift, true), paths[0].ToName);
            StringAssert.StartsWith(LiftStationReach.StationName(lift, true) + " ", FacilityPaths.Describe(paths));

            // The check lists the paths, and warns when none reach it (only when it knows where the base is).
            var far = F(FacilityKind.Restaurant, 600, 1500, 180);
            Assert.AreEqual(0, FacilityPaths.For(far, pad, lifts).Count);
            Assert.AreEqual("none", FacilityPaths.Describe(FacilityPaths.For(far, pad, lifts)));
            var report = FacilityPlacementCheck.Check(far, new TerrainQuery(Mountain.Field), null, null, lifts, null, null, Starter);
            Assert.IsTrue(report.Has("no-path"), string.Join("; ", report.Issues));
            Assert.IsFalse(report.HasErrors && report.FirstError.Contains("path"), "a missing path is a warning");
            Assert.IsFalse(FacilityPlacementCheck.Check(far, Flat).Has("no-path"), "no base known, no path check");
        }

        // Seats

        [Test]
        public void Seats_AreTakenOneAGuest_UntilTheRoomIsFull_AndGivenBackWithoutLoss()
        {
            var plan = new FacilityPlan();
            var site = plan.Place(F(FacilityKind.Restaurant, 1000, 500, 180));
            var room = new DiningRoom(site);
            Assert.AreEqual(64, room.Seats);
            Assert.AreEqual(0, room.InUse);

            for (int guest = 1; guest <= room.Seats; guest++)
            {
                int seat = room.Take(guest);
                Assert.AreEqual(guest - 1, seat);
                Assert.AreEqual(guest, room.GuestAt(seat));
                Assert.AreEqual(seat, room.Take(guest), "a seated guest keeps their seat");
            }

            Assert.IsTrue(room.IsFull);
            Assert.AreEqual(-1, room.Take(999), "full");
            Assert.AreEqual(-1, room.SeatOf(999));
            int version = room.Version;
            Assert.IsTrue(room.Release(10));
            Assert.IsFalse(room.Release(10));
            Assert.Greater(room.Version, version);
            Assert.AreEqual(room.Seats - 1, room.InUse);
            Assert.AreEqual(1, room.Free);
            Assert.AreEqual(9, room.Take(999), "the freed seat");
            Assert.AreEqual(room.Seats, room.InUse + room.Free);
            Assert.Throws<ArgumentOutOfRangeException>(() => room.Take(0));
            Assert.Throws<ArgumentException>(() => new DiningRoom(plan.Place(F(FacilityKind.TicketOffice, 1100, 500, 180))));

            // Every seat lies inside the building, apart from the others; the front row is nearest the entrance.
            var points = Enumerable.Range(0, room.Seats).Select(room.SeatPoint).ToArray();
            foreach (var p in points) Assert.IsTrue(site.Footprint.Body.Contains(p), p.ToString());
            Assert.AreEqual(room.Seats, points.Distinct().Count());
            Assert.Less(Distance(points[0], site.Footprint.Entrance), Distance(points[room.Seats - 1], site.Footprint.Entrance));
        }

        [Test]
        public void DiningRooms_FollowThePlan_AndKeepTheirGuests()
        {
            var plan = new FacilityPlan();
            var lodge = StarterFacilities.AddTo(plan, Starter);
            var restaurant = plan.Place(F(FacilityKind.Restaurant, 1000, 900, 180));
            var rooms = new DiningRoomSet();
            rooms.Sync(plan);
            Assert.AreEqual(2, rooms.Rooms.Count);
            Assert.AreEqual(96 + 64, rooms.Seats);
            rooms.Of(lodge.Id).Take(7);

            plan.Place(F(FacilityKind.TicketOffice, 1200, 900, 180));
            rooms.Sync(plan);
            Assert.AreEqual(2, rooms.Rooms.Count, "a ticket office has no dining room");
            Assert.AreEqual(0, rooms.Of(lodge.Id).SeatOf(7), "kept rooms keep their guests");

            plan.Remove(restaurant.Id);
            rooms.Sync(plan);
            Assert.AreEqual(1, rooms.Rooms.Count);
            Assert.IsNull(rooms.Of(restaurant.Id));
        }

        // Obstacles

        [Test]
        public void ANewTrail_MayNotRunIntoABuilding_ButMayCrossItsApproach()
        {
            var plan = new FacilityPlan();
            plan.Place(F(FacilityKind.Lodge, 1000, 500, 180)); // body 984–1016 E, 490–510 N; approach 482–490 N

            Assert.AreEqual("runs into Lodge 1", FacilityObstacles.TrailBlocker(new[] { P(1000, 700), P(1000, 400) }, 20, plan));
            // A 20 m trail whose edge stops 1 m short of the lodge's east wall.
            Assert.IsNull(FacilityObstacles.TrailBlocker(new[] { P(1027, 700), P(1027, 400) }, 20, plan));
            Assert.AreEqual("runs into Lodge 1", FacilityObstacles.TrailBlocker(new[] { P(1025, 700), P(1025, 400) }, 20, plan));
            // Across the approach in front of the entrance, 5 m south of the wall with a 6 m wide trail: allowed.
            Assert.IsNull(FacilityObstacles.TrailBlocker(new[] { P(900, 485), P(1100, 485) }, 6, plan));
            Assert.IsNull(FacilityObstacles.TrailBlocker(new[] { P(1000, 700), P(1000, 400) }, 20, null));
        }

        [Test]
        public void ANewLift_MayNotStandOnOrPassOverABuilding()
        {
            var ramp = LiftLoopTests.Ramp();
            var plan = new FacilityPlan();
            var lodge = plan.Place(F(FacilityKind.Lodge, 1000, 700, 90)); // 20 m east–west, 32 m north–south

            var onIt = LiftPlacementCheck.Check(P(1000, 700), P(1000, 1100), ramp);
            FacilityObstacles.AddTo(onIt, plan);
            Assert.IsTrue(onIt.Has("facility"), string.Join("; ", onIt.Issues));
            Assert.AreEqual("the lower terminal would stand on " + lodge.Name, onIt.Issues.First(i => i.Code == "facility").Message);

            var over = LiftPlacementCheck.Check(P(1005, 500), P(1005, 1100), ramp);
            FacilityObstacles.AddTo(over, plan);
            Assert.IsTrue(over.Has("facility-line"), string.Join("; ", over.Issues));
            Assert.IsFalse(over.Has("facility"));

            var clear = LiftPlacementCheck.Check(P(1030, 500), P(1030, 1100), ramp);
            bool before = clear.HasErrors;
            FacilityObstacles.AddTo(clear, plan);
            Assert.IsFalse(clear.Has("facility") || clear.Has("facility-line"), string.Join("; ", clear.Issues));
            Assert.AreEqual(before, clear.HasErrors);
        }
    }
}
