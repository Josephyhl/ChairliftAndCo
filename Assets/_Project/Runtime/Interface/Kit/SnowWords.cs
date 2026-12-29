using System.Collections.Generic;
using ChairliftCo.Runtime.Simulation;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>What there is to say about the snow (M10).</summary>
    public static class SnowWords
    {
        /// <summary>"12 cm of snow fell, the snow guns made 850 m³ and 2 trails were groomed."</summary>
        public static string Night(ResortBusiness business)
        {
            var night = business.Operations.Night;
            var parts = new List<string>();
            if (night.SnowfallCm >= 0.5) parts.Add(Kit.Number(night.SnowfallCm) + " cm of snow fell");
            if (night.CubicMeters >= 0.5) parts.Add("the snow guns made " + Kit.Number(night.CubicMeters) + " m³");
            if (night.Groomed.Count > 0) parts.Add(Kit.Count(night.Groomed.Count, "trail was", "trails were") + " groomed");
            if (parts.Count == 0) return "A quiet night.";
            string text = parts[0];
            for (int i = 1; i < parts.Count; i++) text += (i + 1 < parts.Count ? ", " : " and ") + parts[i];
            return Words.Sentence(text) + ".";
        }
    }
}
