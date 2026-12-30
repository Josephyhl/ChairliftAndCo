using System;
using System.Collections.Generic;
using ChairliftCo.Core.Snow;
using ChairliftCo.Runtime.Simulation;
using static ChairliftCo.Core.Languages.Speech;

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
            if (trail.Care.Closed) notes.Say(NoteKind.Warning, T("You keep it closed."));
            if (!trail.HasSnowToOpen) notes.Say(trail.Care.Closed ? NoteKind.Info : NoteKind.Error, trail.Care.Closed
                ? T("It has {0}, and it needs {1} to open.", now, Kit.Number(mountain.LeastToOpenCm(trail)))
                : T("Closed: {0}, and it needs {1} to open.", now, Kit.Number(mountain.LeastToOpenCm(trail))));
            else if (trail.ThinnestCm < need.FairCm) notes.Say(NoteKind.Warning, T("Thin cover, {0}: guests mind until it has {1}.", now, Kit.Number(need.FairCm)));
            else if (trail.ThinnestCm < need.GoodCm) notes.Say(NoteKind.Info, T("Fair cover, {0}. From {1} on nobody minds.", now, Kit.Number(need.GoodCm)));
            else notes.Say(NoteKind.Good, T("Good cover, {0}.", now));
        }

        /// <summary>"11 cm at its thinnest"; a trail without enough snow never seems to have enough.</summary>
        public static string Thinnest(TrailSnow trail) => T("{0} cm at its thinnest", Kit.Number(trail.HasSnowToOpen ? trail.ThinnestCm : Math.Floor(trail.ThinnestCm)));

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
            ? (T("Let it open"), T("It opens by itself as soon as it has enough snow."))
            : (T("Keep it closed"), T("Until you say otherwise, whatever the snow. Whoever is on it skis down; its snow guns can work by day."));

        /// <summary>"12 cm of snow fell, the snow guns made 850 m³ and 2 trails were groomed."</summary>
        public static string Night(ResortBusiness business)
        {
            var night = business.Operations.Night;
            var parts = new List<string>();
            if (night.SnowfallCm >= 0.5) parts.Add(T("{0} cm of snow fell", Kit.Number(night.SnowfallCm)));
            if (night.CubicMeters >= 0.5) parts.Add(T("the snow guns made {0} m³", Kit.Number(night.CubicMeters)));
            if (night.Groomed.Count > 0) parts.Add(night.Groomed.Count == 1 ? T("{0} trail was groomed", 1) : T("{0} trails were groomed", night.Groomed.Count));
            if (parts.Count == 0) return T("A quiet night.");
            string text = parts[0];
            for (int i = 1; i < parts.Count; i++) text = i + 1 < parts.Count ? T("{0}, {1}", text, parts[i]) : T("{0} and {1}|sentences", text, parts[i]);
            return T("{0}.", Words.Sentence(text));
        }
    }
}
