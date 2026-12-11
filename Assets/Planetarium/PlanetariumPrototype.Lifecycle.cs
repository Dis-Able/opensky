using UnityEngine;
using UnityEngine.XR;

namespace Planetarium
{
    public sealed partial class PlanetariumPrototype
    {
        private bool initialized;
        private bool observing;
        private bool focused = true;
        private bool paused;
        private bool accessStarted;
        private AudioListener addedListener;
        private CameraClearFlags previousClearFlags;
        private Color previousBackground;

        private void OnApplicationFocus(bool value)
        {
#if UNITY_EDITOR
            // Switching from Game to Inspector is not a headset suspension.
            if (!XRSettings.isDeviceActive)
            {
                if (!value && initialized)
                    ResetPointer();
                return;
            }
#endif
            SetObservationFocus(value);
        }

        internal void SetObservationFocus(bool value)
        {
            focused = value;
            deviceLocation?.SetFocused(value);
            SyncActivity();
        }

        private void OnApplicationPause(bool value)
        {
            paused = value;
            deviceLocation?.SetPaused(value);
            SyncActivity();
        }

        private void OnEnable()
        {
#if !UNITY_EDITOR
            focused = Application.isFocused;
#endif
            SyncActivity();
        }

        private void OnDisable()
        {
            if (!initialized)
                return;
            SuspendObservation();
            deviceLocation.Cancel();
            // Unity stops coroutines when the whole GameObject is deactivated.
            if (!locationReady)
            {
                StopAllCoroutines();
                accessStarted = false;
            }
        }

        // Focus and pause notifications can arrive in either order, including during permission dialogs.
        private void SyncActivity()
        {
            if (!initialized)
                return;
            bool active = isActiveAndEnabled && focused && !paused;
            if (active == observing)
                return;
            if (!active)
            {
                SuspendObservation();
                return;
            }

            observing = true;
            previousClearFlags = observerCamera.clearFlags;
            previousBackground = observerCamera.backgroundColor;
            skyRoot.gameObject.SetActive(true);
            panel.SetRuntimeActive(true);
            if (addedListener) addedListener.enabled = true;
            music.Resume();
            ConnectNorthEvents();
            if (northCalibrated && (picoRuntime || XRSettings.isDeviceActive))
                FlagNorthRelocation();

            if (picoRuntime)
                eyeHands.Resume();
            deviceLocation.SetFocused(focused);
            deviceLocation.SetPaused(paused);
            SetPassthrough(panel.Passthrough);
            RefreshObservation();
            if (!accessStarted)
            {
                accessStarted = true;
                StartCoroutine(InitializeAccess());
            }
            else if (deviceLocation.Status is DeviceLocationStatus.Suspended or DeviceLocationStatus.Waiting)
                RetryDeviceLocation();
        }

        private void SuspendObservation()
        {
            if (!observing)
                return;
            observing = false;
            ApplyDevicePassthrough(false);
            if (observerCamera)
            {
                observerCamera.clearFlags = previousClearFlags;
                observerCamera.backgroundColor = previousBackground;
            }
            CancelNorthCalibration();
            DisconnectNorthEvents();
            eyeHands.Stop();
            ResetPointer();
            panel.SetRuntimeActive(false);
            skyRoot.gameObject.SetActive(false);
            music.Pause();
            if (addedListener) addedListener.enabled = false;
            hipsSurvey.Suspend();
        }

        private void OnDestroy()
        {
            eyeHands.Dispose();
            if (deviceLocation != null)
            {
                deviceLocation.Changed -= OnDeviceLocationChanged;
                deviceLocation.Cancel();
            }
            northAnchor.Clear();
            if (addedListener) Destroy(addedListener);
            if (controllerRay) Destroy(controllerRay.gameObject);
            if (skyRoot) Destroy(skyRoot.gameObject);
            atmosphere?.Dispose();
            panel?.Dispose();
            solarSystem?.Dispose();
            deepSkyLayer?.Dispose();
            hipsSurvey?.Dispose();
            faintStars?.Dispose();
            music?.Dispose();
            if (sky) Destroy(sky);
            if (markerMaterial) Destroy(markerMaterial);
            if (ground) Destroy(ground);
            if (constellationLines) Destroy(constellationLines);
            if (starMesh) Destroy(starMesh);
            if (lineMesh) Destroy(lineMesh);
            if (chinesePrimaryMesh) Destroy(chinesePrimaryMesh);
            if (chineseDetailMesh) Destroy(chineseDetailMesh);
            if (chineseSelectionMesh) Destroy(chineseSelectionMesh);
            if (chineseDetailLines) Destroy(chineseDetailLines);
            // Scene unload releases shared Resources textures once the last renderer is gone.
            panorama = null;
        }
    }
}
