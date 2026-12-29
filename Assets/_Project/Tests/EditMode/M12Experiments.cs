using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Saves;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Whether every difficulty can be won (M12.9): the inherited resort from November 1 to its first opening, and for one winter in five the two weeks after it, with
    /// the money, prices and bank of each. Run by name.
    /// </summary>
    [Explicit("Minutes long: run by name."), Timeout(3_600_000)]
    public sealed class M12Difficulty : M10Experiment
    {
        const int DaysOpen = 14;

        [Test]
        public void ReachesItsFirstOpening([Values(GameDifficulty.Easy, GameDifficulty.Normal, GameDifficulty.Hard)] GameDifficulty difficulty, [Values(1, 6, 11, 16)] int firstSeed, [Values(Thrift.AllGuns, Thrift.OneTrail)] Thrift thrift)
        {
            for (int seed = firstSeed; seed < firstSeed + 5; seed++)
            {
                var economy = CompanyEconomy.Of(difficulty, SandboxOptions.Default, NewCompany.DefaultYear);
                using var lab = new EconomyLab(seed, cash: economy.StartingCashDollars, economy: economy, winter: true);
                var b = lab.Business;
                var targets = b.Operations.Snow.Trails.ToDictionary(t => t, t => t.Care.Target);
                Care(b, thrift);
                bool opens = GetReady(b);
                string opened = opens ? b.Calendar.Describe(b.Day) : b.Bankrupt ? "bankrupt " + b.Calendar.Describe(b.Day) : "never";
                long cash = lab.Funds.Balance, debt = b.Bank.DebtDollars;
                if (opens) b.OpenSeason();
                foreach (var trail in b.Operations.Snow.Trails) trail.Care.Target = targets[trail]; // the others are made as soon as guests pay for them
                int ran = 0;
                while (opens && seed == firstSeed && ran < DaysOpen && b.SeasonEnded == null && Settle(b))
                {
                    foreach (var r in lab.Resort.Facilities.Restaurants.All.ToList()) r.MealsPerDay = Math.Max(20, (int)Math.Round(0.075 * Math.Min(b.Forecast().Total, 2.4 * r.Seats)) * 10);
                    b.RunDay(6000);
                    ran++;
                }

                lab.CheckBooks();
                var open = b.Days.Where(d => !d.Closed).ToList();
                Say(string.Join("|", new[]
                {
                    "DIFF", difficulty.ToString(), thrift.ToString(), N(seed), opened, N(b.Days.Count(d => d.Closure == DayClosure.Preseason)), N(cash), N(debt), N(ran), N(open.Count), N(open.Sum(d => d.Visitors.Admitted)),
                    N(lab.Funds.BalanceCents / 100.0), N(lab.Funds.Ledger.DebtCents / 100.0), b.Bankrupt ? "bankrupt" : "",
                }));
                Assert.IsTrue(difficulty == GameDifficulty.Hard || opens, seed + " cannot open");
            }
        }

        /// <summary>The winters that are worst for whoever starts with little: what an owner can do about them, and what would have to change if nothing helps.</summary>
        [Test]
        public void TheWorstWinters([Values(3, 7, 20)] int seed, [Values] Thrift thrift, [Values(30_000, 40_000, 50_000)] long cash)
        {
            var economy = CompanyEconomy.Of(GameDifficulty.Hard, SandboxOptions.Default, NewCompany.DefaultYear);
            economy.StartingCashDollars = cash;
            using var lab = new EconomyLab(seed, cash: cash, economy: economy, winter: true);
            var b = lab.Business;
            Care(b, thrift);
            bool opens = GetReady(b);
            lab.CheckBooks();
            Say(string.Join("|", new[] { "WORST", N(seed), thrift.ToString(), N(cash), opens ? "opens" : b.Bankrupt ? "bankrupt" : "never", b.Calendar.Describe(b.Day), N(b.Days.Count), N(lab.Funds.Balance), N(b.Bank.DebtDollars), N(lab.Funds.Ledger.CashOutCents / 100.0 / Math.Max(1, b.Days.Count)) }));
        }

        public enum Thrift
        {
            AllGuns,
            OneTrail,
        }

        /// <summary>First Tracks before the others, as an owner does who has read the snow window; or First Tracks alone, as one who counts every dollar.</summary>
        static void Care(ResortBusiness b, Thrift thrift)
        {
            foreach (var trail in b.Operations.Snow.Trails)
                if (trail.Trail.Name == "First Tracks") trail.Care.Snowmaking = CarePriority.High;
                else if (thrift == Thrift.OneTrail) trail.Care.Target = SnowTarget.Off;
        }
    }

    /// <summary>What a save costs (M12.11): the whole demo resort on a busy day at noon with so many guests, and its game through every step to the disk and back. Run by name.</summary>
    [Explicit("Minutes long: run by name."), Timeout(3_600_000)]
    public sealed class M12Benchmark : M10Experiment
    {
        /// <summary>A lot, tickets, gear and tables for thousands, so that they are on the mountain and not on their way home.</summary>
        static EconomySettings RoomForAll()
        {
            var economy = new EconomySettings();
            economy.Facilities[(int)FacilityKind.ParkingLot].Levels[1].Adds = new FacilityCapacity(parkingSpaces: 3_000);
            economy.Facilities[(int)FacilityKind.Lodge].Levels[1].Adds = new FacilityCapacity(seats: 800, kitchenStations: 60, ticketServers: 80, rentalCounters: 80, rentalSets: 3_000);
            return economy;
        }

        /// <summary>Makes the resort just as well known as so many visitors a day take.</summary>
        static void Draw(ResortBusiness b, int visitors)
        {
            double low = 0.0, high = visitors * 4.0;
            for (int i = 0; i < 30; i++)
            {
                double middle = (low + high) / 2.0;
                b.Awareness.Restore(middle, 0.0);
                if (b.Forecast().Total < visitors) low = middle;
                else high = middle;
            }
        }

        static DemoResortFixture Mountain(ResortLayout? layout, EconomySettings economy, long cash) => new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: layout, funds: new Funds(cash, false, economy));

        static ResortBusiness Business(DemoResortFixture resort)
        {
            resort.Guests.GameSeed = 7;
            var b = resort.NewBusiness(ordinary: false, snow: true, preseason: true);
            b.FixedWeather = day => new DayWeather(-9, -3, snowCm: day < 12 ? 14 : 0);
            return b;
        }

        static double Median(Func<double> once, int times = 5)
        {
            var all = Enumerable.Range(0, times).Select(_ => once()).OrderBy(ms => ms).ToList();
            return all[all.Count / 2];
        }

        static double Milliseconds(Action what)
        {
            GC.Collect();
            var watch = Stopwatch.StartNew();
            what();
            return watch.Elapsed.TotalMilliseconds;
        }

        [Test]
        public void SavingAndLoading([Values(250, 1_000, 3_000)] int crowd)
        {
            using var resort = Mountain(ResortLayout.Demo, RoomForAll(), 5_000_000);
            var b = Business(resort);
            for (int day = 0; day < 40 && !b.CanOpenSeason; day++) b.WaitADay();
            foreach (var kind in new[] { FacilityKind.ParkingLot, FacilityKind.Lodge }) Assert.IsTrue(resort.Facilities.TryUpgrade(resort.Facilities.Plan.Sites.First(s => s.Kind == kind)), resort.Facilities.LastMessage);
            b.SetTicketPrice(20);
            Draw(b, crowd);
            Assert.IsTrue(b.OpenSeason());
            while (b.Traffic.ServiceSeconds < 3.5 * 3600) b.Traffic.AdvanceTicks(600);
            int here = b.Guests.Roster.Guests.Count(g => g.State != GuestState.Expected && g.State != GuestState.Departed);

            CompanyState company = null;
            LedgerSnapshot books = null;
            byte[] game = null;
            string folder = Path.Combine(Path.GetTempPath(), "chairlift-benchmark-" + Guid.NewGuid().ToString("N"));
            try
            {
                void Capture()
                {
                    company = CompanyState.Begin(new NewCompany { ResortName = "Benchmark" }, 7);
                    company.Clock.Speed = 100.0;
                    books = resort.Funds.Ledger.Capture();
                    var state = b.Capture();
                    (state.Name, state.RegionId) = (company.Resorts[0].Name, company.Resorts[0].RegionId);
                    company.Resorts[0] = state;
                }

                double capture = Median(() => Milliseconds(Capture));
                long before = GC.GetTotalMemory(true);
                double write = Median(() => Milliseconds(() =>
                {
                    company.Finance = new CompanyState.FinanceState { Ledger = books.ToState() };
                    Assert.IsNull(CompanyFile.ProblemWith(company)); // as the game does before it writes
                    game = CompanyFile.Write(company);
                }));
                double check = Median(() => Milliseconds(() => CompanyFile.ProblemWith(company)));
                long held = GC.GetTotalMemory(false) - before;
                var store = new SaveStore(folder, CompanyFile.Problem);
                SaveSummary save = null;
                double disk = Median(() => Milliseconds(() => save = store.Save(new SaveSummary { Name = "Benchmark", CompanyId = company.Id, CompanyName = company.Name }, null, game)));
                CompanyState read = null;
                double load = Median(() => Milliseconds(() => read = CompanyFile.Read(store.Load(save.Id).Game, SaveSchema.Current)));
                using var other = Mountain(null, RoomForAll(), 0);
                var again = Business(other);
                double restore = Milliseconds(() =>
                {
                    other.Funds.Ledger.Restore(read.Finance.Ledger);
                    again.Restore(read.Resorts[0]);
                });
                Assert.IsNull(StateDiff.First(company.Resorts[0].Traffic, again.Capture().Traffic, "Traffic"));
                Say("SAVE|visitors|at the resort|capture ms|check and write ms|of it the check|disk ms|size KB|unpacked KB|read and check ms|restore ms|memory while writing MB");
                Say(string.Join("|", new[] { "SAVE", N(b.Guests.Roster.Count), N(here), N(capture, "0.0"), N(write, "0.0"), N(check, "0.0"), N(disk, "0.0"), N(save.SizeBytes / 1024.0), N(game.Length / 1024.0), N(load, "0.0"), N(restore), N(held / 1048576.0, "0.0") }));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}
