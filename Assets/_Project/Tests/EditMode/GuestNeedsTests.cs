using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 6.6 acceptance, in the model: hunger and energy start from the seed and change by what the guest does; guests ask
    /// for admission and rental on arrival and for a meal or a rest when due, planning within their budget — requests,
    /// not charges (D68).
    /// </summary>
    public class GuestNeedsTests
    {
        const int Seed = MountainSettings.DefaultSeed;

        static GuestRosterSettings Fixed(double hunger, double energy) => new GuestRosterSettings
        {
            Needs = new GuestNeedsSettings { MinStartHunger = hunger, MaxStartHunger = hunger, MinStartEnergy = energy, MaxStartEnergy = energy },
        };

        [Test]
        public void StartingNeeds_AreSeededPerGuest_WithinTheirRanges_AndLeaveTheOtherAttributesAlone()
        {
            var roster = new GuestRoster(Seed);
            roster.Generate(500);
            var s = roster.Settings.Needs;
            foreach (var g in roster.Guests)
            {
                Assert.That(g.Needs.Hunger, Is.InRange(s.MinStartHunger, s.MaxStartHunger), g.ToString());
                Assert.That(g.Needs.Energy, Is.InRange(s.MinStartEnergy, s.MaxStartEnergy), g.ToString());
                Assert.AreEqual(g.Needs.StartHunger, g.Needs.Hunger);
                Assert.IsFalse(g.Needs.Arrived);
                Assert.IsEmpty(g.Needs.Requests);
                Assert.AreEqual(0, g.Needs.IntendedSpend);
            }

            // Spread over the ranges, the same for a guest however the roster grew, different for another seed.
            Assert.Greater(roster.Guests.Max(g => g.Needs.Hunger) - roster.Guests.Min(g => g.Needs.Hunger), 0.25);
            Assert.Greater(roster.Guests.Max(g => g.Needs.Energy) - roster.Guests.Min(g => g.Needs.Energy), 0.12);
            var g77 = GuestRoster.Create(Seed, 77);
            Assert.AreEqual(roster.Find(77).Needs.Hunger, g77.Needs.Hunger);
            Assert.AreEqual(roster.Find(77).Needs.Energy, g77.Needs.Energy);
            Assert.AreNotEqual(g77.Needs.Hunger, GuestRoster.Create(Seed + 1, 77).Needs.Hunger);

            // Needs have a stream of their own: other start ranges change no other attribute.
            var other = new GuestRoster(Seed, Fixed(0.5, 0.5));
            other.Generate(500);
            Assert.AreEqual(roster.Checksum(), other.Checksum(), "profile, skill, budget, patience, variety and jacket unchanged");
            Assert.IsTrue(other.Guests.All(g => g.Needs.Hunger == 0.5 && g.Needs.Energy == 0.5));
        }

        [Test]
        public void Needs_ChangeByWhatTheGuestDoes_AndStayBetweenZeroAndOne()
        {
            var settings = Fixed(0.2, 0.8);
            var s = settings.Needs;
            (double hunger, double energy) HourIn(GuestState state, int id = 1)
            {
                var roster = new GuestRoster(Seed, settings);
                roster.Generate(id);
                var guest = roster.Find(id);
                if (state != GuestState.Expected) roster.SetState(id, state);
                guest.Needs.Advance(3600.0, 3600.0, s);
                return (guest.Needs.Hunger, guest.Needs.Energy);
            }

            var resting = HourIn(GuestState.Expected);
            Assert.AreEqual((0.2, 0.8), resting, "not at the resort: nothing changes");
            var queueing = HourIn(GuestState.Queueing);
            var riding = HourIn(GuestState.Riding);
            var skiing = HourIn(GuestState.Skiing);
            var walking = HourIn(GuestState.Walking);
            Assert.AreEqual(0.2 + s.HungerPerHour, queueing.hunger, 1e-9);
            Assert.AreEqual(0.8, queueing.energy, 1e-9, "standing in line neither tires nor rests");
            Assert.AreEqual(0.2 + s.HungerPerHour, riding.hunger, 1e-9);
            Assert.AreEqual(0.8 + s.RideRecoveryPerHour, riding.energy, 1e-9, "the chair rests the legs a little");
            Assert.AreEqual(0.2 + s.HungerPerHour + s.ActiveHungerPerHour, skiing.hunger, 1e-9, "skiing makes hungry faster");
            Assert.AreEqual(0.2 + s.HungerPerHour + s.ActiveHungerPerHour, walking.hunger, 1e-9);
            Assert.AreEqual(0.8 - s.WalkEnergyPerHour, walking.energy, 1e-9);
            Assert.Less(skiing.energy, walking.energy, "skiing tires more than walking");

            // Beginners tire fastest on skis.
            Assert.Less(GuestNeeds.EnergyRate(GuestState.Skiing, GuestSkill.Beginner, s), GuestNeeds.EnergyRate(GuestState.Skiing, GuestSkill.Expert, s));
            Assert.AreEqual(0.0, GuestNeeds.HungerRate(GuestState.Departed, s));

            // A long day clamps: never above 1 hunger or below 0 energy.
            var day = new GuestRoster(Seed, settings);
            day.Generate(1);
            day.SetState(1, GuestState.Skiing);
            var g = day.Find(1);
            for (int h = 1; h <= 12; h++) g.Needs.Advance(h * 3600.0, 3600.0, s);
            Assert.AreEqual(1.0, g.Needs.Hunger);
            Assert.AreEqual(0.0, g.Needs.Energy);
        }

        [Test]
        public void OnArrival_DayGuestsAskForATicket_AndGuestsWithoutGearForARental_OnceADay()
        {
            var roster = new GuestRoster(Seed);
            roster.Generate(300);
            var s = roster.Settings.Needs;
            var renter = roster.Guests.First(g => g.Admission == GuestAdmission.DayTicket && g.NeedsRental && g.Budget >= s.TicketDollars + s.RentalDollars);
            var passholder = roster.Guests.First(g => g.Admission == GuestAdmission.SeasonPass && g.OwnsGear);
            var made = new List<GuestRequest>();
            foreach (var g in new[] { renter, passholder })
            {
                g.Needs.Advance(0.0, 0.1, s, made);
                Assert.IsFalse(g.Needs.Arrived, "expected guests have not arrived");
                roster.SetState(g.Id, GuestState.Walking);
                g.Needs.Advance(120.0, 0.1, s, made);
                Assert.IsTrue(g.Needs.Arrived);
                Assert.AreEqual(120.0, g.Needs.ArrivedSeconds);
            }

            CollectionAssert.AreEqual(new[] { (renter.Id, GuestRequestKind.Ticket, 75L), (renter.Id, GuestRequestKind.Rental, 40L) },
                made.Select(r => (r.GuestId, r.Kind, r.Dollars)).ToArray(), "a ticket and a rental for the day guest; nothing for the passholder with own gear");
            Assert.IsTrue(made.All(r => r.Status == GuestRequestStatus.Pending && r.Seconds == 120.0));
            Assert.AreEqual(115, renter.Needs.IntendedSpend);
            Assert.AreEqual(renter.Budget - 115, renter.Needs.BudgetLeft);
            Assert.AreEqual(0, passholder.Needs.IntendedSpend);

            // Back to the expected pool and in again (the development loop): no second ticket.
            roster.SetState(renter.Id, GuestState.Expected);
            roster.SetState(renter.Id, GuestState.Walking);
            renter.Needs.Advance(600.0, 0.1, s, made);
            Assert.AreEqual(2, renter.Needs.Requests.Count);
            StringAssert.Contains("ticket $75 at 0 h 02 min", made[0].ToString());
        }

        [Test]
        public void AMeal_IsWanted_WhenHungerReachesTheThreshold_ARest_WhenEnergyRunsLow_EachOnce()
        {
            var roster = new GuestRoster(Seed, Fixed(0.6, 0.4));
            roster.Generate(60);
            var s = roster.Settings.Needs;
            var guest = roster.Guests.First(g => g.Admission == GuestAdmission.SeasonPass && g.OwnsGear && g.Budget >= s.MealDollars);
            roster.SetState(guest.Id, GuestState.Skiing);
            var made = new List<GuestRequest>();
            double mealAt = double.NaN, restAt = double.NaN;
            for (int step = 1; step <= 3 * 60; step++)
            {
                double now = step * 60.0;
                guest.Needs.Advance(now, 60.0, s, made);
                if (double.IsNaN(mealAt) && guest.Needs.Hungry) mealAt = now;
                if (double.IsNaN(restAt) && guest.Needs.Tired) restAt = now;
            }

            // Skiing: hunger + 0.18/h from 0.6 reaches 0.65 after ~1000 s; energy − 0.30 × effort/h from 0.4 reaches 0.3 after ~1000–1300 s.
            double hungerRate = (s.HungerPerHour + s.ActiveHungerPerHour) / 3600.0;
            Assert.That(mealAt, Is.InRange((s.MealHunger - 0.6) / hungerRate, (s.MealHunger - 0.6) / hungerRate + 60.0));
            double energyRate = s.SkiEnergyPerHour * s.SkiEffort[(int)guest.Skill] / 3600.0;
            Assert.That(restAt, Is.InRange((0.4 - s.RestEnergy) / energyRate - 1e-6, (0.4 - s.RestEnergy) / energyRate + 60.0));
            CollectionAssert.AreEqual(new[] { (GuestRequestKind.Meal, mealAt, s.MealDollars), (GuestRequestKind.Rest, restAt, 0L) }.OrderBy(r => r.Item2).ToArray(),
                made.Select(r => (r.Kind, r.Seconds, r.Dollars)).ToArray(), "one meal and one rest in three hours: wants are not repeated every tick");
            Assert.AreEqual(s.MealDollars, guest.Needs.IntendedSpend);
            Assert.AreSame(made.First(r => r.Kind == GuestRequestKind.Meal), guest.Needs.Latest(GuestRequestKind.Meal));
            StringAssert.Contains("wants " + string.Join(", ", made.Select(r => r.Kind == GuestRequestKind.Meal ? "meal $20" : "rest")) + " · $20 of", guest.Needs.Describe(), "the wants in the order made");
        }

        [Test]
        public void Requests_NeverPlanMoreThanTheBudget_WhatItCannotCoverIsMarkedOverBudget()
        {
            var roster = new GuestRoster(Seed);
            roster.Generate(2000);
            var s = roster.Settings.Needs;
            var made = new List<GuestRequest>();
            foreach (var g in roster.Guests) roster.SetState(g.Id, GuestState.Skiing);
            for (int h = 0; h <= 8; h++)
                foreach (var g in roster.Guests) g.Needs.Advance(h * 3600.0, h == 0 ? 0.0 : 3600.0, s, made);

            foreach (var g in roster.Guests)
            {
                Assert.LessOrEqual(g.Needs.IntendedSpend, g.Budget, g.ToString());
                Assert.AreEqual(g.Needs.Requests.Where(r => r.Intended).Sum(r => r.Dollars), g.Needs.IntendedSpend, g.ToString());
                Assert.AreEqual(g.Admission == GuestAdmission.DayTicket ? 1 : 0, g.Needs.Requests.Count(r => r.Kind == GuestRequestKind.Ticket));
                Assert.AreEqual(g.NeedsRental ? 1 : 0, g.Needs.Requests.Count(r => r.Kind == GuestRequestKind.Rental));
            }

            Assert.AreEqual(made.Count, roster.Guests.Sum(g => g.Needs.Requests.Count));
            Assert.That(made.Count(r => r.Kind == GuestRequestKind.Meal), Is.EqualTo(2000), "eight hours skiing makes everyone hungry once");
            Assert.Greater(made.Count(r => r.Kind == GuestRequestKind.Rental && r.Status == GuestRequestStatus.OverBudget), 0, "some first-timers cannot cover ticket and rental");
            Assert.Greater(made.Count(r => r.Kind == GuestRequestKind.Meal && r.Status == GuestRequestStatus.OverBudget), 0, "some passholders with a small budget cannot cover a meal");
            Assert.IsTrue(made.Where(r => r.Status == GuestRequestStatus.OverBudget).All(r => !r.Intended));
        }

        [Test]
        public void Settings_RejectNonsense()
        {
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, new GuestRosterSettings { Needs = null }));
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, new GuestRosterSettings { Needs = new GuestNeedsSettings { MinStartHunger = 0.5, MaxStartHunger = 0.2 } }));
            Assert.Throws<ArgumentException>(() => new GuestNeedsSettings { HungerPerHour = -1 }.Validate());
            Assert.Throws<ArgumentException>(() => new GuestNeedsSettings { SkiEffort = new[] { 1.0 } }.Validate());
            Assert.Throws<ArgumentException>(() => new GuestNeedsSettings { MealHunger = 0.0 }.Validate());
            Assert.Throws<ArgumentException>(() => new GuestNeedsSettings { MealDollars = -5 }.Validate());
            Assert.DoesNotThrow(() => new GuestNeedsSettings().Validate());
        }
    }
}
