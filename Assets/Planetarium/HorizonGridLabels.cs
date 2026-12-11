using TMPro;
using System.Globalization;
using UnityEngine;

namespace Planetarium
{
    internal sealed class HorizonGridLabels
    {
        internal const int AzimuthStep = 15;
        internal const int AltitudeStep = 10;

        private const int SamplesPerEdge = 48;
        private const float MaxHorizontalAngle = 24f;
        private const float MaxVerticalAngle = 22f;
        private const float MaxHalfWidth = 0.23f;
        private const float MaxHalfHeight = 0.24f;
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly string[] AzimuthText = new string[360 / AzimuthStep];
        private static readonly string[] AltitudeText = new string[180 / AltitudeStep + 1];

        private readonly Camera camera;
        private readonly Transform root;
        private readonly TextMeshPro[] labels = new TextMeshPro[36];
        private readonly Vector2[] positions = new Vector2[36];
        private Transform head;
        private SkyProjection projection;
        private Quaternion horizontalToWorld;
        private Quaternion worldToHorizontal;
        private Vector2 viewportPixels;
        private float emPixels;
        private int count;

        static HorizonGridLabels()
        {
            for (int i = 0; i < AzimuthText.Length; i++)
                AzimuthText[i] = (i * AzimuthStep).ToString(Invariant) + "°";
            for (int i = 0; i < AltitudeText.Length; i++)
                AltitudeText[i] = (i * AltitudeStep - 90).ToString("+0;-0;0", Invariant) + "°";
        }

        internal HorizonGridLabels(Transform parent, Camera camera, TMP_FontAsset font, Material outlineMaterial)
        {
            this.camera = camera;
            root = new GameObject("Horizon grid degrees").transform;
            root.SetParent(parent, false);
            for (int i = 0; i < labels.Length; i++)
            {
                var label = WorldUi.SkyText("Grid degree", root, font, new Vector2(130, 46), SkyLabels.StarTextSize,
                    new Color32(194, 148, 122, 242), 5);
                label.fontSharedMaterial = outlineMaterial;
                label.transform.localScale = Vector3.one * (10f * SkyLabels.TextScale);
                labels[i] = label;
                label.gameObject.SetActive(false);
            }
            root.gameObject.SetActive(false);
        }

        internal void Update(bool visible, SkyProjection projection, Quaternion horizontalToWorld,
            HorizonOcclusion terrain)
        {
            if (root.gameObject.activeSelf != visible)
                root.gameObject.SetActive(visible);
            if (!visible)
                return;

            head = camera.transform;
            this.projection = projection;
            this.horizontalToWorld = horizontalToWorld;
            worldToHorizontal = Quaternion.Inverse(horizontalToWorld);
            viewportPixels = new Vector2(camera.pixelWidth, camera.pixelHeight);
            // Keep the frame inside both the central viewport and a comfortable angular field.
            // Wide headset projections otherwise put the numbers too far into peripheral vision.
            var matrix = camera.projectionMatrix;
            float halfWidth = Mathf.Min(MaxHalfWidth, 0.5f * Mathf.Abs(matrix.m00) *
                Mathf.Tan(MaxHorizontalAngle * Mathf.Deg2Rad));
            float halfHeight = Mathf.Min(MaxHalfHeight, 0.5f * Mathf.Abs(matrix.m11) *
                Mathf.Tan(MaxVerticalAngle * Mathf.Deg2Rad));
            float left = 0.5f - halfWidth;
            float right = 0.5f + halfWidth;
            float bottom = 0.5f - halfHeight;
            float top = 0.5f + halfHeight;
            emPixels = 0.5f * viewportPixels.y * Mathf.Abs(matrix.m11) *
                SkyLabels.StarTextSize * SkyLabels.TextScale / SkyLabels.Radius;
            count = 0;

            TraceEdge(new Vector2(left, top), new Vector2(right, top), true, terrain);
            TraceEdge(new Vector2(left, bottom), new Vector2(right, bottom), true, terrain);
            TraceEdge(new Vector2(left, bottom), new Vector2(left, top), false, terrain);
            TraceEdge(new Vector2(right, bottom), new Vector2(right, top), false, terrain);

            for (int i = count; i < labels.Length; i++)
                labels[i].gameObject.SetActive(false);
        }

        private void TraceEdge(Vector2 start, Vector2 end, bool azimuth, HorizonOcclusion terrain)
        {
            int step = azimuth ? AzimuthStep : AltitudeStep;
            Vector2 previous = start;
            float previousAngle = EdgeAngle(start, azimuth);
            for (int i = 1; i <= SamplesPerEdge && count < labels.Length; i++)
            {
                Vector2 next = Vector2.Lerp(start, end, (float)i / SamplesPerEdge);
                float nextAngle = EdgeAngle(next, azimuth);
                float span = azimuth ? Mathf.DeltaAngle(previousAngle, nextAngle) : nextAngle - previousAngle;
                if (Mathf.Abs(span) >= 0.0001f)
                {
                    float unwrappedEnd = previousAngle + span;
                    int firstTick = Mathf.CeilToInt(Mathf.Min(previousAngle, unwrappedEnd) / step);
                    int lastTick = Mathf.FloorToInt(Mathf.Max(previousAngle, unwrappedEnd) / step);
                    for (int tick = firstTick; tick <= lastTick && count < labels.Length; tick++)
                    {
                        float degrees = tick * step;
                        float fraction = (degrees - previousAngle) / span;
                        if (fraction >= 0f && fraction < 1f)
                        {
                            Vector2 crossing = FindCrossing(previous, next, previousAngle, span, degrees, azimuth);
                            PlaceTick(crossing, tick, azimuth, terrain);
                        }
                    }
                }
                previous = next;
                previousAngle = nextAngle;
            }
        }

        private Vector2 FindCrossing(Vector2 start, Vector2 end, float initial, float span, float degrees, bool azimuth)
        {
            float low = 0f;
            float high = 1f;
            for (int i = 0; i < 7; i++)
            {
                float middle = (low + high) * 0.5f;
                float midAngle = EdgeAngle(Vector2.Lerp(start, end, middle), azimuth);
                if (azimuth)
                    midAngle = initial + Mathf.DeltaAngle(initial, midAngle);
                if ((midAngle < degrees) == (span > 0f))
                    low = middle;
                else
                    high = middle;
            }
            return Vector2.Lerp(start, end, (low + high) * 0.5f);
        }

        private void PlaceTick(Vector2 crossing, int tick, bool azimuth, HorizonOcclusion terrain)
        {
            Vector3 direction = DirectionAt(crossing);
            if ((azimuth && Mathf.Abs(direction.y) > 0.98f) ||
                terrain.Obscures(projection.Project(direction)))
                return;

            Vector2 degrees = SkyCatalogue.HorizontalCoordinates(worldToHorizontal * direction);
            string value;
            Vector2 tangent;
            if (azimuth)
            {
                int index = (tick % AzimuthText.Length + AzimuthText.Length) % AzimuthText.Length;
                degrees.x = index * AzimuthStep;
                tangent = CurveTangent(degrees, new Vector2(0f, 0.3f));
                value = AzimuthText[index];
            }
            else
            {
                int index = tick + 90 / AltitudeStep;
                if (index <= 0 || index >= AltitudeText.Length - 1)
                    return;
                degrees.y = tick * AltitudeStep;
                tangent = CurveTangent(degrees, new Vector2(0.3f, 0f));
                value = AltitudeText[index];
            }

            Vector2 pixelTangent = Vector2.Scale(tangent, viewportPixels);
            if (pixelTangent.sqrMagnitude < 0.01f)
                return;
            float angle = Mathf.Atan2(pixelTangent.y, pixelTangent.x) * Mathf.Rad2Deg;
            if (angle > 90f)
                angle -= 180f;
            else if (angle < -90f)
                angle += 180f;

            // Keep the label beside the curve, with its baseline following the curve's tangent.
            Vector2 unit = pixelTangent.normalized;
            Vector2 perpendicular = new(-unit.y, unit.x);
            if ((azimuth && perpendicular.x < 0f) || (!azimuth && perpendicular.y < 0f))
                perpendicular = -perpendicular;
            float gap = 0.85f * emPixels;
            Vector2 textPoint = crossing + new Vector2(
                perpendicular.x * gap / viewportPixels.x, perpendicular.y * gap / viewportPixels.y);

            for (int i = 0; i < count; i++)
            {
                if (Vector2.Scale(positions[i] - textPoint, viewportPixels).sqrMagnitude <
                    Mathf.Pow(emPixels * 2.6f, 2f))
                    return;
            }

            positions[count] = textPoint;
            var label = labels[count++];
            if (label.text != value)
                label.text = value;
            label.rectTransform.SetPositionAndRotation(
                head.position + camera.ViewportPointToRay(textPoint).direction * SkyLabels.Radius,
                head.rotation * Quaternion.AngleAxis(angle, Vector3.forward));
            label.gameObject.SetActive(true);
        }

        private Vector2 CurveTangent(Vector2 degrees, Vector2 offset)
        {
            Vector2 a = ProjectHorizontal(degrees - offset);
            Vector2 b = ProjectHorizontal(degrees + offset);
            return b - a;
        }

        private Vector2 ProjectHorizontal(Vector2 degrees)
        {
            float azimuth = degrees.x * Mathf.Deg2Rad;
            float altitude = degrees.y * Mathf.Deg2Rad;
            float horizontal = Mathf.Cos(altitude);
            Vector3 direction = new(Mathf.Sin(azimuth) * horizontal, Mathf.Sin(altitude), Mathf.Cos(azimuth) * horizontal);
            return camera.WorldToViewportPoint(head.position + projection.Project(horizontalToWorld * direction) * SkyLabels.Radius);
        }

        private float EdgeAngle(Vector2 edge, bool azimuth)
        {
            Vector2 degrees = SkyCatalogue.HorizontalCoordinates(worldToHorizontal * DirectionAt(edge));
            return azimuth ? degrees.x : degrees.y;
        }

        private Vector3 DirectionAt(Vector2 viewport)
        {
            Vector3 ray = camera.ViewportPointToRay(viewport).direction;
            return projection.Unproject(ray);
        }
    }
}
