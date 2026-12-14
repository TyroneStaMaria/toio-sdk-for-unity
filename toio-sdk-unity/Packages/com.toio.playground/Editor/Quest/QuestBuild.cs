using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

namespace toio.Playground.Editor
{
    // Only the explicit Quest commands change the host project's Android configuration.
    public static class QuestBuild
    {
        const BuildTargetGroup Android = BuildTargetGroup.Android;
        const string Output = "Builds/ToioPlayground.apk";

        [MenuItem("Tools/toio/Quest/Configure Android")]
        public static void Configure()
        {
            PlayerSettings.productName = "toio Playground";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.toio.research.playground");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.GameActivity;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });

            if (!EditorBuildSettings.TryGetConfigObject<XRGeneralSettingsPerBuildTarget>(
                    XRGeneralSettings.k_SettingsKey, out var settings))
            {
                if (!AssetDatabase.IsValidFolder("Assets/XR")) AssetDatabase.CreateFolder("Assets", "XR");
                settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(settings, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, settings, true);
            }
            if (!settings.HasManagerSettingsForBuildTarget(Android))
                settings.CreateDefaultManagerSettingsForBuildTarget(Android);
            var general = settings.SettingsForBuildTarget(Android);
            general.InitManagerOnStart = true;
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(settings);
            if (!XRPackageMetadataStore.AssignLoader(general.Manager, typeof(OpenXRLoader).FullName, Android))
                throw new BuildFailedException("OpenXR loader could not be assigned to Android.");

            FeatureHelpers.RefreshFeatures(Android);
            foreach (var id in new[] {
                "com.unity.openxr.feature.metaquest",
                "com.meta.openxr.feature.metaxr",
                "com.unity.openxr.feature.input.oculustouch",
                "com.unity.openxr.feature.input.metaquestplus"
            })
            {
                var feature = FeatureHelpers.GetFeatureWithIdForBuildTarget(Android, id);
                if (!feature) throw new BuildFailedException($"Missing Android OpenXR feature {id}.");
                feature.enabled = true;
                EditorUtility.SetDirty(feature);
            }

            var config = OVRProjectConfig.CachedProjectConfig;
            config.targetDeviceTypes = new() { OVRProjectConfig.DeviceType.Quest3, OVRProjectConfig.DeviceType.Quest3S };
            config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
            config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
            config.anchorSupport = OVRProjectConfig.AnchorSupport.Enabled;
            config.sceneSupport = OVRProjectConfig.FeatureSupport.Required;
            OVRProjectConfig.CommitProjectConfig(config);
            // Merge the XR settings into the SDK's existing Bluetooth manifest.
            OVRManifestPreprocessor.GenerateOrUpdateAndroidManifest(true);
            ConfigureGameActivity();
            AssetDatabase.SaveAssets();
            Debug.Log("Quest 3 / 3S configured. Use Tools > toio > Quest > Build APK.");
        }

        static void ConfigureGameActivity()
        {
            // Meta updates the activity class in the legacy BLE manifest. Unity's
            // GameActivity also needs its AppCompat theme and native entry library.
            const string path = "Assets/Plugins/Android/AndroidManifest.xml";
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var manifest = XDocument.Load(path);
            var activity = manifest.Descendants("activity").Single(node =>
                (string)node.Attribute(android + "name") == "com.unity3d.player.UnityPlayerGameActivity");
            activity.SetAttributeValue(android + "theme", "@style/BaseUnityGameActivityTheme");
            var library = activity.Elements("meta-data").FirstOrDefault(node =>
                (string)node.Attribute(android + "name") == "android.app.lib_name");
            if (library == null)
            {
                library = new XElement("meta-data", new XAttribute(android + "name", "android.app.lib_name"));
                activity.Add(library);
            }
            library.SetAttributeValue(android + "value", "game");
            manifest.Save(path);
            AssetDatabase.ImportAsset(path);
        }

        [MenuItem("Tools/toio/Quest/Build APK")]
        public static void Build()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                Debug.Log("Switching to Android. Choose Build APK again after the platform switch.");
                EditorUserBuildSettings.SwitchActiveBuildTargetAsync(Android, BuildTarget.Android);
                return;
            }
            var active = SceneManager.GetActiveScene();
            bool useActive = active.IsValid() && active.isLoaded && System.Array.Exists(active.GetRootGameObjects(),
                root => root.GetComponentInChildren<ToioMRSetup>(true));
            if (useActive && active.isDirty && !Application.isBatchMode &&
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string scenePath = useActive ? active.path : PlaygroundSetup.ScenePath;
            if (!File.Exists(scenePath))
                throw new BuildFailedException("Save the playground scene or create one from Tools > toio > Setup.");

            Debug.Log($"Building {scenePath} for Quest");
            Configure();
            Directory.CreateDirectory("Builds");
            EditorUserBuildSettings.buildAppBundle = false;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { scenePath },
                target = BuildTarget.Android,
                locationPathName = Output
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Quest build " + report.summary.result);
            Debug.Log($"Built {Path.GetFullPath(Output)}");
        }
    }
}
