using System;
using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 3.8: difficulty bands, adjustments and the deciding factor; since D122 the level with the largest share of the length decides.</summary>
    public class TrailDifficultyTests
    {
        static TrailProfile Profile(double average, double? steepest = null) =>
            new TrailProfile(300, 320, 100, 100, 0, average, steepest ?? average, 0, 30, false);

        /// <summary>A trail of stretches (meters, degrees) from its start to its end.</summary>
        static DifficultyRating Rate(params (double Meters, double Degrees)[] stretches)
        {
            double length = stretches.Sum(s => s.Meters), drop = stretches.Sum(s => s.Meters * Math.Tan(s.Degrees * Math.PI / 180));
            return TrailDifficulty.Rate(new TrailProfile(length, length, drop, drop, 0, Math.Atan(drop / length) * 180 / Math.PI, stretches.Max(s => s.Degrees), 0, 30, false,
                stretches.Select(s => new TrailPitch(s.Meters, s.Degrees)).ToArray()), 24);
        }

        [TestCase(0.0, DifficultyLevel.Green)]
        [TestCase(9.99, DifficultyLevel.Green)]
        [TestCase(10.0, DifficultyLevel.Blue)]
        [TestCase(19.99, DifficultyLevel.Blue)]
        [TestCase(20.0, DifficultyLevel.Black)]
        [TestCase(29.99, DifficultyLevel.Black)]
        [TestCase(30.0, DifficultyLevel.DoubleBlack)]
        [TestCase(55.0, DifficultyLevel.DoubleBlack)]
        public void Bands_OfOneEvenSlope_FollowItsPitch(double pitch, DifficultyLevel expected)
        {
            var rating = TrailDifficulty.Rate(Profile(pitch), 24);
            Assert.AreEqual(expected, rating.Level);
            Assert.AreEqual(expected, rating.PitchLevel);
            Assert.AreEqual(DifficultyFactor.Pitch, rating.Factor);
            Assert.AreEqual(1.0, rating.Share);
            Assert.AreEqual(pitch, rating.AverageDegrees);
        }

        /// <summary>The owner's case (D122): a gentle start pulled the average of a run that is mostly black down to 16°, and it was called blue.</summary>
        [Test]
        public void TheLargestShare_Decides_NotTheAverage()
        {
            var rating = Rate((145, 1), (50, 13), (340, 23), (95, 13));
            Assert.AreEqual(DifficultyLevel.Black, rating.Level);
            Assert.That(rating.AverageDegrees, Is.InRange(14.0, 18.0), "blue on average");
            Assert.AreEqual(340.0 / 630.0, rating.Share, 1e-9);
        }

        [Test]
        public void StretchesOfOneColor_CountTogether_AndTheHarderOfTwoEqualsWins()
        {
            var parted = Rate((100, 25), (150, 15), (100, 25));
            Assert.AreEqual(DifficultyLevel.Black, parted.Level, "200 m of black in two stretches are more than 150 m of blue in one");
            Assert.AreEqual(200.0 / 350.0, parted.Share, 1e-9);
            Assert.AreEqual(DifficultyLevel.Black, Rate((200, 15), (200, 25)).Level);
            Assert.AreEqual(DifficultyLevel.Blue, Rate((200, 15), (200, 5)).Level);
            Assert.AreEqual(DifficultyLevel.Green, Rate((200, -20), (150, 25)).Level, "a climb counts as green");
        }

        [TestCase(6.0, DifficultyLevel.Green)]
        [TestCase(15.0, DifficultyLevel.Blue)]
        [TestCase(25.0, DifficultyLevel.Black)]
        public void OneSteepStretch_IsTold_ButDoesNotDecide(double average, DifficultyLevel expected)
        {
            var rating = TrailDifficulty.Rate(Profile(average, 34), 24);
            Assert.AreEqual(expected, rating.Level);
            Assert.AreEqual(DifficultyFactor.Pitch, rating.Factor);
            Assert.AreEqual(average, rating.AverageDegrees);
            Assert.AreEqual(34.0, rating.SteepestDegrees);
            StringAssert.EndsWith(", steepest 34.0°", rating.DecidingFactor());
        }

        [Test]
        public void NarrowCorridor_RaisesBlueAndHarder_ByOneLevel()
        {
            var blue = TrailDifficulty.Rate(Profile(15, 21), 10);
            Assert.AreEqual(DifficultyLevel.Black, blue.Level);
            Assert.AreEqual(DifficultyLevel.Blue, blue.PitchLevel);
            Assert.AreEqual(DifficultyFactor.NarrowCorridor, blue.Factor);
            Assert.AreEqual("100% of it blue (10–20°), raised to black: only 10 m wide (under 12 m), average 15.0°, steepest 21.0°", blue.DecidingFactor());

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
            Assert.AreEqual("100% of it black (20–30°), average 25.3°, steepest 31.4°", TrailDifficulty.Rate(Profile(25.3, 31.4), 24).DecidingFactor());
            Assert.AreEqual("100% of it green (under 10°), average 4.0°, steepest 6.0°", TrailDifficulty.Rate(Profile(4, 6), 24).DecidingFactor());
            Assert.AreEqual("100% of it double black (30° or more), average 31.0°, steepest 36.0°", TrailDifficulty.Rate(Profile(31, 36), 24).DecidingFactor());
            Assert.AreEqual("75% of it blue (10–20°), average 14.6°, steepest 22.0°", Rate((300, 12), (100, 22)).DecidingFactor(), "a black stretch in a blue run");
            Assert.AreEqual("Green circle", TrailDifficulty.Name(DifficultyLevel.Green));
            Assert.AreEqual("\u25C6\u25C6", TrailDifficulty.Symbol(DifficultyLevel.DoubleBlack));
            Assert.AreEqual(4, new[] { "\u25CF", "\u25A0", "\u25C6", "\u25C6\u25C6" }.Length);
        }

        [Test]
        public void ClimbingOnly_RatesByZeroDescent_AndSettingsMoveTheBands()
        {
            var climbing = TrailDifficulty.Rate(Profile(-12), 24);
            Assert.AreEqual(DifficultyLevel.Green, climbing.Level);
            Assert.AreEqual(0.0, climbing.AverageDegrees);
            Assert.AreEqual(0.0, climbing.SteepestDegrees);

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
            var rating = RateSlope(_ => degrees);
            Assert.AreEqual(expected, rating.Level);
            Assert.AreEqual(degrees, rating.AverageDegrees, 1e-3);
            Assert.AreEqual(1.0, rating.Share, 1e-9);
        }

        /// <summary>The owner's first case (D118): 400 m of easy slope with 48 m as steep as a double black in the middle is a blue run, not a black one.</summary>
        [Test]
        public void ABlueRun_WithAShortBlackStretch_StaysBlue()
        {
            var rating = RateSlope(north => north >= 1200 && north < 1248 ? 32 : 11);
            Assert.AreEqual(DifficultyLevel.Blue, rating.Level);
            double expected = Math.Atan((48 * Math.Tan(32 * Math.PI / 180) + 352 * Math.Tan(11 * Math.PI / 180)) / 400) * 180 / Math.PI;
            Assert.AreEqual(expected, rating.AverageDegrees, 0.05);
            Assert.That(rating.Share, Is.InRange(0.8, 0.9));
            Assert.Greater(rating.SteepestDegrees, 30.0);
        }

        /// <summary>The run of the owner's picture on the ground: a gentle start, more than half of it black, a blue end.</summary>
        [Test]
        public void ARunMostlyBlack_WithAGentleStart_IsBlack()
        {
            var rating = RateSlope(north => north >= 1310 ? 2 : north >= 1070 ? 24 : 13); // from its start at 1400 down to 1000
            Assert.AreEqual(DifficultyLevel.Black, rating.Level);
            Assert.That(rating.Share, Is.InRange(0.55, 0.65));
            Assert.Less(rating.AverageDegrees, 20.0);
        }

        /// <summary>Rates a straight 400 m run down a slope whose pitch is given by the north coordinate.</summary>
        static DifficultyRating RateSlope(Func<double, double> pitchAt)
        {
            var frame = MapFrame.Default;
            var field = new HeightField(frame, 0f);
            int n = frame.SamplesPerSide;
            double h = 100;
            for (int row = 0; row < n; row++)
            {
                for (int column = 0; column < n; column++) field[new GridCoord(column, row)] = (float)h;
                h += frame.SampleSpacingMeters * Math.Tan(pitchAt(row * frame.SampleSpacingMeters) * Math.PI / 180);
            }

            var path = new TrailPath();
            path.Rebuild(new[] { new MapPoint(1000, 1400), new MapPoint(1000, 1000) }, frame);
            var metrics = new TrailMetrics();
            metrics.Compute(path, new TerrainQuery(field));
            return TrailDifficulty.Rate(metrics.ToProfile(), 24);
        }
    }
}
