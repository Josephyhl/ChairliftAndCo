using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Saves;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// A file may come from anywhere (M12.7): what no game can hold is refused with a sentence, before anybody gives up a running one for it. The game
    /// they begin with is a real one, saved at noon by version 1 of the format: every later version has to read it.
    /// </summary>
    public sealed class CompanyFileTests
    {
        static byte[] s_game;
        static int s_version;

        static string Folder([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here), "Saves");

        static CompanyState Noon()
        {
            if (s_game == null)
            {
                using var file = File.OpenRead(Path.Combine(Folder(), "noon-v1.chairlift"));
                var front = SaveFile.ReadFront(file, true);
                s_version = front.SchemaVersion;
                s_game = SaveFile.ReadGame(file, front);
            }

            return CompanyFile.Read(s_game, s_version);
        }

        [Test]
        public void TheFirstVersion_IsStillRead()
        {
            var noon = Noon();
            Assert.AreEqual(1, s_version);
            var resort = noon.Resorts.Single();
            Assert.AreEqual((3, 1, true), (resort.Trails.Trails.Length, resort.Lifts.Lines.Length, resort.Business.Open));
            Assert.Greater(resort.Traffic.Guests.People.Length, 50);
            Assert.Greater(resort.Traffic.Movers.Length, 10);
            Assert.IsNull(CompanyFile.ProblemWith(noon));
            Assert.IsFalse(CompanyFile.IsCurrent(s_game, s_version), "it was made before all of today's fields were there");
            Assert.IsTrue(CompanyFile.IsCurrent(CompanyFile.Write(noon), SaveSchema.Current));
            Assert.AreEqual(CompanyFile.Print(CompanyFile.Write(noon)), CompanyFile.Print(CompanyFile.Write(CompanyFile.Read(CompanyFile.Write(noon), SaveSchema.Current))));
        }

        static void Change<T>(T[] all, Func<T, T> change, int at = 0) => all[at] = change(all[at]);

        static readonly Dictionary<string, Action<CompanyState>> Spoilt = new Dictionary<string, Action<CompanyState>>
        {
            ["no name"] = c => c.Name = " ",
            ["a name with a line break"] = c => c.Name = "Two\nlines",
            ["a year too far"] = c => c.FirstYear = 9_999,
            ["a playing time below nothing"] = c => c.PlayedSeconds = -1,
            ["a playing time without end"] = c => c.PlayedSeconds = double.PositiveInfinity,
            ["no money"] = c => c.Finance = null,
            ["no ledger"] = c => c.Finance.Ledger = null,
            ["a ledger with a column missing"] = c => c.Finance.Ledger.Cents = new long[1],
            ["a day that never was"] = c => c.Finance.Ledger.Day = -4,
            ["an unknown region"] = c => c.World.Regions[0].Id = "atlantis",
            ["a region it does not own"] = c => c.World.Regions[0].Owned = false,
            ["no resort"] = c => c.Resorts = new ResortState[0],
            ["two resorts"] = c => c.Resorts = new[] { c.Resorts[0], c.Resorts[0] },
            ["an active resort that is not there"] = c => c.ActiveResort = 7,
            ["a clock that stands at no speed"] = c => c.Clock.Speed = 0,
            ["a clock too fast"] = c => c.Clock.Speed = 1e12,
            ["no trails"] = c => c.Resorts[0].Trails = null,
            ["a trail of one point"] = c => c.Resorts[0].Trails.Trails[0].Points = c.Resorts[0].Trails.Trails[0].Points.Take(1).ToArray(),
            ["a trail off the map"] = c => c.Resorts[0].Trails.Trails[0].Points[0] = (1e9, 0),
            ["a trail to nowhere in numbers"] = c => c.Resorts[0].Trails.Trails[0].Points[0] = (double.NaN, 0),
            ["a trail a mile wide"] = c => c.Resorts[0].Trails.Trails[0].WidthMeters = 1_600,
            ["two trails with one number"] = c => c.Resorts[0].Trails.Trails[1].Id = c.Resorts[0].Trails.Trails[0].Id,
            ["a trail numbered beyond the next"] = c => c.Resorts[0].Trails.NextId = 1,
            ["a trail from a lift that is not there"] = c => (c.Resorts[0].Trails.Trails[0].Start.Kind, c.Resorts[0].Trails.Trails[0].Start.LiftId) = (TrailEndKind.Lift, 99),
            ["a lift of an unknown kind"] = c => c.Resorts[0].Lifts.Lines[0].Preset = "teleporter",
            ["a lift without length"] = c => (c.Resorts[0].Lifts.Lines[0].UpperEast, c.Resorts[0].Lifts.Lines[0].UpperNorth) = (c.Resorts[0].Lifts.Lines[0].LowerEast, c.Resorts[0].Lifts.Lines[0].LowerNorth),
            ["a chair with nobody known on it"] = c => c.Resorts[0].Lifts.Lines[0].Operation.Seats[0] = 1_000_000,
            ["a line with somebody unknown in it"] = c => c.Resorts[0].Lifts.Lines[0].Operation.Queue = new[] { (1_000_000, 0.0) }.Concat(c.Resorts[0].Lifts.Lines[0].Operation.Queue).ToArray(),
            ["a building off the map"] = c => c.Resorts[0].Buildings.Sites[0].East = -1e9,
            ["snow on a trail that is not there"] = c => c.Resorts[0].Mountain.Trails[0].TrailId = 88,
            ["a price below nothing"] = c => c.Resorts[0].Business.Economy.Prices.Ticket = -5,
            ["a reputation beyond the best"] = c => c.Resorts[0].Business.Economy.Reputation = 1_000,
            ["an opening day still to come"] = c => c.Resorts[0].Business.OpenedOn = 5_000,
            ["two guests with one number"] = c => c.Resorts[0].Traffic.Guests.People[1].Id = c.Resorts[0].Traffic.Guests.People[0].Id,
            ["a guest on no way"] = c => Change(c.Resorts[0].Traffic.Movers, m => { m.Route = 100_000; return m; }),
            ["a guest under way who is not there"] = c => Change(c.Resorts[0].Traffic.Movers, m => { m.Id = 1_000_000; return m; }),
            ["a way off the map"] = c => c.Resorts[0].Traffic.Routes[0].Points[0] = (0, 1e12),
            ["a mountain without time"] = c => c.Resorts[0].Mountain.Hours = double.NaN,
            ["a day without end"] = c => c.Resorts[0].Traffic.ServiceSeconds = double.PositiveInfinity,
            ["a mountain in another year"] = c => (c.Resorts[0].Mountain.Hours, c.Resorts[0].Mountain.WorkedHours) = (24.0 * 900_000, 24 * 900_000),
            ["a mountain with a year of work to do"] = c => c.Resorts[0].Mountain.WorkedHours -= 9_000,
            ["more snowcats than any garage holds"] = c => c.Resorts[0].Mountain.Fleet = Enumerable.Repeat(c.Resorts[0].Mountain.Fleet[0], 60).ToArray(),
            ["a lift that has years to make up for"] = c => c.Resorts[0].Lifts.Lines[0].Operation.Seconds = -1e12,
            ["a day of a thousand hours"] = c => c.Resorts[0].Traffic.LiftTimeOffset = 3.6e6,
            ["a clock at the end of its figures"] = c => c.Clock.Ticks = long.MaxValue / 2,
            ["a clock with a year to make up for"] = c => c.Clock.PendingNanos = long.MaxValue,
            ["a desk with two thousand million counters"] = c => c.Resorts[0].Buildings.Sites[0].RentalCounters = 2_000_000_000,
            ["a lodge with fewer seats than none"] = c => c.Resorts[0].Buildings.Sites[0].Seats = -90,
            ["more lifts gone than there were guests"] = c => c.Resorts[0].Traffic.FormerLifts = Enumerable.Range(1_000, 60_000).Select(i => (i, "Gone")).ToArray(),
            ["somebody who moves at no speed that is one"] = c => Change(c.Resorts[0].Traffic.Movers, m => { m.Speed = double.NaN; return m; }),
        };

        static IEnumerable<string> Kinds => Spoilt.Keys;

        [TestCaseSource(nameof(Kinds))]
        public void WhatNoGameHolds_IsRefused(string kind)
        {
            var game = Noon();
            Spoilt[kind](game);
            byte[] bytes = CompanyFile.Write(game);
            var refused = Assert.Throws<SaveException>(() => CompanyFile.Read(bytes, SaveSchema.Current));
            Assert.AreEqual(SaveProblem.NotASave, refused.Problem);
            StringAssert.StartsWith("This game cannot be played: ", refused.Message);
            Assert.AreEqual(refused.Message, CompanyFile.Problem(bytes, SaveSchema.Current));
        }

        /// <summary>The check goes by names: one that was changed in a state would not be looked at any more.</summary>
        [Test]
        public void EveryFigureLookedAt_IsStillThere()
        {
            var names = (HashSet<string>)typeof(CompanyFile).GetField("Driving", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            var types = typeof(CompanyFile).Assembly.GetTypes().Where(t => t.Name.EndsWith("State")).ToLookup(t => t.Name);
            foreach (string name in names) Assert.IsTrue(types[name.Split('.')[0]].Any(t => t.GetField(name.Split('.')[1])?.FieldType == typeof(double)), name);
        }

        /// <summary>Any byte may be another one: either the game is refused with a sentence, or it is still one that can be read.</summary>
        [Test]
        public void SpoiltBytes_NeverBreakTheReader()
        {
            Noon();
            var random = new System.Random(5);
            int refused = 0;
            for (int i = 0; i < 300; i++)
            {
                byte[] bytes = (byte[])s_game.Clone();
                for (int n = random.Next(1, 4); n > 0; n--) bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
                if (i % 5 == 0) Array.Resize(ref bytes, random.Next(bytes.Length));
                if (CompanyFile.Problem(bytes, SaveSchema.Current) != null) refused++;
            }

            Assert.Greater(refused, 60);
        }

        /// <summary>An imported file is looked through in the same way before it becomes a save.</summary>
        [Test]
        public void AFileWithAnImpossibleGame_IsNotBroughtIn()
        {
            string folder = Path.Combine(Path.GetTempPath(), "chairlift-company-" + Guid.NewGuid().ToString("N"));
            try
            {
                var game = Noon();
                var store = new SaveStore(Path.Combine(folder, "Saves"), CompanyFile.Problem);
                var good = store.Save(new SaveSummary { Name = "Noon", CompanyId = game.Id, CompanyName = game.Name }, null, CompanyFile.Write(game));
                string file = store.Export(good.Id, null, folder);
                Assert.AreEqual("Noon", store.Import(file).Name);
                game.Resorts[0].Trails.Trails[0].Points[0] = (1e9, 0);
                var careless = new SaveStore(Path.Combine(folder, "Careless"));
                string bad = careless.Export(careless.Save(new SaveSummary { Name = "Bad", CompanyId = game.Id, CompanyName = game.Name }, null, CompanyFile.Write(game)).Id, null, folder);
                Assert.AreEqual(SaveProblem.NotASave, Assert.Throws<SaveException>(() => store.Import(bad)).Problem);
                Assert.AreEqual(2, store.List().Count);
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}
