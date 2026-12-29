using System;
using System.Globalization;
using System.Reflection;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Where two saved states differ first (M12): exact to the last bit of every number.</summary>
    public static class StateDiff
    {
        /// <summary>"World.Guests[3].Needs.Hunger: 0.25 and 0.3", or null when they are the same.</summary>
        public static string First(object a, object b, string at = "")
        {
            if (a == null || b == null) return a == b ? null : at + ": " + Told(a) + " and " + Told(b);
            var type = a.GetType();
            if (type != b.GetType()) return at + ": a " + type.Name + " and a " + b.GetType().Name;
            if (type.IsPrimitive || type.IsEnum || a is string || a is DateTime) return a.Equals(b) ? null : at + ": " + Told(a) + " and " + Told(b);
            if (a is Array x)
            {
                var y = (Array)b;
                for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
                {
                    string inside = First(x.GetValue(i), y.GetValue(i), at + "[" + i + "]");
                    if (inside != null) return inside;
                }

                return x.Length == y.Length ? null : at + ": " + x.Length + " and " + y.Length + " of them";
            }

            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                string inside = First(field.GetValue(a), field.GetValue(b), at.Length > 0 ? at + "." + field.Name : field.Name);
                if (inside != null) return inside;
            }

            return null;
        }

        static string Told(object value) => value switch
        {
            null => "nothing",
            double d => d.ToString("R", CultureInfo.InvariantCulture),
            float f => f.ToString("R", CultureInfo.InvariantCulture),
            _ when value.GetType().IsPrimitive || value is string || value is Enum => Convert.ToString(value, CultureInfo.InvariantCulture),
            _ => value.GetType().Name,
        };
    }
}
