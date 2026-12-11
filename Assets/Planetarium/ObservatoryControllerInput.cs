using ByteDance.PICO.XR;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;

namespace Planetarium
{
    internal sealed class ObservatoryControllerInput
    {
        internal readonly struct Sample
        {
            internal readonly Ray Pointer;
            internal readonly EyeHandInput.Pinch Trigger;
            internal readonly bool HasZoomAxis;
            internal readonly float ZoomAxis;

            internal Sample(Ray pointer, EyeHandInput.Pinch trigger, bool hasZoomAxis, float zoomAxis)
            {
                Pointer = pointer;
                Trigger = trigger;
                HasZoomAxis = hasZoomAxis;
                ZoomAxis = zoomAxis;
            }
        }

        private readonly Hand left = new();
        private readonly Hand right = new();
        private Hand active;
        private const float SwitchDelay = 0.10f;
        private float switchStartedAt = float.PositiveInfinity;

        internal void ConfirmClick() => active?.ConfirmClick();

        internal bool TryRead(Transform origin, out Sample sample)
        {
            bool wasHeld = active?.Held == true;
            bool hasLeft = left.TryRead(InputSystem.GetDevice<XRControllerWithRumble>(UnityEngine.InputSystem.CommonUsages.LeftHand) ??
                XRController.leftHand, origin, out Sample l);
            bool hasRight = right.TryRead(InputSystem.GetDevice<XRControllerWithRumble>(UnityEngine.InputSystem.CommonUsages.RightHand) ??
                XRController.rightHand, origin, out Sample r);
            bool lostActive = active != null && (active == left ? !hasLeft : !hasRight);
            if (active == null || lostActive)
            {
                active = hasRight ? right : hasLeft ? left : null;
            }

            sample = default;
            if (active == null)
                return false;

            Sample current = active == left ? l : r;
            if (lostActive && wasHeld)
            {
                sample = new Sample(current.Pointer, new EyeHandInput.Pinch(EyeHandInput.PinchPhase.Cancelled),
                    current.HasZoomAxis, 0f);
                return true;
            }

            bool triggerBusy = current.Trigger.Phase is EyeHandInput.PinchPhase.Held or EyeHandInput.PinchPhase.Released;
            if (!triggerBusy)
            {
                if (hasLeft && l.Trigger.Phase == EyeHandInput.PinchPhase.Began)
                    active = left;
                else if (hasRight && r.Trigger.Phase == EyeHandInput.PinchPhase.Began)
                    active = right;
                else if (hasLeft && Mathf.Abs(l.ZoomAxis) > 0f)
                    active = left;
                else if (hasRight && Mathf.Abs(r.ZoomAxis) > 0f)
                    active = right;
            }

            sample = active == left ? l : r;
            return true;
        }

        internal bool ChooseController(bool available, Sample sample, bool handRayValid, ActiveInputDevice device,
            EyeHandInput.PinchPhase handPhase, bool gestureActive, bool usingController, float now)
        {
            bool handStarted = handRayValid && handPhase == EyeHandInput.PinchPhase.Began;
            bool triggerStarted = sample.Trigger.Phase == EyeHandInput.PinchPhase.Began;
            bool controllerInput = triggerStarted || Mathf.Abs(sample.ZoomAxis) > 0f;
            // Direct input is immediate. An in-flight gesture belongs to its original source.
            if (!available || gestureActive || handStarted || controllerInput || !handRayValid)
            {
                switchStartedAt = float.PositiveInfinity;
                if (!available || gestureActive)
                    return available && usingController;
                if (handStarted)
                    return triggerStarted && device == ActiveInputDevice.ControllerActive;
                return true;
            }

            bool requested = device switch
            {
                ActiveInputDevice.ControllerActive => true,
                ActiveInputDevice.HandTrackingActive => false,
                _ => usingController
            };
            if (requested == usingController)
            {
                switchStartedAt = float.PositiveInfinity;
                return usingController;
            }
            // A transient device report should not flash a controller ray over the gaze UI.
            switchStartedAt = Mathf.Min(now, switchStartedAt);
            if (now - switchStartedAt < SwitchDelay)
                return usingController;
            switchStartedAt = float.PositiveInfinity;
            return requested;
        }

        internal void Reset()
        {
            left.Reset();
            right.Reset();
            active = null;
            switchStartedAt = float.PositiveInfinity;
        }

        private sealed class Hand
        {
            private XRController device;
            private PoseControl pointerPose;
            private ButtonControl triggerButton;
            private AxisControl triggerValue;
            private Vector2Control zoomStick;
            private bool armed;
            private bool held;
            internal bool Held => held;

            internal void ConfirmClick()
            {
                if (device is XRControllerWithRumble controller && controller.added)
                    controller.SendImpulse(0.18f, 0.025f);
            }

            internal bool TryRead(XRController controller, Transform origin, out Sample sample)
            {
                sample = default;
                if (controller != device)
                {
                    device = controller;
                    armed = false;
                    held = false;
                    pointerPose = device?.TryGetChildControl<PoseControl>("pointerPose");
                    triggerValue = device?.TryGetChildControl<AxisControl>("trigger");
                    triggerButton = device?.TryGetChildControl<ButtonControl>("triggerPressed") ??
                        device?.TryGetChildControl<ButtonControl>("select");
                    if (triggerButton == null && triggerValue == null)
                        triggerButton = device?.TryGetChildControl<ButtonControl>("primaryButton");
                    zoomStick = device?.TryGetChildControl<Vector2Control>("thumbstick") ??
                        device?.TryGetChildControl<Vector2Control>("primary2DAxis");
                }

                if (device == null || (triggerButton == null && triggerValue == null) || !device.isTracked.isPressed)
                {
                    Reset();
                    return false;
                }

                Vector3 position = device.devicePosition.ReadValue();
                Quaternion rotation = device.deviceRotation.ReadValue();
                var tracking = (InputTrackingState)device.trackingState.ReadValue();
                var aim = pointerPose?.ReadValue();
                if (aim.HasValue && aim.Value.isTracked && (aim.Value.trackingState & InputTrackingState.Rotation) != 0)
                {
                    rotation = aim.Value.rotation;
                    if ((aim.Value.trackingState & InputTrackingState.Position) != 0)
                        position = aim.Value.position;
                }
                else if ((tracking & InputTrackingState.Rotation) == 0)
                {
                    Reset();
                    return false;
                }

                float rotationLength = Quaternion.Dot(rotation, rotation);
                if (!float.IsFinite(rotationLength) || rotationLength < 0.5f ||
                    !float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z))
                {
                    Reset();
                    return false;
                }

                Vector3 direction = rotation.normalized * Vector3.forward;
                if (origin)
                {
                    position = origin.TransformPoint(position);
                    direction = origin.TransformDirection(direction);
                }

                bool pressed = triggerButton?.isPressed == true ||
                    (triggerButton == null && (triggerValue?.ReadValue() ?? 0f) > (held ? 0.48f : 0.62f));
                var phase = EyeHandInput.PinchPhase.None;
                if (pressed && (armed || held))
                    phase = held ? EyeHandInput.PinchPhase.Held : EyeHandInput.PinchPhase.Began;
                else if (held)
                    phase = EyeHandInput.PinchPhase.Released;
                held = pressed && (armed || held);
                armed = !pressed;

                float y = zoomStick?.ReadValue().y ?? 0f;
                const float deadZone = 0.23f;
                float amount = Mathf.Sign(y) * Mathf.InverseLerp(deadZone, 1f, Mathf.Abs(y));
                var trigger = new EyeHandInput.Pinch(phase, position, (tracking & InputTrackingState.Position) != 0);
                sample = new Sample(new Ray(position, direction), trigger, zoomStick != null, amount);
                return true;
            }

            internal void Reset()
            {
                armed = false;
                held = false;
            }
        }
    }
}
