using System;
using System.IO;
using System.Linq;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Saves;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>The folder with the saves (M12.6, M12.7): many companies, five rolling automatic saves, interrupted writes, damaged and foreign files.</summary>
    public sealed class SaveStoreTests
    {
        string _root;
        SaveStore _store;
        DateTime _now;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "chairlift-tests-" + Guid.NewGuid().ToString("N"));
            _store = new SaveStore(Path.Combine(_root, "Saves"));
            _now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }

        static readonly string Birch = new string('a', 32), North = new string('b', 32);

        static byte[] Game(int seed, int length = 5_000)
        {
            var random = DeterministicRandom.ForStream(seed, 1);
            return Enumerable.Range(0, length).Select(i => (byte)(i % 7 == 0 ? random.NextDouble() * 256.0 : 3)).ToArray();
        }

        SaveSummary Save(string name, int game, SaveKind kind = SaveKind.Manual, string company = null, string id = null, byte[] picture = null) =>
            _store.Save(new SaveSummary { Name = name, Kind = kind, CompanyId = company ?? Birch, CompanyName = "Birch Hill", CashCents = 12_345, SavedAtUtc = _now = _now.AddMinutes(1) }, picture, Game(game), id);

        /// <summary>The beginning of a PNG, with its size.</summary>
        static byte[] Picture(int width = 640, int height = 360, byte tail = 0) => new byte[]
        {
            0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
            (byte)(width >> 24), (byte)(width >> 16), (byte)(width >> 8), (byte)width, (byte)(height >> 24), (byte)(height >> 16), (byte)(height >> 8), (byte)height, 8, tail,
        };

        string FileOf(string id) => Path.Combine(_store.Folder, id + SaveStore.Extension);

        static void Damage(string path, long at = -20)
        {
            using var stream = new FileStream(path, FileMode.Open);
            stream.Seek(at < 0 ? stream.Length + at : at, SeekOrigin.Begin);
            int b = stream.ReadByte();
            stream.Seek(-1, SeekOrigin.Current);
            stream.WriteByte((byte)(b ^ 0x55));
        }

        SaveProblem ProblemOf(Action act) => Assert.Throws<SaveException>(() => act()).Problem;

        [Test]
        public void WhatIsSavedIsListedAndLoaded()
        {
            Assert.IsEmpty(_store.List());
            var first = Save("One", 1, picture: Picture());
            var second = Save("Two", 2, company: North);
            var list = _store.List();
            CollectionAssert.AreEqual(new[] { "Two", "One" }, list.Select(s => s.Name));
            Assert.IsTrue(list.All(s => s.Condition == SaveCondition.Good && s.SizeBytes > 0 && s.CashCents == 12_345 && s.SchemaVersion == SaveSchema.Current));
            CollectionAssert.AreEqual(Game(1), _store.Load(first.Id).Game);
            CollectionAssert.AreEqual(Game(2), _store.Load(second.Id).Game);
            CollectionAssert.AreEqual(Picture(), _store.PictureOf(first.Id));
            Assert.IsNull(_store.PictureOf(second.Id));
            CollectionAssert.AreEqual(list.Select(s => s.Id), new SaveStore(_store.Folder).List().Select(s => s.Id), "another program run finds the same");
        }

        [Test]
        public void OverwritingKeepsTheIdAndLeavesABackup()
        {
            string id = Save("Mine", 1).Id;
            Assert.AreEqual(id, Save("Mine", 2, id: id).Id);
            Assert.AreEqual(1, _store.List().Count);
            CollectionAssert.AreEqual(Game(2), _store.Load(id).Game);
            Damage(FileOf(id));
            Assert.AreEqual(SaveCondition.Recoverable, _store.List().Single().Condition);
            Assert.AreEqual(SaveProblem.Damaged, ProblemOf(() => _store.Load(id)));
            Assert.AreEqual(SaveCondition.Good, _store.Recover(id).Condition);
            CollectionAssert.AreEqual(Game(1), _store.Load(id).Game);
            Assert.AreEqual(SaveProblem.Missing, ProblemOf(() => Save("Gone", 3, id: SaveStore.NewId())));
        }

        [Test]
        public void ADamagedSaveIsNeverTheBackupOfTheNextOne()
        {
            string id = Save("Mine", 1).Id;
            Save("Mine", 2, id: id);
            Damage(FileOf(id));
            Save("Mine", 3, id: id);
            Damage(FileOf(id));
            _store.Recover(id);
            CollectionAssert.AreEqual(Game(1), _store.Load(id).Game);
        }

        [Test]
        public void AnyDamageIsFound([Values(0, 9, 13, 30, 60, 90, 120, 300, -1)] int at)
        {
            string id = Save("Mine", 1, picture: new byte[2_000]).Id;
            Damage(FileOf(id), at);
            Assert.AreEqual(SaveCondition.Good == _store.List().Single().Condition, false);
            Assert.Throws<SaveException>(() => _store.Load(id));
            Assert.AreEqual(id, _store.List().Single().Id);
            _store.Delete(id);
            Assert.IsEmpty(_store.List());
        }

        [Test]
        public void ACutFileIsDamagedAndAnEmptyOneToo()
        {
            string a = Save("Cut", 1).Id, b = Save("Empty", 2).Id;
            File.WriteAllBytes(FileOf(a), File.ReadAllBytes(FileOf(a)).Take(400).ToArray());
            File.WriteAllBytes(FileOf(b), Array.Empty<byte>());
            Assert.IsTrue(_store.List().All(s => s.Condition == SaveCondition.Damaged && s.Name.Length > 0));
        }

        [Test]
        public void AnInterruptedWriteLosesNothing()
        {
            string id = Save("Mine", 1).Id, path = FileOf(id);
            byte[] whole = File.ReadAllBytes(path);

            // Half written beside it.
            File.WriteAllBytes(path + SaveStore.TempExtension, whole.Take(whole.Length / 2).ToArray());
            CollectionAssert.AreEqual(Game(1), _store.Load(_store.List().Single().Id).Game);
            Assert.IsFalse(File.Exists(path + SaveStore.TempExtension));

            // The old one is its backup already, the new one is whole but not in its place.
            string other = Save("Other", 2).Id;
            byte[] next = File.ReadAllBytes(FileOf(other));
            File.Move(path, path + SaveStore.BackupExtension);
            File.WriteAllBytes(path + SaveStore.TempExtension, next);
            Assert.AreEqual(2, _store.List().Count);
            CollectionAssert.AreEqual(Game(2), _store.Load(id).Game);

            // The same with a new one that is broken: the old one comes back.
            File.Delete(path);
            File.WriteAllBytes(path + SaveStore.TempExtension, next.Take(300).ToArray());
            Assert.AreEqual(2, _store.List().Count);
            CollectionAssert.AreEqual(Game(1), _store.Load(id).Game);
        }

        [Test]
        public void AWriteThatFailsLeavesTheOldSave()
        {
            string id = Save("Mine", 1).Id;
            Directory.CreateDirectory(FileOf(id) + SaveStore.TempExtension); // nothing can be written there
            Assert.AreEqual(SaveProblem.Disk, ProblemOf(() => Save("Mine", 2, id: id)));
            CollectionAssert.AreEqual(Game(1), _store.Load(id).Game);
        }

        [Test]
        public void FiveAutomaticSavesOfEachCompanyAreKept()
        {
            for (int i = 0; i < 8; i++)
            {
                Save("Auto " + i, i, SaveKind.Automatic);
                Save("Auto " + i, i, SaveKind.Automatic, North);
                if (i % 4 == 0) Save("Winter " + i, i, SaveKind.SeasonEnd);
            }

            Save("Mine", 9);
            var birch = _store.List().Where(s => s.CompanyId == Birch).ToList();
            CollectionAssert.AreEqual(new[] { "Auto 7", "Auto 6", "Auto 5", "Auto 4", "Auto 3" }, birch.Where(s => s.Kind == SaveKind.Automatic).Select(s => s.Name));
            Assert.AreEqual(2, birch.Count(s => s.Kind == SaveKind.SeasonEnd));
            Assert.AreEqual(1, birch.Count(s => s.Kind == SaveKind.Manual));
            Assert.AreEqual(5, _store.List().Count(s => s.CompanyId == North));
        }

        /// <summary>The computer's clock was a day ahead and was put right: the saves of then look later than any new one.</summary>
        [Test]
        public void AnAutomaticSaveMadeNow_StaysWhateverTheClockSaid()
        {
            _now = _now.AddDays(1);
            for (int i = 0; i < 5; i++) Save("Tomorrow " + i, i, SaveKind.Automatic);
            _now = _now.AddDays(-1);
            for (int i = 0; i < 3; i++)
            {
                var made = Save("Today " + i, 10 + i, SaveKind.Automatic);
                CollectionAssert.AreEqual(Game(10 + i), _store.Load(made.Id).Game);
                Assert.AreEqual(SaveStore.AutomaticKept, _store.List().Count);
            }
        }

        /// <summary>A leftover that another program holds on to, or that is locked, does not keep the others from being found and new ones from being made.</summary>
        [Test]
        public void AFileThatCannotBeTouched_HindersNobody()
        {
            if (!File.Exists("/usr/bin/chflags")) Assert.Ignore("Files are locked with a tool of macOS here.");
            void Lock(string flag, string file)
            {
                using var tool = System.Diagnostics.Process.Start("/usr/bin/chflags", flag + " \"" + file + "\"");
                tool.WaitForExit();
                Assert.AreEqual(0, tool.ExitCode);
            }

            Save("One", 1);
            string stuck = FileOf(new string('c', 32)) + SaveStore.TempExtension;
            File.WriteAllBytes(stuck, new byte[] { 1 });
            Lock("uchg", stuck);
            try
            {
                Assert.AreEqual(1, _store.List().Count);
                for (int i = 0; i < 7; i++) Save("By itself", i, SaveKind.Automatic);
                Assert.AreEqual(1 + SaveStore.AutomaticKept, _store.List().Count);
            }
            finally
            {
                Lock("nouchg", stuck);
            }

            Assert.AreEqual(1 + SaveStore.AutomaticKept, _store.List().Count);
            Assert.IsFalse(File.Exists(stuck), "gone as soon as it can be");
        }

        [TestCase(640, 360, true)]
        [TestCase(2_048, 1_152, true)]
        [TestCase(16_384, 16_384, false)]
        [TestCase(-5, 360, false)]
        [TestCase(640, 0, false)]
        public void APictureThatWouldFillTheMemory_IsNotShown(int width, int height, bool shown) => Assert.AreEqual(shown, _store.PictureOf(Save("One", 1, picture: Picture(width, height)).Id) != null);

        [Test]
        public void AJpegTellsItsSizeToo()
        {
            byte[] Jpeg(byte high) => new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 1, 0xFF, 0xC0, 0, 17, 8, high, 104, high, 128, 3, 1, 1, 1 };
            Assert.IsTrue(SaveFile.CanBeShown(Jpeg(2)));
            Assert.IsFalse(SaveFile.CanBeShown(Jpeg(200)));
            foreach (byte[] no in new[] { new byte[0], new byte[] { 1, 2, 3 }, new byte[] { 0xFF, 0xD8 }, new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0 } }) Assert.IsFalse(SaveFile.CanBeShown(no));
        }

        [Test]
        public void RenamingKeepsTheGameThePictureAndTheId()
        {
            string id = Save("Mine", 1, picture: Picture(tail: 5)).Id;
            var renamed = _store.Rename(id, " Yours ");
            Assert.AreEqual((id, "Yours", SaveCondition.Good), (renamed.Id, renamed.Name, renamed.Condition));
            CollectionAssert.AreEqual(Game(1), _store.Load(id).Game);
            CollectionAssert.AreEqual(Picture(tail: 5), _store.PictureOf(id));
        }

        [Test]
        public void ExportAndImportMakeAnotherCompanyOfAKnownOne()
        {
            string shared = Path.Combine(_root, "Shared"), id = Save("My/very: *best*?", 1, picture: new byte[] { 7 }).Id;
            string path = _store.Export(id, null, shared), again = _store.Export(id, null, shared);
            Assert.AreEqual("Birch Hill - My very best.chairlift", Path.GetFileName(path));
            Assert.AreNotEqual(path, again);
            var copy = _store.Import(path);
            Assert.AreNotEqual(id, copy.Id);
            Assert.AreNotEqual(Birch, copy.CompanyId, "the company is here already");
            CollectionAssert.AreEqual(Game(1), _store.Load(copy.Id).Game);
            Assert.AreEqual(2, _store.List().Count);
            _store.Delete(id);
            _store.Delete(copy.Id);
            Assert.AreEqual(Birch, _store.Import(path).CompanyId, "elsewhere it is the company it was");
        }

        [Test]
        public void AForeignFileIsBelievedInNothing()
        {
            string id = Save("Mine", 1).Id, path = Path.Combine(_root, "strange.chairlift");
            Assert.AreEqual(SaveProblem.Missing, ProblemOf(() => _store.Import(path)));
            File.WriteAllText(path, "Not a save at all, only a few words in a file that has the right name and is long enough to be read as one, or so somebody thought, and so on and on.");
            Assert.AreEqual(SaveProblem.NotASave, ProblemOf(() => _store.Import(path)));
            byte[] good = File.ReadAllBytes(FileOf(id));
            var random = DeterministicRandom.ForStream(3, 1);
            for (int i = 0; i < 300; i++)
            {
                byte[] bad = (byte[])good.Clone();
                bad[(int)(random.NextDouble() * bad.Length)] ^= (byte)(1 << i % 8);
                File.WriteAllBytes(path, bad);
                Assert.Throws<SaveException>(() => _store.Import(path));
            }

            var strict = new SaveStore(_store.Folder, (game, version) => "a lift without a station");
            File.WriteAllBytes(path, good);
            Assert.AreEqual(SaveProblem.NotASave, ProblemOf(() => strict.Import(path)));
            Assert.AreEqual(1, _store.List().Count, "nothing came in");
        }

        [Test]
        public void ASaveOfALaterVersionIsShownButNotRead()
        {
            string id = Save("Mine", 1).Id;
            using (var stream = new FileStream(FileOf(id), FileMode.Create)) SaveFile.Write(stream, new SaveSummary { Name = "Later", CompanyId = Birch, SavedAtUtc = _now }, null, Game(1), SaveSchema.Current + 1);
            var summary = _store.List().Single();
            Assert.AreEqual((SaveCondition.Newer, "Later", SaveSchema.Current + 1), (summary.Condition, summary.Name, summary.SchemaVersion));
            Assert.AreEqual(SaveProblem.NewerVersion, ProblemOf(() => _store.Load(id)));
            Assert.AreEqual(SaveProblem.NewerVersion, ProblemOf(() => _store.Import(FileOf(id))));
        }

        [Test]
        public void NoIdLeadsOutOfTheFolder()
        {
            foreach (string id in new[] { null, "", "../../secrets", "..", "/etc/passwd", "C:\\x", new string('A', 32), new string('a', 31) + "/" })
            {
                Assert.IsFalse(SaveStore.IsId(id));
                Assert.AreEqual(SaveProblem.Missing, ProblemOf(() => _store.Delete(id)));
            }

            Assert.IsTrue(SaveStore.IsId(SaveStore.NewId()));
            Assert.AreEqual("Save", SaveStore.FileName("../.."));
            Assert.AreEqual("a b", SaveStore.FileName("..\\a/b\0"));
        }
    }
}
