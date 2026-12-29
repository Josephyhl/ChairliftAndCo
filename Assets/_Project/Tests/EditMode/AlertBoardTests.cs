using System.Linq;
using ChairliftCo.Core.Overview;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 11.8: every matter is on the board once, the worst first, steady while a figure wavers, and gone once it is over or put away and gets no worse.</summary>
    public class AlertBoardTests
    {
        static Alert Make(string key, AlertLevel level = AlertLevel.Warning, string detail = "") => new Alert(key, level, "info", key, detail);

        static string[] Keys(AlertBoard board) => board.Shown.Select(a => a.Key).ToArray();

        [Test]
        public void Board_ShowsEachMatterOnce_WorstFirst_AndOtherwiseInTheOrderTheyCameUp()
        {
            var board = new AlertBoard();
            Assert.IsTrue(board.Update(new[] { Make("wait-1"), Make("wait-1", detail: "again"), Make("goal", AlertLevel.Good) }, 0.0));
            CollectionAssert.AreEqual(new[] { "wait-1", "goal" }, Keys(board));
            Assert.AreEqual("again", board.Shown[0].Detail, "the latest word on a matter");

            Assert.IsTrue(board.Update(new[] { Make("goal", AlertLevel.Good), Make("wait-2"), Make("wait-1"), Make("cash", AlertLevel.Critical) }, 1.0));
            CollectionAssert.AreEqual(new[] { "cash", "wait-1", "wait-2", "goal" }, Keys(board));

            // The same again is no change; another text is, in the same place.
            Assert.IsFalse(board.Update(new[] { Make("wait-2"), Make("cash", AlertLevel.Critical), Make("wait-1"), Make("goal", AlertLevel.Good) }, 2.0));
            Assert.IsTrue(board.Update(new[] { Make("wait-2", detail: "40 guests"), Make("cash", AlertLevel.Critical), Make("wait-1"), Make("goal", AlertLevel.Good) }, 3.0));
            CollectionAssert.AreEqual(new[] { "cash", "wait-1", "wait-2", "goal" }, Keys(board));

            // One that gets worse moves up and stays the same matter.
            Assert.IsTrue(board.Update(new[] { Make("wait-2", AlertLevel.Critical), Make("cash", AlertLevel.Critical), Make("wait-1"), Make("goal", AlertLevel.Good) }, 4.0));
            CollectionAssert.AreEqual(new[] { "wait-2", "cash", "wait-1", "goal" }, Keys(board));
        }

        [Test]
        public void AFigureAroundItsLimit_DoesNotMakeItsAlertFlicker()
        {
            var board = new AlertBoard { HoldSeconds = 3.0 };
            board.Update(new[] { Make("wait-1") }, 0.0);
            var none = new Alert[0];
            for (double t = 0.2; t < 3.0; t += 0.2) Assert.IsFalse(board.Update(none, t), "held at " + t);
            board.Update(new[] { Make("wait-1") }, 3.0);
            Assert.IsFalse(board.Update(none, 5.9));
            Assert.IsTrue(board.Update(none, 6.1), "over for good");
            CollectionAssert.IsEmpty(board.Shown);
        }

        [Test]
        public void PutAway_StaysAway_UntilTheMatterIsOverAndComesUpAgain()
        {
            var board = new AlertBoard { HoldSeconds = 3.0 };
            board.Update(new[] { Make("wait-1"), Make("sets-2") }, 0.0);
            Assert.IsTrue(board.Dismiss("wait-1"));
            Assert.IsFalse(board.Dismiss("wait-1"), "only once");
            Assert.IsFalse(board.Dismiss("nothing"));
            CollectionAssert.AreEqual(new[] { "sets-2" }, Keys(board));
            for (int t = 1; t < 60; t++) board.Update(new[] { Make("wait-1", detail: t + " guests"), Make("sets-2") }, t);
            CollectionAssert.AreEqual(new[] { "sets-2" }, Keys(board), "as long as it goes on as it was");

            board.Update(new[] { Make("sets-2") }, 64.0);
            Assert.IsTrue(board.Update(new[] { Make("wait-1"), Make("sets-2") }, 65.0), "it came up again");
            CollectionAssert.AreEquivalent(new[] { "wait-1", "sets-2" }, Keys(board));

            board.Clear();
            CollectionAssert.IsEmpty(board.Shown);
        }

        [Test]
        public void PutAway_ComesBackWhenItGetsWorse_ButNotForWavering()
        {
            var board = new AlertBoard { HoldSeconds = 3.0 };
            Alert[] low = { Make("cash") }, gone = { Make("cash", AlertLevel.Critical, "below zero") };
            board.Update(low, 0.0);
            board.Dismiss("cash");
            Assert.IsFalse(board.Update(low, 1.0));
            Assert.IsTrue(board.Update(gone, 2.0), "out of cash is more than what was put away");
            Assert.AreEqual((AlertLevel.Critical, "below zero"), (board.Shown.Single().Level, board.Shown[0].Detail));

            // Put away at its worst it stays away, however often the figure crosses the limit.
            Assert.IsTrue(board.Dismiss("cash"));
            for (int t = 3; t < 60; t++) Assert.IsFalse(board.Update(t % 3 == 0 ? gone : low, t), "at " + t);

            // Once it has eased for good, running out again is news.
            for (int t = 60; t < 65; t++) Assert.IsFalse(board.Update(low, t));
            Assert.IsTrue(board.Update(gone, 65.0));
            Assert.AreEqual(1, board.Shown.Count);
        }
    }
}
