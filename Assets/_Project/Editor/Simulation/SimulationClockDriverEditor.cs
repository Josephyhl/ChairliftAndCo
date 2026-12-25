using ChairliftCo.Runtime.Simulation;
using UnityEditor;
using UnityEngine;

namespace ChairliftCo.Editor.Simulation
{
    /// <summary>Shows read-only clock diagnostics under the driver's settings while in Play Mode.</summary>
    [CustomEditor(typeof(SimulationClockDriver))]
    public sealed class SimulationClockDriverEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Diagnostics (read-only)", EditorStyles.boldLabel);

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Enter Play Mode to see the running clock.", MessageType.None);
                return;
            }

            var driver = (SimulationClockDriver)target;
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.DoubleField("Simulation Time (s)", driver.SimulationTimeSeconds);
                EditorGUILayout.LongField("Tick Count", driver.TickCount);
                EditorGUILayout.DoubleField("Speed", driver.Speed);
                EditorGUILayout.Toggle("Paused", driver.IsPaused);
                EditorGUILayout.LongField("Backlog Ticks", driver.BacklogTicks);
            }
        }

        public override bool RequiresConstantRepaint() => Application.isPlaying;
    }
}
