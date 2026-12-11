using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Planetarium.Editor
{
    internal sealed class PlanetariumAndroidManifest : IPostGenerateGradleAndroidProject
    {
        // PICO XR 6.3.2 writes its own manifest entries at order 10000.
        public int callbackOrder => 10001;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            var document = XDocument.Load(manifestPath, LoadOptions.PreserveWhitespace);
            if (PrepareManifest(document.Root))
                document.Save(manifestPath, SaveOptions.DisableFormatting);
        }

        internal static bool PrepareManifest(XElement manifest)
        {
            XNamespace android = "http://schemas.android.com/apk/res/android";
            // The planetarium uses app-private storage and does not modify system settings.
            var unnecessary = manifest.Elements("uses-permission")
                .Where(element => (string)element.Attribute(android + "name") == "android.permission.WRITE_SETTINGS")
                .ToArray();
            unnecessary.Remove();
            var legacyStorage = manifest.Element("application")?.Attribute(android + "requestLegacyExternalStorage");
            legacyStorage?.Remove();
            bool changed = unnecessary.Length > 0 || legacyStorage != null;
            foreach (string permission in new[] { "android.permission.ACCESS_COARSE_LOCATION",
                "android.permission.ACCESS_FINE_LOCATION" })
            {
                if (manifest.Elements("uses-permission").Any(element => (string)element.Attribute(android + "name") == permission))
                    continue;
                manifest.AddFirst(new XText("\n  "), new XElement("uses-permission", new XAttribute(android + "name", permission)));
                changed = true;
            }
            return changed;
        }
    }

    public static class PlanetariumAndroidBuild
    {
        private const string PrototypeScene = "Assets/Scenes/PlanetariumPrototype.unity";
        private const string ReleasePackage = "org.opensky.app";
        // Keep the package ID used by existing development installs.
        internal const string DevelopmentPackage = "org.openskyplanetarium.app.dev";
        private const string AndroidAppName = "OpenSky";
        private const string Building = "Planetarium.Android.Building";
        private static string RestorePath => Path.Combine(Application.dataPath, "..", "Library", "PlanetariumAndroidBuildRestore.json");

        [Serializable]
        private sealed class BuildSettings
        {
            public string Package;
            public string Product;
            public string Version;
            public bool CustomKeystore;
            public string Keystore;
            public string Alias;
            public bool Bundle;
            public bool Export;

            public void Restore()
            {
                PlayerSettings.productName = Product;
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, Package);
                PlayerSettings.bundleVersion = Version;
                PlayerSettings.Android.keystoreName = Keystore;
                PlayerSettings.Android.keyaliasName = Alias;
                PlayerSettings.Android.useCustomKeystore = CustomKeystore;
                EditorUserBuildSettings.buildAppBundle = Bundle;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = Export;
                AssetDatabase.SaveAssets();
            }
        }

        [InitializeOnLoadMethod]
        private static void ScheduleInterruptedRecovery()
        {
            if (File.Exists(RestorePath))
                EditorApplication.delayCall += RestoreInterruptedBuild;
        }

        private static void RestoreInterruptedBuild()
        {
            if (!File.Exists(RestorePath) || SessionState.GetBool(Building, false))
                return;

            var settings = JsonUtility.FromJson<BuildSettings>(File.ReadAllText(RestorePath));
            if (settings == null || string.IsNullOrEmpty(settings.Package) || string.IsNullOrEmpty(settings.Version))
                throw new BuildFailedException("Unable to restore Android player settings after an interrupted build.");

            settings.Restore();
            File.Delete(RestorePath);
        }

        public static void BuildDevelopmentApk() => BuildApk(ReadBuildOutput(), development: true);

        public static void BuildReleaseApk() => BuildApk(ReadBuildOutput(), development: false);

        public static void BuildApk() => BuildReleaseApk();

        public static void BuildOpenXrApk() => BuildWithOpenXr(false);

        public static void BuildQuestApk() => BuildWithOpenXr(true);

        private static void BuildWithOpenXr(bool quest)
        {
            string outputPath = ReadBuildOutput();
            PlanetariumOpenXrBuild.WithLoader(quest, () => BuildApk(outputPath, development: false));
        }

        private static void BuildApk(string outputPath, bool development)
        {
            RestoreInterruptedBuild();
            if (PlanetariumPicoProject.UsesPico())
            {
                PlanetariumPicoProject.CheckFirstImport();
                PlanetariumPicoProject.ValidateFeatures();
            }
            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length == 0 || scenes[0] != PrototypeScene)
                throw new BuildFailedException("Enable the planetarium prototype as the first build scene.");

            if (!development)
                ValidateReleaseIdentity(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android),
                    PlayerSettings.bundleVersion, PlayerSettings.Android.bundleVersionCode);
            var signing = development ? default : ReadReleaseSigning();
            var original = new BuildSettings
            {
                Package = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android),
                Product = PlayerSettings.productName,
                Version = PlayerSettings.bundleVersion,
                CustomKeystore = PlayerSettings.Android.useCustomKeystore,
                Keystore = PlayerSettings.Android.keystoreName,
                Alias = PlayerSettings.Android.keyaliasName,
                Bundle = EditorUserBuildSettings.buildAppBundle,
                Export = EditorUserBuildSettings.exportAsGoogleAndroidProject
            };
            string originalStorePassword = PlayerSettings.Android.keystorePass;
            string originalKeyPassword = PlayerSettings.Android.keyaliasPass;

            // Unity can persist PlayerSettings while packaging. Keep a password-free
            // restore point in Library in case the process exits before finally runs.
            string pendingRestore = RestorePath + ".tmp";
            File.WriteAllText(pendingRestore, JsonUtility.ToJson(original));
            File.Move(pendingRestore, RestorePath);
            SessionState.SetBool(Building, true);

            try
            {
                PlayerSettings.productName = development ? AndroidAppName + " Dev" : AndroidAppName;
                if (development)
                {
                    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, DevelopmentPackage);
                    PlayerSettings.bundleVersion = original.Version + "-dev";
                    PlayerSettings.Android.useCustomKeystore = false;
                }
                else
                {
                    PlayerSettings.Android.useCustomKeystore = true;
                    PlayerSettings.Android.keystoreName = signing.Path;
                    PlayerSettings.Android.keystorePass = signing.StorePassword;
                    PlayerSettings.Android.keyaliasName = signing.Alias;
                    PlayerSettings.Android.keyaliasPass = signing.KeyPassword;
                }
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;

                Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    target = BuildTarget.Android,
                    scenes = scenes,
                    locationPathName = outputPath,
                    options = development ? BuildOptions.Development : BuildOptions.None
                });

                if (report.summary.result != BuildResult.Succeeded)
                    throw new BuildFailedException($"Planetarium Android build {report.summary.result}.");
            }
            finally
            {
                SessionState.SetBool(Building, false);
                original.Restore();
                PlayerSettings.Android.keystorePass = originalStorePassword;
                PlayerSettings.Android.keyaliasPass = originalKeyPassword;
                File.Delete(RestorePath);
            }
        }

        internal static void ValidateReleaseIdentity(string package, string version, int versionCode)
        {
            if (package != ReleasePackage || string.IsNullOrWhiteSpace(version) ||
                version.EndsWith("-dev", StringComparison.OrdinalIgnoreCase) || versionCode <= 3)
                throw new BuildFailedException($"Check release identity: expected {ReleasePackage}, a release version and versionCode > 3.");
        }

        private static (string Path, string StorePassword, string Alias, string KeyPassword) ReadReleaseSigning()
        {
            string project = Path.GetDirectoryName(Application.dataPath);
            string keystore = Path.GetFullPath(Path.Combine(project, ReadEnvironment("PLANETARIUM_ANDROID_KEYSTORE")));
            if (!File.Exists(keystore))
                throw new BuildFailedException("The release keystore file configured by PLANETARIUM_ANDROID_KEYSTORE does not exist.");

            string alias = ReadEnvironment("PLANETARIUM_ANDROID_KEY_ALIAS");
            if (alias.Equals("androiddebugkey", StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(keystore).Equals("debug.keystore", StringComparison.OrdinalIgnoreCase))
                throw new BuildFailedException("A debug key cannot sign the planetarium release.");
            return (keystore, ReadEnvironment("PLANETARIUM_ANDROID_KEYSTORE_PASSWORD"),
                alias, ReadEnvironment("PLANETARIUM_ANDROID_KEY_PASSWORD"));
        }

        private static string ReadBuildOutput()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(arguments, "-buildOutput");
            if (index < 0 || index + 1 >= arguments.Length ||
                !string.Equals(Path.GetExtension(arguments[index + 1]), ".apk", StringComparison.OrdinalIgnoreCase))
                throw new BuildFailedException("Provide an APK output path with unity build --output.");

            return Path.GetFullPath(arguments[index + 1]);
        }

        private static string ReadEnvironment(string name)
        {
            string value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value))
                throw new BuildFailedException($"Set the {name} environment variable.");

            return value;
        }
    }
}
