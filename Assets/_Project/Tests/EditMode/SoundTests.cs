using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Editor.Setup;
using ChairliftCo.Editor.Title;
using ChairliftCo.Runtime.Audio;
using ChairliftCo.Runtime.Interface;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// The music and the sounds (14.6): every file is in the game and kept for what it is for, and of all that is asked for, that is heard which
    /// should be. How it sounds is for people to judge.
    /// </summary>
    public class SoundTests
    {
        static SoundBank Bank => AssetDatabase.LoadAssetAtPath<SoundBank>(SoundSetup.BankPath);
        static IEnumerable<T> All<T>() => Enum.GetValues(typeof(T)).Cast<T>();
        static AudioImporterSampleSettings Kept(AudioClip clip) => ((AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip))).defaultSampleSettings;

        // ---- The files ----

        [Test]
        public void EveryCueHasItsSound_EveryMoodItsMusic_AndNoFileIsLeftOver()
        {
            Assert.IsNotNull(Bank, "made by the scene setup");
            foreach (var cue in All<Cue>()) Assert.Greater(Bank.Of(cue).Count, 0, cue + " has no sound");
            foreach (var mood in All<Mood>()) Assert.Greater(Bank.Of(mood).Count, 0, mood + " has no music");
            var used = All<Cue>().SelectMany(c => Bank.Of(c)).Concat(All<Mood>().SelectMany(m => Bank.Of(m))).Distinct().Select(AssetDatabase.GetAssetPath);
            var there = AssetDatabase.FindAssets("t:AudioClip", new[] { SoundSetup.Folder }).Select(AssetDatabase.GUIDToAssetPath);
            CollectionAssert.AreEquivalent(there, used);
        }

        [Test]
        public void Music_ComesFromTheDisk_AndTheSoundsAreReadyInMemory()
        {
            foreach (var piece in All<Mood>().SelectMany(m => Bank.Of(m)).Distinct())
            {
                Assert.AreEqual(AudioClipLoadType.Streaming, Kept(piece).loadType, piece.name);
                Assert.That(piece.length, Is.InRange(90f, 240f), piece.name + ": long enough not to come round all the time");
                Assert.AreEqual(2, piece.channels, piece.name);
            }

            foreach (var cue in All<Cue>())
            foreach (var clip in Bank.Of(cue))
            {
                Assert.AreEqual((AudioClipLoadType.DecompressOnLoad, true), (Kept(clip).loadType, Kept(clip).preloadAudioData), clip.name);
                Assert.LessOrEqual(clip.length, Cues.IsTune(cue) ? 6f : 2.2f, clip.name);
            }
        }

        [Test]
        public void TheSetup_RunAgain_LeavesTheBankAlone()
        {
            var result = new BootstrapSetupResult();
            var bank = SoundSetup.EnsureBank(result);
            Assert.AreSame(Bank, bank);
            Assert.IsFalse(result.Changed || EditorUtility.IsDirty(bank));
        }

        [TestCase(TitleSceneSetup.ScenePath)]
        [TestCase(BootstrapSceneSetup.StarterScenePath)]
        [TestCase(BootstrapSceneSetup.DemoScenePath)]
        [TestCase(BootstrapSceneSetup.DefaultScenePath)]
        public void EveryScene_PlaysItsSoundsOnOneObject(string path)
        {
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                T[] In<T>() where T : Component => scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();
                var sound = In<GameSound>().Single();
                Assert.AreSame(Bank, sound.Bank);
                Assert.AreEqual(1, In<AudioListener>().Length, "somebody listens");
                Assert.AreSame(sound, path == TitleSceneSetup.ScenePath ? In<TitleScreen>().Single().Sound : In<ResortUi>().Single().Sound);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        // ---- The cues ----

        [Test]
        public void OfAllThatIsAskedForInOneMoment_OnlyTheWeightiestIsHeard()
        {
            var choice = new CueChoice();
            Cue? At(double now, params Cue[] asked)
            {
                foreach (var cue in asked) choice.Ask(cue);
                return choice.Next(now, out _);
            }

            Assert.IsNull(At(1.0), "nothing was asked for");
            Assert.AreEqual(Cue.BuildLift, At(1.0, Cue.Click, Cue.BuildLift, Cue.Undo, Cue.Good), "a new lift is one sound");
            Assert.IsNull(At(1.02, Cue.Undo), "what trails a frame behind belongs to it");
            Assert.AreEqual(Cue.Undo, At(1.2, Cue.Undo), "later it is something else");
            Assert.AreEqual(Cue.Open, At(1.22, Cue.Open), "what weighs more comes through");
            Assert.IsNull(At(5.0), "and nothing is left over");
        }

        [Test]
        public void AButtonHeldDown_Ticks_DaysThatFlyByAreNotAllRungIn_AndNewsDoNotTalkIntoATune()
        {
            var choice = new CueChoice();
            int ticks = 0;
            for (int frame = 0; frame < 60; frame++)
            {
                choice.Ask(Cue.StepUp);
                if (choice.Next(frame / 60.0, out _) != null) ticks++;
            }

            Assert.That(ticks, Is.InRange(9, 15), "in a second");

            void Ask(params Cue[] cues) => Array.ForEach(cues, c => choice.Ask(c));
            Ask(Cue.Morning, Cue.Info);
            Assert.AreEqual(Cue.Morning, choice.Next(10.0, out _));
            Ask(Cue.Morning, Cue.Info);
            Assert.AreEqual(Cue.Info, choice.Next(13.0, out _), "the next morning is too soon, and lets the message through");
            Ask(Cue.Morning);
            Assert.AreEqual(Cue.Morning, choice.Next(20.1, out _));

            choice.Hush(30.0);
            Ask(Cue.Alert);
            Assert.IsNull(choice.Next(29.0, out _));
            Ask(Cue.Denied);
            Assert.AreEqual(Cue.Denied, choice.Next(29.5, out _), "the player is always answered");
            Ask(Cue.Alert);
            Assert.AreEqual(Cue.Alert, choice.Next(30.0, out _));
        }

        [Test]
        public void ATrail_IsDrawnUpTheFiveNotes()
        {
            Assert.AreEqual(1f, Cues.Pitch(0));
            var notes = Enumerable.Range(1, 60).Select(i => Mathf.RoundToInt(12f * Mathf.Log(Cues.Pitch(i), 2f))).ToArray();
            CollectionAssert.AreEqual(new[] { -4, -2, 0, 3, 5, 8, 10, 12 }, notes.Take(8), "F G A C D F G A");
            for (int i = 1; i < notes.Length; i++) Assert.AreNotEqual(notes[i - 1], notes[i], "note " + (i + 1));
            Assert.IsTrue(notes.Skip(8).All(n => n >= 5 && n <= 12), "a long one stays at the top");
        }

        [Test]
        public void FileNames_LeadToTheirCues()
        {
            Assert.AreEqual(Cue.Click, Cues.Of("Click2"));
            Assert.AreEqual(Cue.Speed2, Cues.Of("Speed2"));
            Assert.AreEqual(Cue.Start, Cues.Of("Start"));
            foreach (string nothing in new[] { "Speed", "3", "Clack1", "" }) Assert.IsNull(Cues.Of(nothing), nothing);
        }

        // ---- The music ----

        const float Tick = 0.1f;

        static MusicProgram Program(int seed) => new MusicProgram(Bank.Of, new System.Random(seed));

        static AudioClip Run(MusicProgram program, float seconds, Mood? mood)
        {
            for (int i = 0; i < Mathf.RoundToInt(seconds / Tick); i++) program.Step(Tick, mood);
            return program.Piece;
        }

        [Test]
        public void Pieces_AreHeardOut_WithSomeQuietBetweenThem_AndAllHaveTheirTurn()
        {
            for (int seed = 1; seed <= 5; seed++)
            {
                var program = Program(seed);
                var heard = new List<AudioClip>();
                float quiet = 0f;
                for (int i = 0; i < 90 * 600; i++) // ninety minutes
                {
                    var before = program.Piece;
                    float at = program.At;
                    program.Step(Tick, Mood.Day);
                    if (program.Piece == null) quiet += Tick;
                    else Assert.AreEqual(1f, program.Level, "nothing fades while the mood stays");
                    if (before != null && program.Piece == null) Assert.GreaterOrEqual(at + 2f * Tick, before.length, before.name + " was cut off");
                    if (before != null || program.Piece == null) continue;
                    if (heard.Count > 0) Assert.That(quiet, Is.InRange(MusicProgram.LeastRest - 2f * Tick, MusicProgram.MostRest + 2f * Tick));
                    heard.Add(program.Piece);
                    quiet = 0f;
                }

                var pieces = Bank.Of(Mood.Day).Concat(Bank.Of(Mood.Planning)).ToArray();
                int all = pieces.Length;
                CollectionAssert.AreEquivalent(pieces, heard.Distinct());
                CollectionAssert.Contains(Bank.Of(Mood.Day), heard[0], "a day begins with a piece of its own");
                for (int i = 0; i < heard.Count; i++) CollectionAssert.DoesNotContain(heard.Skip(i + 1).Take(all / 2 - 1), heard[i], "too soon again");
                TestContext.WriteLine(seed + ": " + string.Join(", ", heard.Select(p => p.name)));
            }
        }

        [Test]
        public void Music_GoesWithTheMood_ButIsNotTornByAQuickDay_AndIsSilentBehindTheCurtain()
        {
            const float Change = MusicProgram.Settled + MusicProgram.FadeSeconds + MusicProgram.ShortRest + 1f;
            var program = Program(7);
            Assert.IsNull(Run(program, 30f, null), "no mood, no music");
            var plans = Run(program, MusicProgram.FirstRest + 4f, Mood.Planning);
            CollectionAssert.Contains(Bank.Of(Mood.Planning), plans);
            Assert.AreSame(plans, Run(program, 30f, Mood.Day), "it has only just begun");
            Assert.AreEqual(1f, program.Level);
            var day = Run(program, MusicProgram.Least - 30f + MusicProgram.FadeSeconds + MusicProgram.ShortRest + 1f, Mood.Day);
            Assert.AreNotSame(plans, day);
            CollectionAssert.Contains(Bank.Of(Mood.Day), day);

            Run(program, MusicProgram.Least, Mood.Day);
            for (int i = 0; i < 10; i++)
            {
                Run(program, 0.5f * MusicProgram.Settled, Mood.Night);
                Run(program, 0.5f * MusicProgram.Settled, Mood.Day);
            }

            Assert.AreEqual((day, 1f), (program.Piece, program.Level), "a mood that does not last changes nothing");
            var night = Run(program, Change, Mood.Night);
            CollectionAssert.Contains(Bank.Of(Mood.Night), night);

            var evening = Run(program, MusicProgram.Least + Change, Mood.Planning);
            program.Turn();
            CollectionAssert.Contains(Bank.Of(Mood.Planning), evening);
            CollectionAssert.Contains(Bank.Of(Mood.Day), Run(program, Change, Mood.Day), "the player opens the day: that is heard at once");

            Assert.IsNull(Run(program, MusicProgram.QuickFadeSeconds + 2f * Tick, null), "the curtain has closed");
            Assert.IsNull(Run(program, 60f, null));
            CollectionAssert.Contains(Bank.Of(Mood.Title), Run(program, MusicProgram.ShortRest + 1f, Mood.Title));
        }

        // ---- The volumes ----

        [Test]
        public void Volumes_AreKept_StayWithinTheirEnds_AndGoBackToTheUsual()
        {
            string[] keys = { "sound.all", "sound.music", "sound.effects" };
            var before = keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k) : (int?)null);
            foreach (string key in keys) PlayerPrefs.DeleteKey(key);
            var sound = new GameObject("Sound").AddComponent<GameSound>();
            try
            {
                var options = new SoundOptions(sound);
                Assert.AreEqual((100, SoundOptions.UsualMusic, SoundOptions.UsualCues), (options.All, options.Music, options.Cues));
                Assert.AreEqual(SoundOptions.UsualMusic / 100f, sound.MusicVolume, 1e-6f);
                options.All = 50;
                options.Music += 500;
                options.Cues = -20;
                Assert.AreEqual((50, 100, 0), (options.All, options.Music, options.Cues));
                Assert.AreEqual((0.5f, 0f), (sound.MusicVolume, sound.CueVolume), "all of it counts for both");
                Assert.AreEqual((50, 100, 0), (new SoundOptions(null).All, new SoundOptions(null).Music, new SoundOptions(null).Cues), "the next start knows");
                options.Reset();
                Assert.AreEqual((SoundOptions.UsualMusic / 100f, SoundOptions.UsualCues / 100f), (sound.MusicVolume, sound.CueVolume));
            }
            finally
            {
                Object.DestroyImmediate(sound.gameObject);
                foreach (var pair in before)
                    if (pair.Value.HasValue) PlayerPrefs.SetInt(pair.Key, pair.Value.Value);
                    else PlayerPrefs.DeleteKey(pair.Key);
            }
        }
    }
}
