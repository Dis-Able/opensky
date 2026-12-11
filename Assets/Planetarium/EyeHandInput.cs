using System.Collections;
using ByteDance.PICO.XR;
using UnityEngine;

#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
using System.Collections.Generic;
using UnityEngine.Android;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif

namespace Planetarium
{
    internal sealed class EyeHandInput
    {
        internal enum PinchPhase { None, Began, Held, Released, Cancelled }
        private enum PinchSource { None, Input, Aim }
        private const double PinchSampleTimeout = 0.15;

        internal readonly struct Pinch
        {
            internal readonly PinchPhase Phase;
            internal readonly Vector3 Position;
            internal readonly bool PositionValid;

            internal Pinch(PinchPhase phase, Vector3 position = default, bool positionValid = false)
            {
                Phase = phase;
                Position = position;
                PositionValid = positionValid;
            }
        }

        internal string Status { get; private set; } = "";
        internal ActiveInputDevice ActiveDevice { get; private set; }

#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
        private const string EyePermission = "com.picovr.permission.EYE_TRACKING";
        private const string HandPermission = "com.picovr.permission.HAND_TRACKING";
        private const float GazeDropoutSeconds = 0.25f;
        private readonly EyeTrackingDataGetInfo gazeRequest = new()
        {
            flags = EyeTrackingDataGetFlags.PXR_EYE_POSITION | EyeTrackingDataGetFlags.PXR_EYE_ORIENTATION
        };
        private EyeTrackingData gazeData = new() { eyeDatas = new PerEyeData[(int)PerEyeUsage.EyeCount] };
        private PinchState left;
        private PinchState right;
        private PinchSample leftSample;
        private PinchSample rightSample;
        private HandType? activeHand;
        private HandJointLocations joints;
        private bool eyeAllowed;
        private bool handAllowed;
        private bool permissionsReady;
        private bool eyeStarted;
        private bool pinchUsesEyes;
        private float retryAt;
        private float checkPermissionAt;
        private float lastValidGazeAt = float.NegativeInfinity;
        private Ray lastGaze;

        private struct PinchSample
        {
            internal PicoHandInteraction Device;
            internal double Timestamp;
            internal bool PressPending;
        }

        private void CapturePinchSample(InputEventPtr inputEvent, InputDevice device)
        {
            if (device is not PicoHandInteraction hand || !inputEvent.IsA<DeltaStateEvent>())
                return;

            bool isLeft = hand == PicoHandInteraction.left;
            if (!isLeft && hand != PicoHandInteraction.right)
                return;

            ref var sample = ref (isLeft ? ref leftSample : ref rightSample);
            if (sample.Device != hand)
                sample = new PinchSample { Device = hand, Timestamp = double.NegativeInfinity };

            if (hand.pinchValue.ReadValueFromEvent(inputEvent, out float strength) && float.IsFinite(strength))
                sample.Timestamp = inputEvent.time;
            // Keep a short tap even when the SDK sends both button edges before LateUpdate.
            if (hand.pinchTouched.ReadValueFromEvent(inputEvent, out float value) && value > 0f)
                sample.PressPending = true;
        }

        private bool UpdateHand(ref PinchState state, HandType hand, ref PinchSample sample, bool handsActive, double now)
        {
            bool pressed = sample.PressPending;
            sample.PressPending = false;
            var interaction = hand == HandType.HandLeft ? PicoHandInteraction.left : PicoHandInteraction.right;
            // The SDK sends pinchValue every valid sample but pinchTouched only on edges.
            // Use the axis for freshness and let the SDK button decide both press and release.
            if ((!state.Held || state.Source == PinchSource.Input) && interaction != null && interaction.added &&
                sample.Device == interaction && IsFreshPinchSample(now, sample.Timestamp) &&
                (handsActive || interaction.isTracked.isPressed || interaction.pinchReady.isPressed))
            {
                // PICO XR 6.3.2 queues a bool into a BYTE control. Unity can normalize
                // true to 1/255, below ButtonControl.isPressed's generic press point.
                bool touched = interaction.pinchTouched.ReadValue() > 0f || (!state.Held && pressed);
                return state.Update(PinchSource.Input, touched);
            }

            // Keep a held press on its original input stream until release or loss.
            // An unrelated open sample on another stream cannot release that press.
            var aim = new HandAimState();
            if ((!state.Held || state.Source == PinchSource.Aim) && PXR_HandTracking.GetAimState(hand, ref aim) &&
                (aim.aimStatus & HandAimStatus.AimComputed) != 0)
            {
                bool pinching = (aim.aimStatus & HandAimStatus.AimIndexPinching) != 0;
                return state.Update(PinchSource.Aim, pinching);
            }
            return state.Update(PinchSource.None);
        }
#endif

        private struct PinchState
        {
            private bool armed;
            internal bool Held { get; private set; }
            internal PinchSource Source { get; private set; }
            internal bool Tracked => Source != PinchSource.None;

            internal bool Update(PinchSource source, bool touched = false)
            {
                if (source != Source)
                {
                    Source = source;
                    armed = false;
                    Held = false;
                }
                if (!Tracked)
                    return false;
                if (!touched)
                {
                    Held = false;
                    armed = true;
                    return false;
                }
                if (Held || !armed)
                    return false;
                Held = true;
                armed = false;
                return true;
            }
        }

        private static bool IsFreshPinchSample(double now, double timestamp) =>
            now >= timestamp && now - timestamp <= PinchSampleTimeout;

        internal IEnumerator RequestPermissions()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            permissionsReady = true;
            checkPermissionAt = 0f;
            var pending = new HashSet<string>();
            if (!Permission.HasUserAuthorizedPermission(EyePermission))
                pending.Add(EyePermission);
            if (!Permission.HasUserAuthorizedPermission(HandPermission))
                pending.Add(HandPermission);

            if (pending.Count > 0)
            {
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += value => pending.Remove(value);
                callbacks.PermissionDenied += value => pending.Remove(value);
                var requested = new string[pending.Count];
                pending.CopyTo(requested);
                Permission.RequestUserPermissions(requested, callbacks);
                float focusedSince = Time.realtimeSinceStartup;
                while (pending.Count > 0 && !AllPermissionsGranted())
                {
                    if (!Application.isFocused)
                        focusedSince = Time.realtimeSinceStartup;
                    else if (Time.realtimeSinceStartup - focusedSince > 12f)
                        break;
                    yield return null;
                }
            }
            checkPermissionAt = 0f;
#endif
            yield break;
        }

        internal bool TryRead(Transform head, out Ray pointer, out Pinch pinch)
        {
            pointer = default;
            pinch = default;
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            if (!Application.isFocused || !head)
                return false;
            ActiveDevice = PXR_HandTracking.GetActiveInputDevice();
            if (!permissionsReady)
                return false;

            float now = Time.unscaledTime;
            if (now >= checkPermissionAt)
            {
                checkPermissionAt = now + 1f;
                eyeAllowed = Permission.HasUserAuthorizedPermission(EyePermission);
                handAllowed = Permission.HasUserAuthorizedPermission(HandPermission);
                if (!eyeAllowed)
                    StopEyeTracking();
            }

            if (eyeAllowed && !eyeStarted && now >= retryAt)
            {
                retryAt = now + 2f;
                // PXR_ProjectSetting requests system calibration on app entry.
                var start = new EyeTrackingStartInfo { mode = EyeTrackingMode.PXR_ETM_BOTH, needCalibration = 1 };
                int result = PXR_MotionTracking.StartEyeTracking(ref start);
                eyeStarted = result == 0;
            }

            if (eyeAllowed && eyeStarted && TryReadGaze(head.parent, out Ray gaze))
            {
                lastGaze = gaze;
                lastValidGazeAt = now;
            }

            bool eyesAvailable = eyeAllowed && now - lastValidGazeAt <= GazeDropoutSeconds;
            bool usingEyes = activeHand.HasValue ? pinchUsesEyes : eyesAvailable;
            if (usingEyes && !eyesAvailable)
            {
                // A held eye-guided press must never release onto a head-guided target.
                ResetPinch();
                pinch = new Pinch(PinchPhase.Cancelled);
                return false;
            }

            pointer = usingEyes ? lastGaze : new Ray(head.position, head.forward);
            if (handAllowed)
            {
                Status = usingEyes ? "" : "眼动暂不可用 · 用头部指向并捏合";
                pinch = ReadPinch(head.parent, usingEyes);
            }
            else
            {
                Status = "请在系统设置授权手部追踪";
                ResetPinch();
            }
            return usingEyes || left.Tracked || right.Tracked;
#else
            return false;
#endif
        }

        internal void ResetPinch()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            left = default;
            right = default;
            leftSample = default;
            rightSample = default;
            activeHand = null;
            pinchUsesEyes = false;
#endif
        }

        internal void ClearFocus()
        {
            ActiveDevice = ActiveInputDevice.HeadActive;
            ResetPinch();
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            lastValidGazeAt = float.NegativeInfinity;
            checkPermissionAt = 0f;
#endif
        }

        internal void Resume()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            InputSystem.onEvent -= CapturePinchSample;
            InputSystem.onEvent += CapturePinchSample;
            checkPermissionAt = 0f;
#endif
        }

        internal void Stop()
        {
            ClearFocus();
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            InputSystem.onEvent -= CapturePinchSample;
            StopEyeTracking();
#endif
        }

        internal void Dispose()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            permissionsReady = false;
#endif
            Stop();
        }

#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
        private void StopEyeTracking()
        {
            lastValidGazeAt = float.NegativeInfinity;
            if (!eyeStarted)
                return;
            var stop = new EyeTrackingStopInfo();
            PXR_MotionTracking.StopEyeTracking(ref stop);
            eyeStarted = false;
            retryAt = 0f;
        }

        private Pinch ReadPinch(Transform trackingOrigin, bool usingEyes)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            bool handsActive = ActiveDevice == ActiveInputDevice.HandTrackingActive;
            bool wasHeld = left.Held || right.Held;
            bool leftPressed = UpdateHand(ref left, HandType.HandLeft, ref leftSample, handsActive, now);
            bool rightPressed = UpdateHand(ref right, HandType.HandRight, ref rightSample, handsActive, now);
            PinchPhase phase = PinchPhase.Held;
            if (activeHand.HasValue)
            {
                PinchState state = activeHand == HandType.HandLeft ? left : right;
                if (!state.Tracked || !state.Held)
                {
                    activeHand = null;
                    return new Pinch(state.Tracked ? PinchPhase.Released : PinchPhase.Cancelled);
                }
            }
            else
            {
                if (wasHeld || (!leftPressed && !rightPressed))
                    return default;
                activeHand = leftPressed ? HandType.HandLeft : HandType.HandRight;
                pinchUsesEyes = usingEyes;
                phase = PinchPhase.Began;
            }

            bool valid = TryReadWrist(activeHand.Value, trackingOrigin, out Vector3 position);
            return new Pinch(phase, position, valid);
        }

        private bool TryReadWrist(HandType hand, Transform trackingOrigin, out Vector3 position)
        {
            position = default;
            const int wristIndex = (int)HandJoint.JointWrist;
            const HandLocationStatus required = HandLocationStatus.PositionValid | HandLocationStatus.PositionTracked;
            if (joints.jointLocations == null || joints.jointLocations.Length != (int)HandJoint.JointMax)
                joints.jointLocations = new HandJointLocation[(int)HandJoint.JointMax];

            if (!PXR_HandTracking.GetJointLocations(hand, ref joints) || joints.isActive == 0 ||
                joints.jointLocations == null || joints.jointCount <= wristIndex ||
                joints.jointLocations.Length <= wristIndex)
                return false;

            var wrist = joints.jointLocations[wristIndex];
            if ((wrist.locationStatus & required) != required)
                return false;
            position = wrist.pose.Position.ToVector3();
            if (trackingOrigin)
                position = trackingOrigin.TransformPoint(position);
            return float.IsFinite(position.x) && float.IsFinite(position.y) && float.IsFinite(position.z);
        }

        private static bool AllPermissionsGranted() =>
            Permission.HasUserAuthorizedPermission(EyePermission) && Permission.HasUserAuthorizedPermission(HandPermission);

        private bool TryReadGaze(Transform trackingOrigin, out Ray gaze)
        {
            gaze = default;
            bool tracking = false;
            var state = new EyeTrackingState();
            int stateResult = PXR_MotionTracking.GetEyeTrackingState(ref tracking, ref state);
            if (stateResult != 0 || !tracking)
                return false;

            var request = gazeRequest;
            if (gazeData.eyeDatas == null || gazeData.eyeDatas.Length != (int)PerEyeUsage.EyeCount)
                gazeData.eyeDatas = new PerEyeData[(int)PerEyeUsage.EyeCount];
            for (int i = 0; i < gazeData.eyeDatas.Length; i++)
                gazeData.eyeDatas[i].SetVersion(PXR_MotionTracking.PXR_EYE_TRACKING_API_VERSION);
            int dataResult = PXR_MotionTracking.GetEyeTrackingData(ref request, ref gazeData);
            if (dataResult != 0 ||
                gazeData.eyeDatas == null || gazeData.eyeDatas.Length < (int)PerEyeUsage.EyeCount)
                return false;

            var combined = gazeData.eyeDatas[(int)PerEyeUsage.Combined];
            var leftEye = gazeData.eyeDatas[(int)PerEyeUsage.LeftEye];
            var rightEye = gazeData.eyeDatas[(int)PerEyeUsage.RightEye];
            if (combined.isPoseValid == 0 || (IsClosed(leftEye) && IsClosed(rightEye)))
                return false;

            // PXR reports a right-handed tracking pose. Convert it before applying the XR rig transform.
            var position = combined.pose.position;
            var orientation = combined.pose.orientation;
            var origin = new Vector3(position.x, position.y, -position.z);
            var rotation = new Quaternion(orientation.x, orientation.y, -orientation.z, -orientation.w);
            float rotationLength = Quaternion.Dot(rotation, rotation);
            if (!float.IsFinite(rotationLength) || rotationLength < 0.5f ||
                !float.IsFinite(origin.x) || !float.IsFinite(origin.y) || !float.IsFinite(origin.z))
                return false;

            Vector3 direction = rotation.normalized * Vector3.forward;
            if (trackingOrigin)
            {
                origin = trackingOrigin.TransformPoint(origin);
                direction = trackingOrigin.TransformDirection(direction);
            }
            gaze = new Ray(origin, direction);
            return true;
        }

        private static bool IsClosed(PerEyeData eye) => eye.isOpennessValid != 0 && eye.openness < 0.15f;
#endif
    }
}
