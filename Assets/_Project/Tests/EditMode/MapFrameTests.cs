using System;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Spatial;
using NUnit.Framework;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    public class MapFrameTests
    {
        static readonly MapFrame Frame = MapFrame.Default;

        [Test]
        public void Default_MatchesDesignBaseline()
        {
            Assert.AreEqual(2000.0, Frame.SizeMeters);
            Assert.AreEqual(1000.0, Frame.HalfSizeMeters);
            Assert.AreEqual(4.0, Frame.SampleSpacingMeters);
            Assert.AreEqual(400.0, Frame.MinElevationMeters);
            Assert.AreEqual(1100.0, Frame.MaxElevationMeters);
            Assert.AreEqual(500, Frame.IntervalsPerSide);
            Assert.AreEqual(501, Frame.SamplesPerSide);
            Assert.AreEqual(251_001, Frame.SampleCount);
        }

        [Test]
        public void KnownPoint_RoundTripsThroughMapAndGridExactly()
        {
            var world = new WorldPosition(250.5, 812.25, -337.75);

            var map = Frame.WorldToMap(world);
            Assert.AreEqual(new MapPoint(1250.5, 662.25), map);

            var grid = Frame.MapToGrid(map);
            Assert.AreEqual(new GridPoint(312.625, 165.5625), grid);

            var backToMap = Frame.GridToMap(grid);
            Assert.AreEqual(map, backToMap);

            var backToWorld = Frame.MapToWorld(backToMap, world.Y);
            Assert.AreEqual(world, backToWorld);

            Assert.AreEqual(new GridCoord(313, 166), Frame.NearestSample(map));
        }

        [TestCase(0.1, 500.0, -999.9)]
        [TestCase(-123.456789, 1099.999, 987.654321)]
        [TestCase(999.999999, 400.0, -0.000001)]
        public void ArbitraryPoint_RoundTripsWithinNanometers(double x, double y, double z)
        {
            var world = new WorldPosition(x, y, z);

            var back = Frame.MapToWorld(Frame.GridToMap(Frame.MapToGrid(Frame.WorldToMap(world))), world.Y);

            Assert.AreEqual(world.X, back.X, 1e-9);
            Assert.AreEqual(world.Y, back.Y);
            Assert.AreEqual(world.Z, back.Z, 1e-9);
        }

        [Test]
        public void CornersAndCenter_MapToExpectedSamples()
        {
            AssertLandmark(new WorldPosition(-1000, 0, -1000), new MapPoint(0, 0), new GridCoord(0, 0));       // south-west
            AssertLandmark(new WorldPosition(1000, 0, -1000), new MapPoint(2000, 0), new GridCoord(500, 0));   // south-east
            AssertLandmark(new WorldPosition(-1000, 0, 1000), new MapPoint(0, 2000), new GridCoord(0, 500));   // north-west
            AssertLandmark(new WorldPosition(1000, 0, 1000), new MapPoint(2000, 2000), new GridCoord(500, 500)); // north-east
            AssertLandmark(new WorldPosition(0, 0, 0), new MapPoint(1000, 1000), new GridCoord(250, 250));     // center
        }

        static void AssertLandmark(WorldPosition world, MapPoint expectedMap, GridCoord expectedSample)
        {
            var map = Frame.WorldToMap(world);
            Assert.AreEqual(expectedMap, map, world.ToString());
            Assert.AreEqual(expectedSample, Frame.NearestSample(map), world.ToString());
            Assert.AreEqual(expectedMap, Frame.SampleToMap(expectedSample), world.ToString());
        }

        [Test]
        public void Axes_EastIsPlusXAndNorthIsPlusZ()
        {
            var origin = Frame.MapToWorld(new MapPoint(1000, 1000), 500);
            var east = Frame.MapToWorld(new MapPoint(1010, 1000), 500);
            var north = Frame.MapToWorld(new MapPoint(1000, 1010), 500);

            Assert.AreEqual(10.0, east.X - origin.X);
            Assert.AreEqual(0.0, east.Z - origin.Z);
            Assert.AreEqual(10.0, north.Z - origin.Z);
            Assert.AreEqual(0.0, north.X - origin.X);
            Assert.AreEqual(500.0, origin.Y, "Y is elevation above sea level.");
        }

        [TestCase(1.99, 0)]
        [TestCase(2.0, 1)] // exact half rounds north-east
        [TestCase(5.99, 1)]
        [TestCase(6.0, 2)]
        [TestCase(1999.0, 500)]
        [TestCase(2000.0, 500)]
        public void NearestSample_RoundsToClosestSample(double meters, int expected)
        {
            Assert.AreEqual(new GridCoord(expected, expected), Frame.NearestSample(new MapPoint(meters, meters)));
        }

        [Test]
        public void SampleIndex_RoundTripsForEverySample()
        {
            for (int index = 0; index < Frame.SampleCount; index++)
            {
                var sample = Frame.FromIndex(index);
                if (Frame.ToIndex(sample) != index)
                {
                    Assert.Fail($"Index {index} -> {sample} -> {Frame.ToIndex(sample)}");
                }
            }

            Assert.AreEqual(new GridCoord(0, 0), Frame.FromIndex(0));
            Assert.AreEqual(new GridCoord(500, 0), Frame.FromIndex(500));
            Assert.AreEqual(new GridCoord(0, 1), Frame.FromIndex(501), "Rows are stored south to north.");
            Assert.AreEqual(new GridCoord(500, 500), Frame.FromIndex(Frame.SampleCount - 1));
        }

        [Test]
        public void Bounds_AreInclusiveAndRejectNaN()
        {
            Assert.IsTrue(Frame.Contains(new MapPoint(0, 2000)));
            Assert.IsFalse(Frame.Contains(new MapPoint(-0.001, 10)));
            Assert.IsFalse(Frame.Contains(new MapPoint(10, 2000.001)));
            Assert.IsFalse(Frame.Contains(new MapPoint(double.NaN, 10)));
            Assert.IsTrue(Frame.Contains(new WorldPosition(-1000, 0, 1000)));
            Assert.IsFalse(Frame.Contains(new WorldPosition(1000.5, 0, 0)));

            Assert.IsTrue(Frame.IsWithinElevationRange(400));
            Assert.IsTrue(Frame.IsWithinElevationRange(1100));
            Assert.IsFalse(Frame.IsWithinElevationRange(399.9));
            Assert.IsFalse(Frame.IsWithinElevationRange(double.NaN));
        }

        [Test]
        public void OutOfRangeQueries_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Frame.NearestSample(new MapPoint(-1, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => Frame.SampleToMap(new GridCoord(501, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => Frame.ToIndex(new GridCoord(0, -1)));
            Assert.Throws<ArgumentOutOfRangeException>(() => Frame.FromIndex(Frame.SampleCount));
            Assert.Throws<ArgumentOutOfRangeException>(() => Frame.FromIndex(-1));
        }

        [Test]
        public void InvalidFrames_AreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new MapFrame(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MapFrame(2000, double.NaN));
            Assert.Throws<ArgumentException>(() => new MapFrame(2000, 3)); // 2000 / 3 is not whole
            Assert.Throws<ArgumentException>(() => new MapFrame(2000, 4000)); // fewer than one interval
            Assert.Throws<ArgumentException>(() => new MapFrame(100000, 1)); // index would overflow int
            Assert.Throws<ArgumentException>(() => new MapFrame(2000, 4, 800, 800));
        }

        [Test]
        public void ConfiguredFrame_UsesItsOwnSizeAndSpacing()
        {
            var frame = new MapFrame(1000, 2.5, 0, 500);

            Assert.AreEqual(401, frame.SamplesPerSide);
            var world = new WorldPosition(123.4, 250, -321.9);
            var back = frame.MapToWorld(frame.GridToMap(frame.MapToGrid(frame.WorldToMap(world))), world.Y);
            Assert.AreEqual(world.X, back.X, 1e-9);
            Assert.AreEqual(world.Z, back.Z, 1e-9);
            Assert.AreEqual(new GridCoord(400, 0), frame.NearestSample(frame.WorldToMap(new WorldPosition(500, 0, -500))));
        }

        [Test]
        public void UnityVector3_RoundTripsWithinFloatPrecision()
        {
            var world = new WorldPosition(250.5, 812.25, -337.75);
            Vector3 vector = world.ToVector3();

            Assert.AreEqual(new Vector3(250.5f, 812.25f, -337.75f), vector);
            Assert.AreEqual(world, vector.ToWorldPosition(), "Binary-exact values survive the float round trip.");

            var edge = new WorldPosition(999.987654321, 1099.123456789, -999.987654321);
            var back = edge.ToVector3().ToWorldPosition();
            Assert.AreEqual(edge.X, back.X, 1e-4);
            Assert.AreEqual(edge.Y, back.Y, 1e-4);
            Assert.AreEqual(edge.Z, back.Z, 1e-4);
        }

        [Test]
        public void UnityAxes_MatchWorldAxes()
        {
            Assert.AreEqual(Vector3.up, new WorldPosition(0, 1, 0).ToVector3());
            Assert.AreEqual(Vector3.forward, new WorldPosition(0, 0, 1).ToVector3(), "North is Unity forward (+Z).");
            Assert.AreEqual(Vector3.right, new WorldPosition(1, 0, 0).ToVector3(), "East is Unity right (+X).");
        }
    }
}
