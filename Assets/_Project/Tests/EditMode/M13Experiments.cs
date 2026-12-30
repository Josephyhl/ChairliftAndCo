using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// What so many guests come to, whichever way the program works it out (Step 13.5, 13.6): a fingerprint of a busy morning, to be the same before
    /// and after every change for speed. Run by name.
    /// </summary>
    [Explicit("Minutes long: run by name."), Timeout(3_600_000)]
    public sealed class M13Fingerprint : M10Experiment
    {
        /// <summary>The way back to the base from the bottom of every lift, by skill: where there is none, staff bring guests home.</summary>
        [Test]
        public void WaysHome()
        {
            using var resort = new DemoResortFixture(guests: 0);
            var traffic = resort.Traffic;
            foreach (var lift in resort.Lifts.Lifts.Lifts)
                foreach (GuestSkill skill in Enum.GetValues(typeof(GuestSkill)))
                {
                    var at = traffic.Graph.LiftBottom(lift.Id);
                    var way = traffic.ToBase(at, skill);
                    Say($"HOME|{lift.Name}|{skill}|{(way == null ? "none" : N(way.WalkMeters) + " m on foot, " + N(way.SkiSeconds) + " s on skis")}|{N(Math.Sqrt(Math.Pow(at.Point.East - traffic.Graph.Base.Point.East, 2) + Math.Pow(at.Point.North - traffic.Graph.Base.Point.North, 2)))} m from the base");
                }
        }

        [Test]
        public void ABusyMorning([Values(500, 2_000)] int crowd)
        {
            var economy = new EconomySettings();
            economy.Facilities[(int)FacilityKind.ParkingLot].Levels[1].Adds = new FacilityCapacity(parkingSpaces: 3_000);
            economy.Facilities[(int)FacilityKind.Lodge].Levels[1].Adds = new FacilityCapacity(seats: 800, kitchenStations: 60, ticketServers: 80, rentalCounters: 80, rentalSets: 3_000);
            using var resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: ResortLayout.Demo, funds: new Funds(5_000_000, false, economy));
            resort.Guests.GameSeed = 7;
            var b = resort.NewBusiness(ordinary: false, snow: true, preseason: true);
            b.FixedWeather = day => new DayWeather(-9, -3, snowCm: day < 12 ? 14 : 0);
            for (int day = 0; day < 40 && !b.CanOpenSeason; day++) b.WaitADay();
            foreach (var kind in new[] { FacilityKind.ParkingLot, FacilityKind.Lodge }) Assert.IsTrue(resort.Facilities.TryUpgrade(resort.Facilities.Plan.Sites.First(s => s.Kind == kind)), resort.Facilities.LastMessage);
            b.SetTicketPrice(20);
            double low = 0.0, high = crowd * 4.0;
            for (int i = 0; i < 30; i++)
            {
                double middle = (low + high) / 2.0;
                b.Awareness.Restore(middle, 0.0);
                if (b.Forecast().Total < crowd) low = middle;
                else high = middle;
            }

            Assert.IsTrue(b.OpenSeason());
            var watch = Stopwatch.StartNew();
            while (b.Traffic.ServiceSeconds < 3.5 * 3600) b.Traffic.AdvanceTicks(600);
            double seconds = watch.Elapsed.TotalSeconds;
            ulong print = 14695981039346656037UL;
            void Mix(long v)
            {
                for (int i = 0; i < 8; i++) print = (print ^ (byte)(v >> (8 * i))) * 1099511628211UL;
            }

            foreach (var g in b.Guests.Roster.Guests)
            {
                Mix(g.Id);
                Mix((int)g.State);
                Mix(BitConverter.DoubleToInt64Bits(g.Satisfaction.Score));
                Mix(g.History.LiftChoices);
                if (b.Traffic.Movement.TryGetProgress(g.Id, out var p)) Mix(BitConverter.DoubleToInt64Bits(p.DistanceMeters));
            }

            Mix(b.Funds.BalanceCents);
            Say(string.Join("|", new[] { "PRINT", N(crowd), N(b.Guests.Roster.Present), print.ToString("X16"), N(b.Funds.BalanceCents), "seconds " + N(seconds, "0.0") }));
        }
    }
}
