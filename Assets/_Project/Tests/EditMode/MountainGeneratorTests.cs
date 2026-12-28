using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 1.3: seeded peaks, ridges and valleys.</summary>
    public class MountainGeneratorTests
    {
        static readonly MapFrame Frame = MapFrame.Default;

        /// <summary>
        /// Checksums of the default seed, first computed with .NET 10 on macOS arm64. Matching them inside
        /// Unity (Mono) shows the output does not depend on the runtime. If the algorithm changes on purpose,
        /// bump <see cref="MountainGenerator.Version"/> and record the new value here.
        /// </summary>
        const ulong DefaultSeedChecksumV5 = 0xE6472A30498C5029UL;

        /// <summary>Since version 4, with the base reservation turned off (landforms + detail).</summary>
        const ulong DefaultSeedChecksumV4BaseOff = 0x7B3F6BD74BC7A3AFUL;

        /// <summary>Since version 4, with detail and base turned off (landforms only).</summary>
        const ulong DefaultSeedChecksumV4LandformsOnly = 0x395DB8E5248426A3UL;

        static GeneratedMountain Generate(int seed) => MountainGenerator.Generate(Frame, new MountainSettings { Seed = seed });

        static IEnumerable<int> SampleSeeds() => Enumerable.Range(1, 60).Append(MountainSettings.DefaultSeed).Append(-123456).Append(int.MaxValue);

        // Random numbers

        [Test]
        public void SplitMix64_MatchesReferenceVector()
        {
            var random = new DeterministicRandom(0);
            Assert.AreEqual(0xE220A8397B1DCDAFUL, random.NextULong());
            Assert.AreEqual(0x6E789E6AA1B965F4UL, random.NextULong());
        }

        [Test]
        public void RandomStreams_AreReproducibleAndIndependent()
        {
            var terrainA = DeterministicRandom.ForStream(42, RandomStreams.Terrain);
            var terrainB = DeterministicRandom.ForStream(42, RandomStreams.Terrain);
            var guests = DeterministicRandom.ForStream(42, RandomStreams.Guests);

            var a = Enumerable.Range(0, 8).Select(_ => terrainA.NextULong()).ToArray();
            CollectionAssert.AreEqual(a, Enumerable.Range(0, 8).Select(_ => terrainB.NextULong()).ToArray());
            CollectionAssert.AreNotEqual(a, Enumerable.Range(0, 8).Select(_ => guests.NextULong()).ToArray());

            for (int i = 0; i < 1000; i++)
            {
                double d = terrainA.NextDouble();
                Assert.That(d, Is.GreaterThanOrEqualTo(0.0).And.LessThan(1.0));
                int k = terrainA.Range(2, 4);
                Assert.That(k, Is.InRange(2, 3));
            }
        }

        // Reproducibility

        [Test]
        public void SameSeed_ProducesBitIdenticalTerrain()
        {
            var first = Generate(MountainSettings.DefaultSeed);
            var second = Generate(MountainSettings.DefaultSeed);

            for (int i = 0; i < first.Field.SampleCount; i++)
            {
                if (BitConverter.SingleToInt32Bits(first.Field.GetAtIndex(i)) != BitConverter.SingleToInt32Bits(second.Field.GetAtIndex(i)))
                {
                    Assert.Fail($"Sample {i} differs: {first.Field.GetAtIndex(i)} vs {second.Field.GetAtIndex(i)}");
                }
            }

            Assert.AreEqual(first.Field.ComputeChecksum(), second.Field.ComputeChecksum());
            Assert.AreEqual(first.Summit, second.Summit);
            CollectionAssert.AreEqual(first.RidgeEnds, second.RidgeEnds);
        }

        [Test]
        public void DefaultSeed_MatchesRecordedChecksum()
        {
            var mountain = Generate(MountainSettings.DefaultSeed);

            Assert.AreEqual(5, mountain.GeneratorVersion);
            Assert.AreEqual(MountainSettings.DefaultSeed, mountain.Seed);
            Assert.AreEqual(DefaultSeedChecksumV5, mountain.Field.ComputeChecksum(),
                $"Got 0x{mountain.Field.ComputeChecksum():X16}. An intentional change needs a new generator version.");
        }

        [Test]
        public void BaseOff_MatchesRecordedChecksum()
        {
            var mountain = MountainGenerator.Generate(Frame, new MountainSettings { ReserveBase = false });
            Assert.IsNull(mountain.BaseSite);
            Assert.AreEqual(DefaultSeedChecksumV4BaseOff, mountain.Field.ComputeChecksum(),
                $"Got 0x{mountain.Field.ComputeChecksum():X16}.");
        }

        [Test]
        public void DetailAndBaseOff_MatchesRecordedChecksum()
        {
            var mountain = MountainGenerator.Generate(Frame, new MountainSettings { DetailAmplitudeMeters = 0, ReserveBase = false });
            Assert.AreEqual(DefaultSeedChecksumV4LandformsOnly, mountain.Field.ComputeChecksum(),
                $"Got 0x{mountain.Field.ComputeChecksum():X16}.");
        }

        [Test]
        public void DifferentSeeds_ProduceDifferentTerrain()
        {
            var checksums = SampleSeeds().Select(s => Generate(s).Field.ComputeChecksum()).ToList();
            Assert.AreEqual(checksums.Count, checksums.Distinct().Count());
        }

        // Shape

        [Test]
        public void Elevations_StayWithinFrameAndPeakRange()
        {
            foreach (int seed in SampleSeeds())
            {
                var mountain = Generate(seed);
                float min = float.MaxValue, max = float.MinValue;
                for (int i = 0; i < mountain.Field.SampleCount; i++)
                {
                    float h = mountain.Field.GetAtIndex(i);
                    if (h < min) min = h;
                    if (h > max) max = h;
                }

                Assert.GreaterOrEqual(min, 400f, $"seed {seed}");
                Assert.LessOrEqual(max, 1100f, $"seed {seed}");
                Assert.AreEqual(max, (float)mountain.PeakElevationMeters, $"seed {seed}");
                Assert.That(mountain.PeakElevationMeters, Is.InRange(939.99, 970.0), $"seed {seed}");
            }
        }

        [Test]
        public void Summit_IsInTheNorthAndIsTheHighestPoint()
        {
            foreach (int seed in SampleSeeds())
            {
                var mountain = Generate(seed);
                int highest = 0;
                for (int i = 1; i < mountain.Field.SampleCount; i++)
                {
                    if (mountain.Field.GetAtIndex(i) > mountain.Field.GetAtIndex(highest)) highest = i;
                }

                var top = Frame.SampleToMap(Frame.FromIndex(highest));
                Assert.Greater(top.North, 1400.0, $"seed {seed}: summit should be in the northern part");
                double dx = top.East - mountain.Summit.East, dz = top.North - mountain.Summit.North;
                Assert.Less(Math.Sqrt(dx * dx + dz * dz), 80.0, $"seed {seed}: highest sample far from planned summit");
            }
        }

        [Test]
        public void NaturalBaseApron_IsLowAndGentle()
        {
            // The natural apron before the base pad is cut into it (BaseSiteTests cover the pad).
            foreach (int seed in SampleSeeds())
            {
                var field = MountainGenerator.Generate(Frame, new MountainSettings { Seed = seed, ReserveBase = false }).Field;
                double maxGrade = 0;
                for (int r = 0; r < 100; r++) // southern 400 m
                for (int c = 0; c < Frame.IntervalsPerSide; c++)
                {
                    float h = field[new GridCoord(c, r)];
                    Assert.LessOrEqual(h, 450f, $"seed {seed} sample {c},{r}");
                    maxGrade = Math.Max(maxGrade, Math.Abs(field[new GridCoord(c, r + 1)] - h) / 4.0);
                    maxGrade = Math.Max(maxGrade, Math.Abs(field[new GridCoord(c + 1, r)] - h) / 4.0);
                }

                Assert.LessOrEqual(maxGrade, 0.12, $"seed {seed}: apron grade {maxGrade:P1}");
            }
        }

        [Test]
        public void CrossSection_ShowsOneRaisedCrestPerRidge()
        {
            var counts = new Dictionary<int, int>();
            foreach (int seed in SampleSeeds())
            {
                var mountain = Generate(seed);
                counts[mountain.RidgeCount] = counts.TryGetValue(mountain.RidgeCount, out int n) ? n + 1 : 1;

                double endNorth = mountain.RidgeEnds.Average(e => e.North);
                double north = endNorth + 0.35 * (mountain.Summit.North - endNorth);
                int row = (int)Math.Round(north / Frame.SampleSpacingMeters);
                var profile = Enumerable.Range(0, Frame.SamplesPerSide).Select(c => mountain.Field[new GridCoord(c, row)]).ToArray();

                Assert.AreEqual(mountain.RidgeCount, CountCrests(profile, 15.0), $"seed {seed} at north {north:0} m");
            }

            Assert.That(counts.Keys, Is.EquivalentTo(new[] { 2, 3 }), "Seeds should produce both two and three ridges.");
        }

        [Test]
        public void Valleys_AreLowerThanTheRidgesBesideThem()
        {
            foreach (int seed in SampleSeeds())
            {
                var mountain = Generate(seed);
                Assert.AreEqual(mountain.RidgeCount - 1, mountain.ValleyEnds.Count);

                for (int k = 0; k < mountain.ValleyEnds.Count; k++)
                {
                    // Compare points a third of the way from each end toward the summit.
                    float valley = ElevationToward(mountain, mountain.ValleyEnds[k]);
                    float left = ElevationToward(mountain, mountain.RidgeEnds[k]);
                    float right = ElevationToward(mountain, mountain.RidgeEnds[k + 1]);
                    Assert.Less(valley, Math.Min(left, right) - 20f, $"seed {seed} valley {k}");
                }
            }
        }

        static float ElevationToward(GeneratedMountain mountain, MapPoint end)
        {
            var point = new MapPoint(end.East + (mountain.Summit.East - end.East) / 3.0, end.North + (mountain.Summit.North - end.North) / 3.0);
            return mountain.Field[Frame.NearestSample(point)];
        }

        /// <summary>Local maxima that stand at least <paramref name="prominence"/> above the lowest point toward any higher ground.</summary>
        static int CountCrests(float[] profile, double prominence)
        {
            int count = 0;
            for (int i = 1; i < profile.Length - 1; i++)
            {
                if (!(profile[i] > profile[i - 1] && profile[i] >= profile[i + 1])) continue;
                float leftMin = profile[i], rightMin = profile[i];
                for (int j = i - 1; j >= 0 && profile[j] <= profile[i]; j--) leftMin = Math.Min(leftMin, profile[j]);
                for (int j = i + 1; j < profile.Length && profile[j] <= profile[i]; j++) rightMin = Math.Min(rightMin, profile[j]);
                if (profile[i] - Math.Max(leftMin, rightMin) >= prominence) count++;
            }

            return count;
        }

        // Settings

        [Test]
        public void InvalidSettings_AreRejected()
        {
            Assert.Throws<ArgumentNullException>(() => MountainGenerator.Generate(null, new MountainSettings()));
            Assert.Throws<ArgumentNullException>(() => MountainGenerator.Generate(Frame, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { BaseApronFraction = 0.6 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { PeakElevationMaxMeters = 1200 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { PeakElevationMinMeters = 1095 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { BaseRiseMeters = -1 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { DetailAmplitudeMeters = -1 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { DetailAmplitudeMeters = 51 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { DetailAmplitudeMeters = double.NaN }));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { DetailWavelengthMeters = 8 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { DetailOctaves = 0 }));
            Assert.Throws<ArgumentNullException>(() => MountainGenerator.Generate(Frame, new MountainSettings { Base = null }));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { Base = new BaseSiteSettings { LodgeWidthMeters = 0 } }));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { Base = new BaseSiteSettings { ClearanceMeters = 2 } }));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { Base = new BaseSiteSettings { MaxBlendGrade = 0 } }));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame,
                new MountainSettings { Base = new BaseSiteSettings { LotWidthMeters = 500, LodgeWidthMeters = 500, StationWidthMeters = 500, ClearanceMeters = 300 } }),
                "A base wider than the map must be rejected.");
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { DetailOctaves = 7 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Generate(Frame, new MountainSettings { DetailWavelengthMeters = 32, DetailOctaves = 4 })); // finest 4 m < 2 samples
        }
    }
}
