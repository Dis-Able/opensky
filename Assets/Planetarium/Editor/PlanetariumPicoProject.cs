using System.IO;
using System.Linq;
using ByteDance.PICO.XR;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.XR.Management;
using UnityEngine;

namespace Planetarium.Editor
{
    internal static class PlanetariumPicoProject
    {
        private const string SettingsPath = "Assets/Resources/PXR_ProjectSetting.asset";
        private const string ImportMarker = "Library/OpenSkyPicoImport.v1";

        internal static bool UsesPico()
        {
            var manager = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android)?.AssignedSettings;
            return manager && manager.activeLoaders.Any(loader => loader is PXR_Loader);
        }

        [InitializeOnLoadMethod]
        private static void ScheduleImportCheck()
        {
            if (!File.Exists(ImportMarker))
                EditorApplication.delayCall += CheckFirstImport;
        }

        // The SDK can regenerate its Resources asset before Unity imports the checked-in settings.
        // Only recover the all-off default signature on the first Android import of this project.
        internal static void CheckFirstImport()
        {
            if (File.Exists(ImportMarker) || EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall -= CheckFirstImport;
                EditorApplication.delayCall += CheckFirstImport;
                return;
            }
            var settings = AssetDatabase.LoadAssetAtPath<PXR_ProjectSetting>(SettingsPath);
            if (!settings || !UsesPico())
                return;
            if (!settings.handTracking && !settings.eyeTracking && !settings.eyetrackingCalibration &&
                !settings.videoSeeThrough && !settings.spatialAnchor && settings.portalFirstSelected == 0 &&
                !settings.isSpatialAdapter)
                Apply(settings);
            File.WriteAllText(ImportMarker, "checked\n");
        }

        [MenuItem("Tools/Planetarium/Restore PICO XR features")]
        private static void RestoreFeatures()
        {
            var settings = AssetDatabase.LoadAssetAtPath<PXR_ProjectSetting>(SettingsPath);
            if (!settings || !UsesPico() || settings.isSpatialAdapter)
                throw new BuildFailedException("Select the project's Android PICO XR loader before restoring features.");
            Apply(settings);
        }

        private static void Apply(PXR_ProjectSetting settings)
        {
            settings.handTracking = true;
            settings.handTrackingSupportType = HandTrackingSupport.ControllersAndHands;
            settings.eyeTracking = true;
            settings.eyetrackingCalibration = true;
            settings.videoSeeThrough = true;
            settings.spatialAnchor = true;
            settings.environmentDepth = false;
            settings.portalFirstSelected = 1;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
        }

        internal static void ValidateFeatures()
        {
            var settings = AssetDatabase.LoadAssetAtPath<PXR_ProjectSetting>(SettingsPath);
            if (!settings || !settings.handTracking || !settings.eyeTracking || !settings.eyetrackingCalibration ||
                !settings.videoSeeThrough || !settings.spatialAnchor || settings.environmentDepth ||
                settings.isSpatialAdapter || settings.handTrackingSupportType != HandTrackingSupport.ControllersAndHands)
                throw new BuildFailedException("Check PICO settings or use Tools/Planetarium/Restore PICO XR features.");
        }
    }
}
