using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Planetarium
{
    internal readonly struct DeepSkyAppearance
    {
        private static readonly DeepSkyAppearance Default = new(new Vector4(0.008f, 0.008f, 0.008f, 0.002f),
            1f, 0.64f, Vector4.zero, Vector4.zero);
        private static readonly Dictionary<string, DeepSkyAppearance> Profiles = Load();

        internal readonly Vector4 BlackAndNoise;
        internal readonly float Exposure;
        internal readonly float ColorStrength;
        internal readonly Vector4 ClusterA;
        internal readonly Vector4 ClusterB;

        private DeepSkyAppearance(Vector4 blackAndNoise, float exposure, float colorStrength,
            Vector4 clusterA, Vector4 clusterB)
        {
            BlackAndNoise = blackAndNoise;
            Exposure = exposure;
            ColorStrength = colorStrength;
            ClusterA = clusterA;
            ClusterB = clusterB;
        }

        internal static DeepSkyAppearance ForPlate(string code) =>
            Profiles.TryGetValue(code, out var profile) ? profile : Default;

        private static Dictionary<string, DeepSkyAppearance> Load()
        {
            var profiles = new Dictionary<string, DeepSkyAppearance>(StringComparer.Ordinal);
            var profileData = Resources.Load<TextAsset>("DeepSky/PlateAppearance");
            if (!profileData)
                return profiles;
            foreach (string line in profileData.text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] fields = line.Split('\t');
                if (fields.Length != 15)
                    throw new FormatException($"Deep-sky appearance record {fields[0]} has the wrong number of fields.");
                float Value(int index) => float.Parse(fields[index], CultureInfo.InvariantCulture);
                Vector4 Four(int index) => new(Value(index), Value(index + 1), Value(index + 2), Value(index + 3));
                profiles.Add(fields[0], new DeepSkyAppearance(Four(1), Value(5), Value(6), Four(7), Four(11)));
            }
            return profiles;
        }
    }
}
