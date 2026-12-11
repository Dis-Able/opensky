using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace Planetarium
{
    internal sealed class HipsSurveyLayer : IDisposable
    {
        private const string Server = "https://irsa.ipac.caltech.edu/data/hips/CDS/DSS2/color";
        private const int BaseOrder = 2;
        private const int PatchOrder = 4;
        private const int PatchLimit = 40;
        private const int CacheLimit = 54;
        private const int Concurrency = 4;
        private const float RefreshInterval = 0.16f;
        private const float CandidateAngle = 0.10f * Mathf.Deg2Rad;
        private static readonly int MilkyWayEnabled = Shader.PropertyToID("_MilkyWayEnabled");
        private static readonly int FineTexture = Shader.PropertyToID("_FineTile");
        private static readonly int CoarseTexture = Shader.PropertyToID("_CoarseTile");
        private static readonly int FineTransform = Shader.PropertyToID("_FineTransform");
        private static readonly int CoarseTransform = Shader.PropertyToID("_CoarseTransform");
        private static readonly int Opacity = Shader.PropertyToID("_TileBlend");
        private static readonly int EdgeCoverage = Shader.PropertyToID("_EdgeCoverage");

        private readonly Transform root;
        private readonly Material material;
        private readonly MaterialPropertyBlock properties = new();
        private readonly Dictionary<(int Order, int Pixel), Download> cache = new();
        private readonly Dictionary<int, Patch> active = new();
        private readonly List<int> finished = new();
        private readonly List<(int Pixel, float Alignment)> candidates = new();
        private readonly HashSet<int> wanted = new();
        private readonly float[] candidateThresholds = new float[PatchOrder + 1];
        private float nextRefresh;
        private float stableOrderAt;
        private Vector3 candidateAxis;
        private float candidateRadius;
        private bool panoramaEnabled = true;
        private int candidateOrder = BaseOrder;
        private int pendingDownloads;

        private sealed class Download
        {
            internal Texture2D Texture;
            internal UnityWebRequest Request;
            internal float LastUsed;
            internal float RetryAt;
        }

        private sealed class Patch
        {
            internal Mesh Mesh;
            internal MeshRenderer Renderer;
            internal Texture2D Fine, Coarse;
            internal int FineOrder, CoarseOrder;
            internal float Fade, Mix;
            internal int[] Neighbors;
            internal bool NeedsBind = true;
            internal Vector4 BoundBlend, BoundEdges;
        }

        internal int VisibleTiles { get; private set; }
        internal int DownloadedTiles { get; private set; }
        internal string LastError { get; private set; }
        internal int Order { get; private set; } = BaseOrder;

        internal HipsSurveyLayer(Transform equatorialRoot, Texture2D panorama)
        {
            root = new GameObject("DSS2 color sky survey").transform;
            root.SetParent(equatorialRoot, false);
            material = new Material(Resources.Load<Shader>("DeepSky/HipsSurvey"));
            material.SetTexture("_MilkyWayPhoto", panorama);
        }

        internal void Update(Camera eye, SkyProjection projection, Vector3 worldAxis, float zoom, float darkness,
            bool enabled, bool showPanorama)
        {
            if (!enabled)
            {
                Suspend();
                return;
            }

            float now = Time.unscaledTime;
            if (pendingDownloads != 0)
                PollDownloads(now);
            if (zoom > 1.30f && darkness > 0.045f)
            {
                if (now >= nextRefresh)
                {
                    nextRefresh = now + RefreshInterval;
                    RefreshOrder(eye, zoom, now);
                    RefreshTiles(projection, worldAxis, now);
                }
            }
            else
            {
                wanted.Clear();
                nextRefresh = 0f;
            }

            if (panoramaEnabled != showPanorama)
            {
                panoramaEnabled = showPanorama;
                material.SetFloat(MilkyWayEnabled, showPanorama ? 1f : 0f);
            }
            RenderTiles();
        }

        private void RefreshOrder(Camera eye, float zoom, float now)
        {
            float pixels = Mathf.Max(720, eye.pixelHeight) / eye.fieldOfView * zoom * 58.6f;
            int wantedOrder = Mathf.Clamp(Mathf.CeilToInt(Mathf.Log(pixels * 1.7f / 512f, 2f)), BaseOrder, PatchOrder);
            if (wantedOrder != candidateOrder)
            {
                candidateOrder = wantedOrder;
                stableOrderAt = now + 0.28f;
            }
            if (now >= stableOrderAt)
                Order = candidateOrder;
        }

        private void RefreshTiles(SkyProjection projection, Vector3 worldAxis, float now)
        {
            Vector3 perpendicular = Vector3.Cross(worldAxis, Vector3.up);
            if (perpendicular.sqrMagnitude < 0.00001f)
                perpendicular = Vector3.Cross(worldAxis, Vector3.right);
            Vector3 edge = (worldAxis + perpendicular.normalized * Mathf.Tan(23f * Mathf.Deg2Rad)).normalized;
            Vector3 sourceAxis = projection.Unproject(worldAxis);
            float radius = Vector3.Angle(sourceAxis, projection.Unproject(edge)) * Mathf.Deg2Rad;
            Vector3 axis = root.InverseTransformDirection(sourceAxis);
            if ((axis - candidateAxis).sqrMagnitude > CandidateAngle * CandidateAngle ||
                Mathf.Abs(radius - candidateRadius) > CandidateAngle)
            {
                candidateAxis = axis;
                candidateRadius = radius;
                for (int order = 0; order <= PatchOrder; order++)
                    candidateThresholds[order] = Mathf.Cos(radius + 1.49f / (1 << order));
                candidates.Clear();
                for (int face = 0; face < 12; face++)
                    Collect(0, face, axis);
                candidates.Sort((a, b) => b.Alignment.CompareTo(a.Alignment));
            }
            int count = Mathf.Min(PatchLimit, candidates.Count);
            wanted.Clear();
            for (int i = 0; i < count; i++)
                wanted.Add(candidates[i].Pixel);

            // Coarse and fine images stay resident while bound, even if the viewer pauses or turns quickly.
            foreach (var pair in active)
            {
                Lookup(pair.Key, pair.Value.FineOrder, now);
                if (pair.Value.Mix < 1f)
                    Lookup(pair.Key, pair.Value.CoarseOrder, now);
            }

            int free = Concurrency - pendingDownloads;
            for (int index = 0; index < count && free > 0; index++)
            {
                int pixel = candidates[index].Pixel;
                if (!active.ContainsKey(pixel))
                    Request(pixel, BaseOrder, now, ref free);
            }
            for (int index = 0; index < count; index++)
            {
                int pixel = candidates[index].Pixel;
                int readyOrder = Order;
                Texture2D ready = Lookup(pixel, readyOrder, now);
                while (!ready && readyOrder > BaseOrder)
                    ready = Lookup(pixel, --readyOrder, now);
                if (!ready)
                {
                    if (Order > BaseOrder && cache.TryGetValue(TileKey(pixel, BaseOrder), out var coarse) &&
                        coarse.RetryAt > now)
                        Request(pixel, Order, now, ref free);
                    continue;
                }
                if (!active.TryGetValue(pixel, out var patch))
                {
                    Mesh mesh = HipsGeometry.CreateMesh(PatchOrder, pixel);
                    patch = new Patch
                    {
                        Mesh = mesh,
                        Renderer = PlanetariumPrototype.AddMesh(mesh.name, root, mesh, material),
                        Fine = ready,
                        FineOrder = readyOrder,
                        CoarseOrder = readyOrder,
                        Neighbors = HipsGeometry.Neighbors(PatchOrder, pixel),
                        Mix = 1f
                    };
                    active.Add(pixel, patch);
                }
                else if (readyOrder > patch.FineOrder && patch.Mix >= 1f)
                {
                    patch.Coarse = patch.Fine;
                    patch.CoarseOrder = patch.FineOrder;
                    patch.Fine = ready;
                    patch.FineOrder = readyOrder;
                    patch.Mix = 0f;
                    patch.NeedsBind = true;
                }
                if (Order > readyOrder && Order > patch.FineOrder)
                    Request(pixel, Order, now, ref free);
            }
        }

        private void RenderTiles()
        {
            float dt = Time.unscaledDeltaTime;
            finished.Clear();
            VisibleTiles = 0;
            foreach (var pair in active)
            {
                var patch = pair.Value;
                bool inView = wanted.Contains(pair.Key);
                patch.Fade = Mathf.MoveTowards(patch.Fade, inView ? 1f : 0f, dt * 2.4f);
                patch.Mix = Mathf.MoveTowards(patch.Mix, 1f, dt * 2.5f);
                if (!inView && patch.Fade <= 0f)
                    finished.Add(pair.Key);
                if (patch.Mix >= 1f && patch.Coarse)
                {
                    patch.Coarse = null;
                    patch.NeedsBind = true;
                }
            }
            foreach (int pixel in finished)
            {
                Remove(active[pixel]);
                active.Remove(pixel);
            }
            foreach (var pair in active)
            {
                int pixel = pair.Key;
                var patch = pair.Value;
                if (patch.Fade > 0.01f)
                    VisibleTiles++;
                var blend = new Vector4(Ease(patch.Fade), Ease(patch.Mix), 0f, 0f);
                var edges = new Vector4(NeighborFade(patch.Neighbors[0]), NeighborFade(patch.Neighbors[1]),
                    NeighborFade(patch.Neighbors[2]), NeighborFade(patch.Neighbors[3]));
                if (!patch.NeedsBind && patch.BoundBlend == blend && patch.BoundEdges == edges)
                    continue;

                patch.NeedsBind = false;
                patch.BoundBlend = blend;
                patch.BoundEdges = edges;
                properties.Clear();
                properties.SetTexture(FineTexture, patch.Fine);
                properties.SetTexture(CoarseTexture, patch.Coarse ? patch.Coarse : patch.Fine);
                properties.SetVector(FineTransform, HipsGeometry.ParentTransform(PatchOrder, pixel, patch.FineOrder));
                properties.SetVector(CoarseTransform, HipsGeometry.ParentTransform(PatchOrder, pixel, patch.CoarseOrder));
                properties.SetVector(Opacity, blend);
                properties.SetVector(EdgeCoverage, edges);
                patch.Renderer.SetPropertyBlock(properties);
            }
        }

        private static float Ease(float value) => value * value * (3f - 2f * value);

        private float NeighborFade(int pixel) => active.TryGetValue(pixel, out var patch) ? Ease(patch.Fade) : 0f;

        private void Collect(int order, int pixel, Vector3 axis)
        {
            float alignment = Vector3.Dot(HipsGeometry.Direction(order, pixel, 0.5f, 0.5f), axis);
            if (alignment < candidateThresholds[order])
                return;
            if (order == PatchOrder)
            {
                candidates.Add((pixel, alignment));
                return;
            }
            for (int child = 0; child < 4; child++)
                Collect(order + 1, pixel * 4 + child, axis);
        }

        private static (int Order, int Pixel) TileKey(int pixel, int order) =>
            (order, pixel >> (2 * (PatchOrder - order)));

        private Texture2D Lookup(int pixel, int order, float now)
        {
            if (!cache.TryGetValue(TileKey(pixel, order), out var item))
                return null;
            item.LastUsed = now;
            return item.Texture;
        }

        private void Request(int pixel, int order, float now, ref int free)
        {
            if (free <= 0)
                return;
            var key = TileKey(pixel, order);
            if (!cache.TryGetValue(key, out var item))
            {
                if (cache.Count >= CacheLimit && !EvictOldest(now))
                    return;
                item = new Download();
                cache.Add(key, item);
            }
            if (item.Texture || item.Request != null || item.RetryAt > now)
                return;
            string url = $"{Server}/Norder{key.Order}/Dir{key.Pixel / 10000 * 10000}/Npix{key.Pixel}.jpg";
            item.Request = UnityWebRequestTexture.GetTexture(url, true);
            item.Request.timeout = 9;
            item.Request.SendWebRequest();
            item.LastUsed = now;
            pendingDownloads++;
            free--;
        }

        private void PollDownloads(float now)
        {
            foreach (var item in cache.Values)
            {
                var request = item.Request;
                if (request == null || !request.isDone)
                    continue;
                if (request.result == UnityWebRequest.Result.Success)
                {
                    item.Texture = DownloadHandlerTexture.GetContent(request);
                    item.Texture.wrapMode = TextureWrapMode.Clamp;
                    item.Texture.filterMode = FilterMode.Bilinear;
                    DownloadedTiles++;
                }
                else
                {
                    LastError = request.error;
                    item.RetryAt = now + 25f;
                }
                request.Dispose();
                item.Request = null;
                pendingDownloads--;
            }
        }

        private bool EvictOldest(float now)
        {
            (int Order, int Pixel) oldest = default;
            float time = now - 1f;
            bool found = false;
            foreach (var pair in cache)
            {
                if (pair.Value.Request != null || pair.Value.LastUsed >= time)
                    continue;
                oldest = pair.Key;
                time = pair.Value.LastUsed;
                found = true;
            }
            if (!found)
                return false;
            UnityEngine.Object.Destroy(cache[oldest].Texture);
            cache.Remove(oldest);
            return true;
        }

        private void ClearActive()
        {
            foreach (var patch in active.Values)
                Remove(patch);
            active.Clear();
            wanted.Clear();
        }

        internal void Suspend()
        {
            if (pendingDownloads != 0)
                CancelDownloads();
            if (active.Count != 0 || wanted.Count != 0)
                ClearActive();
            nextRefresh = 0f;
            VisibleTiles = 0;
        }

        private void CancelDownloads()
        {
            foreach (var item in cache.Values)
            {
                if (item.Request == null)
                    continue;
                item.Request.Abort();
                item.Request.Dispose();
                item.Request = null;
            }
            pendingDownloads = 0;
        }

        private static void Remove(Patch patch)
        {
            patch.Renderer.enabled = false;
            UnityEngine.Object.Destroy(patch.Renderer.gameObject);
            UnityEngine.Object.Destroy(patch.Mesh);
        }

        public void Dispose()
        {
            Suspend();
            foreach (var item in cache.Values)
                UnityEngine.Object.Destroy(item.Texture);
            cache.Clear();
            UnityEngine.Object.Destroy(material);
            UnityEngine.Object.Destroy(root.gameObject);
        }
    }
}
