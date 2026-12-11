using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using ByteDance.PICO.XR;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Planetarium.Editor
{
    [TestFixture, Category("Planetarium")]
    public class PlanetariumRegressionTests
    {
        private static readonly DateTimeOffset Now = new(2026, 12, 31, 18, 30, 0, TimeSpan.Zero);

        [Test]
        public void PreviewYearUsesObserverMidnight()
        {
            var clock = new ObservationClock(TimeZoneInfo.CreateCustomTimeZone("Local+8", TimeSpan.FromHours(8), "Local+8", "Local+8"));
            Assert.AreEqual("当前时间", clock.Caption(clock.Local(Now), Now));
            Assert.IsEmpty(clock.Shift("小时", -4, Now));
            Assert.AreEqual("2026-12-31", clock.Caption(clock.Local(clock.Instant(Now)), Now));
            Assert.IsEmpty(clock.Shift("小时", 4, Now));
            Assert.AreEqual("1月1日", clock.Caption(clock.Local(clock.Instant(Now)), Now));
            clock.ReturnToNow(Now);
            Assert.IsTrue(clock.IsLive);
        }

        [TestCase("2024-02-29 23:59", "Minute", true, "2024-03-01 00:00")]
        [TestCase("2026-01-01 00:00", "Hour", false, "2025-12-31 23:00")]
        [TestCase("2024-03-01 12:30", "Day", false, "2024-02-29 12:30")]
        [TestCase("2024-01-31 14:00", "Month", true, "2024-02-29 14:00")]
        [TestCase("2024-02-29 14:00", "Year", true, "2025-02-28 14:00")]
        public void DateArrowsUseCalendarCarry(string initial, string field, bool increase, string expected)
        {
            DateTime Parse(string value) => DateTime.ParseExact(value, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            Assert.IsTrue(ObservationClock.TryStepDate(Parse(initial), Enum.Parse<DateField>(field), increase, out var adjusted));
            Assert.AreEqual(Parse(expected), adjusted);
        }

        [Test]
        public void DateArrowsStopAtSupportedYears()
        {
            var first = new DateTime(ObservationClock.FirstYear, 1, 1, 0, 0, 0);
            var last = new DateTime(ObservationClock.LastYear, 12, 31, 23, 59, 0);
            Assert.IsFalse(ObservationClock.TryStepDate(first, DateField.Minute, false, out var lower));
            Assert.IsFalse(ObservationClock.TryStepDate(last, DateField.Minute, true, out var upper));
            Assert.IsFalse(ObservationClock.TryStepDate(DateTime.MaxValue, DateField.Year, true, out _));
            Assert.AreEqual(first, lower);
            Assert.AreEqual(last, upper);
        }

        [Test]
        public void ConstellationStrokeDoesNotInheritPhotoMatchFromTangent()
        {
            var lines = new SkyCatalogue.FigureLines();
            lines.AddArc(Vector3.forward, Vector3.up);
            var mesh = lines.CreateMesh(Color.white, "Test constellation stroke");
            try
            {
                Assert.AreEqual(mesh.vertexCount, mesh.uv3.Length);
                Assert.IsTrue(mesh.uv3.All(value => value == Vector2.zero));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void ZoneChangeKeepsInstantAndShowsFallback()
        {
            var clock = new ObservationClock(TimeZoneInfo.Utc);
            clock.Shift("天", 1, Now);
            DateTimeOffset preview = clock.Instant(Now);
            var fallback = new ObservationZones(null).Resolve(0, 0, ClockZoneMode.Observer);
            clock.SetZone(fallback.Zone, fallback.Label, Now);
            Assert.AreEqual(preview, clock.Instant(Now));
            StringAssert.Contains("备用", clock.ZoneSummary(clock.Local(preview)));
            clock.SetZone(TimeZoneInfo.Utc, "UTC", Now);
            Assert.AreEqual("UTC", clock.ZoneSummary(preview));
        }

        [Test]
        public void DeviceAndIpCachesRespectSourceAndAge()
        {
            double seconds = Now.ToUnixTimeSeconds();
            Assert.AreEqual(DeviceLocationStatus.Expired, DeviceLocationFix.Read(30, 120, seconds - 301, 10, Now, out _));
            Assert.AreEqual(DeviceLocationStatus.Located, DeviceLocationFix.Read(30, 120, seconds * 1000, 10, Now, out var device));
            Assert.IsNull(DeviceLocationFix.Restore(device.SavedSite(), Now, true, false));
            Assert.IsTrue(DeviceLocationFix.TryIp("{\"success\":true,\"latitude\":30,\"longitude\":120,\"city\":\"杭州\"}", Now, out var ip));
            Assert.IsNull(DeviceLocationFix.Restore(ip.SavedSite(), Now, false, true));
            var saved = DeviceLocationFix.Restore(ip.SavedSite(), Now, true, false);
            Assert.IsTrue(saved.HasValue);
            Assert.IsFalse(saved.Value.IsFresh(Now));
            Assert.AreEqual("杭州", saved.Value.City);
        }

        [Test]
        public void NearbyCityIsAnEstimateWithinEightyKilometres()
        {
            Assert.AreEqual("北京", ObservationCities.Nearest(39.9042, 116.4074, out double distance));
            Assert.That(distance, Is.InRange(2d, 5d));
            Assert.IsEmpty(ObservationCities.Nearest(0, 0, out double remote));
            Assert.IsTrue(double.IsNaN(remote));
        }

        [TestCase(1f)]
        [TestCase(1.5f)]
        [TestCase(4f)]
        public void LensRoundTripAcrossCoreShoulderAndEdge(float zoom)
        {
            var lens = new SkyProjection(Vector3.forward, zoom);
            for (int angle = -90; angle <= 90; angle++)
            {
                var source = Quaternion.Euler(0, angle, 0) * Vector3.forward;
                Assert.Less(Vector3.Distance(source, lens.Unproject(lens.Project(source))), 0.0001f, $"angle {angle}");
            }
        }

        [Test]
        public void NorthUsesShortArcAndRejectsDisagreement()
        {
            Quaternion first = PlanetariumPrototype.NorthFromReference(Vector3.forward, 1f);
            Quaternion second = PlanetariumPrototype.NorthFromReference(Vector3.forward, 359f);
            Assert.IsTrue(PlanetariumPrototype.TryCombineNorth(first, second, out var north, out var delta));
            Assert.That(delta, Is.EqualTo(2f).Within(0.01f));
            Assert.Less(Quaternion.Angle(north, Quaternion.identity), 0.05f);
            Assert.IsFalse(PlanetariumPrototype.TryCombineNorth(first, Quaternion.Euler(0, 8, 0), out _, out _));
        }

        [Test]
        public void InputSwitchDoesNotStealAnActiveGesture()
        {
            var input = new ObservatoryControllerInput();
            var trigger = new EyeHandInput.Pinch(EyeHandInput.PinchPhase.Began);
            var sample = new ObservatoryControllerInput.Sample(default, trigger, true, 0);
            Assert.IsFalse(input.ChooseController(true, sample, true, ActiveInputDevice.ControllerActive,
                EyeHandInput.PinchPhase.Held, true, false, 0f));
            Assert.IsTrue(input.ChooseController(true, sample, true, ActiveInputDevice.ControllerActive,
                EyeHandInput.PinchPhase.None, false, false, 1f));
            Assert.IsFalse(input.ChooseController(true, default, true, ActiveInputDevice.HandTrackingActive,
                EyeHandInput.PinchPhase.Began, false, true, 2f));
        }

        [Test]
        public void CatalogueReferencesAndCityGlyphsArePresent()
        {
            var font = Resources.Load<TMP_FontAsset>("ObservationFontSdf");
            Assert.IsNotNull(font);
            foreach (string line in Resources.Load<TextAsset>("ObservationCities").text.Split('\n'))
            {
                if (line.Length == 0) continue;
                string name = line.Split('\t').Last().Trim();
                Assert.IsTrue(font.HasCharacters(name), name);
            }
            var catalogue = new DeepSkyCatalogue(Resources.Load<TextAsset>("DeepSky/OpenNgcCatalogue"));
            foreach (var photo in DeepSkyTargets.Targets)
            {
                string path = "Assets/Planetarium/Resources/DeepSky/" + photo.Code;
                Assert.IsTrue(File.Exists(path + "Preview.jpg"), photo.Code);
                if (photo.HasDetail) Assert.IsTrue(File.Exists(path + ".jpg"), photo.Code);
                foreach (string id in photo.Identifiers)
                    Assert.IsTrue(catalogue.TryFind(id, out _), id);
            }
            foreach (string name in Enum.GetNames(typeof(LandscapeKind)))
            {
                var horizon = Resources.Load<TextAsset>("Landscapes/" + name + "Horizon");
                Assert.AreEqual(2048, horizon.text.TrimEnd().Split('\n').Length, name);
            }
        }

        [Test]
        public void GeneratedManifestIsIdempotentAndKeepsTracking()
        {
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var manifest = new XElement("manifest",
                new XElement("application", new XAttribute(android + "requestLegacyExternalStorage", "true")),
                new XElement("uses-permission", new XAttribute(android + "name", "android.permission.WRITE_SETTINGS")),
                new XElement("uses-permission", new XAttribute(android + "name", "com.picovr.permission.HAND_TRACKING")));
            Assert.IsTrue(PlanetariumAndroidManifest.PrepareManifest(manifest));
            Assert.IsFalse(PlanetariumAndroidManifest.PrepareManifest(manifest));
            var permissions = manifest.Elements("uses-permission").Select(e => (string)e.Attribute(android + "name"));
            CollectionAssert.AreEquivalent(new[] { "com.picovr.permission.HAND_TRACKING",
                "android.permission.ACCESS_FINE_LOCATION", "android.permission.ACCESS_COARSE_LOCATION" }, permissions);
            Assert.IsNull(manifest.Element("application").Attribute(android + "requestLegacyExternalStorage"));
        }

        [Test]
        public void AndroidUsesPicoAndKeepsObservationFeatures()
        {
            Assert.IsTrue(PlanetariumPicoProject.UsesPico());
            PlanetariumPicoProject.ValidateFeatures();
            Assert.AreEqual(AndroidArchitecture.ARM64, PlayerSettings.Android.targetArchitectures);
            Assert.AreEqual(ScriptingImplementation.IL2CPP, PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android));
        }

        [Test]
        public void ReleaseRejectsDevelopmentIdentity()
        {
            string package = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            int code = PlayerSettings.Android.bundleVersionCode;
            Assert.AreEqual("org.opensky.app", package);
            Assert.AreEqual("org.openskyplanetarium.app.dev", PlanetariumAndroidBuild.DevelopmentPackage);
            PlanetariumAndroidBuild.ValidateReleaseIdentity(package, PlayerSettings.bundleVersion, code);
            Assert.Throws<BuildFailedException>(() => PlanetariumAndroidBuild.ValidateReleaseIdentity(PlanetariumAndroidBuild.DevelopmentPackage, "1.0", code));
            Assert.Throws<BuildFailedException>(() => PlanetariumAndroidBuild.ValidateReleaseIdentity("org.openskyplanetarium.app", "1.0", code));
            Assert.Throws<BuildFailedException>(() => PlanetariumAndroidBuild.ValidateReleaseIdentity(package, "1.0-dev", code));
            Assert.Throws<BuildFailedException>(() => PlanetariumAndroidBuild.ValidateReleaseIdentity(package, "1.0", 3));
        }
    }
}
