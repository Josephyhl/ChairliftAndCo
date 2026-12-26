using System;
using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 2.2: exposed rock. Acceptance: changing the threshold changes coverage predictably.</summary>
    public class RockCoverTests
    {
        const double OverlayWindowMeters = 8.0;
        static readonly MapFrame Frame = MapFrame.Default;

        static SlopeOverlayMap _defaultSlopes;

        static SlopeOverlayMap DefaultSlopes =>
            _defaultSlopes ??= SlopeOverlayMap.Compute(
                new TerrainQuery(MountainGenerator.Generate(Frame, new MountainSettings()).Field), OverlayWindowMeters);

        static SlopeOverlayMap PlaneSlopes(double degrees)
        {
            double grade = Math.Tan(degrees * Math.PI / 180.0);
            var field = HeightField.Flat(Frame, 0f);
            for (int i = 0; i < field.SampleCount; i++)
            {
                field.SetAtIndex(i, (float)(100.0 + grade * Frame.FromIndex(i).Column * Frame.SampleSpacingMeters));
            }
            return SlopeOverlayMap.Compute(new TerrainQuery(field), OverlayWindowMeters);
        }

        // Weight

        [Test]
        public void Weight_IsZeroBelowTheBandOneAboveAndHalfAtTheThreshold()
        {
            var s = new RockSettings(32, 4);
            Assert.AreEqual(0.0, s.WeightAt(0));
            Assert.AreEqual(0.0, s.WeightAt(30));
            Assert.AreEqual(0.5, s.WeightAt(32), 1e-12);
            Assert.AreEqual(1.0, s.WeightAt(34));
            Assert.AreEqual(1.0, s.WeightAt(90));
            Assert.AreEqual(0.15625, s.WeightAt(31), 1e-12); // smoothstep(0.25)

            double previous = 0;
            for (double d = 0; d <= 90; d += 0.25)
            {
                double w = s.WeightAt(d);
                Assert.That(w, Is.GreaterThanOrEqualTo(previous), $"{d}°");
                Assert.AreEqual(d >= 32, w >= 0.5, $"{d}°: rock exactly from the threshold");
                previous = w;
            }
        }

        [Test]
        public void Weight_WithoutBlend_IsAHardEdge()
        {
            var s = new RockSettings(30, 0);
            Assert.AreEqual(0.0, s.WeightAt(29.999));
            Assert.AreEqual(1.0, s.WeightAt(30));
        }

        [Test]
        public void Settings_RejectOutOfRangeValues()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new RockSettings(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RockSettings(91));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RockSettings(double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RockSettings(30, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new RockSettings(30, 31));
            Assert.Throws<ArgumentNullException>(() => RockCover.Compute(null, RockSettings.Default));
            Assert.AreEqual(32.0, RockSettings.Default.ThresholdDegrees);
            Assert.AreEqual(4.0, RockSettings.Default.BlendDegrees);
        }

        // Coverage

        [Test]
        public void Planes_AreAllRockAboveTheThresholdAndNoneBelow()
        {
            var slopes = PlaneSlopes(25);
            Assert.AreEqual(1.0, RockCover.Compute(slopes, new RockSettings(20)).Coverage);
            Assert.AreEqual(0.0, RockCover.Compute(slopes, new RockSettings(30)).Coverage);

            var steep = RockCover.Compute(PlaneSlopes(35), new RockSettings(32));
            Assert.AreEqual(1.0, steep.Coverage);
            Assert.AreEqual(1f, steep.WeightAt(new GridCoord(250, 250)));
            Assert.IsTrue(steep.IsRock(new GridCoord(0, 0)));
        }

        [Test]
        public void Coverage_EqualsTheShareOfSamplesAtLeastThatSteep()
        {
            var slopes = DefaultSlopes;
            var degrees = Enumerable.Range(0, Frame.SampleCount).Select(slopes.DegreesAtIndex).ToArray();

            double previous = double.PositiveInfinity;
            for (int t = 0; t <= 90; t++)
            {
                var cover = RockCover.Compute(slopes, new RockSettings(t));
                int expected = degrees.Count(d => d >= t);
                Assert.AreEqual(expected, cover.RockSamples, $"threshold {t}°");
                Assert.That(cover.Coverage, Is.LessThanOrEqualTo(previous), $"raising the threshold to {t}° must not add rock");
                previous = cover.Coverage;
            }

            Assert.AreEqual(1.0, RockCover.Compute(slopes, new RockSettings(0)).Coverage);
            Assert.AreEqual(0.0, RockCover.Compute(slopes, new RockSettings(90)).Coverage);
        }

        [Test]
        public void Coverage_DoesNotDependOnTheBlendWidth()
        {
            var slopes = DefaultSlopes;
            int hard = RockCover.Compute(slopes, new RockSettings(32, 0)).RockSamples;
            foreach (double blend in new[] { 1.0, 4.0, 10.0 })
            {
                Assert.AreEqual(hard, RockCover.Compute(slopes, new RockSettings(32, blend)).RockSamples, $"blend {blend}°");
            }
        }

        [Test]
        public void DefaultSeed_ShowsRockOnlyOnTheSteepestWalls()
        {
            var slopes = DefaultSlopes;
            var cover = RockCover.Compute(slopes, RockSettings.Default);
            TestContext.WriteLine($"default seed rock at 32°: {cover.Coverage:P2} ({cover.RockSamples} samples); " +
                $"28° {RockCover.Compute(slopes, new RockSettings(28)).Coverage:P2}, 36° {RockCover.Compute(slopes, new RockSettings(36)).Coverage:P2}");

            Assert.That(cover.Coverage, Is.InRange(0.02, 0.10));
            for (int i = 0; i < Frame.SampleCount; i++)
            {
                float w = cover.WeightAtIndex(i);
                if (w != (float)cover.Settings.WeightAt(slopes.DegreesAtIndex(i))) Assert.Fail($"sample {i}: stored weight differs");
            }

            // The base pad and apron stay snow.
            var mountain = MountainGenerator.Generate(Frame, new MountainSettings());
            var pad = mountain.BaseSite.Pad;
            for (double e = pad.MinEast; e <= pad.MaxEast; e += 4)
            for (double n = pad.MinNorth; n <= pad.MaxNorth; n += 4)
            {
                Assert.AreEqual(0f, cover.WeightAt(Frame.NearestSample(new MapPoint(e, n))), $"pad at ({e}, {n})");
            }
        }
    }
}
