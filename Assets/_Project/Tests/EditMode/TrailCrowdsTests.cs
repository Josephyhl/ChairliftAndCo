using System.Linq;
using ChairliftCo.Core.Overview;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 11.6: crowding is counted by the snow a trail has, not by heads alone.</summary>
    public class TrailCrowdsTests
    {
        [Test]
        public void TheSameGuests_CrowdASmallTrailAndNotALargeOne()
        {
            double path = TrailCrowds.Hectares(300.0, 10.0), boulevard = TrailCrowds.Hectares(1500.0, 40.0);
            Assert.AreEqual(0.3, path, 1e-12);
            Assert.AreEqual(6.0, boulevard, 1e-12);
            Assert.AreEqual(10.0 / 0.3, TrailCrowds.PerHectare(10, path), 1e-9);
            Assert.AreEqual((CrowdLevel.Crowded, CrowdLevel.Quiet), (TrailCrowds.Level(10, path), TrailCrowds.Level(10, boulevard)));
            Assert.AreEqual(CrowdLevel.Busy, TrailCrowds.Level(100, boulevard));
            Assert.AreEqual(CrowdLevel.Crowded, TrailCrowds.Level(180, boulevard));
            for (int n = 0; n < 400; n++) Assert.GreaterOrEqual(TrailCrowds.Level(n + 1, boulevard), TrailCrowds.Level(n, boulevard), "never less with one more");
        }

        [Test]
        public void NobodyIsEmpty_AndOneGuestNeverCrowdsATrail()
        {
            Assert.AreEqual(CrowdLevel.Empty, TrailCrowds.Level(0, 1.0));
            Assert.AreEqual(0.0, TrailCrowds.PerHectare(0, 0.0));
            Assert.AreEqual(CrowdLevel.Quiet, TrailCrowds.Level(1, 0.001));
            Assert.AreEqual(CrowdLevel.Busy, TrailCrowds.Level(3, 0.001));
            Assert.AreEqual(0, TrailCrowds.Count(null, Enumerable.Empty<MapPoint>()).Count);
        }
    }
}
