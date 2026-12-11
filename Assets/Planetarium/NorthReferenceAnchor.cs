using UnityEngine;

#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
using System;
using System.Threading;
using ByteDance.PICO.XR;
#endif

namespace Planetarium
{
    internal sealed class NorthReferenceAnchor
    {
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
        private ulong handle;
        private bool unavailable;
        private CancellationTokenSource request;

        internal async void Bind(Vector3 trackingPosition, Quaternion trackingRotation)
        {
            Clear();
            if (unavailable)
                return;

            var pending = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            request = pending;
            try
            {
                const PxrSenseDataProviderType provider = PxrSenseDataProviderType.SpatialAnchor;
                if (PXR_MixedReality.GetSenseDataProviderState(provider, out var state) != PxrResult.SUCCESS ||
                    state != PxrSenseDataProviderState.Running)
                {
                    var started = await PXR_MixedReality.StartSenseDataProvider(provider, pending.Token);
                    if (started != PxrResult.SUCCESS)
                        return;
                }

                var result = await PXR_MixedReality.CreateSpatialAnchorAsync(
                    trackingPosition, trackingRotation, pending.Token);
                if (result.result != PxrResult.SUCCESS || result.anchorHandle == 0)
                    return;

                if (request == pending && !pending.IsCancellationRequested)
                    handle = result.anchorHandle;
                else
                    PXR_MixedReality.DestroyAnchor(result.anchorHandle);
            }
            catch (OperationCanceledException)
            {
                // Calibration was replaced or the reference was not ready in time.
            }
            catch (EntryPointNotFoundException)
            {
                unavailable = true;
            }
            catch (DllNotFoundException)
            {
                unavailable = true;
            }
            finally
            {
                if (request == pending)
                    request = null;
                pending.Dispose();
            }
        }

        internal bool TryGetRotation(Transform origin, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            if (handle == 0 ||
                PXR_MixedReality.LocateAnchor(handle, out var position, out var trackedRotation) != PxrResult.SUCCESS)
                return false;

            // This SDK returns a zero pose when the location flags are invalid.
            float magnitude = Quaternion.Dot(trackedRotation, trackedRotation);
            if (!float.IsFinite(magnitude) || magnitude < 0.5f ||
                !float.IsFinite(position.sqrMagnitude) || position.sqrMagnitude < 0.000001f)
                return false;
            rotation = origin ? origin.rotation * trackedRotation.normalized : trackedRotation.normalized;
            return true;
        }

        internal void Clear()
        {
            var previous = request;
            request = null;
            previous?.Cancel();
            if (handle != 0)
                PXR_MixedReality.DestroyAnchor(handle);
            handle = 0;
        }
#else
        internal void Bind(Vector3 trackingPosition, Quaternion trackingRotation) { }

        internal bool TryGetRotation(Transform origin, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            return false;
        }

        internal void Clear() { }
#endif
    }
}
