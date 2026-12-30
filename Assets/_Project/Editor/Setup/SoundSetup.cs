using System;
using System.IO;
using System.Linq;
using ChairliftCo.Runtime.Audio;
using UnityEditor;
using UnityEngine;

namespace ChairliftCo.Editor.Setup
{
    /// <summary>
    /// Takes the music and the sounds that <c>tools/audio</c> has made into the game (Step 14.6): how Unity keeps them, and the bank they are found in.
    /// Repeatable; to be run again when a file was added or taken away.
    /// </summary>
    public static class SoundSetup
    {
        public const string Folder = "Assets/_Project/Audio", MusicFolder = Folder + "/Music", EffectsFolder = Folder + "/Effects", BankPath = Folder + "/SoundBank.asset";

        [MenuItem("Chairlift & Co./Setup/Create or Update Sound Bank", priority = 14)]
        static void FromMenu() => EnsureBank();

        /// <summary>The bank with every file there is, made or brought up to date.</summary>
        public static SoundBank EnsureBank(BootstrapSetupResult result = null)
        {
            // Music comes from the disk while it is played; the short sounds are ready in memory, or a click would be late.
            // So quiet a music is small at any quality: the best of it takes a tenth to a fifth more room than the middle.
            var effects = Clips(EffectsFolder, AudioClipLoadType.DecompressOnLoad, 0.7f);
            var bank = AssetDatabase.LoadAssetAtPath<SoundBank>(BankPath);
            bool isNew = bank == null;
            if (isNew) bank = ScriptableObject.CreateInstance<SoundBank>();
            bool changed = bank.Fill(mood => Clips(MusicFolder + "/" + mood, AudioClipLoadType.Streaming, 1f), effects);
            if (isNew) AssetDatabase.CreateAsset(bank, BankPath);
            else if (changed) EditorUtility.SetDirty(bank);
            if (!isNew && !changed) return bank;
            AssetDatabase.SaveAssetIfDirty(bank);
            if (isNew) result?.Created.Add(BankPath);
            return bank;
        }

        static AudioClip[] Clips(string folder, AudioClipLoadType load, float quality)
        {
            if (!AssetDatabase.IsValidFolder(folder)) return Array.Empty<AudioClip>();
            var paths = AssetDatabase.FindAssets("t:AudioClip", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(Path.GetFileName, StringComparer.Ordinal).ToArray();
            foreach (string path in paths) Import(path, load, quality);
            return paths.Select(AssetDatabase.LoadAssetAtPath<AudioClip>).ToArray();
        }

        static void Import(string path, AudioClipLoadType load, float quality)
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            var kept = importer.defaultSampleSettings;
            bool ready = load == AudioClipLoadType.DecompressOnLoad;
            if (kept.loadType == load && kept.compressionFormat == AudioCompressionFormat.Vorbis && Mathf.Approximately(kept.quality, quality) && kept.preloadAudioData == ready) return;
            kept.loadType = load;
            kept.compressionFormat = AudioCompressionFormat.Vorbis;
            kept.quality = quality;
            kept.preloadAudioData = ready;
            importer.defaultSampleSettings = kept;
            importer.SaveAndReimport();
        }
    }
}
