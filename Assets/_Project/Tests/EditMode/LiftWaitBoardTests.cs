using System.Linq;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Guests;
using NUnit.Framework;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 6.5b: a board at each lift's bottom station shows the wait for a guest joining the line now.</summary>
    public class LiftWaitBoardTests
    {
        [Test]
        public void DemoResort_EachLiftHasAWaitBoard_BesideItsBottomStation_ShowingTheCurrentWait()
        {
            using var demo = new DemoResortFixture(guests: 0);
            var traffic = demo.Traffic;
            var network = demo.Lifts.Lifts;
            var query = demo.View.Query;
            traffic.DrawFrame(0.0);
            var boards = traffic.WaitBoards;
            Assert.IsNotNull(boards);
            Assert.AreEqual(network.Count, boards.Count);
            foreach (var lift in network.Lifts)
            {
                Assert.AreEqual(lift.Name + " · Wait < 1 min", boards.TextOf(lift));
                var board = boards.BoardOf(lift);
                Assert.IsTrue(LiftWaitBoards.TryPlacement(lift, query, out var position, out float yaw));
                Assert.Less(Vector3.Distance(position, board.transform.position), 1e-3f);

                // Off the station, behind it (away from the cable), on the side away from the queue entry, facing down the line.
                var spot = query.Field.Frame.WorldToMap(new WorldPosition(position.x, position.y, position.z));
                var foot = lift.Lower;
                Assert.Greater(foot.DistanceTo(spot), LiftWaitBoards.ClearanceMeters - 0.5, lift.Name);
                double de = lift.Upper.Center.East - foot.Center.East, dn = lift.Upper.Center.North - foot.Center.North;
                Assert.Less(de * (spot.East - foot.Center.East) + dn * (spot.North - foot.Center.North), 0.0, lift.Name + ": behind the station");
                var entry = lift.Report.LowerStation.Value.Find(StationAnchorKind.Entry).Value.Point;
                double se = dn, sn = -de;
                Assert.Less((se * (spot.East - foot.Center.East) + sn * (spot.North - foot.Center.North)) * (se * (entry.East - foot.Center.East) + sn * (entry.North - foot.Center.North)), 0.0,
                    lift.Name + ": across the station from the queue entry");
                var front = board.transform.rotation * Vector3.forward;
                Assert.Less(front.x * de + front.z * dn, 0.0, lift.Name + ": faces guests coming down to it");
                Assert.Greater(boards.WidthOf(lift), 0f);
            }

            // A long line shows on the board at the next frame; the lettering is rebuilt.
            var express = network.Find(2);
            for (int i = 0; i < 400; i++) express.Operation.Queue.Join(100000 + i, 0.0);
            traffic.DrawFrame(0.0);
            Assert.AreEqual("Lift 2 · Wait ~8 min", boards.TextOf(express), "400 ahead, eight to a cabin every 10 s");
            var lettering = boards.LetteringOf(express);
            if (boards.Font != null) Assert.Greater(lettering.vertexCount, 0);
            express.Operation.Queue.Clear();

            // A closed lift says so; a removed lift's board goes.
            var meadow = network.Find(5);
            Assert.IsTrue(meadow.Operation.Close());
            traffic.DrawFrame(0.0);
            StringAssert.StartsWith("Lift 5 · Clos", boards.TextOf(meadow));
            Assert.IsTrue(network.Remove(5));
            traffic.DrawFrame(0.0);
            Assert.AreEqual(network.Count, boards.Count);
            Assert.IsNull(boards.BoardOf(meadow));

            // Off: no boards.
            traffic.WaitBoardsEnabled = false;
            Assert.IsNull(traffic.WaitBoards);
            traffic.DrawFrame(0.0);
            Assert.IsNull(traffic.WaitBoards);
        }

        [Test]
        public void WaitText_IsForAGuestJoiningNow_InWholeMinutes()
        {
            using var demo = new DemoResortFixture(guests: 0);
            var op = demo.Lifts.Lifts.Find(1).Operation; // a double, a chair every 6 s
            Assert.AreEqual("Wait < 1 min", LiftWaitBoards.WaitText(op));
            for (int i = 0; i < 19; i++) op.Queue.Join(200000 + i, 0.0);
            Assert.AreEqual("Wait < 1 min", LiftWaitBoards.WaitText(op), "19 ahead: the tenth chair, 57 s");
            op.Queue.Join(200019, 0.0);
            Assert.AreEqual("Wait ~1 min", LiftWaitBoards.WaitText(op), "20 ahead: 63 s");
            Assert.AreEqual("", LiftWaitBoards.WaitText(null));
        }
    }
}
