using UnityEngine;

namespace Planetarium
{
    internal sealed class SkyAimMotion
    {
        private const float SteeringTime = 0.38f;
        private Vector3 angularVelocity;

        internal Vector3 Update(Vector3 current, Vector3 aim, float deltaTime, float zoom)
        {
            float step = Mathf.Min(deltaTime, 0.04f);
            if (step <= 0f)
                return current;

            float distance = Vector3.Angle(current, aim);
            Vector3 steering = Vector3.ProjectOnPlane(aim, current).normalized;
            if (distance > 179.9f && steering.sqrMagnitude < 0.5f)
            {
                Vector3 up = Mathf.Abs(current.y) < 0.95f ? Vector3.up : Vector3.right;
                steering = Vector3.Cross(current, up).normalized;
            }

            float magnification = Mathf.InverseLerp(1f, SkyProjection.MaximumZoom, zoom);
            float deadZone = Mathf.Lerp(0.35f, 0.62f, magnification);
            float maximumSpeed = Mathf.Lerp(32f, 18f, magnification);
            float acceleration = Mathf.Lerp(86f, 43f, magnification);
            float remaining = Mathf.Max(0f, distance - deadZone);
            float desiredSpeed = Mathf.Min(maximumSpeed, Mathf.Min(remaining / SteeringTime,
                Mathf.Sqrt(2f * acceleration * remaining)));
            // Keep momentum in the tangent plane as the lens turns or the gaze changes direction.
            angularVelocity = Vector3.ProjectOnPlane(angularVelocity, current);
            angularVelocity = Vector3.MoveTowards(angularVelocity, steering * desiredSpeed, acceleration * step);
            float speed = angularVelocity.magnitude;
            if (speed <= 0.0001f)
                return current;

            Vector3 travel = angularVelocity / speed;
            float turn = speed * step;
            if (turn >= remaining && remaining > 0f && Vector3.Dot(steering, travel) > 0.999f)
            {
                turn = remaining;
                angularVelocity = Vector3.zero;
            }
            float radians = turn * Mathf.Deg2Rad;
            return (current * Mathf.Cos(radians) + travel * Mathf.Sin(radians)).normalized;
        }

        internal void Reset() => angularVelocity = Vector3.zero;
    }
}
