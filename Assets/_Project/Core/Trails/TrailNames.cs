using System;
using System.Text;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Trails
{
    /// <summary>Rules for trail names the player types (Step 3.9).</summary>
    public static class TrailNames
    {
        public const int MaxLength = 32;

        /// <summary>Names offered for new trails, in order, skipping any in use.</summary>
        public static readonly string[] Suggestions =
        {
            "Timberline", "Fox Run", "Ridgeback", "Powder Lane", "Pine Glade", "Lookout",
            "Snowdrift", "Cedar Path", "Bluebird", "Hollow Run", "Eagle Way", "Summit Road",
            "Larch Chute", "Owl's Glen", "Quarry", "Windfall",
        };

        /// <summary>Trims the name and collapses runs of whitespace to one space.</summary>
        public static string Normalize(string name)
        {
            if (name == null) return "";
            var b = new StringBuilder(name.Length);
            bool space = false;
            foreach (char c in name.Trim())
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c))
                {
                    space = true;
                    continue;
                }

                if (space && b.Length > 0) b.Append(' ');
                space = false;
                b.Append(c);
            }

            return b.ToString();
        }

        /// <summary>Why a name (before normalizing) is unusable on its own, or null.</summary>
        public static string Problem(string name)
        {
            string n = Normalize(name);
            if (n.Length == 0) return T("the name is empty");
            if (n.Length > MaxLength) return T("the name is longer than {0} characters", MaxLength);
            return null;
        }

        public static bool Same(string a, string b) => string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);
    }
}
