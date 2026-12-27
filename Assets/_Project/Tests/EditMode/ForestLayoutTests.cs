using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Vegetation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 2.4: trees by slope and elevation. Acceptance: reproduce positions from the seed.</summary>
    public class ForestLayoutTests
    {
        /// <summary>
        /// Default seed, generator v4, forest layout v3, default settings; recorded in Unity (Mono) on macOS arm64.
        /// (v2 was computed with .NET 10 and matched Unity, so positions do not depend on the runtime.)
        /// </summary>
        const ulong DefaultSeedForestChecksumV3 = 0x2C439274DE3B5091UL;
        const int DefaultSeedTreeCount = 19310;

        static readonly MapFrame Frame = MapFrame.Default;
        static GeneratedMountain _mountain;
        static TerrainQuery _query;

        static GeneratedMountain Mountain => _mountain ??= MountainGenerator.Generate(Frame, new MountainSettings());
        static TerrainQuery Query => _query ??= new TerrainQuery(Mountain.Field);

        static IReadOnlyList<PlacedTree> DefaultForest(ForestSettings settings = null) => ForestLayout.Generate(Query, Mountain.Seed, settings);

        static TerrainQuery Plane(double baseElevation, double grade)
        {
            var field = HeightField.Flat(Frame, 0f);
            for (int i = 0; i < field.SampleCount; i++)
            {
                field.SetAtIndex(i, (float)(baseElevation + grade * Frame.FromIndex(i).Row * Frame.SampleSpacingMeters));
            }
            return new TerrainQuery(field);
        }

        // Reproducibility

        [Test]
        public void DefaultSeed_ReproducesTheRecordedForest()
        {
            var trees = DefaultForest();
            Assert.AreEqual(3, ForestLayout.Version);
            Assert.AreEqual(DefaultSeedForestChecksumV3, ForestLayout.ComputeChecksum(trees),
                $"got 0x{ForestLayout.ComputeChecksum(trees):X16} with {trees.Count} trees; if the rule changed on purpose, bump ForestLayout.Version and record the new value");
            Assert.AreEqual(DefaultSeedTreeCount, trees.Count);
        }

        [Test]
        public void SameSeed_GivesTheSameTreesAndOtherSeedsDiffer()
        {
            var a = DefaultForest();
            var b = ForestLayout.Generate(new TerrainQuery(MountainGenerator.Generate(Frame, new MountainSettings()).Field), Mountain.Seed);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].Position, b[i].Position);
                Assert.AreEqual(a[i].ElevationMeters, b[i].ElevationMeters);
                Assert.AreEqual(a[i].Variant, b[i].Variant);
                Assert.AreEqual(a[i].YawDegrees, b[i].YawDegrees);
                Assert.AreEqual(a[i].Scale, b[i].Scale);
            }

            // Another forest seed on the same terrain moves the trees.
            var other = ForestLayout.Generate(Query, Mountain.Seed + 1);
            Assert.AreNotEqual(ForestLayout.ComputeChecksum(a), ForestLayout.ComputeChecksum(other));
        }

        [Test]
        public void PlacingTrees_DoesNotChangeTheTerrain()
        {
            ulong before = Mountain.Field.ComputeChecksum();
            DefaultForest();
            Assert.AreEqual(before, Mountain.Field.ComputeChecksum());
        }

        [Test]
        public void LowerDensity_KeepsASubsetOfTheSameTrees()
        {
            var full = new HashSet<MapPoint>(DefaultForest().Select(t => t.Position));
            var thin = DefaultForest(new ForestSettings { MaxDensity = 0.4 });
            Assert.That(thin.Count, Is.LessThan(full.Count * 0.6));
            Assert.IsTrue(thin.All(t => full.Contains(t.Position)), "thinning never moves a tree");
        }

        [Test]
        public void LocalTerrainChange_OnlyAffectsNearbyTrees()
        {
            // Raise a 200 m square by 30 m; trees farther than the slope window from it must not change.
            var field = HeightField.Flat(Frame, 0f);
            for (int i = 0; i < field.SampleCount; i++) field.SetAtIndex(i, Mountain.Field.GetAtIndex(i));
            var box = new MapRect(1400, 600, 1600, 800);
            for (int i = 0; i < field.SampleCount; i++)
            {
                var p = Frame.SampleToMap(Frame.FromIndex(i));
                if (box.Contains(p)) field.SetAtIndex(i, field.GetAtIndex(i) + 30f);
            }

            var before = DefaultForest();
            var after = ForestLayout.Generate(new TerrainQuery(field), Mountain.Seed);
            bool Far(PlacedTree t) => box.DistanceTo(t.Position) > 12.0;
            var farBefore = before.Where(Far).ToList();
            var farAfter = after.Where(Far).ToList();
            Assert.AreEqual(farBefore.Count, farAfter.Count);
            for (int i = 0; i < farBefore.Count; i++) Assert.AreEqual(farBefore[i].Position, farAfter[i].Position);
            Assert.AreNotEqual(before.Count(t => !Far(t)), 0, "the test box holds trees");
        }

        static double Distance(MapPoint a, MapPoint b)
        {
            double dx = a.East - b.East, dy = a.North - b.North;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        // Rules

        [Test]
        public void Density_FollowsSlopeElevationAndGroves()
        {
            var s = new ForestSettings();
            Assert.AreEqual(s.MaxDensity, ForestLayout.DensityAt(s, 0.0, 500, 1.0), 1e-12);
            Assert.AreEqual(s.MaxDensity * 0.5, ForestLayout.DensityAt(s, 0.5, 500, 1.0), 1e-12, "half way between 0.40 and 0.60 grade");
            Assert.AreEqual(0.0, ForestLayout.DensityAt(s, 0.60, 500, 1.0));
            Assert.AreEqual(s.MaxDensity * 0.5, ForestLayout.DensityAt(s, 0.0, 790, 1.0), 1e-12, "half way to the treeline");
            Assert.AreEqual(0.0, ForestLayout.DensityAt(s, 0.0, 860, 1.0));
            Assert.AreEqual(0.0, ForestLayout.DensityAt(s, 0.0, 500, -1.0), "open meadow");

            double previous = 1;
            for (double g = 0; g <= 0.7; g += 0.01)
            {
                double d = ForestLayout.DensityAt(s, g, 500, 1.0);
                Assert.That(d, Is.LessThanOrEqualTo(previous + 1e-15));
                previous = d;
            }
        }

        [Test]
        public void GentleLowPlane_WithFullGroves_HasATreeInEveryCell()
        {
            var settings = new ForestSettings { MaxDensity = 1.0, PatchCover = 1.0 };
            var trees = ForestLayout.Generate(Plane(450, 0.1), 7, settings);
            int cells = (int)Math.Floor(Frame.SizeMeters / settings.CellMeters);
            Assert.That(trees.Count, Is.InRange(cells * cells - 4 * cells, cells * cells), "every cell except the map rim");

            foreach (var t in trees)
            {
                int column = (int)Math.Floor(t.Position.East / settings.CellMeters);
                int row = (int)Math.Floor(t.Position.North / settings.CellMeters);
                double fx = t.Position.East / settings.CellMeters - column, fy = t.Position.North / settings.CellMeters - row;
                Assert.That(fx, Is.InRange(settings.CellMargin, 1 - settings.CellMargin));
                Assert.That(fy, Is.InRange(settings.CellMargin, 1 - settings.CellMargin));
            }
        }

        [Test]
        public void SteepOrHighGround_HasNoTrees()
        {
            var settings = new ForestSettings { MaxDensity = 1.0, PatchCover = 1.0 };
            Assert.AreEqual(0, ForestLayout.Generate(Plane(450, 0.65), 7, settings).Count, "steeper than 0.60 grade");
            Assert.AreEqual(0, ForestLayout.Generate(Plane(870, 0.0), 7, settings).Count, "above the treeline");
        }

        [Test]
        public void DefaultSeed_TreesAvoidRockStayBelowTheTreelineAndKeepTheirSpacing()
        {
            var trees = DefaultForest();
            var settings = new ForestSettings();
            var rock = RockCover.Compute(SlopeOverlayMap.Compute(Query, 8.0), RockSettings.Default);

            Assert.AreEqual(0, trees.Count(t => rock.IsRock(Frame.NearestSample(t.Position))), "no trees on rock");
            Assert.That(trees.Max(t => t.ElevationMeters), Is.LessThan(settings.TreelineMeters));
            foreach (var t in trees)
            {
                Assert.AreEqual(Query.HeightAt(t.Position), t.ElevationMeters, "standing on the rendered surface");
                Assert.That(t.Variant, Is.InRange(0, ConiferGenerator.StandardVariationCount - 1));
                Assert.That(t.Scale, Is.InRange(0.8, 1.2));
                Assert.That(t.YawDegrees, Is.InRange(0.0, 360.0));
            }

            double minSpacing = double.MaxValue;
            var byCell = trees.GroupBy(t => ((int)(t.Position.East / settings.CellMeters), (int)(t.Position.North / settings.CellMeters)))
                .ToDictionary(g => g.Key, g => g.ToArray());
            Assert.IsTrue(byCell.Values.All(g => g.Length == 1), "at most one tree per cell");
            foreach (var t in trees)
            {
                int cx = (int)(t.Position.East / settings.CellMeters), cy = (int)(t.Position.North / settings.CellMeters);
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    if ((dx != 0 || dy != 0) && byCell.TryGetValue((cx + dx, cy + dy), out var near))
                        minSpacing = Math.Min(minSpacing, Distance(t.Position, near[0].Position));
                }
            }
            Assert.That(minSpacing, Is.GreaterThanOrEqualTo(2 * settings.CellMargin * settings.CellMeters - 1e-9));
        }

        [Test]
        public void DefaultSeed_ThinsWithHeightAndShiftsTowardWindsweptTrees()
        {
            var trees = DefaultForest();
            var low = trees.Where(t => t.ElevationMeters < 720).ToList();
            var high = trees.Where(t => t.ElevationMeters >= 720).ToList();
            double windLow = low.Count(t => t.Variant % 3 == (int)ConiferForm.Windswept) / (double)low.Count;
            double windHigh = high.Count(t => t.Variant % 3 == (int)ConiferForm.Windswept) / (double)high.Count;

            // Area-normalized density: trees per growable sample, below vs above full-density height.
            int samplesLow = 0, samplesHigh = 0;
            for (int i = 0; i < Mountain.Field.SampleCount; i++)
            {
                float h = Mountain.Field.GetAtIndex(i);
                if (h < 720) samplesLow++;
                else if (h < 860) samplesHigh++;
            }

            double densityLow = low.Count / (double)samplesLow, densityHigh = high.Count / (double)samplesHigh;
            TestContext.WriteLine($"{trees.Count} trees; below 720 m {low.Count} ({densityLow:0.000}/sample, {windLow:P0} windswept), " +
                $"720–860 m {high.Count} ({densityHigh:0.000}/sample, {windHigh:P0} windswept)");
            Assert.That(densityHigh, Is.LessThan(densityLow), "thinner toward the treeline");
            Assert.That(windHigh, Is.GreaterThan(2 * windLow), "more windswept trees up high");
            for (int f = 0; f < 3; f++) Assert.That(trees.Count(t => t.Variant % 3 == f), Is.GreaterThan(trees.Count / 10), $"form {(ConiferForm)f} present");
        }

        [Test]
        public void InvalidSettings_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => ForestLayout.Generate(null, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => ForestLayout.Generate(Query, 1, new ForestSettings { CellMeters = 2 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => ForestLayout.Generate(Query, 1, new ForestSettings { CellMargin = 0.5 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => ForestLayout.Generate(Query, 1, new ForestSettings { MaxDensity = 1.5 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => ForestLayout.Generate(Query, 1, new ForestSettings { FullDensityGrade = 0.7 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => ForestLayout.Generate(Query, 1, new ForestSettings { TreelineMeters = 700 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => ForestLayout.Generate(Query, 1, new ForestSettings { PatchCover = -0.1 }));
        }
    }
}
