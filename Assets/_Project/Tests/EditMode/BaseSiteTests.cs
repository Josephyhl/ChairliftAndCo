using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 1.5: reserve a buildable base — the starter lodge and lower station fit.</summary>
    public class BaseSiteTests
    {
        static readonly MapFrame Frame = MapFrame.Default;

        static IEnumerable<int> SampleSeeds() => Enumerable.Range(1, 60).Append(MountainSettings.DefaultSeed).Append(-123456).Append(int.MaxValue);

        static (GeneratedMountain natural, GeneratedMountain withBase) Pair(int seed) => (
            MountainGenerator.Generate(Frame, new MountainSettings { Seed = seed, ReserveBase = false }),
            MountainGenerator.Generate(Frame, new MountainSettings { Seed = seed }));

        static IEnumerable<GridCoord> SamplesUnder(MapRect rect)
        {
            // Every sample whose grid cell touches the rectangle, so the whole mesh under it is covered.
            double s = Frame.SampleSpacingMeters;
            int c0 = Math.Max(0, (int)Math.Floor(rect.MinEast / s)), c1 = Math.Min(Frame.IntervalsPerSide, (int)Math.Ceiling(rect.MaxEast / s));
            int r0 = Math.Max(0, (int)Math.Floor(rect.MinNorth / s)), r1 = Math.Min(Frame.IntervalsPerSide, (int)Math.Ceiling(rect.MaxNorth / s));
            for (int r = r0; r <= r1; r++)
            for (int c = c0; c <= c1; c++)
                yield return new GridCoord(c, r);
        }

        [Test]
        public void DefaultSeed_StarterLodgeAndLowerStationFit()
        {
            var mountain = MountainGenerator.Generate(Frame, new MountainSettings());
            var site = mountain.BaseSite;
            var defaults = new BaseSiteSettings();

            Assert.IsNotNull(site);
            Assert.AreEqual(defaults.LodgeWidthMeters, site.Lodge.WidthEast);
            Assert.AreEqual(defaults.LodgeDepthMeters, site.Lodge.DepthNorth);
            Assert.AreEqual(defaults.StationWidthMeters, site.LowerStation.WidthEast);
            Assert.AreEqual(defaults.StationDepthMeters, site.LowerStation.DepthNorth);
            AssertFootprintFits(mountain, site.Lodge, "lodge");
            AssertFootprintFits(mountain, site.LowerStation, "lower station");
            AssertFootprintFits(mountain, site.ParkingLot, "parking lot");
        }

        [Test]
        public void EverySeed_FootprintsAreLevelSeparatedAndInsideThePad()
        {
            foreach (int seed in SampleSeeds())
            {
                var mountain = MountainGenerator.Generate(Frame, new MountainSettings { Seed = seed });
                var site = mountain.BaseSite;
                var footprints = new[] { site.LowerStation, site.Lodge, site.ParkingLot };

                foreach (var footprint in footprints) AssertFootprintFits(mountain, footprint, $"seed {seed}");

                double clearance = new BaseSiteSettings().ClearanceMeters;
                for (int i = 0; i < footprints.Length; i++)
                for (int j = i + 1; j < footprints.Length; j++)
                    Assert.IsFalse(footprints[i].Inflate(clearance / 2.0 - 1e-9).Overlaps(footprints[j].Inflate(clearance / 2.0 - 1e-9)),
                        $"seed {seed}: footprints {i} and {j} closer than the clearance");
            }
        }

        static void AssertFootprintFits(GeneratedMountain mountain, MapRect footprint, string label)
        {
            var site = mountain.BaseSite;
            double clearance = new BaseSiteSettings().ClearanceMeters;
            var map = new MapRect(0, 0, Frame.SizeMeters, Frame.SizeMeters);

            var ground = footprint == site.ParkingLot ? site.LowerGround : site.Pad;
            Assert.IsTrue(map.Contains(ground.Inflate(new BaseSiteSettings().MinBlendMeters)), $"{label}: level ground and narrowest ring inside the map");
            Assert.IsTrue(ground.Inflate(-clearance + 1e-9).Contains(footprint), $"{label}: {footprint} inside {ground} with clearance");

            float level = (float)site.PadElevationMeters;
            foreach (var sample in SamplesUnder(footprint.Inflate(clearance / 2.0)))
                Assert.AreEqual(level, mountain.Field[sample], $"{label}: sample {sample.Column},{sample.Row} not level");
        }

        [Test]
        public void LowerStation_SitsUphillAtTheFootOfTheCentralValley()
        {
            foreach (int seed in SampleSeeds())
            {
                var mountain = MountainGenerator.Generate(Frame, new MountainSettings { Seed = seed });
                var site = mountain.BaseSite;
                var valley = mountain.ValleyEnds.OrderBy(e => Math.Abs(e.East - mountain.Summit.East)).First();

                Assert.AreEqual(valley.East, site.LowerStation.Center.East, 1e-9, $"seed {seed}");
                Assert.AreEqual(site.Lodge.MaxNorth, site.LowerStation.MaxNorth, $"seed {seed}: buildings face the mountain");
                Assert.Greater(site.LowerStation.MinEast, site.Lodge.MaxEast, $"seed {seed}: station east of the lodge");
                Assert.Greater(site.Lodge.MinEast, site.ParkingLot.MaxEast, $"seed {seed}: lodge between station and lot");

                // The straight line from the station to the summit climbs all the way: room for a lift.
                var from = site.LowerStation.Center;
                var to = mountain.Summit;
                float previous = mountain.Field[Frame.NearestSample(from)];
                for (int k = 1; k <= 10; k++)
                {
                    double t = k / 10.0;
                    var point = new MapPoint(from.East + (to.East - from.East) * t, from.North + (to.North - from.North) * t);
                    float h = mountain.Field[Frame.NearestSample(point)];
                    Assert.Greater(h, previous, $"seed {seed}: the station-to-summit line should climb (step {k})");
                    previous = h;
                }
            }
        }

        [Test]
        public void Base_ChangesTerrainOnlyInsideThePadAndBlendRing_WithinElevationLimits()
        {
            foreach (int seed in SampleSeeds())
            {
                var (natural, withBase) = Pair(seed);
                var site = withBase.BaseSite;
                float level = (float)site.PadElevationMeters;

                Assert.That(level, Is.InRange(400f, 450f), $"seed {seed}: pad on the low apron");
                for (int i = 0; i < natural.Field.SampleCount; i++)
                {
                    float before = natural.Field.GetAtIndex(i), after = withBase.Field.GetAtIndex(i);
                    if (before == after) continue;

                    var point = Frame.SampleToMap(Frame.FromIndex(i));
                    Assert.Less(site.DistanceTo(point), site.BlendMeters, $"seed {seed}: change outside the blend ring at {point}");
                    Assert.That(after, Is.InRange(Math.Min(before, level), Math.Max(before, level)),
                        $"seed {seed}: blended height must lie between natural and pad elevation at {point}");
                }

                Assert.AreEqual(natural.PeakElevationMeters, withBase.PeakElevationMeters, $"seed {seed}");
                Assert.AreEqual(natural.Summit, withBase.Summit, $"seed {seed}");
            }
        }

        [Test]
        public void Base_KeepsTheSurfaceContinuous()
        {
            // The blend ring is a smoothstep from pad to natural terrain. Its added slope is at most
            // 1.5 × (height difference) / (ring width); compared with the natural terrain no 4 m step may
            // change by more than 1.5 m (the same limit as terrain detail), so no cliff appears at the pad edge.
            const double maxStepChange = 1.5;
            int n = Frame.SamplesPerSide;
            foreach (int seed in SampleSeeds())
            {
                var (natural, withBase) = Pair(seed);
                double worst = 0;
                for (int r = 0; r < n; r++)
                for (int c = 0; c + 1 < n; c++)
                {
                    worst = Math.Max(worst, Math.Abs(Step(withBase.Field, c, r, c + 1, r) - Step(natural.Field, c, r, c + 1, r)));
                    worst = Math.Max(worst, Math.Abs(Step(withBase.Field, r, c, r, c + 1) - Step(natural.Field, r, c, r, c + 1)));
                }

                Assert.LessOrEqual(worst, maxStepChange, $"seed {seed}");
            }
        }

        [Test]
        public void TheVeryLargeLot_LiesBelowTheRow_BesideTheSquareInFrontOfTheLodge()
        {
            foreach (int seed in SampleSeeds())
            {
                var site = MountainGenerator.Generate(Frame, new MountainSettings { Seed = seed }).BaseSite;
                var lot = site.ParkingLot;
                Assert.AreEqual(180.0, lot.WidthEast, $"seed {seed}");
                Assert.AreEqual(80.0, lot.DepthNorth, $"seed {seed}");
                Assert.AreEqual(8.0, site.Lodge.MinEast - lot.MaxEast, 1e-9, $"seed {seed}: right beside the lodge");
                Assert.AreEqual(28.0, site.Lodge.MaxNorth - lot.MaxNorth, 1e-9, $"seed {seed}: the snow above it stays free for skiers");
                Assert.Less(lot.Center.North, site.Lodge.MinNorth, $"seed {seed}: its gate opens onto the ground in front of the lodge");
                Assert.IsTrue(site.Pad.Overlaps(site.LowerGround), $"seed {seed}: one level ground");
                Assert.IsFalse(lot.Overlaps(site.Lodge) || lot.Overlaps(site.LowerStation), $"seed {seed}");
                var square = new MapRect(lot.MaxEast, site.LowerGround.MinNorth, site.LowerGround.MaxEast, site.Lodge.MinNorth);
                Assert.GreaterOrEqual(Math.Min(square.WidthEast, square.DepthNorth), 60.0, $"seed {seed}: room for the other buildings");
                Assert.LessOrEqual(site.BlendMeters, 110.0, $"seed {seed}: at most about 7 m of cut or fill");
                Assert.AreEqual(0.0, site.DistanceTo(lot.Center));
                Assert.AreEqual(0.0, site.DistanceTo(site.Lodge.Center));
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { Base = new BaseSiteSettings { LotDropMeters = 60 } }));
        }

        [Test]
        public void LargerBuildings_StillFitOrAreRejected()
        {
            var settings = new MountainSettings { Base = new BaseSiteSettings { LodgeWidthMeters = 60, LodgeDepthMeters = 36, LotWidthMeters = 120 } };
            var mountain = MountainGenerator.Generate(Frame, settings);
            Assert.AreEqual(60, mountain.BaseSite.Lodge.WidthEast);
            Assert.IsTrue(mountain.BaseSite.Pad.Inflate(-8 + 1e-9).Contains(mountain.BaseSite.Lodge));

            float level = (float)mountain.BaseSite.PadElevationMeters;
            foreach (var sample in SamplesUnder(mountain.BaseSite.Lodge))
                Assert.AreEqual(level, mountain.Field[sample]);
        }

        [Test]
        public void MapRect_Geometry()
        {
            var a = new MapRect(0, 0, 10, 10);
            Assert.IsTrue(a.Contains(new MapPoint(10, 10)));
            Assert.IsFalse(a.Contains(new MapPoint(10.001, 5)));
            Assert.IsFalse(a.Overlaps(new MapRect(10, 0, 20, 10)), "touching edges do not overlap");
            Assert.IsTrue(a.Overlaps(new MapRect(9, 9, 20, 20)));
            Assert.AreEqual(0.0, a.DistanceTo(new MapPoint(5, 5)));
            Assert.AreEqual(5.0, a.DistanceTo(new MapPoint(13, 14)), 1e-12);
            Assert.AreEqual(new MapRect(-2, -2, 12, 12), a.Inflate(2));
            Assert.AreEqual(new MapPoint(5, 5), MapRect.FromCenter(new MapPoint(5, 5), 4, 6).Center);
            Assert.Throws<ArgumentException>(() => new MapRect(5, 0, 4, 1));
        }

        static double Step(HeightField field, int c0, int r0, int c1, int r1) =>
            field[new GridCoord(c1, r1)] - field[new GridCoord(c0, r0)];
    }
}
