using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Trails;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// What a guest is thinking, in its own words: picked from what it is doing and what bothers it. Only words; the figures behind
    /// them are on the same card. The same guest in the same situation always thinks the same.
    /// </summary>
    public static class Thoughts
    {
        public static string Of(Guest guest, UiContext ui)
        {
            var needs = guest.Needs;
            var mood = guest.Satisfaction;
            bool beginner = guest.Skill == GuestSkill.Beginner, expert = guest.Skill == GuestSkill.Expert, board = guest.Equipment == GuestEquipment.Snowboard;
            if (guest.State == GuestState.Expected) return Pick(guest, T("Packing the car. Snow tires, check. Snacks, double check."), T("Five more minutes of sleep. Then mountain."), T("Where did I leave my goggles?"));
            if (guest.State == GuestState.Departed)
                return mood.Score >= 75.0 ? Pick(guest, T("What a day. Same time next week?"), T("My legs hurt. My heart is full."), T("I'm telling everyone about this place."))
                    : mood.Score >= 50.0 ? Pick(guest, T("Not bad. Not great. Not bad."), T("Nice snow. Next time I bring sandwiches."))
                    : Pick(guest, T("I won't be back in a hurry."), T("I've had more fun scraping the windshield."));
            if (guest.State == GuestState.InService)
            {
                var eating = ui.Traffic.EatingAt(guest.Id);
                if (eating != null)
                    return eating.IsSeated(guest.Id) ? Pick(guest, T("Everything tastes better at this altitude."), T("Soup. Glorious soup."), T("One more hot chocolate, then back out."))
                        : Pick(guest, T("It smells wonderful. How long is this line?"), T("If they are out of fries, I'll cry."));
                if (ui.Buildings.TicketWindows.InLineAt(guest.Id) != null) return Pick(guest, T("One ticket to happiness, please."), T("Tickets first, then snow!"), T("Can this line go any slower?"));
                if (ui.Buildings.Rentals.InLineAt(guest.Id) != null) return Pick(guest, T("Were ski boots ever comfortable?"), board ? T("Goofy or regular? Is that a trick question?") : T("Do these come in a size that fits?"), T("Red ones go faster, right?"));
            }

            if (ui.Traffic.LeavingReason(guest.Id) != null) return mood.Score >= 60.0 ? Pick(guest, T("That's enough for one day. Home, sofa, bliss."), T("Last run done. Best run done.")) : Pick(guest, T("I'm going home."), T("That's it. Where did we park?"));
            if (needs.Hungry) return Pick(guest, T("My stomach is louder than the snow groomers."), T("Is there food on this mountain?"), T("I could eat a snowman."));
            if (needs.Tired) return Pick(guest, T("My legs are made of jelly."), T("One more run. Or a nap. Definitely a nap."), T("Is there anywhere to sit down up here?"));
            if (mood.Score < 50.0 && mood.MainDeduction.HasValue)
                switch (mood.MainDeduction.Value)
                {
                    case SatisfactionDriver.Waits:
                    case SatisfactionDriver.Impatience: return Pick(guest, T("I came to ski, not to stand."), T("I've seen glaciers move faster than this line."));
                    case SatisfactionDriver.ForcedRuns: return Pick(guest, T("That was much too steep for me!"), T("Who put a cliff there?"));
                    case SatisfactionDriver.Walks: return Pick(guest, T("Walking in ski boots is not a sport."), T("I paid to go downhill, not across."));
                    case SatisfactionDriver.OverBudget: return Pick(guest, T("For that price I expected golden snow."), T("My wallet is lighter than powder."));
                    case SatisfactionDriver.NoWayDown: return Pick(guest, T("Great view. Now how do I get down?"), T("Hello? Anybody? Which way is down?"));
                    case SatisfactionDriver.Service: return Pick(guest, T("Sold out? Really?"), T("Nobody has time for me here."));
                    default: return Pick(guest, T("This is not what the brochure promised."), T("I could be at home with a book."));
                }

            switch (guest.State)
            {
                case GuestState.Queueing: return Pick(guest, T("Nearly our turn. Poles in one hand!"), T("So that's where everybody is."), T("This run had better be worth the wait."));
                case GuestState.Riding:
                    return beginner ? Pick(guest, T("Is it normal to be this high up?"), T("Don't look down. Don't look down."), T("Tips up, they said. Which end is that?"))
                        : Pick(guest, T("Look at that view!"), T("Rest now, legs. You'll be needed."), T("I can see the parking lot from here."), T("Best seat on the mountain."));
                case GuestState.Skiing:
                    return beginner ? Pick(guest, board ? T("I'm standing! I'm actually standing!") : T("Pizza! Pizza! PIZZA!"), T("I'm doing it! Is anyone filming?"), T("Turning is easy. Stopping is a secret."))
                        : expert ? Pick(guest, T("Finally, something steep."), T("Fast is just slow with style."), board ? T("Edge to edge. Pure silk.") : T("Carving like on television."))
                        : Pick(guest, board ? T("Smooth. Very smooth.") : T("Carve left. Carve right. Repeat forever."), T("The snow is perfect today."), T("Wheeeee!"));
                case GuestState.Walking: return Pick(guest, T("Click, clack, click, clack. So graceful."), T("Fresh air! Heavy boots!"), T("A little walk never hurt anybody. Much."));
            }

            return Pick(guest, T("Smell that? Pine and sunscreen."), T("Today is going to be a good day."));
        }

        static string Pick(Guest guest, params string[] words)
        {
            unchecked
            {
                uint h = (uint)guest.Id * 2654435761u + (uint)guest.State * 40503u + (uint)guest.History.Descents * 97u;
                h ^= h >> 15;
                return words[h % (uint)words.Length];
            }
        }
    }
}
