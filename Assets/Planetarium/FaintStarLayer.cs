using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Planetarium
{
    internal sealed class FaintStarLayer : IDisposable
    {
        private const int RightAscensionBins = 24;
        private const int DeclinationBins = 12;
        private const float SourceFieldRadius = 13f;
        private const float RetentionSeconds = 8f;
        private readonly Sector[] sectors = new Sector[RightAscensionBins * DeclinationBins];
        private readonly Transform root;
        private readonly Material material;
        private bool loaded;

        private sealed class Sector
        {
            internal readonly List<(Vector3 Direction, float Magnitude, float ColorIndex)> Records = new();
            internal Vector3 Centre;
            internal float Threshold;
            internal MeshRenderer Renderer;
            internal Mesh Mesh;
            internal float LastSeen;
        }

        internal FaintStarLayer(Transform parent, Material starMaterial)
        {
            root = new GameObject("Faint stars in local magnification").transform;
            root.SetParent(parent, false);
            material = new Material(starMaterial);
            material.SetFloat("_FaintStars", 1f);
        }

        internal void Update(Vector3 worldAxis, float zoom, float darkness)
        {
            bool visible = zoom > 1.15f && darkness > 0.035f;
            if (visible && !loaded)
                Load();
            if (!loaded)
                return;

            Vector3 axis = root.InverseTransformDirection(worldAxis);
            float now = Time.unscaledTime;
            int constructionBudget = 2;
            foreach (var sector in sectors)
            {
                if (sector == null)
                    continue;
                bool nearby = visible && Vector3.Dot(sector.Centre, axis) >= sector.Threshold;
                if (nearby)
                {
                    sector.LastSeen = now;
                    if (!sector.Renderer && constructionBudget > 0)
                    {
                        sector.Mesh = SkyCatalogue.CreateFaintStarMesh(sector.Records);
                        sector.Mesh.UploadMeshData(true);
                        sector.Renderer = PlanetariumPrototype.AddMesh("HYG faint star sector", root, sector.Mesh, material);
                        // The GPU moves points outside the source sector near the lens shoulder.
                        sector.Renderer.localBounds = new Bounds(Vector3.zero, Vector3.one * 100f);
                        constructionBudget--;
                    }
                }
                if (!sector.Renderer)
                    continue;
                sector.Renderer.enabled = nearby;
                if (!nearby && now > sector.LastSeen + RetentionSeconds)
                    Evict(sector);
            }
        }

        private void Load()
        {
            loaded = true;
            var table = Resources.Load<TextAsset>("HygFaintStars");
            if (!table)
                return;
            using var records = new BinaryReader(new MemoryStream(table.bytes, false));
            while (records.BaseStream.Length - records.BaseStream.Position >= 16)
            {
                float ra = records.ReadSingle();
                float dec = records.ReadSingle();
                float magnitude = records.ReadSingle();
                float bv = records.ReadSingle();
                int x = Mathf.Clamp((int)(ra / 15f), 0, RightAscensionBins - 1);
                int y = Mathf.Clamp((int)((dec + 90f) / 15f), 0, DeclinationBins - 1);
                var sector = sectors[y * RightAscensionBins + x] ??= new Sector();
                Vector3 direction = SkyCatalogue.EquatorialDirection(ra, dec);
                sector.Centre += direction;
                sector.Records.Add((direction, magnitude, bv));
            }
            Resources.UnloadAsset(table);
            foreach (var sector in sectors)
            {
                if (sector == null)
                    continue;
                sector.Centre.Normalize();
                float edge = 1f;
                foreach (var record in sector.Records)
                    edge = Mathf.Min(edge, Vector3.Dot(sector.Centre, record.Direction));
                float sectorRadius = Mathf.Acos(Mathf.Clamp(edge, -1f, 1f));
                sector.Threshold = Mathf.Cos(sectorRadius + SourceFieldRadius * Mathf.Deg2Rad);
            }
        }

        private static void Evict(Sector sector)
        {
            UnityEngine.Object.Destroy(sector.Renderer.gameObject);
            UnityEngine.Object.Destroy(sector.Mesh);
            sector.Renderer = null;
            sector.Mesh = null;
        }

        public void Dispose()
        {
            foreach (var sector in sectors)
                if (sector?.Renderer)
                    Evict(sector);
            UnityEngine.Object.Destroy(root.gameObject);
            UnityEngine.Object.Destroy(material);
        }
    }
}
