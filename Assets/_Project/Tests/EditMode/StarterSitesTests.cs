using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Vegetation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 2.5: clearings and protected starter sites. Acceptance: check exclusion masks.</summary>
    public class StarterSitesTests
    {
        /// <summary>
        /// Default seed, generator v5, forest layout v3, default forest and starter-site settings; recorded in Unity (Mono)
        /// on macOS arm64. The unmasked forest stays at 19,310 trees (the forest layout's own golden value).
        /// </summary>
        const ulong DefaultSeedStarterForestChecksum = 0x2047D94300E3A9F4UL;
        const int DefaultSeedStarterTreeCount = 18844;

        static readonly MapFrame Frame = MapFrame.Default;
        static GeneratedMountain _mountain;
        static TerrainQuery _query;
        static IReadOnlyList<PlacedTree> _unmasked;

        static GeneratedMountain Mountain => _mountain ??= MountainGenerator.Generate(Frame, new MountainSettings());
        static TerrainQuery Query => _query ??= new TerrainQuery(Mountain.Field);
        static IReadOnlyList<PlacedTree> Unmasked => _unmasked ??= ForestLayout.Generate(Query, Mountain.Seed);

        static HashSet<MapPoint> Positions(IEnumerable<PlacedTree> trees) => new HashSet<MapPoint>(trees.Select(t => t.Position));

        // Starter sites

        [Test]
        public void DefaultSeed_StarterLiftClimbsStraightNorthFromTheLowerStation()
        {
            var sites = StarterSites.Plan(Mountain);
            var station = Mountain.BaseSite.LowerStation;

            Assert.AreEqual(station.Center, sites.LiftBottom);
            Assert.AreEqual(sites.LiftBottom.East, sites.LiftTop.East, "straight north");
            Assert.AreEqual(sites.LiftBottom.North + 600.0, sites.LiftTop.North, 1e-9);
            Assert.AreEqual(sites.LiftTop, sites.TopStation.Center);
            Assert.AreEqual(16.0, sites.TopStation.WidthEast, 1e-9);
            Assert.AreEqual(12.0, sites.TopStation.DepthNorth, 1e-9);
            Assert.AreEqual(sites.TopStation.Inflate(8.0), sites.TopSite);
            Assert.AreEqual(Query.HeightAt(sites.LiftTop), sites.TopElevationMeters);
            Assert.That(sites.LiftRiseMeters, Is.InRange(150.0, 300.0), "a typical starter double chair");
            Assert.That(sites.TopElevationMeters, Is.LessThan(new ForestSettings().TreelineMeters));
            TestContext.WriteLine($"Top station at {sites.LiftTop}, {sites.TopElevationMeters:0.0} m, rise {sites.LiftRiseMeters:0.0} m");
        }

        [Test]
        public void Plan_IsReproducibleAndNeedsABase()
        {
            var a = StarterSites.Plan(Mountain);
            var b = StarterSites.Plan(MountainGenerator.Generate(Frame, new MountainSettings()));
            Assert.AreEqual(a.LiftTop, b.LiftTop);
            Assert.AreEqual(a.TopSite, b.TopSite);
            Assert.AreEqual(a.TopElevationMeters, b.TopElevationMeters);

            var noBase = MountainGenerator.Generate(Frame, new MountainSettings { ReserveBase = false });
            Assert.Throws<ArgumentException>(() => StarterSites.Plan(noBase));
            Assert.Throws<ArgumentOutOfRangeException>(() => StarterSites.Plan(Mountain, new StarterSiteSettings { LiftLengthMeters = 50 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => StarterSites.Plan(Mountain, new StarterSiteSettings { LiftLineWidthMeters = 2 }));
        }

        [Test]
        public void Mask_ProtectsEveryStarterFootprintAndTheLiftLine()
        {
            var sites = StarterSites.Plan(Mountain);
            var mask = sites.ToMask();

            CollectionAssert.AreEqual(new[] { StarterSites.BasePadZone, StarterSites.BaseGroundZone, StarterSites.LiftLineZone, StarterSites.TopStationZone }, mask.Zones.Select(z => z.Name));
            Assert.IsTrue(mask.Zones.All(z => z.Kind == (z.Name == StarterSites.BaseGroundZone ? ExclusionKind.Clearing : ExclusionKind.Protected)), "the ground below the pad is cleared, not closed");

            var b = Mountain.BaseSite;
            foreach (var rect in new[] { b.Pad, b.LowerStation, b.Lodge, sites.TopStation, sites.TopSite })
            foreach (var corner in Corners(rect))
                Assert.IsTrue(mask.IsProtected(corner), $"{rect} corner {corner}");

            foreach (var corner in Corners(b.ParkingLot).Concat(Corners(b.LowerGround)))
                Assert.IsTrue(mask.TryFindZone(corner, out _), $"no trees on the level ground: {corner}");

            for (double t = 0; t <= 1.0; t += 0.05)
            {
                var onLine = new MapPoint(sites.LiftBottom.East, sites.LiftBottom.North + t * (sites.LiftTop.North - sites.LiftBottom.North));
                Assert.IsTrue(mask.IsProtected(onLine), "lift line center");
                Assert.IsTrue(mask.IsProtected(new MapPoint(onLine.East + 9.9, onLine.North)), "within 10 m of the line");
                if (t > 0.2) Assert.IsFalse(mask.TryFindZone(new MapPoint(onLine.East + 40, onLine.North), out _), "40 m beside the upper line is open");
            }
        }

        [Test]
        public void OtherSeeds_StarterSitesStayOnTheMapAndClimb()
        {
            for (int seed = 1; seed <= 10; seed++)
            {
                var mountain = MountainGenerator.Generate(Frame, new MountainSettings { Seed = seed });
                var sites = StarterSites.Plan(mountain);
                Assert.IsTrue(new MapRect(0, 0, Frame.SizeMeters, Frame.SizeMeters).Contains(sites.TopSite), $"seed {seed}");
                Assert.IsFalse(sites.TopSite.Overlaps(mountain.BaseSite.Pad.Inflate(mountain.BaseSite.BlendMeters)), $"seed {seed}: top station clear of the base");
                Assert.That(sites.LiftRiseMeters, Is.GreaterThan(100.0), $"seed {seed}");
            }
        }

        // Forest with the mask

        [Test]
        public void DefaultSeed_StarterForestMatchesTheRecordedValue()
        {
            var trees = ForestLayout.Generate(Query, Mountain.Seed, null, StarterSites.Plan(Mountain).ToMask());
            Assert.AreEqual(DefaultSeedStarterTreeCount, trees.Count);
            Assert.AreEqual(DefaultSeedStarterForestChecksum, ForestLayout.ComputeChecksum(trees), $"got 0x{ForestLayout.ComputeChecksum(trees):X16}");
        }

        [Test]
        public void StarterMask_RemovesTreesFromTheSitesAndNothingElse()
        {
            var mask = StarterSites.Plan(Mountain).ToMask();
            var settings = new ForestSettings();
            var masked = ForestLayout.Generate(Query, Mountain.Seed, settings, mask);

            var all = Positions(Unmasked);
            Assert.IsTrue(masked.All(t => all.Contains(t.Position)), "the mask only removes trees");

            double nearest = masked.Min(t => mask.Zones.Min(z => z.DistanceTo(t.Position)));
            Assert.That(nearest, Is.GreaterThan(settings.ExclusionClearanceMeters), "no trunk inside a zone or its clearance");

            var pad = Mountain.BaseSite.Pad;
            Assert.That(Unmasked.Count(t => pad.Contains(t.Position)), Is.GreaterThan(20), "without the mask trees stand on the pad");
            Assert.AreEqual(0, masked.Count(t => pad.Contains(t.Position)));

            // Beyond every zone's clearance and feather the forest is untouched.
            bool Far(MapPoint p) => mask.Zones.All(z => z.DistanceTo(p) >= settings.ExclusionClearanceMeters + z.FeatherMeters);
            var maskedSet = Positions(masked);
            var farUnmasked = Unmasked.Where(t => Far(t.Position)).ToList();
            Assert.IsTrue(farUnmasked.All(t => maskedSet.Contains(t.Position)));
            Assert.AreEqual(farUnmasked.Count, masked.Count(t => Far(t.Position)));
            TestContext.WriteLine($"Removed {Unmasked.Count - masked.Count} of {Unmasked.Count} trees; nearest trunk {nearest:0.00} m from a site");
        }

        [Test]
        public void Clearing_RemovesExactlyTheTreesInsideIt()
        {
            var starter = StarterSites.Plan(Mountain).ToMask();
            var before = ForestLayout.Generate(Query, Mountain.Seed, null, starter);

            var trail = ExclusionZone.Corridor("Test trail", ExclusionKind.Clearing, new MapPoint(700, 900), new MapPoint(900, 500), 30, 0);
            var mask = new ExclusionMask(starter.Zones);
            mask.Add(trail);
            var after = ForestLayout.Generate(Query, Mountain.Seed, null, mask);

            double clearance = new ForestSettings().ExclusionClearanceMeters;
            var expected = before.Where(t => trail.DistanceTo(t.Position) > clearance).Select(t => t.Position).ToList();
            CollectionAssert.AreEqual(expected, after.Select(t => t.Position).ToList(), "same trees, same order, minus the trail");
            Assert.That(before.Count - after.Count, Is.GreaterThan(10), "the trail crosses forest");
        }

        static IEnumerable<MapPoint> Corners(MapRect r)
        {
            yield return new MapPoint(r.MinEast, r.MinNorth);
            yield return new MapPoint(r.MaxEast, r.MinNorth);
            yield return new MapPoint(r.MinEast, r.MaxNorth);
            yield return new MapPoint(r.MaxEast, r.MaxNorth);
        }
    }
}
