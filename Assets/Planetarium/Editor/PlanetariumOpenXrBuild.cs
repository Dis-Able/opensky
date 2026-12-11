using System;
using System.Collections.Generic;
using System.Linq;
using ByteDance.PICO.XR;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

namespace Planetarium.Editor
{
    public sealed class PlanetariumOpenXrBuild : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        internal static void WithLoader(bool quest, Action build)
        {
            var manager = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android)?.AssignedSettings;
            var loader = AssetDatabase.LoadAssetAtPath<OpenXRLoader>("Assets/XR/Loaders/OpenXRLoader.asset");
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (!manager || !loader || !settings)
                throw new BuildFailedException("The Android OpenXR loader or settings are missing.");

            var touch = settings.GetFeature<OculusTouchControllerProfile>();
            var simple = settings.GetFeature<KHRSimpleControllerProfile>();
            var questSupport = settings.GetFeature<MetaQuestFeature>();
            if (!touch || !simple || !questSupport)
                throw new BuildFailedException("The Android OpenXR controller profiles or Meta Quest feature are missing.");

            var existingLoaders = manager.activeLoaders.ToList();
            var features = new OpenXRFeature[] { touch, simple, questSupport };
            var flags = features.Select(feature => feature.enabled).ToArray();
            try
            {
                if (!manager.TrySetLoaders(new List<XRLoader> { loader }))
                    throw new BuildFailedException("Unable to select the Android OpenXR loader.");
                touch.enabled = true;
                simple.enabled = true;
                questSupport.enabled = quest;
                build();
            }
            finally
            {
                for (int i = 0; i < features.Length; i++)
                {
                    features[i].enabled = flags[i];
                    EditorUtility.SetDirty(features[i]);
                }
                if (!manager.TrySetLoaders(existingLoaders))
                    throw new BuildFailedException("Unable to restore the previous Android XR loaders.");
                EditorUtility.SetDirty(manager);
                AssetDatabase.SaveAssets();
            }
        }

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.Android)
                return;

            var manager = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android)?.AssignedSettings;
            if (!manager || !manager.activeLoaders.Any(loader => loader is OpenXRLoader) ||
                manager.activeLoaders.Any(loader => loader is PXR_Loader))
                return;

            RemovePicoComponents(scene);
        }

        internal static void RemovePicoComponents(Scene scene)
        {
            // The shared rig uses Unity's tracked camera. PICO components call the native PICO SDK on Awake.
            var picoAssembly = typeof(PXR_Manager).Assembly;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (component && component.GetType().Assembly == picoAssembly)
                        UnityEngine.Object.DestroyImmediate(component);
        }
    }
}
