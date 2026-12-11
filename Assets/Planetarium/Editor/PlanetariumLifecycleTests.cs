using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Planetarium.Editor
{
    // Run asynchronously from Edit Mode. All changes are confined to the play session.
    [TestFixture, Category("PlanetariumLifecycle")]
    public class PlanetariumLifecycleTests
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        [UnityTest]
        public IEnumerator ObservationSurvivesSuspensionAndSceneReload()
        {
            yield return new EnterPlayMode();
            for (int pass = 0; pass < 3; pass++)
            {
                yield return SceneManager.LoadSceneAsync("Assets/Scenes/PlanetariumPrototype.unity");
                yield return null;
                var app = Object.FindFirstObjectByType<PlanetariumPrototype>();
                Assert.IsNotNull(app);
                var sky = app.transform.Find("Celestial sphere").gameObject;
                var ui = app.transform.Find("Observation interface").gameObject;
                var audio = app.GetComponentsInChildren<AudioSource>(true).Single();
                Assert.AreEqual(1, app.GetComponentsInChildren<Canvas>(true).Count(c => c.name == "Observation interface"));
                Assert.AreEqual(1, Resources.FindObjectsOfTypeAll<Texture2D>()
                    .Count(t => t.name == "Atmospheric refraction and transmission"));

                void AssertActive(bool expected)
                {
                    Assert.AreEqual(expected, sky.activeSelf);
                    Assert.AreEqual(expected, ui.activeSelf);
                    if (!expected)
                        Assert.IsFalse(audio.isPlaying);
                }

                AssertActive(true);
                app.SetObservationFocus(false);
                app.SendMessage("OnApplicationPause", true);
                app.SetObservationFocus(true);
                AssertActive(false);
                app.SendMessage("OnApplicationPause", false);
                AssertActive(true);
                app.SendMessage("OnApplicationPause", true);
                app.SetObservationFocus(false);
                app.SendMessage("OnApplicationPause", false);
                AssertActive(false);
                app.SetObservationFocus(true);
                AssertActive(true);
                for (int i = 0; i < 5; i++)
                {
                    app.enabled = false;
                    AssertActive(false);
                    app.enabled = true;
                    AssertActive(true);
                    app.gameObject.SetActive(false);
                    AssertActive(false);
                    app.gameObject.SetActive(true);
                    AssertActive(true);
                }
                yield return null;
                Assert.AreEqual(1, app.GetComponentsInChildren<AudioSource>(true).Length);
                CheckHiddenTap(app);
            }
        }

        private static void CheckHiddenTap(PlanetariumPrototype app)
        {
            var panel = (ObservatoryPanel)typeof(PlanetariumPrototype).GetField("panel", Private).GetValue(app);
            var activate = typeof(PlanetariumPrototype).GetMethod("Activate", Private);
            var selected = typeof(PlanetariumPrototype).GetField("selectedObject", Private);
            var setPage = typeof(ObservatoryPanel).GetMethod("SetPage", Private);
            object hidden = System.Enum.Parse(setPage.GetParameters()[0].ParameterType, "Hidden");
            activate.Invoke(app, new object[] { null, 100, false });
            setPage.Invoke(panel, new[] { hidden });
            Assert.IsTrue(panel.UiHidden);
            activate.Invoke(app, new object[] { null, -1, true });
            Assert.IsFalse(panel.UiHidden);
            Assert.AreEqual(100, selected.GetValue(app));
            activate.Invoke(app, new object[] { null, -1, true });
            Assert.AreEqual(-1, selected.GetValue(app));
        }

        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            if (Application.isPlaying)
                yield return new ExitPlayMode();
        }
    }
}
