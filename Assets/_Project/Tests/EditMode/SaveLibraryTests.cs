using System;
using System.IO;
using System.Linq;
using System.Threading;
using ChairliftCo.Core.Saves;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Saves worked on beside the game (M12.6): one after another, told on the thread that asks, and never forgotten.</summary>
    public sealed class SaveLibraryTests
    {
        string _folder;
        SaveLibrary _library;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "chairlift-library-" + Guid.NewGuid().ToString("N"));
            _library = new SaveLibrary(Path.Combine(_folder, "Saves"), Path.Combine(_folder, "Shared"));
        }

        [TearDown]
        public void TearDown()
        {
            _library.Finish();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        static SaveSummary Summary(string name, SaveKind kind = SaveKind.Manual) => new SaveSummary { Name = name, Kind = kind, CompanyId = "one", CompanyName = "One", SavedAtUtc = DateTime.UtcNow };

        SaveTask Save(string name, Func<byte[]> game, Action<SaveSummary> then = null) => _library.Save(new SaveTask(SaveTaskKind.Save), Summary(name), null, game, null, then ?? (_ => { }));

        [Test]
        public void NothingIsTold_BeforeItIsAsked()
        {
            Assert.IsTrue(_library.Reading);
            using var written = new ManualResetEventSlim();
            int main = Thread.CurrentThread.ManagedThreadId, worker = 0, told = 0;
            var task = Save("First", () =>
            {
                worker = Thread.CurrentThread.ManagedThreadId;
                written.Set();
                return new byte[100];
            });
            task.Finished += t => told = Thread.CurrentThread.ManagedThreadId;
            Assert.IsTrue(written.Wait(10_000));
            Thread.Sleep(50);
            Assert.IsFalse(task.IsDone, "the game has not looked yet");
            _library.Finish();
            Assert.IsTrue(task.Succeeded, task.Message);
            Assert.AreEqual(main, told);
            Assert.AreNotEqual(main, worker);
            Assert.AreEqual("First", _library.Latest.Name);
            Assert.IsFalse(_library.Reading || _library.Busy);
        }

        [Test]
        public void SavesNeverOverlap_AndComeInOrder()
        {
            int inside = 0, most = 0;
            string order = "";
            for (int i = 0; i < 6; i++)
            {
                int n = i;
                Save("Save " + n, () =>
                {
                    most = Math.Max(most, Interlocked.Increment(ref inside));
                    Thread.Sleep(5);
                    Interlocked.Decrement(ref inside);
                    return new[] { (byte)n };
                }).Finished += t => order += n;
            }

            _library.Finish();
            Assert.AreEqual((1, "012345", 6), (most, order, _library.Saves.Count));
        }

        [Test]
        public void AFailure_IsTold_AndTheNextOneWorks()
        {
            bool then = false;
            var broken = Save("Broken", () => throw new InvalidOperationException("a fault"), _ => then = true);
            var good = Save("Good", () => new byte[1]);
            _library.Finish();
            Assert.AreEqual((SaveProblem.Failed, false), (broken.Problem, then));
            StringAssert.Contains("a fault", broken.Message);
            Assert.IsTrue(good.Succeeded);
            Assert.AreEqual(1, _library.Saves.Count);
            var missing = _library.Load(new SaveTask(SaveTaskKind.Load), SaveStore.NewId(), (s, g) => g.Length, (s, n) => Assert.Fail("there is none"));
            _library.Finish();
            Assert.AreEqual(SaveProblem.Missing, missing.Problem);
        }

        /// <summary>Somebody waits for every task, a closed curtain for one: a fault in who only listens does not keep it open.</summary>
        [Test]
        public void ATaskEnds_WhateverAListenerDoes()
        {
            void Fault() => throw new InvalidOperationException("in a window");
            _library.Finish();
            _library.Changed += Fault;
            var task = Save("Safe", () => new byte[10]);
            Assert.Throws<InvalidOperationException>(() => _library.Finish());
            _library.Changed -= Fault;
            Assert.IsTrue(task.Succeeded);
            Assert.IsFalse(_library.Busy);
        }

        [Test]
        public void AFile_GoesOutAndComesBackIn()
        {
            Save("Out", () => new byte[] { 1, 2, 3 });
            _library.Finish();
            var export = _library.Export(_library.Latest.Id, null);
            _library.Finish();
            Assert.IsTrue(export.Succeeded, export.Message);
            Assert.AreEqual(new[] { export.Path }, _library.FilesToImport().ToArray());
            var import = _library.Import(export.Path);
            _library.Finish();
            Assert.IsTrue(import.Succeeded, import.Message);
            Assert.AreEqual(2, _library.Saves.Count);
            Assert.AreNotEqual(_library.Saves[0].CompanyId, _library.Saves[1].CompanyId, "a company of its own");
            byte[] game = null;
            _library.Load(new SaveTask(SaveTaskKind.Load), import.Save.Id, (s, g) => g, (s, g) => game = g);
            _library.Finish();
            Assert.AreEqual(new byte[] { 1, 2, 3 }, game);
        }
    }
}
