using System;
using System.Collections.Generic;
using UnityEngine;

namespace Planetarium
{
    internal sealed class DeepSkyMarkers
    {
        private readonly DeepSkyCatalogue catalogue;
        private readonly List<int> candidates = new();
        private readonly List<(int Index, float Rank)> ranked = new();
        private static readonly Comparison<(int Index, float Rank)> CompareRank =
            (a, b) => a.Rank == b.Rank ? a.Index.CompareTo(b.Index) : a.Rank.CompareTo(b.Rank);
        private float refreshAt;

        internal DeepSkyMarkers(DeepSkyCatalogue catalogue) => this.catalogue = catalogue;

        internal void Update(Vector3 equatorialView)
        {
            if (Time.unscaledTime < refreshAt)
                return;

            catalogue.Query(equatorialView, 86f, candidates);
            ranked.Clear();
            foreach (int i in candidates)
            {
                var entry = catalogue[i];
                float magnitude = float.IsFinite(entry.Magnitude) ? entry.Magnitude : 12f;
                if (entry.Highlight || entry.Photo != null || magnitude <= 11.4f)
                    ranked.Add((i, magnitude + (entry.Highlight ? -20f : entry.Photo != null ? -4f : 0f)));
            }
            ranked.Sort(CompareRank);
            refreshAt = Time.unscaledTime + 0.22f;
        }

        internal List<(int Index, float Rank)> Ranked => ranked;

        internal static bool IsVisible(DeepSkyCatalogue.Entry entry, float magnification) =>
            entry.Highlight || entry.Photo != null ||
            (float.IsFinite(entry.Magnitude) && entry.Magnitude <= Mathf.Lerp(5.8f, 11.4f, Mathf.InverseLerp(1f, 4f, magnification)));
    }
}
