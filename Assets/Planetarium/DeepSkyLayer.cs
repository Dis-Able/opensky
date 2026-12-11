using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Planetarium
{
    internal sealed class DeepSkyLayer : IDisposable
    {
        private const float Depth = 45f;
        private static readonly int Photo = Shader.PropertyToID("_Photo");
        private static readonly int PlateSettings = Shader.PropertyToID("_PlateSettings");
        private static readonly int PlateTone = Shader.PropertyToID("_PlateTone");
        private static readonly int PlateBlack = Shader.PropertyToID("_PlateBlack");
        private static readonly int ClusterA = Shader.PropertyToID("_ClusterA");
        private static readonly int ClusterB = Shader.PropertyToID("_ClusterB");
        private static readonly int DetailPhoto = Shader.PropertyToID("_DetailPhoto");
        private static readonly int MatchOpacity = Shader.PropertyToID("_PlanetariumDeepSkyPhotoVisibility");
        private const int DetailLimit = 3;
        private const float DetailActivationFraction = 0.75f;
        private const float DetailPrefetchZoom = 3.6f;
        private const float DetailDemandGrace = 0.7f;
        private const float CacheSeconds = 12f;
        private readonly Mesh photoMesh;
        private readonly Material material;
        private readonly Plate[] plates;
        private readonly Transform equatorialRoot;
        private readonly MaterialPropertyBlock properties = new();
        // Slot zero denotes an unmatched star. Keep this in sync with StarMarkers.shader.
        internal const int MatchSlots = 96;
        private readonly float[] matchOpacity = new float[MatchSlots];
        private bool matchOpacityBound;

        private sealed class Plate
        {
            internal DeepSkyTargets.Target Target;
            internal DeepSkyAppearance Appearance;
            internal MeshRenderer Renderer;
            internal ResourceRequest Pending;
            internal Texture2D Preview;
            internal Texture2D Detail;
            internal Texture2D BoundPreview;
            internal Texture2D BoundDetail;
            internal Vector4 BoundSettings;
            internal int RequestedLevel;
            internal float Opacity;
            internal float MinimumAlignment;
            internal float VisualWeight;
            internal float ZoomWeight;
            internal float DetailMix;
            internal float LastVisible;
            internal float LastDetailDemand = float.NegativeInfinity;
        }

        internal DeepSkyLayer(Transform equatorialRoot)
        {
            this.equatorialRoot = equatorialRoot;
            material = new Material(Resources.Load<Shader>("DeepSky/DeepSkyPhoto"));
            photoMesh = CreatePhotoMesh();
            plates = new Plate[DeepSkyTargets.Targets.Length];
            for (int i = 0; i < plates.Length; i++)
            {
                var target = DeepSkyTargets.Targets[i];
                var item = new GameObject($"{target.Code} – {target.Name}", typeof(MeshFilter), typeof(MeshRenderer));
                var transform = item.transform;
                transform.SetParent(equatorialRoot, false);
                Vector3 right = Vector3.Cross(Vector3.up, target.Direction).normalized;
                Vector3 up = Vector3.Cross(target.Direction, right);
                transform.localRotation = Quaternion.AngleAxis(-target.NorthLeft, target.Direction)
                    * Quaternion.LookRotation(target.Direction, up);
                item.GetComponent<MeshFilter>().sharedMesh = photoMesh;
                var renderer = item.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
                plates[i] = new Plate { Target = target, Appearance = DeepSkyAppearance.ForPlate(target.Code), Renderer = renderer };
                Place(plates[i]);
            }
        }

        internal void Update(Camera eye, SkyProjection projection, bool brighter, float starlight)
        {
            float now = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;
            float viewHalfHeight = eye.fieldOfView * 0.5f;
            float viewHalfWidth = Mathf.Atan(Mathf.Tan(viewHalfHeight * Mathf.Deg2Rad) *
                Mathf.Max(eye.aspect, 1f)) * Mathf.Rad2Deg;
            float outerView = Mathf.Min(84f, Mathf.Max(viewHalfHeight, viewHalfWidth) * 1.25f + 6f);
            float pixelsPerDegree = Mathf.Max(eye.pixelHeight, 720) / Mathf.Max(eye.fieldOfView, 1f);
            float darkAdaptation = Mathf.Pow(Mathf.Clamp01(starlight), 1.75f);
            bool matchOpacityChanged = !matchOpacityBound;
            int loadBudget = 2;
            for (int i = 0; i < plates.Length; i++)
            {
                var plate = plates[i];
                var target = plate.Target;
                Vector3 source = equatorialRoot.TransformDirection(target.Direction);
                Vector3 direction = projection.Project(source);
                float magnification = projection.Magnification(source);
                float extent = Mathf.Max(target.Footprint.x, target.Footprint.y) * magnification;
                float pixels = pixelsPerDegree * extent;
                float forward = Vector3.Dot(eye.transform.forward, direction);
                bool visible = starlight > 0.013f && pixels >= 1.8f &&
                    forward > Mathf.Cos((outerView + extent) * Mathf.Deg2Rad);
                if (visible)
                    plate.LastVisible = now;

                if (plate.Pending != null && plate.Pending.isDone)
                {
                    var texture = plate.Pending.asset as Texture2D;
                    if (plate.RequestedLevel == 2)
                        plate.Detail = texture;
                    else
                        plate.Preview = texture;
                    plate.Pending = null;
                }

                bool wantsDetail = visible && target.HasDetail && plate.Preview &&
                    (magnification >= DetailPrefetchZoom ||
                        pixels >= DetailActivationFraction * Mathf.Max(plate.Preview.width, plate.Preview.height));
                if (wantsDetail)
                    plate.LastDetailDemand = now;
                if (visible && loadBudget > 0 && plate.Pending == null)
                {
                    if (!plate.Preview && plate.RequestedLevel == 0)
                    {
                        Request(plate, 1);
                        loadBudget--;
                    }
                    else if (wantsDetail && !plate.Detail && plate.RequestedLevel == 1 && ReserveDetail(plate, now))
                    {
                        Request(plate, 2);
                        loadBudget--;
                    }
                }

                if (!visible && plate.Pending == null && now - plate.LastVisible > CacheSeconds)
                    Evict(plate);

                float targetOpacity = visible && plate.Preview
                    ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.8f, 13f, pixels)) : 0f;
                plate.Opacity = Mathf.MoveTowards(plate.Opacity, targetOpacity, dt * 4.7f);
                plate.DetailMix = Mathf.MoveTowards(plate.DetailMix, plate.Detail ? 1f : 0f, dt * 4.5f);
                plate.Renderer.enabled = plate.Opacity > 0.001f && plate.Preview;
                if (plate.Renderer.enabled)
                {
                    plate.ZoomWeight = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1f, 3.4f, magnification));
                    // Use the unzoomed altitude. The lower celestial hemisphere is observable when terrain is hidden.
                    float airMass = 1f / Mathf.Sqrt(source.y * source.y + 0.0144f);
                    float transmission = projection.HasAtmosphere ? 1f : Mathf.Exp(-0.14f * Mathf.Max(0f, airMass - 1f));
                    plate.VisualWeight = plate.Opacity * darkAdaptation * transmission *
                        Mathf.Lerp(0.77f, 1f, plate.ZoomWeight) * (brighter ? 1.42f : 1f);
                    Bind(plate);
                }
                if (i + 1 < MatchSlots)
                {
                    float weight = plate.Renderer.enabled ? Mathf.Clamp01(plate.VisualWeight) : 0f;
                    if (matchOpacity[i + 1] != weight)
                    {
                        matchOpacity[i + 1] = weight;
                        matchOpacityChanged = true;
                    }
                }
            }
            if (matchOpacityChanged)
            {
                Shader.SetGlobalFloatArray(MatchOpacity, matchOpacity);
                matchOpacityBound = true;
            }
        }

        internal DeepSkyTargets.Target Hit(Vector3 sourceDirection, Vector3 equatorialAim,
            Vector3 displayDirection, SkyProjection projection)
        {
            Vector3 origin = equatorialRoot.position;
            float best = 0f;
            float centreLimit = Mathf.Cos(0.85f * Mathf.Deg2Rad);
            DeepSkyTargets.Target found = null;
            foreach (var plate in plates)
            {
                if (plate.Opacity < 0.20f || Vector3.Dot(equatorialAim, plate.Target.Direction) < plate.MinimumAlignment ||
                    !plate.Renderer.enabled)
                    continue;
                var plane = plate.Renderer.transform;
                float dot = Vector3.Dot(plane.forward, sourceDirection);
                if (dot <= 0f)
                    continue;
                Vector3 sample = plane.InverseTransformPoint(origin + sourceDirection * (Depth / dot));
                float edge = Mathf.Max(Mathf.Abs(sample.x), Mathf.Abs(sample.y));
                if (edge > 1f)
                    continue;
                Vector3 centre = projection.Project(plane.forward);
                float alignment = Vector3.Dot(centre, displayDirection);
                bool central = alignment >= centreLimit;
                if (edge > 0.8f && !central)
                    continue;
                float score = central ? 1f + Mathf.InverseLerp(centreLimit, 1f, alignment) :
                    (1f - edge) * plate.Opacity;
                if (score > best)
                {
                    best = score;
                    found = plate.Target;
                }
            }
            return found;
        }

        private bool ReserveDetail(Plate incoming, float now)
        {
            int count = 0;
            Plate oldest = null;
            foreach (var plate in plates)
            {
                if (!plate.Detail && !(plate.Pending != null && plate.RequestedLevel == 2))
                    continue;
                count++;
                if (plate.Detail && plate != incoming && now - plate.LastDetailDemand >= DetailDemandGrace &&
                    (oldest == null || plate.LastDetailDemand < oldest.LastDetailDemand))
                    oldest = plate;
            }
            if (count < DetailLimit)
                return true;
            if (oldest == null)
                return false;
            Resources.UnloadAsset(oldest.Detail);
            oldest.Detail = null;
            oldest.DetailMix = 0f;
            if (oldest.Renderer.enabled)
                Bind(oldest);
            oldest.RequestedLevel = 1;
            return true;
        }

        private static void Request(Plate plate, int level)
        {
            string suffix = level == 1 ? "Preview" : "";
            plate.Pending = Resources.LoadAsync<Texture2D>($"DeepSky/{plate.Target.Code}{suffix}");
            plate.RequestedLevel = level;
        }

        private void Bind(Plate plate)
        {
            var target = plate.Target;
            var detail = plate.Detail ? plate.Detail : plate.Preview;
            var settings = new Vector4(plate.VisualWeight, target.CircularPlate ? 1f : 0f, plate.ZoomWeight, plate.DetailMix);
            if (plate.BoundPreview == plate.Preview && plate.BoundDetail == detail && plate.BoundSettings == settings)
                return;

            plate.BoundPreview = plate.Preview;
            plate.BoundDetail = detail;
            plate.BoundSettings = settings;
            var appearance = plate.Appearance;
            properties.Clear();
            properties.SetTexture(Photo, plate.Preview);
            properties.SetTexture(DetailPhoto, detail);
            properties.SetVector(PlateSettings, settings);
            properties.SetVector(PlateTone, new Vector4(appearance.Exposure * Mathf.Lerp(0.70f, 1.17f, target.Gain / 1.10f),
                appearance.ColorStrength, 0f, 0f));
            properties.SetVector(PlateBlack, appearance.BlackAndNoise);
            properties.SetVector(ClusterA, appearance.ClusterA);
            properties.SetVector(ClusterB, appearance.ClusterB);
            plate.Renderer.SetPropertyBlock(properties);
        }

        private static void Evict(Plate plate)
        {
            if (!plate.Preview && !plate.Detail)
                return;
            plate.Renderer.SetPropertyBlock(null);
            if (plate.Preview)
                Resources.UnloadAsset(plate.Preview);
            if (plate.Detail)
                Resources.UnloadAsset(plate.Detail);
            plate.Preview = null;
            plate.Detail = null;
            plate.BoundPreview = null;
            plate.BoundDetail = null;
            plate.Opacity = 0f;
            plate.DetailMix = 0f;
            plate.RequestedLevel = 0;
        }

        private static void Place(Plate plate)
        {
            var target = plate.Target;
            var transform = plate.Renderer.transform;
            Vector2 half = Depth * target.TangentHalf;
            transform.localScale = new Vector3(half.x * target.AxisSign.x, half.y * target.AxisSign.y, 1f);
            Vector2 offset = Vector2.one - 2f * target.ReferencePixel;
            Vector2 farCorner = Vector2.Scale(target.TangentHalf,
                new Vector2(1f + Mathf.Abs(offset.x), 1f + Mathf.Abs(offset.y)));
            plate.MinimumAlignment = 1f / Mathf.Sqrt(1f + farCorner.sqrMagnitude) - 0.00001f;
            transform.localPosition = target.Direction * Depth +
                transform.localRotation * new Vector3(offset.x * transform.localScale.x, offset.y * transform.localScale.y);
            // Projection runs on the GPU, beyond the source quad's unprojected bounds.
            plate.Renderer.localBounds = new Bounds(Vector3.zero, new Vector3(4f * Depth / half.x, 4f * Depth / half.y, 4f * Depth));
        }

        private static Mesh CreatePhotoMesh()
        {
            // Sample the lens projection across photographs that span the transition zone.
            const int divisions = 18;
            const int row = divisions + 1;
            var vertices = new Vector3[row * row];
            var uv = new Vector2[vertices.Length];
            var indices = new int[divisions * divisions * 6];
            int index = 0;
            for (int y = 0; y < row; y++)
            {
                for (int x = 0; x < row; x++)
                {
                    int corner = y * row + x;
                    uv[corner] = new Vector2((float)x / divisions, (float)y / divisions);
                    vertices[corner] = new Vector3(2f * uv[corner].x - 1f, 2f * uv[corner].y - 1f);
                    if (x == divisions || y == divisions)
                        continue;

                    indices[index++] = corner;
                    indices[index++] = corner + row;
                    indices[index++] = corner + 1;
                    indices[index++] = corner + row;
                    indices[index++] = corner + row + 1;
                    indices[index++] = corner + 1;
                }
            }

            return new Mesh { name = "Deep-sky image plane", vertices = vertices, uv = uv, triangles = indices };
        }

        public void Dispose()
        {
            // ResourceRequest cannot be cancelled. A late callback that force-unloads its
            // asset would also invalidate the same texture in a newly loaded scene.
            foreach (var plate in plates)
            {
                if (plate.Renderer)
                    plate.Renderer.SetPropertyBlock(null);
                plate.Pending = null;
                plate.Detail = plate.Preview = plate.BoundDetail = plate.BoundPreview = null;
            }
            Array.Clear(matchOpacity, 0, matchOpacity.Length);
            Shader.SetGlobalFloatArray(MatchOpacity, matchOpacity);
            UnityEngine.Object.Destroy(photoMesh);
            UnityEngine.Object.Destroy(material);
        }
    }
}
