using System;
using System.Collections.Generic;
using ChairliftCo.Core.Snow;
using ChairliftCo.Runtime.Simulation;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>What there is to say about the snow (M10).</summary>
    public static class SnowWords
    {
        /// <summary>Whether a trail is open, and what the depth of its thinnest stretch means.</summary>
        public static void Opening(Notes notes, MountainOperations mountain, TrailSnow trail)
        {
            var need = trail.Need;
            string now = Thinnest(trail);
            if (trail.Care.Closed) notes.Say(NoteKind.Warning, "You keep it closed.");
            if (!trail.HasSnowToOpen) notes.Say(trail.Care.Closed ? NoteKind.Info : NoteKind.Error, (trail.Care.Closed ? "It has " : "Closed: ") + now + ", and it needs " + Kit.Number(mountain.LeastToOpenCm(trail)) + " to open.");
            else if (trail.ThinnestCm < need.FairCm) notes.Say(NoteKind.Warning, "Thin cover, " + now + ": guests mind until it has " + Kit.Number(need.FairCm) + ".");
            else if (trail.ThinnestCm < need.GoodCm) notes.Say(NoteKind.Info, "Fair cover, " + now + ". From " + Kit.Number(need.GoodCm) + " on nobody minds.");
            else notes.Say(NoteKind.Good, "Good cover, " + now + ".");
        }

        /// <summary>"11 cm at its thinnest"; a trail without enough snow never seems to have enough.</summary>
        public static string Thinnest(TrailSnow trail) => Kit.Number(trail.HasSnowToOpen ? trail.ThinnestCm : Math.Floor(trail.ThinnestCm)) + " cm at its thinnest";

        /// <summary>Guns stand on the mountain and every one of them is switched off.</summary>
        public static bool GunsAreOff(MountainOperations mountain)
        {
            bool any = false;
            if (mountain == null) return false;
            foreach (var trail in mountain.Snow.Trails)
            {
                if (!trail.Care.HasGuns) continue;
                if (!trail.Care.GunsAreOff) return false;
                any = true;
            }

            return any;
        }

        /// <summary>The hint at the button that keeps a trail closed or lets it open.</summary>
        public static (string Title, string Text) Closing(TrailSnow trail) => trail != null && trail.Care.Closed
            ? ("Let it open", "It opens by itself as soon as it has enough snow.")
            : ("Keep it closed", "Until you say otherwise, whatever the snow. Whoever is on it skis down; its snow guns can work by day.");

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
