using System.Collections.Generic;
using ChairliftCo.Core.Snow;
using ChairliftCo.Runtime.Simulation;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>What there is to say about the snow (M10).</summary>
    public static class SnowWords
    {
        /// <summary>Whether a trail is open, and what the depth of its thinnest stretch means.</summary>
        public static void Opening(Notes notes, TrailSnow trail)
        {
            var need = trail.Need;
            string now = Kit.Number(trail.ThinnestCm) + " cm at its thinnest";
            if (trail.Care.Closed) notes.Say(NoteKind.Warning, "You keep it closed.");
            if (!trail.HasSnowToOpen) notes.Say(trail.Care.Closed ? NoteKind.Info : NoteKind.Error, (trail.Care.Closed ? "It has " : "Closed: ") + now + ", and it needs " + Kit.Number(need.MinimumCm) + " to open.");
            else if (trail.ThinnestCm < need.FairCm) notes.Say(NoteKind.Warning, "Thin cover, " + now + ": guests mind until it has " + Kit.Number(need.FairCm) + ".");
            else if (trail.ThinnestCm < need.GoodCm) notes.Say(NoteKind.Info, "Fair cover, " + now + ". From " + Kit.Number(need.GoodCm) + " on nobody minds.");
            else notes.Say(NoteKind.Good, "Good cover, " + now + ".");
        }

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
