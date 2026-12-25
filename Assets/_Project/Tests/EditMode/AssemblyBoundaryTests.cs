using System;
using System.IO;
using System.Linq;
using ChairliftCo.Core;
using ChairliftCo.Runtime;
using NUnit.Framework;
using UnityEditor.Compilation;
using CompilationAssembly = UnityEditor.Compilation.Assembly;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 0.2 guard: player assemblies must never reference editor code,
    /// and the simulation core must stay free of Unity entirely.
    /// </summary>
    public class AssemblyBoundaryTests
    {
        static readonly string[] PlayerAssemblies = { CoreAssembly.Name, RuntimeAssembly.Name };
        static readonly string[] EditorOnlyAssemblies = { "ChairliftCo.Editor", "ChairliftCo.Tests.EditMode", "ChairliftCo.Tests.PlayMode" };

        static CompilationAssembly[] PlayerBuildAssemblies() =>
            CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies);

        static CompilationAssembly FindPlayerAssembly(string name)
        {
            var assembly = PlayerBuildAssemblies().FirstOrDefault(a => a.name == name);
            Assert.IsNotNull(assembly, $"{name} should be compiled into player builds.");
            return assembly;
        }

        static bool IsUnityDll(string path, string prefix) =>
            Path.GetFileName(path).StartsWith(prefix, StringComparison.Ordinal);

        [TestCaseSource(nameof(PlayerAssemblies))]
        public void PlayerAssembly_HasNoEditorReferences(string name)
        {
            var assembly = FindPlayerAssembly(name);

            Assert.IsFalse(assembly.flags.HasFlag(AssemblyFlags.EditorAssembly),
                $"{name} must not be an editor assembly.");

            var editorAssemblyRefs = assembly.assemblyReferences
                .Where(r => r.flags.HasFlag(AssemblyFlags.EditorAssembly) || r.name.StartsWith("UnityEditor", StringComparison.Ordinal))
                .Select(r => r.name)
                .ToArray();
            CollectionAssert.IsEmpty(editorAssemblyRefs, $"{name} references editor assemblies.");

            var editorDlls = assembly.compiledAssemblyReferences
                .Where(p => IsUnityDll(p, "UnityEditor"))
                .Select(Path.GetFileName)
                .ToArray();
            CollectionAssert.IsEmpty(editorDlls, $"{name} references UnityEditor DLLs.");
        }

        // The editor compiles player assemblies with UnityEditor available, so code that
        // uses it outside #if UNITY_EDITOR still compiles here and only breaks the player
        // build. The compiled IL records that usage, so inspect it directly.
        static readonly Type[] PlayerMarkerTypes = { typeof(CoreAssembly), typeof(RuntimeAssembly) };

        [TestCaseSource(nameof(PlayerMarkerTypes))]
        public void PlayerAssembly_CompiledILHasNoEditorReferences(Type marker)
        {
            var editorRefs = marker.Assembly.GetReferencedAssemblies()
                .Select(r => r.Name)
                .Where(n => n.StartsWith("UnityEditor", StringComparison.Ordinal) || EditorOnlyAssemblies.Contains(n))
                .ToArray();
            CollectionAssert.IsEmpty(editorRefs,
                $"{marker.Assembly.GetName().Name} uses editor code outside #if UNITY_EDITOR.");
        }

        [TestCaseSource(nameof(EditorOnlyAssemblies))]
        public void EditorOnlyAssembly_IsExcludedFromPlayer(string name)
        {
            Assert.IsFalse(PlayerBuildAssemblies().Any(a => a.name == name),
                $"{name} must not be compiled into player builds.");
        }

        [Test]
        public void Core_DoesNotReferenceUnity()
        {
            var assembly = FindPlayerAssembly(CoreAssembly.Name);

            CollectionAssert.IsEmpty(assembly.assemblyReferences.Select(r => r.name).ToArray(),
                "Core must not depend on other project assemblies.");

            var unityDlls = assembly.compiledAssemblyReferences
                .Where(p => IsUnityDll(p, "UnityEngine") || IsUnityDll(p, "UnityEditor"))
                .Select(Path.GetFileName)
                .ToArray();
            CollectionAssert.IsEmpty(unityDlls, "Core must compile without Unity references.");
        }

        [Test]
        public void CompiledCore_HasNoUnityReferencesInIL()
        {
            var unityRefs = typeof(CoreAssembly).Assembly.GetReferencedAssemblies()
                .Select(r => r.Name)
                .Where(n => n.StartsWith("UnityEngine", StringComparison.Ordinal) || n.StartsWith("UnityEditor", StringComparison.Ordinal))
                .ToArray();
            CollectionAssert.IsEmpty(unityRefs);
        }

        [Test]
        public void Runtime_CanReachCore()
        {
            Assert.AreEqual(CoreAssembly.Name, RuntimeAssembly.CoreName);
        }
    }
}
