using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 7.2 in Core: a facility footprint is refused on uneven ground, behind a steep entrance, over or in front of another
    /// facility, on or under a built lift, on a built trail and on protected land; milder slopes and an entrance onto a trail
    /// are warnings; the starter base pad's lodge and lot places fit.
    /// </summary>
    public class FacilityPlacementCheckTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        static TerrainQuery _flat;
        static GeneratedMountain _mountain;
        static StarterSites _starter;

        static TerrainQuery Flat => _flat ??= new TerrainQuery(HeightField.Flat(Frame, 500f));
        static GeneratedMountain Mountain => _mountain ??= MountainGenerator.Generate(Frame, new MountainSettings());
        static StarterSites Starter => _starter ??= StarterSites.Plan(Mountain);

        static MapPoint P(double e, double n) => new MapPoint(e, n);

        static FacilityFootprint F(FacilityKind kind, double east, double north, double facing) => new FacilityFootprint(FacilityCatalog.Get(kind), P(east, north), facing);

        /// <summary>Height rises northward at <paramref name="gradeNorth"/>.</summary>
        static TerrainQuery Plane(double gradeNorth)
        {
            var field = HeightField.Flat(Frame, 0f);
            for (int i = 0; i < field.SampleCount; i++)
                field.SetAtIndex(i, (float)(500 + gradeNorth * Frame.FromIndex(i).Row * Frame.SampleSpacingMeters));
            return new TerrainQuery(field);
        }

        static string Codes(FacilityPlacementReport r) => string.Join(", ", r.Issues.Select(i => i.Code));

        static void Only(FacilityPlacementReport r, params string[] codes) => CollectionAssert.AreEquivalent(codes, r.Issues.Select(i => i.Code).ToArray(), Codes(r));

        // Ground and entrance

        [Test]
        public void LevelOpenGround_FitsWithNoIssues()
        {
            var r = FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1000, 500, 180), Flat);
            Only(r);
            Assert.IsFalse(r.HasErrors);
            Assert.IsNull(r.FirstError);
            Assert.AreEqual(0.0, r.GroundRangeMeters, 1e-6);
            Assert.AreEqual(500.0, r.GroundMinMeters, 1e-4);
            Assert.IsNotNull(r.Access);
        }

        [Test]
        public void UnevenGround_IsRefused_ModeratelyUneven_NeedsGrading()
        {
            // A lodge facing east lies 32 m across a north slope; its approach runs level (east).
            var steep = FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1000, 500, 90), Plane(0.3));
            Only(steep, "uneven");
            Assert.AreEqual(9.6, steep.GroundRangeMeters, 1e-3);
            Assert.AreEqual("the ground under it varies by 9.6 m (at most 4 m)", steep.FirstError);
            Assert.AreEqual("✗ the ground under it varies by 9.6 m (at most 4 m)", steep.Issues[0].Line);

            var mild = FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1000, 500, 90), Plane(0.1));
            Only(mild, "grading");
            Assert.IsFalse(mild.HasErrors);
            Assert.AreEqual(FacilityIssueSeverity.Warning, mild.Issues[0].Severity);
            StringAssert.StartsWith("! the ground under it varies by 3.2 m", mild.Issues[0].Line);

            // Turned to face south on a 9 % slope, the lodge lies only 20 m deep across it (1.8 m: no grading), but now walks up its approach.
            var turned = FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1000, 500, 180), Plane(0.09));
            Only(turned, "sloping-entrance");
        }

        [Test]
        public void ASteepApproach_IsRefused_AModerateOne_IsAWarning()
        {
            // A ticket office facing south: 6 m deep across the slope, its 6 m approach straight down it.
            var steep = FacilityPlacementCheck.Check(F(FacilityKind.TicketOffice, 1000, 500, 180), Plane(0.18));
            Only(steep, "steep-entrance");
            Assert.AreEqual("its entrance is too steep: the approach runs at 18 % (at most 15 %)", steep.FirstError);

            var moderate = FacilityPlacementCheck.Check(F(FacilityKind.TicketOffice, 1000, 500, 180), Plane(0.10));
            Only(moderate, "sloping-entrance");
            Assert.IsFalse(moderate.HasErrors);

            // Facing east the approach runs level along the contour.
            Only(FacilityPlacementCheck.Check(F(FacilityKind.TicketOffice, 1000, 500, 90), Plane(0.18)));
        }

        [Test]
        public void OffTheMap_IsRefusedFirst()
        {
            var r = FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1000, 6, 180), Flat);
            Assert.AreEqual("edge", r.Issues[0].Code);
            Assert.AreEqual("it would leave the map", r.FirstError);
        }

        // Other facilities

        [Test]
        public void OverlappingAFacility_IsRefused_TouchingIsFine()
        {
            var plan = new FacilityPlan();
            plan.Place(F(FacilityKind.Lodge, 1000, 500, 180)); // body 984–1016 E, 490–510 N; approach 996–1004 E, 482–490 N

            var over = FacilityPlacementCheck.Check(F(FacilityKind.Restaurant, 1020, 505, 180), Flat, plan: plan);
            Only(over, "overlap");
            Assert.AreEqual("it overlaps Lodge 1", over.FirstError);

            var touching = FacilityPlacementCheck.Check(F(FacilityKind.TicketOffice, 1020, 500, 180), Flat, plan: plan); // 1016–1024 E
            Only(touching);
        }

        [Test]
        public void CoveringAnotherEntrance_OrOpeningIntoAFacility_IsRefused()
        {
            var plan = new FacilityPlan();
            plan.Place(F(FacilityKind.Lodge, 1000, 500, 180));

            // A ticket office facing east standing on the lodge's approach (476–484 N against 482–490).
            var blocking = FacilityPlacementCheck.Check(F(FacilityKind.TicketOffice, 1000, 480, 90), Flat, plan: plan);
            Only(blocking, "blocks-entrance");
            Assert.AreEqual("it would block Lodge 1's entrance", blocking.FirstError);

            // A ticket office north of the lodge facing south: its body clears the lodge (515–521 N) but its approach runs into it.
            var facingIn = FacilityPlacementCheck.Check(F(FacilityKind.TicketOffice, 1000, 518, 180), Flat, plan: plan);
            Only(facingIn, "entrance-blocked");
            Assert.AreEqual("its entrance would open into Lodge 1", facingIn.FirstError);

            // Turned to face north it fits.
            Only(FacilityPlacementCheck.Check(F(FacilityKind.TicketOffice, 1000, 518, 0), Flat, plan: plan));
        }

        // Lifts

        [Test]
        public void OnALiftTerminal_UnderItsLine_OrOpeningIntoATerminal_IsRefused()
        {
            var lifts = new LiftNetwork();
            var lift = LiftLoopTests.BuildLift(lifts, P(1000, 500), P(1000, 1000));

            var onTerminal = FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1000, 500, 90), Flat, lifts: lifts);
            Assert.IsTrue(onTerminal.Has("lift"), Codes(onTerminal));
            Assert.AreEqual("it overlaps " + lift.Name + "'s lower terminal", onTerminal.FirstError);

            // Facing east the lodge is 20 m deep east–west: centered 17 m off the line its west side is 7 m from it.
            var under = FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1017, 700, 90), Flat, lifts: lifts);
            Only(under, "lift-line");
            Assert.AreEqual("it would stand under " + lift.Name + "'s line", under.FirstError);
            Only(FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1020, 700, 90), Flat, lifts: lifts));

            // South of the lower terminal facing north, its entrance 3 m short of the terminal's back.
            var t = lift.Lower;
            double back = t.Center.North - t.LengthMeters / 2;
            var facingIn = FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1000, back - 13, 0), Flat, lifts: lifts);
            Only(facingIn, "entrance-blocked");
            Assert.AreEqual("its entrance would open into " + lift.Name + "'s lower terminal", facingIn.FirstError);
            Only(FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1000, back - 13, 180), Flat, lifts: lifts));
        }

        // Trails

        [Test]
        public void OnABuiltTrail_IsRefused_AnEntranceOntoOne_IsAWarning()
        {
            var trails = new TrailNetwork();
            var line = new[] { P(900, 600), P(1100, 600) };
            int id = trails.TakeId();
            trails.Add(new BuiltTrail(id, line, line, 10, ExclusionZone.Path(BuiltTrail.ClearingName(id), ExclusionKind.Clearing, line, 10, 0), 0, name: "Home Run"));

            var on = FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1000, 600, 180), Flat, trails: trails);
            Only(on, "trail");
            Assert.AreEqual("it would sit on Home Run (a built trail)", on.FirstError);

            // Facing south 20 m north of the centerline: the body clears the 5 m half width, the approach (602–610 N) does not.
            var entrance = FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1000, 620, 180), Flat, trails: trails);
            Only(entrance, "entrance-trail");
            Assert.AreEqual("! its entrance opens onto Home Run (skiers pass there)", entrance.Issues[0].Line);

            Only(FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1000, 620, 0), Flat, trails: trails));
        }

        // Protected land

        [Test]
        public void ProtectedLandAndCorridors_AreRefused_TheBasePadIsBuildable_ClearingsAreIgnored()
        {
            var mask = new ExclusionMask(new[]
            {
                ExclusionZone.Rect(StarterSites.BasePadZone, ExclusionKind.Protected, new MapRect(900, 400, 1100, 480), 0),
                ExclusionZone.Corridor(StarterSites.LiftLineZone, ExclusionKind.Protected, P(1000, 480), P(1000, 900), 16, 0),
                ExclusionZone.Rect(StarterSites.TopStationZone, ExclusionKind.Protected, new MapRect(960, 900, 1040, 960), 0),
                ExclusionZone.Corridor("Trail 1 clearing", ExclusionKind.Clearing, P(1200, 400), P(1200, 900), 30, 0),
            });

            var pad = FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 940, 440, 180), Flat, mask: mask);
            Only(pad, "base-pad");
            Assert.IsTrue(pad.OnBasePad);
            Assert.IsFalse(pad.HasErrors);
            Assert.AreEqual("· on the base pad (level ground)", pad.Issues[0].Line);

            var line = FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1010, 700, 180), Flat, mask: mask);
            Only(line, "protected");
            Assert.AreEqual("it would block the " + StarterSites.LiftLineZone, line.FirstError);

            var top = FacilityPlacementCheck.Check(F(FacilityKind.TicketOffice, 1030, 940, 90), Flat, mask: mask);
            Only(top, "protected");
            Assert.AreEqual("it overlaps protected land (" + StarterSites.TopStationZone + ")", top.FirstError);

            Only(FacilityPlacementCheck.Check(F(FacilityKind.Lodge, 1200, 700, 180), Flat, mask: mask), new string[0]);
        }

        [Test]
        public void TheStarterBase_LodgeAndLotPlacesFit_TheLowerStationPlaceIsReserved()
        {
            var query = new TerrainQuery(Mountain.Field);
            var mask = Starter.ToMask();
            var b = Starter.Base;
            FacilityPlacementReport At(FacilityKind kind, MapRect rect, double facing) =>
                FacilityPlacementCheck.Check(new FacilityFootprint(FacilityCatalog.Get(kind), rect.Center, facing), query, b.Pad.Center, null, null, null, mask, Starter);

            foreach (double facing in new[] { 0.0, 180.0 })
            {
                var lodge = At(FacilityKind.Lodge, b.Lodge, facing);
                Assert.IsFalse(lodge.HasErrors, "lodge facing {0}: {1}", facing, string.Join("; ", lodge.Issues));
                Assert.IsTrue(lodge.OnBasePad);
                Assert.Less(lodge.GroundRangeMeters, 0.5, "the pad is level");
                var lot = At(FacilityKind.ParkingLot, b.ParkingLot, facing + 90.0);
                Assert.Less(lot.GroundRangeMeters, 0.5, "the lot's ground is level");
                Assert.IsFalse(lot.HasErrors, "lot facing {0}: {1}", facing, string.Join("; ", lot.Issues));
            }

            var station = At(FacilityKind.TicketOffice, b.LowerStation, 180);
            Assert.IsTrue(station.Has("reserved"), Codes(station));
            StringAssert.Contains("starter lift's lower station", station.FirstError + string.Join("; ", station.Issues));
        }

        // Report

        [Test]
        public void Issues_ListErrorsFirst_ThenWarnings_ThenContext()
        {
            var plan = new FacilityPlan();
            plan.Place(F(FacilityKind.Lodge, 1000, 500, 180));
            var mask = new ExclusionMask(new[] { ExclusionZone.Rect(StarterSites.BasePadZone, ExclusionKind.Protected, new MapRect(900, 400, 1100, 600), 0) });
            // Sloping (grading warning, sloping approach), on the pad (context) and overlapping the lodge (error).
            var r = FacilityPlacementCheck.Check(F(FacilityKind.Restaurant, 1010, 505, 90), Plane(0.11), plan: plan, mask: mask);
            var severities = r.Issues.Select(i => i.Severity).ToArray();
            CollectionAssert.AreEqual(severities.OrderByDescending(s => s).ToArray(), severities, Codes(r));
            Assert.AreEqual("overlap", r.Issues[0].Code);
            Assert.AreEqual(FacilityIssueSeverity.Info, r.Issues.Last().Severity);
            Assert.IsTrue(r.Has("grading"), Codes(r));
        }
    }
}
