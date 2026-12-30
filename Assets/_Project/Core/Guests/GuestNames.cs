using ChairliftCo.Core.Languages;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Guests
{
    /// <summary>
    /// Names for guests, for the player to recognize them by (D96). Looks only: a name follows from the resort's seed and the
    /// guest's number, is drawn from no simulation stream and is never read by the simulation.
    /// </summary>
    public static class GuestNames
    {
        static readonly string[] First =
        {
            "Alma", "Anders", "Anouk", "Aoife", "Arlo", "Astrid", "Basil", "Bea", "Bruno", "Carmen", "Cleo", "Dalia", "Desmond", "Dot", "Edda", "Elio",
            "Emeka", "Enzo", "Faye", "Felix", "Fern", "Finn", "Freya", "Gus", "Hana", "Hugo", "Ida", "Imani", "Ines", "Iris", "Ivo", "Jonas",
            "June", "Kai", "Kiri", "Lars", "Lena", "Leo", "Lin", "Lotte", "Mabel", "Malik", "Mara", "Marlo", "Mei", "Milo", "Mina", "Nadia",
            "Nico", "Nils", "Noor", "Odette", "Olga", "Omar", "Otis", "Paz", "Pia", "Quinn", "Rafa", "Remy", "Rosa", "Rune", "Sami", "Saskia",
            "Selma", "Sven", "Tala", "Teo", "Tilda", "Uma", "Vera", "Viggo", "Wanda", "Wes", "Yara", "Yuki", "Zadie", "Zeno",
        };

        static readonly string[] Last =
        {
            "Alpine", "Avery", "Banks", "Bergen", "Birch", "Boulder", "Brook", "Carver", "Chill", "Cornice", "Drift", "Edge", "Falls", "Fell", "Flake",
            "Flurry", "Frost", "Glade", "Hale", "Hill", "Holt", "Icely", "Keel", "Knoll", "Lake", "Larch", "Lodge", "Lund", "Mogul", "Moss", "North",
            "Oakes", "Peaks", "Pine", "Plow", "Poole", "Powder", "Ridge", "Rime", "Rowe", "Shaw", "Slater", "Sleet", "Slope", "Snowden", "Spruce", "Steep",
            "Stone", "Summers", "Tarn", "Thaw", "Toboggan", "Vale", "Wax", "West", "Winters", "Wood",
        };

        public static string Of(int seed, int guestId)
        {
            unchecked
            {
                ulong h = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + (ulong)(uint)guestId * 0xC2B2AE3D27D4EB4FUL;
                h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
                h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
                h ^= h >> 31;
                int first = (int)(h % (ulong)First.Length), last = (int)((h >> 32) % (ulong)Last.Length);
                return IsChinese ? ChineseNames.First[first] + "·" + ChineseNames.Last[last] : First[first] + " " + Last[last];
            }
        }
    }
}
