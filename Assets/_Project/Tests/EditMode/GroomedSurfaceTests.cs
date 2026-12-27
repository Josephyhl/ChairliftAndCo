using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Art pass 2: groomed snow as a map-wide field the terrain shader paints (owner A6/A7).</summary>
    public class GroomedSurfaceTests
    {
        static MapPoint P(double e, double n) => new MapPoint(e, n);

        static double Clarity(GroomedSurfaceMap map, MapPoint p)
        {
            int x = (int)(p.East / map.MetersPerTexel), y = (int)(p.North / map.MetersPerTexel), k = GroomedSurfaceMap.Channels * (y * map.Size + x);
            double c = map.Texels[k + 2] / 32767.0, s = map.Texels[k + 3] / 32767.0;
            return System.Math.Sqrt(c * c + s * s);
        }

        [Test]
        public void Trail_IsGroomedToItsWidth_AndKnowsItsSides()
        {
            var map = new GroomedSurfaceMap(512.0, 512);
            Assert.Less(map.InsideAt(P(256, 256)), 0.0, "nothing is groomed at first");
            map.AddTrail(new[] { P(256, 400), P(256, 100) }, 24.0); // runs south: its right is west
            Assert.AreEqual(12.0, map.InsideAt(P(256, 250)), 0.8, "half the width at the centerline");
            Assert.AreEqual(0.0, map.InsideAt(P(268, 250)), 0.8, "zero at the edge");
            Assert.AreEqual(-6.0, map.InsideAt(P(274, 250)), 0.8, "negative outside");
            Assert.AreEqual(5.0, map.AcrossAt(250, 250), 0.8, "right of travel is positive");
            Assert.AreEqual(-7.0, map.AcrossAt(263, 250), 0.8, "left is negative");
            Assert.AreEqual(1.0, Clarity(map, P(250, 250)), 0.01, "its stripes show clearly");

            map.Clear();
            Assert.Less(map.InsideAt(P(256, 250)), -15.0);
            Assert.AreEqual(0.0, Clarity(map, P(256, 250)), 1e-6);
        }

        [Test]
        public void Junction_RoundsItsCorners_AndFadesStripesAlongTheSeam()
        {
            var map = new GroomedSurfaceMap(512.0, 512);
            map.AddTrail(new[] { P(256, 450), P(256, 60) }, 24.0);
            double corner = map.InsideAt(P(270, 270));
            map.AddTrail(new[] { P(256, 256), P(450, 256) }, 24.0);
            Assert.Greater(map.InsideAt(P(270, 270)), corner + 0.5, "the inner corner fills in");
            Assert.AreEqual(12.0, map.InsideAt(P(380, 256)), 1.0, "away from the junction each keeps its width");

            // Halfway round the corner both trails are equally deep: neither's stripes may show.
            Assert.Less(Clarity(map, P(262, 262)), 0.2, "seam");
            Assert.Greater(Clarity(map, P(350, 256)), 0.95, "clear along the branch");
        }

        [Test]
        public void Surface_AddsReplacesAndRemovesShapes()
        {
            var surface = new GroomedSurface(512.0);
            try
            {
                Assert.IsNull(surface.Texture, "nothing is uploaded before it is needed");
                surface.SetTrail("trail 1", new List<MapPoint> { P(100, 400), P(100, 100) }, 20.0);
                surface.SetArea("station", P(300, 300), 0.0, 1.0, 26.0, 22.0, 9.0);
                Assert.IsTrue(surface.Refresh(), "a new texture has to be bound");
                Assert.AreEqual(TextureFormat.RGBA64_SIGNED, surface.Texture.format);
                Assert.Greater(surface.Map.InsideAt(P(100, 250)), 9.0);
                Assert.Greater(surface.Map.InsideAt(P(300, 311)), 0.0, "26 m long northward");
                Assert.Less(surface.Map.InsideAt(P(313, 300)), 0.0, "22 m wide eastward");

                surface.SetTrail("trail 1", new List<MapPoint> { P(160, 400), P(160, 100) }, 20.0);
                Assert.IsFalse(surface.Refresh(), "the same texture shows the change");
                Assert.Less(surface.Map.InsideAt(P(100, 250)), 0.0, "the replaced trail is gone");
                Assert.Greater(surface.Map.InsideAt(P(160, 250)), 9.0);

                Assert.IsTrue(surface.Remove("trail 1"));
                Assert.IsFalse(surface.Remove("trail 1"));
                surface.Refresh();
                Assert.Less(surface.Map.InsideAt(P(160, 250)), 0.0, "natural snow again");
                Assert.Greater(surface.Map.InsideAt(P(300, 300)), 9.0, "the station stays");
                CollectionAssert.AreEqual(new[] { "station" }, surface.Names);
            }
            finally
            {
                surface.Destroy();
            }
        }
    }
}
