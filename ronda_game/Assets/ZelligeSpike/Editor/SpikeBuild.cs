using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Zellige.Spike.EditorTools
{
    /// <summary>
    /// U-2 spike tools: builds the spike scene and spike-only APKs. Build Settings are never changed:
    /// every APK is built from an explicit scene list. The stripping level is set per build and
    /// restored in a finally block; link.xml is moved aside only for the diagnostic build and always
    /// moved back.
    /// </summary>
    public static class SpikeBuild
    {
        public const string ScenePath = "Assets/ZelligeSpike/Scenes/U2Spike.unity";
        public const string FixturesFolder = "Assets/ZelligeSpike/Fixtures";
        public const string LinkXml = "Assets/ZelligeSpike/link.xml";

        /// <summary>Creates or refreshes U2Spike.unity: a camera and one SpikeRunner holding every fixture.</summary>
        [MenuItem("Zellige/U2 Spike/Build or Refresh Spike Scene")]
        public static string BuildScene()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Leave Play Mode first.");
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = File.Exists(ScenePath)
                ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            foreach (var old in UnityEngine.Object.FindObjectsOfType<SpikeRunner>(true)) UnityEngine.Object.DestroyImmediate(old.gameObject);
            if (UnityEngine.Object.FindObjectOfType<Camera>() == null)
            {
                var cam = new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.03f, 0.07f, 0.17f);
                cam.tag = "MainCamera";
            }
            var runner = new GameObject("U2 Spike Runner").AddComponent<SpikeRunner>();
            var fixtures = AssetDatabase.FindAssets("t:TextAsset", new[] { FixturesFolder })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, StringComparer.Ordinal)
                .Select(AssetDatabase.LoadAssetAtPath<TextAsset>).ToArray();
            var so = new SerializedObject(runner);
            var prop = so.FindProperty("fixtures");
            prop.arraySize = fixtures.Length;
            for (int i = 0; i < fixtures.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = fixtures[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            return ScenePath + " (" + fixtures.Length + " fixtures)";
        }

        [MenuItem("Zellige/U2 Spike/Build APK — Development, Minimal stripping")]
        public static string BuildMinimal() => Build("U2Spike_dev_minimal", ManagedStrippingLevel.Minimal, development: true, withLinkXml: true);

        [MenuItem("Zellige/U2 Spike/Build APK — Development, Medium stripping")]
        public static string BuildMedium() => Build("U2Spike_dev_medium", ManagedStrippingLevel.Medium, development: true, withLinkXml: true);

        [MenuItem("Zellige/U2 Spike/Build APK — Development, Medium, WITHOUT link.xml (diagnostic)")]
        public static string BuildMediumNoLink() => Build("U2Spike_dev_medium_nolink", ManagedStrippingLevel.Medium, development: true, withLinkXml: false);

        [MenuItem("Zellige/U2 Spike/Build APK — Non-development (cleartext must be refused)")]
        public static string BuildNonDevelopment() => Build("U2Spike_nondev_minimal", ManagedStrippingLevel.Minimal, development: false, withLinkXml: true);

        public static string Build(string name, ManagedStrippingLevel stripping, bool development, bool withLinkXml)
        {
            var group = BuildTargetGroup.Android;
            var previousStripping = PlayerSettings.GetManagedStrippingLevel(group);
            string parked = Path.Combine("Temp", "u2spike", "link.xml.parked");
            bool movedLink = false;
            try
            {
                PlayerSettings.SetManagedStrippingLevel(group, stripping);
                if (!withLinkXml && File.Exists(LinkXml))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(parked));
                    File.Copy(LinkXml, parked, true);
                    File.Copy(LinkXml + ".meta", parked + ".meta", true);   // keep the GUID: restored byte for byte
                    AssetDatabase.DeleteAsset(LinkXml);
                    movedLink = true;
                }

                string output = Path.Combine("..", "Builds", name + ".apk");
                var options = new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    target = BuildTarget.Android,
                    targetGroup = group,
                    locationPathName = output,
                    options = development ? BuildOptions.Development : BuildOptions.None,
                };
                BuildReport report = BuildPipeline.BuildPlayer(options);
                var s = report.summary;
                return name + ": " + s.result + ", errors " + s.totalErrors + ", warnings " + s.totalWarnings + ", size " + s.totalSize + " bytes, " +
                       s.totalTime.TotalSeconds.ToString("F0") + " s, stripping " + stripping + ", development " + development + ", link.xml " + withLinkXml +
                       ", output " + Path.GetFullPath(output);
            }
            finally
            {
                PlayerSettings.SetManagedStrippingLevel(group, previousStripping);
                if (movedLink)
                {
                    File.Copy(parked, LinkXml, true);
                    File.Copy(parked + ".meta", LinkXml + ".meta", true);
                    AssetDatabase.ImportAsset(LinkXml);
                }
                AssetDatabase.SaveAssets();
            }
        }
    }
}
