using System;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 3.8: difficulty bands, adjustments and the deciding factor.</summary>
    public class TrailDifficultyTests
    {
        static TrailProfile Profile(double steepest, double window = 30.0) =>
            new TrailProfile(300, 320, 100, 100, 0, Math.Min(steepest, 15), steepest, 0, window, false);

        [TestCase(0.0, DifficultyLevel.Green)]
        [TestCase(9.99, DifficultyLevel.Green)]
        [TestCase(10.0, DifficultyLevel.Blue)]
        [TestCase(19.99, DifficultyLevel.Blue)]
        [TestCase(20.0, DifficultyLevel.Black)]
        [TestCase(29.99, DifficultyLevel.Black)]
        [TestCase(30.0, DifficultyLevel.DoubleBlack)]
        [TestCase(55.0, DifficultyLevel.DoubleBlack)]
        public void Bands_FollowTheSteepestSustainedPitch(double pitch, DifficultyLevel expected)
        {
            var rating = TrailDifficulty.Rate(Profile(pitch), 24);
            Assert.AreEqual(expected, rating.Level);
            Assert.AreEqual(expected, rating.PitchLevel);
            Assert.AreEqual(DifficultyFactor.Pitch, rating.Factor);
            Assert.AreEqual(pitch, rating.PitchDegrees);
        }

        [Test]
        public void NarrowCorridor_RaisesBlueAndHarder_ByOneLevel()
        {
            var blue = TrailDifficulty.Rate(Profile(15), 10);
            Assert.AreEqual(DifficultyLevel.Black, blue.Level);
            Assert.AreEqual(DifficultyLevel.Blue, blue.PitchLevel);
            Assert.AreEqual(DifficultyFactor.NarrowCorridor, blue.Factor);
            Assert.AreEqual("narrow: 10 m wide (under 12 m) raises blue (steepest 15.0° over 30 m) to black", blue.DecidingFactor());

            Assert.AreEqual(DifficultyLevel.DoubleBlack, TrailDifficulty.Rate(Profile(25), 8).Level);
            var green = TrailDifficulty.Rate(Profile(5), 8);
            Assert.AreEqual(DifficultyLevel.Green, green.Level, "a narrow cat track stays green");
            Assert.AreEqual(DifficultyFactor.Pitch, green.Factor);
            var top = TrailDifficulty.Rate(Profile(35), 8);
            Assert.AreEqual(DifficultyLevel.DoubleBlack, top.Level, "nothing above double black");
            Assert.AreEqual(DifficultyFactor.Pitch, top.Factor);
            Assert.AreEqual(DifficultyLevel.Blue, TrailDifficulty.Rate(Profile(15), 12).Level, "exactly 12 m is not narrow");
        }

        [Test]
        public void DecidingFactor_NamesThePitchAndItsBand()
        {
            Assert.AreEqual("steepest 25.3° over 30 m (black: 20–30°)", TrailDifficulty.Rate(Profile(25.3), 24).DecidingFactor());
            Assert.AreEqual("steepest 4.0° over 30 m (green: under 10°)", TrailDifficulty.Rate(Profile(4), 24).DecidingFactor());
            Assert.AreEqual("steepest 31.0° over 30 m (double black: 30° or more)", TrailDifficulty.Rate(Profile(31), 24).DecidingFactor());
            Assert.AreEqual("steepest 12.0° over 18 m (blue: 10–20°)", TrailDifficulty.Rate(Profile(12, 18), 24).DecidingFactor(), "a short run's window");
            Assert.AreEqual("Green circle", TrailDifficulty.Name(DifficultyLevel.Green));
            Assert.AreEqual("\u25C6\u25C6", TrailDifficulty.Symbol(DifficultyLevel.DoubleBlack));
            Assert.AreEqual(4, new[] { "\u25CF", "\u25A0", "\u25C6", "\u25C6\u25C6" }.Length);
        }

        [Test]
        public void ClimbingOnly_RatesByZeroDescent_AndSettingsMoveTheBands()
        {
            var climbing = TrailDifficulty.Rate(Profile(-12), 24);
            Assert.AreEqual(DifficultyLevel.Green, climbing.Level);
            Assert.AreEqual(0.0, climbing.PitchDegrees);

            var strict = new DifficultySettings { BlueFromDegrees = 8, BlackFromDegrees = 16, DoubleBlackFromDegrees = 24, NarrowWidthMeters = 0 };
            Assert.AreEqual(DifficultyLevel.DoubleBlack, TrailDifficulty.Rate(Profile(25), 8, strict).Level);
            Assert.AreEqual(DifficultyLevel.Black, TrailDifficulty.Rate(Profile(17), 8, strict).Level, "no narrow adjustment at 0 m");
            Assert.Throws<ArgumentOutOfRangeException>(() => TrailDifficulty.Rate(Profile(10), 24, new DifficultySettings { BlackFromDegrees = 5 }));
        }

        [TestCase(6.0, DifficultyLevel.Green)]
        [TestCase(15.0, DifficultyLevel.Blue)]
        [TestCase(25.0, DifficultyLevel.Black)]
        [TestCase(34.0, DifficultyLevel.DoubleBlack)]
        public void KnownRamps_RateInTheirBand(double degrees, DifficultyLevel expected)
        {
            var frame = MapFrame.Default;
            var field = new HeightField(frame, 0f);
            double tan = Math.Tan(degrees * Math.PI / 180);
            int n = frame.SamplesPerSide;
            for (int row = 0; row < n; row++)
            {
                float h = (float)(100 + row * frame.SampleSpacingMeters * tan);
                for (int column = 0; column < n; column++) field[new GridCoord(column, row)] = h;
            }

            var path = new TrailPath();
            path.Rebuild(new[] { new MapPoint(1000, 1400), new MapPoint(1000, 1000) }, frame);
            var metrics = new TrailMetrics();
            metrics.Compute(path, new TerrainQuery(field));
            var rating = TrailDifficulty.Rate(metrics.ToProfile(), 24);
            Assert.AreEqual(expected, rating.Level);
            Assert.AreEqual(degrees, rating.PitchDegrees, 1e-3);
        }
    }
}
