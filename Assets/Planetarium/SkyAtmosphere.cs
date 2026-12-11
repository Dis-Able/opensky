using System;
using CosineKitty;
using UnityEngine;

namespace Planetarium
{
    // CPU picking and stereo rendering share a linear table indexed by sine of altitude.
    internal sealed class SkyAtmosphere : IDisposable
    {
        private const int Intervals = 2048;
        private readonly Color[] samples = new Color[Intervals + 1];
        private readonly Texture2D table;
        private static readonly int TableId = Shader.PropertyToID("_PlanetariumAirTable");
        private static readonly int AirId = Shader.PropertyToID("_PlanetariumAir");
        private Vector4 settings;

        internal SkyAtmosphere()
        {
            for (int i = 0; i <= Intervals; ++i)
            {
                double y = 2.0 * i / Intervals - 1.0;
                double altitude = Math.Asin(y) * (180.0 / Math.PI);
                float forward = (float)Correction(altitude) * Mathf.Deg2Rad;
                // The standard formula can return a tiny negative value at the zenith.
                // Keep both poles fixed and bound the inverse solve even at the domain limits.
                double geometric = altitude;
                for (int step = 0; step < 8; step++)
                    geometric = altitude - Correction(geometric);
                float inverse = (float)(geometric - altitude) * Mathf.Deg2Rad;
                // Cap the optical path at the horizon and mirror it for below-ground exploration.
                double extraAir = Math.Max(0, 1 / Math.Sqrt(y * y + 0.0064) - 1);
                float transmission = (float)Math.Exp(-0.17 * extraAir);
                float blue = (float)Math.Exp(-0.085 * extraAir);
                samples[i] = new Color(forward, inverse, transmission, blue);
            }
            table = new Texture2D(samples.Length, 1, TextureFormat.RGBAHalf, false, true)
            {
                name = "Atmospheric refraction and transmission",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            table.SetPixels(samples);
            table.Apply(false, true);
            Shader.SetGlobalTexture(TableId, table);
            Shader.SetGlobalVector(AirId, Vector4.zero);
        }

        private static double Correction(double altitude) =>
            Math.Max(0.0, Astronomy.RefractionAngle(Refraction.Normal, altitude));

        internal void Configure(bool enabled, int pollution)
        {
            var next = new Vector4(enabled ? 1f : 0f, enabled ? pollution * 0.5f : 0f,
                (float)Intervals / samples.Length, 0.5f / samples.Length);
            if (settings == next)
                return;
            settings = next;
            Shader.SetGlobalVector(AirId, next);
        }

        internal Vector3 Bend(Vector3 direction, bool inverse)
        {
            float index = Mathf.Clamp01(direction.y * 0.5f + 0.5f) * Intervals;
            int lower = Mathf.Min(Intervals - 1, (int)index);
            Color sample = Color.LerpUnclamped(samples[lower], samples[lower + 1], index - lower);
            float angle = inverse ? sample.g : sample.r;
            Vector3 up = Vector3.up - direction.y * direction;
            return (direction + up * (angle / Mathf.Sqrt(Mathf.Max(up.sqrMagnitude, 1e-12f)))).normalized;
        }

        public void Dispose()
        {
            if (Shader.GetGlobalTexture(TableId) == table)
            {
                Shader.SetGlobalVector(AirId, Vector4.zero);
                Shader.SetGlobalTexture(TableId, null);
            }
            UnityEngine.Object.Destroy(table);
        }
    }
}
