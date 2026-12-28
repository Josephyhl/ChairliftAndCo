using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Trails;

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
            if (guest.State == GuestState.Expected) return Pick(guest, "Packing the car. Snow tires, check. Snacks, double check.", "Five more minutes of sleep. Then mountain.", "Where did I leave my goggles?");
            if (guest.State == GuestState.Departed)
                return mood.Score >= 75.0 ? Pick(guest, "What a day. Same time next week?", "My legs hurt. My heart is full.", "I'm telling everyone about this place.")
                    : mood.Score >= 50.0 ? Pick(guest, "Not bad. Not great. Not bad.", "Nice snow. Next time I bring sandwiches.")
                    : Pick(guest, "I won't be back in a hurry.", "I've had more fun scraping the windshield.");
            if (guest.State == GuestState.InService)
            {
                var eating = ui.Traffic.EatingAt(guest.Id);
                if (eating != null)
                    return eating.IsSeated(guest.Id) ? Pick(guest, "Everything tastes better at this altitude.", "Soup. Glorious soup.", "One more hot chocolate, then back out.")
                        : Pick(guest, "It smells wonderful. How long is this line?", "If they are out of fries, I'll cry.");
                if (ui.Buildings.TicketWindows.InLineAt(guest.Id) != null) return Pick(guest, "One ticket to happiness, please.", "Tickets first, then snow!", "Can this line go any slower?");
                if (ui.Buildings.Rentals.InLineAt(guest.Id) != null) return Pick(guest, "Were ski boots ever comfortable?", board ? "Goofy or regular? Is that a trick question?" : "Do these come in a size that fits?", "Red ones go faster, right?");
            }

            if (ui.Traffic.LeavingReason(guest.Id) != null) return mood.Score >= 60.0 ? Pick(guest, "That's enough for one day. Home, sofa, bliss.", "Last run done. Best run done.") : Pick(guest, "I'm going home.", "That's it. Where did we park?");
            if (needs.Hungry) return Pick(guest, "My stomach is louder than the snow groomers.", "Is there food on this mountain?", "I could eat a snowman.");
            if (needs.Tired) return Pick(guest, "My legs are made of jelly.", "One more run. Or a nap. Definitely a nap.", "Is there anywhere to sit down up here?");
            if (mood.Score < 50.0 && mood.MainDeduction.HasValue)
                switch (mood.MainDeduction.Value)
                {
                    case SatisfactionDriver.Waits:
                    case SatisfactionDriver.Impatience: return Pick(guest, "I came to ski, not to stand.", "I've seen glaciers move faster than this line.");
                    case SatisfactionDriver.ForcedRuns: return Pick(guest, "That was much too steep for me!", "Who put a cliff there?");
                    case SatisfactionDriver.Walks: return Pick(guest, "Walking in ski boots is not a sport.", "I paid to go downhill, not across.");
                    case SatisfactionDriver.OverBudget: return Pick(guest, "For that price I expected golden snow.", "My wallet is lighter than powder.");
                    case SatisfactionDriver.NoWayDown: return Pick(guest, "Great view. Now how do I get down?", "Hello? Anybody? Which way is down?");
                    case SatisfactionDriver.Service: return Pick(guest, "Sold out? Really?", "Nobody has time for me here.");
                    default: return Pick(guest, "This is not what the brochure promised.", "I could be at home with a book.");
                }

            switch (guest.State)
            {
                case GuestState.Queueing: return Pick(guest, "Nearly our turn. Poles in one hand!", "So that's where everybody is.", "This run had better be worth the wait.");
                case GuestState.Riding:
                    return beginner ? Pick(guest, "Is it normal to be this high up?", "Don't look down. Don't look down.", "Tips up, they said. Which end is that?")
                        : Pick(guest, "Look at that view!", "Rest now, legs. You'll be needed.", "I can see the parking lot from here.", "Best seat on the mountain.");
                case GuestState.Skiing:
                    return beginner ? Pick(guest, board ? "I'm standing! I'm actually standing!" : "Pizza! Pizza! PIZZA!", "I'm doing it! Is anyone filming?", "Turning is easy. Stopping is a secret.")
                        : expert ? Pick(guest, "Finally, something steep.", "Fast is just slow with style.", board ? "Edge to edge. Pure silk." : "Carving like on television.")
                        : Pick(guest, board ? "Smooth. Very smooth." : "Carve left. Carve right. Repeat forever.", "The snow is perfect today.", "Wheeeee!");
                case GuestState.Walking: return Pick(guest, "Click, clack, click, clack. So graceful.", "Fresh air! Heavy boots!", "A little walk never hurt anybody. Much.");
            }

            return Pick(guest, "Smell that? Pine and sunscreen.", "Today is going to be a good day.");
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
