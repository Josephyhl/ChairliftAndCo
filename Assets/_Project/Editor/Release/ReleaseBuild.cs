using System;
using ChairliftCo.Editor.Setup;
using ChairliftCo.Editor.Title;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Inspection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ChairliftCo.Editor.Release
{
    /// <summary>
    /// Builds the game as players get it (D108): the title and the starter resort are its scenes, and the tools for development are left out.
    /// Called in batch mode by <c>tools/verify.sh build</c> and <c>build-windows</c>.
    /// </summary>
    public static class ReleaseBuild
    {
        /// <summary>The command-line argument before the path of the player to write.</summary>
        public const string OutputArgument = "-releaseOutput";

        public static void MacOS() => Build(BuildTarget.StandaloneOSX);

        public static void Windows() => Build(BuildTarget.StandaloneWindows64);

        static void Build(BuildTarget target)
        {
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, OutputArgument) + 1;
            if (at == 0 || at == args.Length) throw new BuildFailedException(OutputArgument + " <path> is missing.");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { TitleSceneSetup.ScenePath, BootstrapSceneSetup.StarterScenePath },
                locationPathName = args[at],
                target = target,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.CleanBuildCache, // no scene of an earlier development build
            });
            if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException("The build for " + target + " ended as " + report.summary.result + ".");
        }
    }

    /// <summary>Takes the readouts and marks for development out of the scenes of every player but a development build. The scenes themselves keep them.</summary>
    public sealed class ReleaseScene : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null) return; // Play Mode in the editor
            if ((report.summary.options & BuildOptions.Development) == 0) RemoveDeveloperTools(scene);
        }

        public static void RemoveDeveloperTools(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                Remove<BusinessPanel>(root);
                Remove<TerrainInspectionPanel>(root);
                Remove<TerrainPickingMode>(root);
            }
        }

        static void Remove<T>(GameObject root) where T : Component
        {
            foreach (var tool in root.GetComponentsInChildren<T>(true)) Object.DestroyImmediate(tool);
        }
    }
}
