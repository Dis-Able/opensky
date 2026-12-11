using TMPro;
using System;
using System.Collections.Generic;
using CosineKitty;
using UnityEngine;
using UnityEngine.Rendering;

namespace Planetarium
{

    internal readonly struct SkyProjection
    {
        internal const float MaximumZoom = 4f;
        internal const float PointMarkerGap = 0.0052f;
        // Perspective radii are tan(14°) and tan(40°). The exterior is the original sky.
        private const float CoreRadius = 0.249328f;
        private const float OuterRadius = 0.839100f;
        private const float OuterCosine = 0.7660444f;
        private const float ShoulderWidth = OuterRadius - CoreRadius;
        private const float HalfShoulder = ShoulderWidth * 0.5f;
        private const float MiddleRadius = CoreRadius + HalfShoulder;
        private static readonly int CenterProperty = Shader.PropertyToID("_PlanetariumCenter");
        private static readonly int ZoomProperty = Shader.PropertyToID("_PlanetariumZoom");
        private static readonly int LensGeometryProperty = Shader.PropertyToID("_PlanetariumLensGeometry");
        private static readonly int LensCurveProperty = Shader.PropertyToID("_PlanetariumLensCurve");

        private readonly Vector3 axis;
        private readonly float zoom;
        private readonly float inverseZoom;
        private readonly float coreSourceRadius;
        private readonly float middleSourceRadius;
        private readonly float innerCurve;
        private readonly float outerCurve;

        private readonly SkyAtmosphere atmosphere;
        internal bool HasAtmosphere => atmosphere != null;

        internal SkyProjection(Vector3 axis, float zoom) : this(axis, zoom, null) { }

        internal SkyProjection(Vector3 axis, float zoom, SkyAtmosphere atmosphere)
        {
            this.atmosphere = atmosphere;
            this.axis = axis;
            this.zoom = zoom;
            inverseZoom = 1f / zoom;
            coreSourceRadius = CoreRadius * inverseZoom;
            // Join two quadratic inverse curves with matching slope at the middle and at both ends.
            float middleSlope = 2f * (OuterRadius - coreSourceRadius) / ShoulderWidth - (inverseZoom + 1f) * 0.5f;
            innerCurve = (middleSlope - inverseZoom) / ShoulderWidth;
            outerCurve = (middleSlope - 1f) / ShoulderWidth;
            middleSourceRadius = coreSourceRadius + HalfShoulder * (inverseZoom + innerCurve * HalfShoulder);
        }

        internal void SetShaderView(Vector3 position)
        {
            Shader.SetGlobalVector(CenterProperty, position);
            Shader.SetGlobalVector(ZoomProperty, new Vector4(axis.x, axis.y, axis.z, zoom));
            Shader.SetGlobalVector(LensGeometryProperty, new Vector4(CoreRadius, MiddleRadius, OuterRadius, OuterCosine));
            Shader.SetGlobalVector(LensCurveProperty, new Vector4(coreSourceRadius, middleSourceRadius, innerCurve, outerCurve));
        }

        internal bool IsMagnified => zoom > 1f;

        internal float Magnification(Vector3 direction)
        {
            if (zoom <= 1f)
                return 1f;
            float axial = Vector3.Dot(Apparent(direction), axis);
            if (axial <= OuterCosine)
                return 1f;
            float radius = Mathf.Sqrt(Mathf.Max(0f, 1f - axial * axial)) / axial;
            return radius < 0.0001f ? zoom : DisplayRadius(radius) / radius;
        }

        internal Vector3 Apparent(Vector3 direction) => atmosphere?.Bend(direction, false) ?? direction;

        internal Vector3 Project(Vector3 direction) => Map(Apparent(direction), false);

        internal Vector3 Unproject(Vector3 direction)
        {
            Vector3 apparent = Map(direction, true);
            return atmosphere?.Bend(apparent, true) ?? apparent;
        }

        internal SkyProjection LensOnly => new(axis, zoom);

        private Vector3 Map(Vector3 direction, bool inverse)
        {
            float axial = Vector3.Dot(direction, axis);
            if (zoom <= 1f || axial <= OuterCosine)
                return direction;

            Vector3 tangent = direction - axial * axis;
            float radius = tangent.magnitude / axial;
            if (radius < 0.000001f)
                return direction;

            float mappedRadius = inverse ? SourceRadius(radius) : DisplayRadius(radius);
            return (axis + tangent * (mappedRadius / (radius * axial))).normalized;
        }

        private float SourceRadius(float radius)
        {
            if (radius <= CoreRadius)
                return radius * inverseZoom;
            if (radius <= MiddleRadius)
            {
                float offset = radius - CoreRadius;
                return coreSourceRadius + offset * (inverseZoom + innerCurve * offset);
            }

            float fromEdge = OuterRadius - radius;
            return OuterRadius - fromEdge * (1f + outerCurve * fromEdge);
        }

        private float DisplayRadius(float radius)
        {
            if (radius <= coreSourceRadius)
                return radius * zoom;
            if (radius <= middleSourceRadius)
                return CoreRadius + SolveRadius(radius - coreSourceRadius, inverseZoom, innerCurve);
            return OuterRadius - SolveRadius(OuterRadius - radius, 1f, outerCurve);
        }

        // The positive root of curvature * r² + slope * r = distance, including zero curvature.
        private static float SolveRadius(float distance, float slope, float curvature) =>
            2f * distance / (slope + Mathf.Sqrt(slope * slope + 4f * curvature * distance));
    }

    internal sealed class SolarSystem
    {
        private const float Radius = 46f;
        internal const double KilometersPerAu = 149597870.7;
        private static readonly int TintProperty = Shader.PropertyToID("_MarkerTint");
        private static readonly int DayVisibilityProperty = Shader.PropertyToID("_DayVisibility");

        internal sealed class Target
        {
            internal readonly Body Body;
            internal readonly string Name;
            internal readonly string Kind;
            internal readonly Color Tint;
            internal readonly double RadiusKm;
            internal Vector3 LocalDirection;
            internal Vector3 Direction => Marker.parent.TransformDirection(LocalDirection);
            internal Equatorial Equatorial;
            internal IllumInfo Illumination;
            internal Transform Marker;
            internal MeshRenderer Renderer;
            internal float AngularRadius;
            internal Texture2D Surface;
            internal Vector3 Light, North, Prime, East;
            internal bool VisibleInDaylight => Body == Body.Sun || Body == Body.Moon;

            internal float MarkerGap(float magnification)
            {
                float radius = AngularRadius * (Body == Body.Saturn ? 2.4f : 1f) * magnification;
                return Mathf.Max(SkyProjection.PointMarkerGap, Mathf.Sin(radius) + 0.0032f);
            }

            internal Target(Body body, string name, string kind, Color tint, double radiusKm)
            {
                Body = body;
                Name = name;
                Kind = kind;
                Tint = tint;
                RadiusKm = radiusKm;
            }
        }

        internal readonly Target[] Targets =
        {
            new(Body.Sun, "太阳", "恒星", new Color(1f, 0.86f, 0.54f), 695700),
            new(Body.Moon, "月球", "地球的天然卫星", new Color(0.83f, 0.86f, 0.94f), 1737.4),
            new(Body.Mercury, "水星", "行星", new Color(0.75f, 0.72f, 0.68f), 2439.7),
            new(Body.Venus, "金星", "行星", new Color(1f, 0.89f, 0.65f), 6051.8),
            new(Body.Mars, "火星", "行星", new Color(0.95f, 0.52f, 0.36f), 3389.5),
            new(Body.Jupiter, "木星", "行星", new Color(1f, 0.82f, 0.61f), 71492),
            new(Body.Saturn, "土星", "行星", new Color(0.97f, 0.84f, 0.6f), 60268),
            new(Body.Uranus, "天王星", "行星", new Color(0.56f, 0.88f, 0.91f), 25559),
            new(Body.Neptune, "海王星", "行星", new Color(0.49f, 0.66f, 1f), 24764)
        };
        private readonly Mesh disc;
        private readonly Material pointMaterial;
        private readonly Material discMaterial;
        private readonly Material portraitMaterial;
        private readonly MaterialPropertyBlock properties = new();
        private RenderTexture portrait;
        internal Vector3 SunDirection => Targets[0].Direction;

        internal SolarSystem(Transform parent, Material template)
        {
            disc = new Mesh
            {
                name = "Solar system marker",
                vertices = new[] { new Vector3(-1, -1), new Vector3(1, -1), new Vector3(-1, 1), new Vector3(1, 1) },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one },
                colors = new[] { Color.white, Color.white, Color.white, Color.white },
                triangles = new[] { 0, 2, 1, 2, 3, 1 }
            };
            // The shared star shader needs the local centre and deep-sky photo match for each vertex.
            disc.SetUVs(1, new Vector3[disc.vertexCount]);
            disc.SetUVs(2, new Vector2[disc.vertexCount]);
            pointMaterial = new Material(template) { renderQueue = 2983 };
            pointMaterial.SetFloat("_PointSprites", 1f);
            var bodyShader = Resources.Load<Shader>("SolarBody");
            discMaterial = new Material(bodyShader) { renderQueue = 2983 };
            portraitMaterial = new Material(bodyShader);

            foreach (Target target in Targets)
            {
                var item = new GameObject(target.Name, typeof(MeshFilter), typeof(MeshRenderer));
                item.transform.SetParent(parent, false);
                target.Marker = item.transform;
                item.GetComponent<MeshFilter>().sharedMesh = disc;
                var renderer = item.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = pointMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                target.Renderer = renderer;
                string imageName = target.Body == Body.Venus ? "venus_atmosphere" : target.Body.ToString().ToLowerInvariant();
                target.Surface = Resources.Load<Texture2D>($"SolarBodies/{imageName}");
            }
        }

        internal void Update(AstroTime time, Observer observer, Quaternion equatorialToHorizontal)
        {
            foreach (Target target in Targets)
            {
                var eq = Astronomy.Equator(target.Body, time, observer, EquatorEpoch.J2000, Aberration.Corrected);
                target.Equatorial = eq;
                target.Illumination = Astronomy.Illumination(target.Body, time);
                var e = eq.vec;
                target.LocalDirection = equatorialToHorizontal * new Vector3((float)e.x, (float)e.z, (float)e.y).normalized;
                target.AngularRadius = (float)Math.Asin(target.RadiusKm / (eq.dist * KilometersPerAu));
                target.Marker.localPosition = target.LocalDirection * Radius;
                target.Marker.localRotation = Quaternion.FromToRotation(Vector3.forward, target.LocalDirection);
            }

            foreach (Target target in Targets)
            {
                var bodyToView = Quaternion.Inverse(target.Marker.localRotation);
                var axis = Astronomy.RotationAxis(target.Body, time);
                float ra = (float)(axis.ra * 15) * Mathf.Deg2Rad;
                Vector3 node = new(-Mathf.Sin(ra), 0f, Mathf.Cos(ra));
                Vector3 north = new((float)axis.north.x, (float)axis.north.z, (float)axis.north.y);
                Vector3 prime = Quaternion.AngleAxis(-(float)(axis.spin % 360), north) * node;
                Vector3 east = Vector3.Cross(prime, north);
                Vector3 ToDisc(Vector3 value)
                {
                    Vector3 relative = bodyToView * (equatorialToHorizontal * value);
                    return new Vector3(relative.x, relative.y, -relative.z);
                }
                target.North = ToDisc(north);
                target.Prime = ToDisc(prime);
                target.East = ToDisc(east);
                Vector3 offset = Targets[0].LocalDirection * (float)Targets[0].Equatorial.dist -
                    target.LocalDirection * (float)target.Equatorial.dist;
                var light = bodyToView * offset.normalized;
                target.Light = new Vector3(light.x, light.y, -light.z);
            }
        }

        internal void UpdateView(SkyProjection projection, Camera eye)
        {
            float anglePerPixel = eye.fieldOfView * Mathf.Deg2Rad / Mathf.Max(eye.pixelHeight, 720);
            foreach (var target in Targets)
            {
                float zoom = projection.Magnification(target.Direction);
                float ring = target.Body == Body.Saturn ? 2.4f : 1f;
                float size = Radius * Mathf.Tan(target.AngularRadius) * ring;
                bool resolved = target.VisibleInDaylight || target.AngularRadius * zoom * ring > anglePerPixel * 1.4f;
                var material = resolved ? discMaterial : pointMaterial;
                if (target.Renderer.sharedMaterial != material)
                    target.Renderer.sharedMaterial = material;
                properties.Clear();
                if (resolved)
                {
                    SetSurface(target, ring);
                }
                else
                {
                    float strength = SkyCatalogue.StarStrength((float)target.Illumination.mag);
                    properties.SetColor(TintProperty, target.Tint * Mathf.Lerp(0.12f, 1.12f, strength));
                    properties.SetFloat(DayVisibilityProperty, 0f);
                    size = Radius * Mathf.Lerp(0.0010f, 0.00325f, strength);
                }
                target.Marker.localScale = new Vector3(size, size, 1f);
                float bounds = 4f * Radius;
                target.Renderer.localBounds = new Bounds(Vector3.zero, new Vector3(bounds / size, bounds / size, bounds));
                target.Renderer.SetPropertyBlock(properties);
            }
        }

        internal Texture DrawPortrait(Target target)
        {
            if (!portrait)
                portrait = new RenderTexture(384, 384, 0, RenderTextureFormat.ARGB32) { name = "Selected planet portrait" };
            var surface = target.Surface ? target.Surface : Texture2D.whiteTexture;
            // Keep body north at the top of the card while the sky disc retains its observed roll.
            float roll = Mathf.Atan2(target.North.x, target.North.y) * Mathf.Rad2Deg;
            Quaternion upright = Quaternion.AngleAxis(roll, Vector3.forward);
            portraitMaterial.SetVector("_BodyLight", upright * target.Light);
            portraitMaterial.SetVector("_BodyNorth", upright * target.North);
            portraitMaterial.SetVector("_BodyPrime", upright * target.Prime);
            portraitMaterial.SetVector("_BodyEast", upright * target.East);
            portraitMaterial.SetVector("_BodyOptions", Options(target, target.Body == Body.Saturn ? 2.4f : 1f));
            portraitMaterial.SetVector("_BodyTint", BodyTint(target));
            Graphics.Blit(surface, portrait, portraitMaterial, 1);
            return portrait;
        }

        private void SetSurface(Target target, float ring)
        {
            properties.SetTexture("_MainTex", target.Surface ? target.Surface : Texture2D.whiteTexture);
            properties.SetVector("_BodyLight", target.Light);
            properties.SetVector("_BodyNorth", target.North);
            properties.SetVector("_BodyPrime", target.Prime);
            properties.SetVector("_BodyEast", target.East);
            properties.SetVector("_BodyOptions", Options(target, ring));
            properties.SetVector("_BodyTint", BodyTint(target));
        }

        private static Vector4 Options(Target target, float ring) => new(
            target.Body == Body.Sun ? 1 : 0, target.Body == Body.Saturn ? 1 : 0, ring, target.Surface ? 1 : 0);

        private static Vector4 BodyTint(Target target) => new(target.Tint.r, target.Tint.g, target.Tint.b,
            target.Body == Body.Moon ? 0.84f : 0f);

        internal void Dispose()
        {
            UnityEngine.Object.Destroy(disc);
            UnityEngine.Object.Destroy(pointMaterial);
            UnityEngine.Object.Destroy(discMaterial);
            UnityEngine.Object.Destroy(portraitMaterial);
            if (portrait)
                UnityEngine.Object.Destroy(portrait);
        }
    }

    internal sealed class SkyLabels
    {
        internal const float Radius = 28f;
        internal const float TextScale = 0.011f;
        internal const int StarTextSize = 33;
        private const int BodyTextSize = 37;
        private const int FigureTextSize = 36;
        private const int DeepSkyTextSize = 33;
        private const float FigureCharacterSpacing = 20f;
        private const float NamedStarMagnitudeLimit = 2.75f;
        private const int StarLabelsInView = 9;
        private static readonly Color32 BodyInk = new(226, 224, 255, 255);
        private static readonly Color32 StarInk = new(215, 223, 243, 244);
        private static readonly Color32 FigureInk = new(126, 196, 196, 242);
        private static readonly Color32 DeepSkyInk = new(165, 203, 225, 244);
        private readonly TextMeshPro[] labels = new TextMeshPro[32];
        private readonly Rect[] occupied = new Rect[32];
        private readonly Rect[] hitBounds = new Rect[32];
        private readonly int[] targets = new int[32];
        private readonly List<int> namedStars = new();
        private readonly TMP_FontAsset figureFont;
        private readonly TMP_FontAsset deepSkyFont;
        private readonly Material deepSkyOutline;
        private readonly DeepSkyCatalogue deepSky;
        private readonly DeepSkyMarkers markers;
        private readonly TMP_FontAsset objectFont;
        private readonly Camera camera;
        private readonly SkyCatalogue catalogue;
        private readonly ChineseSkyCulture chineseSky;
        private int shown;

        internal SkyLabels(Transform parent, Camera camera, TMP_FontAsset figureFont, TMP_FontAsset objectFont, SkyCatalogue catalogue,
            TMP_FontAsset deepSkyFont, Material deepSkyOutline, DeepSkyCatalogue deepSky, ChineseSkyCulture chineseSky)
        {
            this.camera = camera;
            this.catalogue = catalogue;
            this.figureFont = figureFont;
            this.objectFont = objectFont;
            this.deepSkyFont = deepSkyFont;
            this.deepSkyOutline = deepSkyOutline;
            this.deepSky = deepSky;
            this.chineseSky = chineseSky;
            markers = new DeepSkyMarkers(deepSky);
            for (int i = 0; i < catalogue.Count; i++)
            {
                if (catalogue[i].Magnitude <= NamedStarMagnitudeLimit &&
                    (catalogue[i].Label.Length != 0 || chineseSky.StarName(catalogue[i].Designation).Length != 0))
                    namedStars.Add(i);
            }
            namedStars.Sort((a, b) => catalogue[a].Magnitude.CompareTo(catalogue[b].Magnitude));

            var root = new GameObject("Celestial labels").transform;
            root.SetParent(parent, false);
            for (int i = 0; i < labels.Length; i++)
            {
                var label = WorldUi.SkyText("Sky name", root, objectFont, new Vector2(290, 38), StarTextSize,
                    StarInk, 10, TextAlignmentOptions.Left);
                label.rectTransform.pivot = new Vector2(0f, 0.5f);
                label.transform.localScale = Vector3.one * (10f * TextScale);
                labels[i] = label;
                label.gameObject.SetActive(false);
            }
        }

        internal void Update(SolarSystem system, Quaternion equatorialToWorld, SkyProjection projection,
            bool showObjects, bool showFigures, HorizonOcclusion terrain, float starlight, bool showDeepSky,
            int selected, bool traditional, bool targetCardVisible)
        {
            shown = 0;
            if (showObjects)
            {
                for (int i = 0; i < system.Targets.Length; i++)
                {
                    var target = system.Targets[i];
                    if (!target.VisibleInDaylight && starlight < SkyLighting.LabelThreshold)
                        continue;
                    var ink = target.VisibleInDaylight ? BodyInk : Fade(BodyInk, starlight);
                    int objectIndex = catalogue.Count + i;
                    if (targetCardVisible && objectIndex == selected)
                        continue;
                    Vector3 direction = target.Direction;
                    float gap = target.MarkerGap(projection.Magnification(direction));
                    if (!TryPlace(target.Name, direction, projection, terrain, ink, BodyTextSize, false, objectIndex, markerGap: gap))
                        TryPlace(target.Name, direction, projection, terrain, ink, BodyTextSize, false, objectIndex, 0.75f, markerGap: gap);
                }
            }

            int figureStart = catalogue.Count + system.Targets.Length + deepSky.Count;
            if (showFigures && traditional)
            {
                PlaceChineseFigures(equatorialToWorld, projection, terrain, figureStart, selected, targetCardVisible);
            }
            else if (showFigures)
            {
                foreach (var figure in catalogue.Figures)
                    TryPlace(figure.Name, equatorialToWorld * figure.Direction,
                        projection, terrain, FigureInk, FigureTextSize, true);
            }

            if (showObjects && starlight >= SkyLighting.LabelThreshold)
            {
                var ink = Fade(StarInk, starlight);
                int starLimit = Mathf.Min(shown + StarLabelsInView, labels.Length);
                foreach (int index in namedStars)
                {
                    if (shown >= starLimit)
                        break;
                    if (targetCardVisible && index == selected)
                        continue;
                    var star = catalogue[index];
                    string alias = traditional ? chineseSky.StarName(star.Designation) : "";
                    if (alias.Length == 0)
                        alias = star.Label;
                    if (alias.Length != 0)
                        TryPlace(alias, equatorialToWorld * star.Direction, projection, terrain, ink, StarTextSize, false, index);
                }
            }

            if (showDeepSky && starlight > 0.12f)
            {
                markers.Update(Quaternion.Inverse(equatorialToWorld) * camera.transform.forward);
                int count = 0;
                int limit = projection.IsMagnified ? 12 : 7;
                var ink = Fade(DeepSkyInk, Mathf.InverseLerp(0.12f, 0.75f, starlight));
                int offset = catalogue.Count + system.Targets.Length;
                var focus = selected >= offset && selected < figureStart ? deepSky[selected - offset] : null;
                Vector3 projectedFocus = focus == null ? Vector3.zero : projection.Project(equatorialToWorld * focus.Direction);
                foreach (var candidate in markers.Ranked)
                {
                    if (count == limit || shown == labels.Length)
                        break;
                    if (candidate.Index + offset == selected)
                        continue;
                    var entry = deepSky[candidate.Index];
                    Vector3 direction = equatorialToWorld * entry.Direction;
                    if (Vector3.Dot(camera.transform.forward, direction) < 0.22f)
                        continue;
                    float magnification = projection.Magnification(direction);
                    if (!DeepSkyMarkers.IsVisible(entry, magnification))
                        continue;
                    if (focus?.Photo != null && entry.Photo == focus.Photo &&
                        Vector3.Dot(projectedFocus, projection.Project(direction)) > 0.99965f)
                        continue;
                    string label = entry.Highlight ? entry.Name : entry.Code;
                    if (TryPlace(label, direction, projection, terrain, ink, DeepSkyTextSize, false,
                        candidate.Index + offset, deepSky: true, markerGap: entry.MarkerGap(magnification)))
                        count++;
                }
            }

            for (int i = shown; i < labels.Length; i++)
                labels[i].gameObject.SetActive(false);
        }

        private void PlaceChineseFigures(Quaternion equatorialToWorld, SkyProjection projection,
            HorizonOcclusion terrain, int firstFigure, int selected, bool targetCardVisible)
        {
            int selectedFigure = selected >= firstFigure ? selected - firstFigure : -1;
            int limit = Mathf.Min(shown + (projection.IsMagnified ? 10 : 7), labels.Length);
            if (selectedFigure >= 0 && !targetCardVisible)
            {
                var figure = chineseSky.Figures[selectedFigure];
                TryPlace(figure.Name, equatorialToWorld * figure.Direction, projection, terrain,
                    new Color32(255, 224, 166, 255), FigureTextSize, true, selected);
            }

            for (int pass = 0; pass < 2 && shown < limit; pass++)
            {
                bool primary = pass == 0;
                for (int i = 0; i < chineseSky.Figures.Count && shown < limit; i++)
                {
                    var figure = chineseSky.Figures[i];
                    if (i == selectedFigure || figure.Primary != primary || !figure.DrawWideLabel)
                        continue;
                    Vector3 direction = equatorialToWorld * figure.Direction;
                    float opacity = primary ? 1f : Mathf.InverseLerp(ChineseSkyCulture.DetailZoomStart,
                        ChineseSkyCulture.DetailZoomFull, projection.Magnification(direction));
                    opacity = Mathf.SmoothStep(0f, 1f, opacity);
                    if (opacity > 0.14f)
                        TryPlace(figure.Name, direction, projection, terrain, Fade(ChineseSkyCulture.LabelInk, opacity),
                            primary ? FigureTextSize : 30, true, firstFigure + i);
                }
            }
        }

        private static Color32 Fade(Color32 ink, float opacity)
        {
            ink.a = (byte)Mathf.RoundToInt(ink.a * opacity);
            return ink;
        }

        internal int Hit(Ray pointer)
        {
            Vector3 point = camera.WorldToViewportPoint(pointer.GetPoint(Radius));
            if (point.z <= 0f)
                return -1;
            for (int i = 0; i < shown; i++)
            {
                if (targets[i] >= 0 && hitBounds[i].Contains(new Vector2(point.x, point.y)))
                    return targets[i];
            }
            return -1;
        }

        internal void ScoreDeepSkyCentres(Vector3 direction, SkyProjection projection, Quaternion equatorialToWorld,
            HorizonOcclusion terrain, int first, int end, ref SkyPick pick)
        {
            float cutoff = Mathf.Cos(1.12f * Mathf.Deg2Rad);
            for (int i = 0; i < shown; i++)
            {
                int target = targets[i];
                if (target < first || target >= end)
                    continue;
                var entry = deepSky[target - first];
                Vector3 source = equatorialToWorld * entry.Direction;
                Vector3 point = projection.Project(source);
                float alignment = Vector3.Dot(direction, point);
                if (alignment <= cutoff || terrain.Obscures(point))
                    continue;
                float magnification = projection.Magnification(source);
                pick.ConsiderDeepSky(target, alignment, magnification, entry.MarkerGap(magnification));
            }
        }

        private bool TryPlace(string name, Vector3 direction, SkyProjection projection, HorizonOcclusion terrain, Color32 ink, int fontSize,
            bool figure, int target = -1, float lift = 0f, bool deepSky = false, float markerGap = SkyProjection.PointMarkerGap)
        {
            if (shown == labels.Length)
                return false;
            Transform head = camera.transform;
            Vector3 projected = projection.Project(direction);
            if (Vector3.Dot(head.forward, projected) < 0.36f ||
                terrain.Obscures(projected))
                return false;

            TMP_FontAsset font = deepSky ? deepSkyFont : figure ? figureFont : objectFont;
            float advance = 0f;
            for (int i = 0; i < name.Length; i++)
            {
                uint code = name[i];
                if (char.IsSurrogatePair(name, i))
                {
                    code = (uint)char.ConvertToUtf32(name, i);
                    i++;
                }
                if (font.characterLookupTable.TryGetValue(code, out TMP_Character character))
                    advance += character.glyph.metrics.horizontalAdvance * character.scale;
            }
            float spacing = figure ? (name.Length - 1) * fontSize * TextScale * FigureCharacterSpacing * 0.01f : 0f;
            float em = fontSize * TextScale;
            var face = font.faceInfo;
            float fontScale = em * face.scale / face.pointSize;
            float width = Mathf.Max(0.24f, advance * fontScale + spacing);
            float textHalfHeight = (face.ascentLine - face.descentLine) * fontScale * 0.5f;
            // Reserve the crosshair arms and a small margin even before gaze feedback appears.
            float clearance = Radius * (markerGap + 0.0075f);
            float outsideMarker = clearance + textHalfHeight;
            bool star = !figure && target >= 0 && target < catalogue.Count;
            float verticalOffset = deepSky ? -outsideMarker : outsideMarker;
            if (figure || star)
                verticalOffset = figure ? 0.3f : 0.06f;
            Vector3 point = head.position + Radius * projected + head.up * (lift + verticalOffset);
            point += head.right * (star ? clearance : -width / 2f);
            Vector3 halfHeight = head.up * textHalfHeight;
            Vector3 start = camera.WorldToViewportPoint(point - halfHeight);
            Vector3 end = camera.WorldToViewportPoint(point + head.right * width + halfHeight);
            if (start.x < 0.025f || end.x > 0.975f || start.y < 0.04f || end.y > 0.96f)
                return false;
            var bounds = Rect.MinMaxRect(start.x - 0.008f, start.y - 0.006f, end.x + 0.008f, end.y + 0.006f);
            for (int i = 0; i < shown; i++)
            {
                if (occupied[i].Overlaps(bounds))
                    return false;
            }

            occupied[shown] = bounds;
            // The space reserved between names should not capture input intended for a nearby star.
            hitBounds[shown] = Rect.MinMaxRect(start.x, start.y, end.x, end.y);
            targets[shown] = target;
            TextMeshPro label = labels[shown++];
            if (label.font != font)
                label.font = font;
            Material material = deepSky ? deepSkyOutline : font.material;
            if (label.fontSharedMaterial != material)
                label.fontSharedMaterial = material;
            if (label.fontSize != fontSize)
                label.fontSize = fontSize;
            float desiredSpacing = figure ? FigureCharacterSpacing : 0f;
            if (label.characterSpacing != desiredSpacing)
                label.characterSpacing = desiredSpacing;
            if (label.text != name)
                label.text = name;
            if (label.color != (Color)ink)
                label.color = ink;
            label.transform.SetPositionAndRotation(point, head.rotation);
            label.gameObject.SetActive(true);
            return true;
        }
    }
}


