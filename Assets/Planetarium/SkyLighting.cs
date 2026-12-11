using UnityEngine;

namespace Planetarium
{
    internal sealed class SkyLighting
    {
        internal const float LabelThreshold = 0.035f;
        private static readonly int SunProperty = Shader.PropertyToID("_ObservationSun");
        private static readonly int LightProperty = Shader.PropertyToID("_ObservationLight");

        internal float Starlight { get; private set; } = 1f;
        internal float Daylight { get; private set; }

        internal void Update(Vector3 sunDirection, bool passthrough, int exposure = 1)
        {
            float altitude = Mathf.Asin(Mathf.Clamp(sunDirection.y, -1f, 1f)) * Mathf.Rad2Deg;
            float day = Ramp(-5f, 10f, altitude);
            float twilight = Ramp(-17f, -3f, altitude) * (1f - Ramp(-2f, 12f, altitude));
            float star = 1f - Ramp(-13f, 1f, altitude);
            Daylight = passthrough ? 0f : day;
            Starlight = passthrough ? exposure switch
            {
                0 => Mathf.Lerp(0.22f, 0.55f, star),
                1 => Mathf.Lerp(0.57f, 0.82f, star),
                _ => 1f
            } : star;
            Shader.SetGlobalVector(SunProperty, sunDirection);
            Shader.SetGlobalVector(LightProperty,
                new Vector4(Daylight, passthrough ? 0f : twilight, Starlight, 0f));
        }

        private static float Ramp(float a, float b, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, value));
    }
}
