using System;
using ChairliftCo.Editor.Setup;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace ChairliftCo.Editor.Release
{
    /// <summary>Builds the player that measures itself (Step 13.1), for <c>tools/benchmark.sh</c>. Its code is compiled only with the define given here, so no release has it.</summary>
    public static class BenchmarkBuild
    {
        public const string Define = "CHAIRLIFT_BENCHMARK";

        public static void MacOS()
        {
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, ReleaseBuild.OutputArgument) + 1;
            if (at == 0 || at == args.Length) throw new BuildFailedException(ReleaseBuild.OutputArgument + " <path> is missing.");
            bool timed = PlayerSettings.enableFrameTimingStats;
            PlayerSettings.enableFrameTimingStats = true; // what each thread and the graphics card need, whatever the screen's own pace
            BuildReport report;
            try
            {
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { BootstrapSceneSetup.DefaultScenePath, BootstrapSceneSetup.DemoScenePath },
                    locationPathName = args[at],
                    target = BuildTarget.StandaloneOSX,
                    targetGroup = BuildTargetGroup.Standalone,
                    extraScriptingDefines = new[] { Define },
                });
            }
            finally
            {
                PlayerSettings.enableFrameTimingStats = timed;
            }

            if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException("The benchmark build ended as " + report.summary.result + ".");
        }
    }
}
