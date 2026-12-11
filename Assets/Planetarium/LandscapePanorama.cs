using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Planetarium
{
    internal enum LandscapeKind { Desert, Beach, Field, Prairie }

    internal readonly struct HorizonOcclusion
    {
        private readonly float[] profile;
        private readonly Quaternion worldToHorizontal;

        internal HorizonOcclusion(float[] profile, Quaternion worldToHorizontal)
        {
            this.profile = profile;
            this.worldToHorizontal = worldToHorizontal;
        }

        internal bool Obscures(Vector3 worldDirection) =>
            profile != null && LandscapePanorama.Obscures(profile, worldToHorizontal * worldDirection);
    }

    internal sealed class LandscapePanorama
    {
        internal readonly Texture2D Texture;
        internal readonly bool NaturallyLow;
        internal readonly float[] Horizon;
        internal readonly float[] LowHorizon;
        internal const float HorizonKnee = 0.034906585f; // 2 degrees
        internal const float HorizonScale = 0.42f;

        internal LandscapePanorama(LandscapeKind kind)
        {
            NaturallyLow = kind is LandscapeKind.Field or LandscapeKind.Prairie;
            Texture = Resources.Load<Texture2D>($"Landscapes/{kind}Panorama");
            var heights = Resources.Load<TextAsset>($"Landscapes/{kind}Horizon");
            if (!Texture || !heights)
                throw new InvalidOperationException($"Missing panorama or horizon for {kind}.");

            using var lines = new StringReader(heights.text);
            Horizon = new float[2048];
            LowHorizon = new float[Horizon.Length];
            for (int i = 0; i < Horizon.Length; i++)
            {
                Horizon[i] = float.Parse(lines.ReadLine(), CultureInfo.InvariantCulture);
                float high = Mathf.Max(0f, Horizon[i] - HorizonKnee);
                LowHorizon[i] = Horizon[i] - high * (1f - HorizonScale);
            }
        }

        internal static bool Obscures(float[] profile, Vector3 direction)
        {
            float azimuth = Mathf.Atan2(direction.x, direction.z);
            int width = profile.Length;
            float sample = Mathf.Repeat((azimuth / (2f * Mathf.PI) + 0.5f) * width, width);
            int index = Mathf.FloorToInt(sample);
            float height = Mathf.Lerp(profile[index], profile[(index + 1) % width], sample - index);
            return direction.y < Mathf.Sin(height);
        }
    }
}
