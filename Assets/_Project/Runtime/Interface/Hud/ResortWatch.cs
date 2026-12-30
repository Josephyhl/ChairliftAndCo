using System;
using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Overview;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Looks over the resort for what the player should know now (Step 11.8, D96). It only reads.</summary>
    public static class ResortWatch
    {
        /// <summary>A line longer than this is worth a warning, and this one an urgent one.</summary>
        public const double LongWaitSeconds = 480.0, VeryLongWaitSeconds = 1200.0;

        /// <summary>So many guests who left for the same reason are worth a warning.</summary>
        const int ManyLost = 5;

        /// <summary>A lift whose guests waited this long on average is remembered the next morning.</summary>
        const double LongMeanWaitSeconds = 300.0;

        public static double WaitOf(BuiltLift lift) => LiftWaits.Seconds(lift.Operation.Queue.Count, lift.Operation.SeatsPerChair, lift.Operation.IntervalSeconds);

        public static void Look(UiContext ui, List<Alert> found)
        {
            Money(ui, found);
            Mountain(ui, found);
            Weather(ui, found);
            Snow(ui, found);
            if (ui.Planning) Yesterday(ui, found);
            else
            {
                Services(ui, found);
                Guests(ui, found);
            }
        }

        static void Money(UiContext ui, List<Alert> found)
        {
            var business = ui.Business;
            if (ui.Funds.Unlimited) return;
            if (business.Bankrupt)
            {
                found.Add(new Alert("bankrupt", AlertLevel.Critical, "bank", "The resort is bankrupt", "Go on in the sandbox or start over from the menu.", AlertTarget.Money));
                return;
            }

            string warning = business.CashWarning();
            if (warning != null) found.Add(new Alert("cash", ui.Funds.BalanceCents < 0 ? AlertLevel.Critical : AlertLevel.Warning, "money", ui.Funds.BalanceCents < 0 ? "Out of cash" : "Cash is getting low", warning, AlertTarget.Money));
            if (business.GoalMetOnDay > 0 && business.GoalMetOnDay >= business.Day - 1) found.Add(new Alert("goal", AlertLevel.Good, "trophy", "Goal reached!", "The mountain is yours: play on as long as you like."));
        }

        static void Mountain(UiContext ui, List<Alert> found)
        {
            var lifts = ui.Lifts.Lifts.Lifts;
            var trails = ui.Trails.Network;
            if (lifts.Count == 0)
            {
                found.Add(new Alert("first-lift", AlertLevel.Info, "lift", "Build your first lift", "Put its lower station near the base and the upper one higher up.", AlertTarget.BuildLift));
                return;
            }

            bool anyRun = false;
            var closed = new List<BuiltLift>();
            foreach (var lift in lifts)
            {
                var op = lift.Operation;
                var loop = LiftLoops.Find(lift, trails, ui.Traffic.Graph);
                if (loop != null) anyRun = true;
                else if (trails.Count > 0) found.Add(new Alert("loop-" + lift.Id, AlertLevel.Warning, "trail", lift.Name + " has no run back down", "Draw a trail from its top station to its bottom one.", AlertTarget.Lift, lift.Id));
                if (ui.Planning)
                {
                    if (op.State != LiftState.Open) closed.Add(lift);
                    continue;
                }

                if (op.State == LiftState.Stopped)
                {
                    found.Add(new Alert("stopped-" + lift.Id, op.RidersAboard > 0 ? AlertLevel.Critical : AlertLevel.Warning, "pause", lift.Name + " is stopped",
                        op.RidersAboard > 0 ? Kit.Count(op.RidersAboard, "guest hangs", "guests hang") + " in the air." : null, AlertTarget.Lift, lift.Id));
                    continue;
                }

                double wait = WaitOf(lift);
                if (op.State == LiftState.Open && op.Queue.Count > 0 && wait >= LongWaitSeconds)
                    found.Add(new Alert("wait-" + lift.Id, wait >= VeryLongWaitSeconds ? AlertLevel.Critical : AlertLevel.Warning, "wait", "Long line at " + lift.Name,
                        Kit.Number(op.Queue.Count) + " guests wait " + Kit.Span(wait) + ". Another lift or a faster one would help.", AlertTarget.Lift, lift.Id));
            }

            if (closed.Count == 1) found.Add(new Alert("closed", AlertLevel.Info, "lift", closed[0].Name + (closed[0].Operation.State == LiftState.Stopped ? " is stopped" : " is closed"),
                closed[0].Operation.State == LiftState.Stopped ? "Let it go on before the day starts." : "Open it again before the day starts.", AlertTarget.Lift, closed[0].Id));
            else if (closed.Count > 1) found.Add(new Alert("closed", AlertLevel.Info, "lift", Kit.Number(closed.Count) + " lifts do not run", "Open them again before the day starts.", AlertTarget.Lifts));
            if (!anyRun && trails.Count == 0)
                found.Add(new Alert("first-trail", AlertLevel.Info, "trail", "Draw your first trail", "From the top of " + lifts[0].Name + " back down to its bottom station.", AlertTarget.BuildTrail));
        }

        /// <summary>What the weather closes, stops, slows down or brings (Step 9.8): ahead of the day while planning, as it is while the lifts run.</summary>
        static void Weather(UiContext ui, List<Alert> found)
        {
            var b = ui.Business;
            if (b.SeasonEnded != null) return;
            var weather = b.WeatherOn(b.Day);
            var impact = b.ImpactOn(b.Day);
            string gusts = "gusts of up to " + Kit.Number(weather.GustKmh) + " km/h";
            if (b.Preparing)
            {
                if (b.CanOpenSeason) found.Add(new Alert("ready", AlertLevel.Good, "sun", "Ready to open", "Open for the season whenever you like. With more snow the trails stay open longer.", AlertTarget.Season));
                return;
            }

            if (ui.Planning)
            {
                string shut = WindWords.Shut(ui);
                if (shut != null && !impact.Closed)
                {
                    found.Add(new Alert("no-trail", ui.Business.IsNight ? AlertLevel.Warning : AlertLevel.Critical, "snow", "No trail is open", "Without one the resort stays closed. Make snow, or look at what keeps them closed.", AlertTarget.Snow));
                    return;
                }

                if (shut != null)
                {
                    found.Add(new Alert("storm", AlertLevel.Critical, Words.IconOf(weather.Kind), "The weather closes the resort", shut + " today: no guests, no tickets, no lifts. Only the fixed costs are owed.", AlertTarget.Lifts));
                    return;
                }

                if (impact.PowderDay) found.Add(new Alert("powder", AlertLevel.Good, "snow", "Powder day!", Kit.Number(impact.PowderCm) + " cm fell yesterday: that draws " + WindWords.Effect(new WeatherImpact(WeatherClosure.None, 1.0, 1.0, 1.0, 1.0, impact.Powder, impact.PowderCm)).TrimStart('+') + " more guests."));
                var ahead = WindWords.Ahead(ui);
                var holds = ahead.FindAll(l => l.Wind.Worst == LiftWindState.Hold);
                if (holds.Count == 1)
                    found.Add(new Alert("wind-hold", AlertLevel.Warning, "wind", holds[0].Lift.Name + " will stand still", "Wind hold " + WindWords.Hours(ui, holds[0].Wind) + ": " + gusts + ", and it stops at " + Kit.Number(WindWords.LimitsOf(ui, holds[0].Lift.Preset).HoldKmh) + ".", AlertTarget.Lift, holds[0].Lift.Id));
                else if (holds.Count > 1)
                    found.Add(new Alert("wind-hold", AlertLevel.Warning, "wind", Kit.Number(holds.Count) + " lifts will stand still", "Wind hold in " + gusts + ".", AlertTarget.Lifts));
                else if (ahead.Count == 1)
                    found.Add(new Alert("wind-slow", AlertLevel.Info, "wind", ahead[0].Lift.Name + " will run slower", "Reduced speed " + WindWords.Hours(ui, ahead[0].Wind) + ": " + gusts + ".", AlertTarget.Lift, ahead[0].Lift.Id));
                else if (ahead.Count > 1)
                    found.Add(new Alert("wind-slow", AlertLevel.Info, "wind", Kit.Number(ahead.Count) + " lifts will run slower", "Reduced speed in " + gusts + ".", AlertTarget.Lifts));
                return;
            }

            if (ui.Traffic.Stage == OperatingStage.Closing) return;
            var held = new List<BuiltLift>();
            var slow = new List<BuiltLift>();
            foreach (var lift in ui.Lifts.Lifts.Lifts)
                if (lift.Operation.State == LiftState.WindHold) held.Add(lift);
                else if (lift.Operation.State == LiftState.Open && lift.Operation.Wind == LiftWindState.Reduced) slow.Add(lift);
            if (ui.Traffic.SuspendedForSnow)
                found.Add(new Alert("no-trail", AlertLevel.Critical, "snow", "Every trail is closed", "Nobody new is let in until one opens again.", AlertTarget.Snow));
            else if (ui.Traffic.AdmissionsSuspended)
                found.Add(new Alert("all-held", AlertLevel.Critical, "wind", "Every lift is on wind hold", "Nobody new is let in until one runs again.", held.Count == 1 ? AlertTarget.Lift : AlertTarget.Lifts, held.Count == 1 ? held[0].Id : 0));
            else if (held.Count == 1)
                found.Add(new Alert("held-" + held[0].Id, AlertLevel.Warning, "wind", held[0].Name + " is on wind hold", "Its guests go to other lifts. It runs again once the gusts stay below " + Kit.Number(WindWords.LimitsOf(ui, held[0].Preset).HoldKmh) + " km/h.", AlertTarget.Lift, held[0].Id));
            else if (held.Count > 1)
                found.Add(new Alert("held", AlertLevel.Warning, "wind", Kit.Number(held.Count) + " lifts are on wind hold", "Their guests go to the lifts that still run.", AlertTarget.Lifts));
            if (slow.Count == 1)
                found.Add(new Alert("slow-" + slow[0].Id, AlertLevel.Info, "wind", slow[0].Name + " runs slower", "The wind lets it carry " + Kit.Number(slow[0].Operation.RidersPerHourNow) + " guests an hour instead of " + Kit.Number(slow[0].Capacity.IdealRidersPerHour) + ".", AlertTarget.Lift, slow[0].Id));
            else if (slow.Count > 1)
                found.Add(new Alert("slow", AlertLevel.Info, "wind", Kit.Number(slow.Count) + " lifts run slower", "Reduced speed because of the wind.", AlertTarget.Lifts));
        }

        /// <summary>What the player can do for the snow (Step 10.11): trails too thin to open or thin enough to annoy, guns held back, snowcats short of time.</summary>
        static void Snow(UiContext ui, List<Alert> found)
        {
            var mountain = ui.Operations;
            if (mountain == null || ui.Business.SeasonEnded != null) return;
            var closed = new List<TrailSnow>();
            var thin = new List<TrailSnow>();
            var off = new List<TrailSnow>();
            bool open = false;
            foreach (var trail in mountain.Snow.Trails)
            {
                open |= trail.IsOpen;
                if (trail.Care.Closed) continue;
                if (trail.Care.GunsAreOff && trail.ThinnestCm < trail.Need.FairCm) off.Add(trail);
                if (!trail.HasSnowToOpen) closed.Add(trail);
                else if (trail.ThinnestCm < trail.Need.FairCm) thin.Add(trail);
            }

            string Lost(TrailSnow trail) => mountain.Night.Lost.Contains(trail.Trail.Id) ? "It has lost its snow since last evening: " : "";
            string Has(TrailSnow trail) => SnowWords.Thinnest(trail) + ", ";
            if (open && closed.Count == 1)
                found.Add(new Alert("snow-closed", AlertLevel.Warning, "snow", closed[0].Trail.Name + " is closed", Words.Sentence(Lost(closed[0]) + Has(closed[0]) + "and it needs " + Kit.Number(mountain.LeastToOpenCm(closed[0])) + "."), AlertTarget.Snow, SnowWindow.Overview));
            else if (open && closed.Count > 1)
                found.Add(new Alert("snow-closed", AlertLevel.Warning, "snow", Kit.Number(closed.Count) + " trails are closed", "They have too little snow to open.", AlertTarget.Snow, SnowWindow.Overview));
            if (thin.Count == 1)
                found.Add(new Alert("snow-thin", AlertLevel.Info, "snow", "Thin cover on " + thin[0].Trail.Name, Has(thin[0]) + "guests mind until it has " + Kit.Number(thin[0].Need.FairCm) + ".", AlertTarget.Snow, SnowWindow.Overview));
            else if (thin.Count > 1)
                found.Add(new Alert("snow-thin", AlertLevel.Info, "snow", "Thin cover on " + Kit.Number(thin.Count) + " trails", "Guests mind. More snow would help.", AlertTarget.Snow, SnowWindow.Overview));
            if (!ui.Planning) return;
            if (off.Count > 0)
                found.Add(new Alert("snow-off", AlertLevel.Info, "snowgun", "Snow guns are off", "On " + (off.Count == 1 ? off[0].Trail.Name : Kit.Number(off.Count) + " trails") + ". Choose how deep the snow should get, and they work as soon as it freezes.", AlertTarget.Snow, SnowWindow.Guns));
            var guns = SnowGunsPage.Ahead(ui);
            if (guns.Limit == SnowmakingLimit.Water)
                found.Add(new Alert("snow-water", AlertLevel.Warning, "water", "Too little water for the snow guns", "They will stand still part of the next 24 hours. A larger reservoir would help, or fewer trails at a time.", AlertTarget.Snow, SnowWindow.Water));
            else if (guns.Limit == SnowmakingLimit.Budget)
                found.Add(new Alert("snow-limit", AlertLevel.Info, "money", "The daily limit holds the snow guns back", "They could make more in the next 24 hours than " + Funds.Format(mountain.Snowmaking.DailyLimitDollars) + " pays for.", AlertTarget.Snow, SnowWindow.Guns));
            else if (guns.Limit == SnowmakingLimit.Cash)
                found.Add(new Alert("snow-cash", AlertLevel.Warning, "money", "No cash for the snow guns", "They never run on credit.", AlertTarget.Snow, SnowWindow.Guns));
            var grooming = mountain.GroomingAhead();
            if (grooming.LeftOver.Count > 0)
                found.Add(new Alert("snow-cats", AlertLevel.Info, "snowcat", "Too much for the snowcats", "They have no time next night for all of " + Kit.Count(grooming.LeftOver.Count, "trail") + ". Another snowcat would help.", AlertTarget.Snow, SnowWindow.Cats));
        }

        static (int Ticket, int Fitting, int Gear) Lost(IEnumerable<KeyValuePair<string, int>> reasons)
        {
            int ticket = 0, fitting = 0, gear = 0;
            foreach (var pair in reasons)
                if (pair.Key == "gave up waiting for a ticket") ticket = pair.Value;
                else if (pair.Key == "gave up waiting for rental gear") fitting = pair.Value;
                else if (pair.Key == "no rental sets left") gear = pair.Value;
            return (ticket, fitting, gear);
        }

        /// <summary>What the buildings that are open today have together, or while planning those that open next.</summary>
        static FacilityCapacity Capacity(UiContext ui)
        {
            var all = new FacilityCapacity();
            foreach (var site in ui.Buildings.Plan.Sites)
                if (ui.Planning ? site.OpensNext : site.IsOpen) all += ui.Buildings.CapacityOf(site);
            return all;
        }

        /// <summary>What the buildings that open next have of something that nobody used the day before, going by <paramref name="used"/> of each building.</summary>
        static int Spare(UiContext ui, Func<FacilityCapacity, int> has, Func<int, int?> used)
        {
            int spare = 0;
            foreach (var site in ui.Buildings.Plan.Sites)
                if (site.OpensNext) spare += Math.Max(0, has(ui.Buildings.CapacityOf(site)) - (used(site.Id) ?? 0));
            return spare;
        }

        /// <summary>Before the day opens: what went wrong the day before and can be put right now. It goes once enough was done about it.</summary>
        static void Yesterday(UiContext ui, List<Alert> found)
        {
            var day = ui.Business.LastDay;
            if (day == null) return;
            var tool = ui.Buildings;
            var (restaurants, windows, rentals, parking) = (tool.Restaurants, tool.TicketWindows, tool.Rentals, tool.Parking);
            var capacity = Capacity(ui);
            foreach (var r in restaurants.All)
            {
                if (r.LeftHungry < ManyLost) continue;
                bool soldOut = r.Sold >= r.Prepared;
                if (soldOut ? restaurants.OrderedEnough : capacity.Seats > restaurants.SeatsWhenGivenUp) continue;
                found.Add(new Alert("hungry-" + r.Site.Id, AlertLevel.Warning, "meal", Kit.Number(r.LeftHungry) + " guests stayed hungry",
                    soldOut ? r.Name + " was sold out yesterday. Prepare more meals." : "The line at " + r.Name + " was too long yesterday. Another restaurant or a larger one would help.", AlertTarget.Facility, r.Site.Id));
            }

            foreach (var lift in ui.Lifts.Lifts.Lifts)
            {
                var queue = lift.Operation.Queue;
                if (queue.TotalBoarded > 0 && queue.MeanWaitSeconds >= LongMeanWaitSeconds)
                    found.Add(new Alert("waited-" + lift.Id, AlertLevel.Warning, "wait", "Long lines at " + lift.Name, "Guests waited " + Kit.Span(queue.MeanWaitSeconds) + " on average yesterday. Another lift or a faster one would help.", AlertTarget.Lift, lift.Id));
            }

            var (ticket, fitting, gear) = Lost(day.Visitors.Lost);
            if (ticket >= ManyLost && capacity.TicketServers <= windows.ServersWhenGivenUp)
                found.Add(new Alert("lost-ticket", AlertLevel.Warning, "ticket", Kit.Number(ticket) + " guests got no ticket", "The lines were too long yesterday. Another ticket office would help.", AlertTarget.BuildBuilding));
            if (capacity.RentalCounters > rentals.CountersWhenGivenUp) fitting = 0;
            if (Spare(ui, c => c.RentalSets, id => rentals.Of(id)?.RentedToday) >= gear) gear = 0;
            if (fitting + gear >= ManyLost)
                found.Add(new Alert("lost-gear", AlertLevel.Warning, "rental", Kit.Number(fitting + gear) + " guests got no rental gear", gear >= fitting ? "Everything was rented yesterday. A rental shop would help." : "The lines were too long yesterday. A rental shop would help.", AlertTarget.BuildBuilding));
            if (parking.TurnedAwayFull >= ManyLost && Spare(ui, c => c.ParkingSpaces, id => parking.Of(id)?.ParkedToday) < parking.TurnedAwayFull)
                found.Add(new Alert("lost-parking", AlertLevel.Warning, "parking", Kit.Number(parking.TurnedAwayFull) + " guests found no parking", "They turned around yesterday. Another lot or a larger one would help.", AlertTarget.BuildBuilding));
        }

        static void Services(UiContext ui, List<Alert> found)
        {
            var tool = ui.Buildings;
            var (restaurants, windows, rentals, parking) = (tool.Restaurants, tool.TicketWindows, tool.Rentals, tool.Parking);
            var capacity = Capacity(ui);
            var (noTicket, noFitting, noGear) = Lost(ui.Traffic.Visitors().Lost);
            if (noTicket >= ManyLost && capacity.TicketServers <= windows.ServersWhenGivenUp)
                found.Add(new Alert("no-ticket", AlertLevel.Warning, "ticket", Kit.Number(noTicket) + " guests left without a ticket", "The lines were too long for them. Another ticket office would help.", AlertTarget.BuildBuilding));
            if (noFitting >= ManyLost && capacity.RentalCounters <= rentals.CountersWhenGivenUp)
                found.Add(new Alert("no-fitting", AlertLevel.Warning, "rental", Kit.Number(noFitting) + " guests gave up on rental gear", "The lines were too long for them. Another rental shop would help.", AlertTarget.BuildBuilding));
            foreach (var point in windows.Points)
                if (point.Queue.Waiting >= 12)
                    found.Add(new Alert("tickets-" + point.Site.Id, AlertLevel.Warning, "ticket", "Line for tickets at " + point.Name, Kit.Number(point.Queue.Waiting) + " guests wait. A ticket office or a larger one would help.", AlertTarget.Facility, point.Site.Id));
            foreach (var desk in rentals.Desks)
            {
                if (desk.Queue.Waiting >= 12)
                    found.Add(new Alert("rentals-" + desk.Site.Id, AlertLevel.Warning, "rental", "Line for rental gear at " + desk.Name, Kit.Number(desk.Queue.Waiting) + " guests wait to be fitted.", AlertTarget.Facility, desk.Site.Id));
                if (desk.IsOpen && desk.Sets > 0 && rentals.Available == 0) // with sets left at another desk nobody goes without
                    found.Add(new Alert("sets-" + desk.Site.Id, AlertLevel.Warning, "rental", desk.Name + " is out of gear", "All " + Kit.Number(desk.Sets) + " sets are rented" + (noGear > 0 ? "; " + Kit.Count(noGear, "guest") + " had to leave." : "."), AlertTarget.Facility, desk.Site.Id));
            }

            foreach (var r in restaurants.All)
            {
                if (!r.IsOpen) continue;
                if (r.Prepared > 0 && r.Left == 0 && !restaurants.OrderedEnough)
                    found.Add(new Alert("meals-" + r.Site.Id, AlertLevel.Warning, "meal", r.Name + " is sold out", "All " + Kit.Number(r.Prepared) + " meals are gone. Prepare more tomorrow.", AlertTarget.Facility, r.Site.Id));
                else if (r.Waiting >= 15)
                    found.Add(new Alert("seats-" + r.Site.Id, AlertLevel.Warning, "seat", "Line for lunch at " + r.Name, Kit.Number(r.Waiting) + " guests wait for a meal.", AlertTarget.Facility, r.Site.Id));
            }

            if (parking.TurnedAwayFull > 0 && !parking.HasSpace)
                found.Add(new Alert("parking", AlertLevel.Warning, "parking", "Parking is full", Kit.Count(parking.TurnedAwayFull, "guest", "guests") + " turned around today.", AlertTarget.Facility, parking.Lots.Count > 0 ? parking.Lots[0].Site.Id : 0));
        }

        static void Guests(UiContext ui, List<Alert> found)
        {
            var mood = Core.Guests.MoodSummary.Of(ui.Guests.Roster.Guests);
            if (mood.Guests >= 10 && mood.Unhappy >= Math.Max(5, mood.Guests / 8))
                found.Add(new Alert("unhappy", AlertLevel.Warning, "heart", Kit.Number(mood.Unhappy) + " guests are unhappy",
                    mood.Complaint.HasValue ? "Mostly because of " + Words.Complaint(mood.Complaint.Value) + "." : null, AlertTarget.Guest));
        }
    }
}
