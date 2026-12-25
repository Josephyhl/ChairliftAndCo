using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 1.4: bounded terrain detail preserves elevation limits and continuity.</summary>
    public class TerrainDetailTests
    {
        static readonly MapFrame Frame = MapFrame.Default;

        static IEnumerable<int> SampleSeeds() => Enumerable.Range(1, 60).Append(MountainSettings.DefaultSeed).Append(-123456).Append(int.MaxValue);

        static (GeneratedMountain plain, GeneratedMountain detailed) Pair(int seed, double amplitude = 15.0) => (
            MountainGenerator.Generate(Frame, new MountainSettings { Seed = seed, DetailAmplitudeMeters = 0 }),
            MountainGenerator.Generate(Frame, new MountainSettings { Seed = seed, DetailAmplitudeMeters = amplitude }));

        // Noise

        [Test]
        public void ValueNoise_StaysWithinUnitRange_AndHasBoundedSlope()
        {
            var noise = new ValueNoise(12345);
            var random = new DeterministicRandom(9);
            double min = double.MaxValue, max = double.MinValue, steepest = 0;
            const double h = 1e-4;

            for (int i = 0; i < 50000; i++)
            {
                double x = random.Range(-50.0, 50.0), y = random.Range(-50.0, 50.0);
                double value = noise.Sample(x, y);
                min = Math.Min(min, value);
                max = Math.Max(max, value);
                steepest = Math.Max(steepest, Math.Abs(noise.Sample(x + h, y) - value) / h);
                steepest = Math.Max(steepest, Math.Abs(noise.Sample(x, y + h) - value) / h);
            }

            Assert.GreaterOrEqual(min, -1.0);
            Assert.LessOrEqual(max, 1.0);
            Assert.Less(min, -0.9, "Noise should use most of its range.");
            Assert.Greater(max, 0.9, "Noise should use most of its range.");
            Assert.LessOrEqual(steepest, ValueNoise.MaxAxisSlope + 1e-3);
            Assert.Greater(steepest, 1.0, "Noise should not be flat.");
        }

        [Test]
        public void ValueNoise_IsContinuousAcrossLatticeLines_AndMatchesLatticeValues()
        {
            var noise = new ValueNoise(777);
            for (int k = -5; k <= 5; k++)
            for (double y = -3.0; y <= 3.0; y += 0.37)
            {
                Assert.AreEqual(noise.Sample(k - 1e-9, y), noise.Sample(k + 1e-9, y), 1e-7, $"x = {k}, y = {y}");
                Assert.AreEqual(noise.Sample(y, k - 1e-9), noise.Sample(y, k + 1e-9), 1e-7, $"y = {k}, x = {y}");
                Assert.AreEqual(noise.Lattice(k, -2), noise.Sample(k, -2.0), 1e-12);
            }
        }

        [Test]
        public void ValueNoise_IsDeterministicPerKey()
        {
            var a = new ValueNoise(1);
            var b = new ValueNoise(1);
            var c = new ValueNoise(2);
            Assert.AreEqual(a.Sample(3.3, -7.1), b.Sample(3.3, -7.1));
            Assert.AreNotEqual(a.Sample(3.3, -7.1), c.Sample(3.3, -7.1));
        }

        // Detail on the mountain

        [Test]
        public void Detail_PreservesElevationLimitsAndLayout()
        {
            foreach (int seed in SampleSeeds())
            {
                var (plain, detailed) = Pair(seed);
                float min = float.MaxValue, max = float.MinValue;
                for (int i = 0; i < detailed.Field.SampleCount; i++)
                {
                    min = Math.Min(min, detailed.Field.GetAtIndex(i));
                    max = Math.Max(max, detailed.Field.GetAtIndex(i));
                }

                Assert.AreEqual(400f, min, $"seed {seed}: lowest point stays at the frame minimum");
                Assert.AreEqual(max, (float)detailed.PeakElevationMeters, $"seed {seed}");
                Assert.AreEqual(plain.PeakElevationMeters, detailed.PeakElevationMeters, 1e-3, $"seed {seed}: peak elevation unchanged");
                Assert.AreEqual(plain.Summit, detailed.Summit, $"seed {seed}");
                CollectionAssert.AreEqual(plain.RidgeEnds, detailed.RidgeEnds, $"seed {seed}");
                CollectionAssert.AreEqual(plain.ValleyEnds, detailed.ValleyEnds, $"seed {seed}");
            }
        }

        [Test]
        public void Detail_LeavesTheBaseApronUntouched()
        {
            foreach (int seed in SampleSeeds())
            {
                var (plain, detailed) = Pair(seed);
                for (int r = 0; r < 100; r++) // southern 400 m
                for (int c = 0; c < Frame.SamplesPerSide; c++)
                {
                    var sample = new GridCoord(c, r);
                    if (plain.Field[sample] != detailed.Field[sample])
                        Assert.Fail($"seed {seed}: apron sample {c},{r} changed from {plain.Field[sample]} to {detailed.Field[sample]}");
                }
            }
        }

        [Test]
        public void Detail_IsBoundedAndNotEmpty()
        {
            const double amplitude = 15.0;
            foreach (int seed in SampleSeeds())
            {
                var (plain, detailed) = Pair(seed, amplitude);
                double largest = 0;
                for (int i = 0; i < plain.Field.SampleCount; i++)
                    largest = Math.Max(largest, Math.Abs(detailed.Field.GetAtIndex(i) - plain.Field.GetAtIndex(i)));

                // Up to A from the noise plus a small share from rescaling the relief to the same peak.
                Assert.LessOrEqual(largest, 1.5 * amplitude, $"seed {seed}");
                Assert.GreaterOrEqual(largest, 0.5 * amplitude, $"seed {seed}: detail should be visible");
            }
        }

        [Test]
        public void Detail_KeepsTheSurfaceContinuous()
        {
            // Neighbouring samples are 4 m apart. The detail's own slope is bounded by
            // A · 3.75 · Σ(w_k / λ_k) / Σw_k ≈ 0.38 for A = 15 m (≈ 1.5 m per 4 m step); allow that much
            // change in any step between neighbours, so no cliff or seam can appear.
            const double maxStepChange = 1.5;
            int n = Frame.SamplesPerSide;
            foreach (int seed in SampleSeeds())
            {
                var (plain, detailed) = Pair(seed);
                double worst = 0;
                for (int r = 0; r < n; r++)
                for (int c = 0; c + 1 < n; c++)
                {
                    worst = Math.Max(worst, Math.Abs(Step(detailed.Field, c, r, c + 1, r) - Step(plain.Field, c, r, c + 1, r)));
                    worst = Math.Max(worst, Math.Abs(Step(detailed.Field, r, c, r, c + 1) - Step(plain.Field, r, c, r, c + 1)));
                }

                Assert.LessOrEqual(worst, maxStepChange, $"seed {seed}");
            }
        }

        [Test]
        public void Detail_ScalesWithAmplitude()
        {
            var plain = MountainGenerator.Generate(Frame, new MountainSettings { DetailAmplitudeMeters = 0 });
            double previous = 0;
            foreach (double amplitude in new[] { 5.0, 15.0, 30.0 })
            {
                var detailed = MountainGenerator.Generate(Frame, new MountainSettings { DetailAmplitudeMeters = amplitude });
                double sumSquares = 0;
                for (int i = 0; i < plain.Field.SampleCount; i++)
                {
                    double d = detailed.Field.GetAtIndex(i) - plain.Field.GetAtIndex(i);
                    sumSquares += d * d;
                }

                double rms = Math.Sqrt(sumSquares / plain.Field.SampleCount);
                Assert.Greater(rms, previous, $"amplitude {amplitude}");
                previous = rms;
            }
        }

        static double Step(HeightField field, int c0, int r0, int c1, int r1) =>
            field[new GridCoord(c1, r1)] - field[new GridCoord(c0, r0)];
    }
}
