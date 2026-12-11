using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using CosineKitty;
using UnityEngine;
using UnityEngine.Rendering;

namespace Planetarium
{
    // Scores use angular distance on the displayed sky, including the lens projection.
    internal struct SkyPick
    {
        private readonly int previous;
        private float previousScore;
        private float bestScore;
        internal int Target { get; private set; }
        internal bool CloseCall => Target != previous && previousScore > 0f && bestScore - previousScore < 0.12f;

        internal SkyPick(int previous)
        {
            this.previous = previous;
            previousScore = bestScore = 0f;
            Target = -1;
        }

        internal void Consider(int index, float score)
        {
            if (index == previous)
                previousScore = Mathf.Max(previousScore, score);
            if (score > bestScore || (score == bestScore && index == previous && score > 0f))
            {
                bestScore = score;
                Target = index;
            }
        }

        internal void ConsiderDeepSky(int index, float alignment, float magnification, float radius)
        {
            // A narrow centre at high zoom lets the user pick individual cluster members.
            float wide = Mathf.Clamp(radius * Mathf.Rad2Deg, 0.85f, 1.12f);
            float degrees = Mathf.Lerp(wide, 0.60f, Mathf.InverseLerp(1f, 4f, magnification));
            float limit = Mathf.Cos(degrees * Mathf.Deg2Rad);
            if (alignment > limit)
                Consider(index, 1.08f * Mathf.InverseLerp(limit, 1f, alignment));
        }
    }

    internal sealed class SkyCatalogue
    {
        private const float Radius = 46f;
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private readonly List<Star> stars = new();
        private const int CellsPerAxis = 20;
        private readonly int[] cellHeads = new int[CellsPerAxis * CellsPerAxis * CellsPerAxis];
        private readonly int[] nextStar;
        private readonly List<Vector2Int> edges = new();
        internal readonly List<(string Name, Vector3 Direction)> Figures = new();

        internal struct Star
        {
            public Vector3 Direction;
            public float Magnitude;
            public float ColorIndex;
            public string Name;
            public string Label;
            public string Designation;
            public string Spectrum;
            public float DistanceParsecs;
            public float RightAscension;
            public float Declination;
            public string DisplayName => Label.Length == 0 ? Name : Label;
        }

        internal int Count => stars.Count;
        internal int EdgeCount => edges.Count;
        internal Star this[int index] => stars[index];

        internal SkyCatalogue(TextAsset catalogue, TextAsset figures, TextAsset figureNames)
        {
            using var records = new StringReader(catalogue.text);
            for (string line = records.ReadLine(); line != null; line = records.ReadLine())
            {
                var fields = line.Split('\t');
                var ra = float.Parse(fields[0], Invariant) * 15f;
                var dec = float.Parse(fields[1], Invariant);
                stars.Add(new Star
                {
                    Direction = EquatorialDirection(ra, dec),
                    Magnitude = float.Parse(fields[2], Invariant),
                    ColorIndex = float.Parse(fields[3], Invariant),
                    Name = fields[4],
                    Designation = fields.Length > 5 ? fields[5] : "",
                    Label = fields.Length > 6 ? fields[6] : "",
                    DistanceParsecs = fields.Length > 7 ? float.Parse(fields[7], Invariant) : 0f,
                    Spectrum = fields.Length > 8 ? fields[8] : "",
                    RightAscension = ra / 15f,
                    Declination = dec
                });
            }

            // Cartesian cells on the unit sphere avoid a meridian seam and special polar cases.
            nextStar = new int[stars.Count];
            Array.Fill(cellHeads, -1);
            for (int i = stars.Count - 1; i >= 0; i--)
            {
                Vector3 v = stars[i].Direction;
                int cell = CellIndex(Cell(v.x), Cell(v.y), Cell(v.z));
                nextStar[i] = cellHeads[cell];
                cellHeads[cell] = i;
            }

            using var segments = new StringReader(figures.text);
            for (string line = segments.ReadLine(); line != null; line = segments.ReadLine())
            {
                var fields = line.Split('\t');
                edges.Add(new Vector2Int(int.Parse(fields[0], Invariant), int.Parse(fields[1], Invariant)));
            }

            using var names = new StringReader(figureNames.text);
            for (string line = names.ReadLine(); line != null; line = names.ReadLine())
            {
                var fields = line.Split('\t');
                Vector3 center = Vector3.zero;
                for (int i = 1; i < fields.Length; i++)
                    center += stars[int.Parse(fields[i], Invariant)].Direction;
                if (center.sqrMagnitude > 0.001f)
                    Figures.Add((fields[0], center.normalized));
            }
        }

        internal static Quaternion EquatorialToWorld(AstroTime time, Observer observer)
        {
            var rotation = Astronomy.Rotation_EQJ_HOR(time, observer);
            // Equatorial mesh local +Z points toward 6h RA, +Y toward the north celestial pole.
            var forward = HorizonToUnity(Astronomy.RotateVector(rotation, new AstroVector(0, 1, 0, time)));
            var up = HorizonToUnity(Astronomy.RotateVector(rotation, new AstroVector(0, 0, 1, time)));
            return Quaternion.LookRotation(forward, up);
        }

        internal static Vector2 HorizontalCoordinates(Vector3 direction)
        {
            var azimuth = Mathf.Repeat(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, 360f);
            var altitude = Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
            return new Vector2(azimuth, altitude);
        }

        private static int Cell(float coordinate) =>
            Mathf.Clamp((int)((coordinate + 1f) * (CellsPerAxis * 0.5f)), 0, CellsPerAxis - 1);

        private static int CellIndex(int x, int y, int z) => x + CellsPerAxis * (y + CellsPerAxis * z);

        internal void ScoreStars(Vector3 gaze, Vector3 displayDirection, Quaternion skyRotation,
            HorizonOcclusion terrain, SkyProjection projection, ref SkyPick pick)
        {
            // The 4-degree shortlist covers the compressed shoulder of the lens at 4x.
            const float span = 4f * Mathf.Deg2Rad;
            float shortlist = Mathf.Cos(span);
            float threshold = Mathf.Cos(1.4f * Mathf.Deg2Rad);
            int minX = Cell(gaze.x - span), maxX = Cell(gaze.x + span);
            int minY = Cell(gaze.y - span), maxY = Cell(gaze.y + span);
            int minZ = Cell(gaze.z - span), maxZ = Cell(gaze.z + span);
            for (int z = minZ; z <= maxZ; z++)
            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                for (int i = cellHeads[CellIndex(x, y, z)]; i >= 0; i = nextStar[i])
                {
                    var star = stars[i];
                    if (Vector3.Dot(gaze, star.Direction) <= shortlist)
                        continue;
                    Vector3 candidate = projection.Project(skyRotation * star.Direction);
                    float alignment = Vector3.Dot(displayDirection, candidate);
                    if (alignment <= threshold || terrain.Obscures(candidate))
                        continue;
                    float centre = Mathf.InverseLerp(threshold, 1f, alignment);
                    float brightness = Mathf.InverseLerp(6.5f, 0f, star.Magnitude);
                    float weight = Mathf.Lerp(0.76f, 1f, brightness);
                    // Very close to the centre, precision wins even for a faint star.
                    pick.Consider(i, centre * Mathf.Lerp(weight, 1f, centre * centre));
                }
            }
        }

        // Pogson flux, then logarithmic display compression to retain faint catalog stars in VR.
        internal static float StarStrength(float magnitude)
        {
            float flux = Mathf.Pow(10f, -0.4f * (Mathf.Clamp(magnitude, -12f, 9f) - 5.4f));
            return Mathf.Clamp01(Mathf.Log(1f + flux, 2f) / 9.3f);
        }

        private static Color StarColor(float bv)
        {
            // Ballesteros effective temperature followed by a Planckian locus approximation.
            float c = 0.92f * Mathf.Clamp(bv, -0.32f, 2.0f);
            float t = Mathf.Clamp(4600f * (1f / (c + 1.7f) + 1f / (c + 0.62f)), 2200f, 22000f);
            float inverse = 1000f / t;
            float x = t < 4000f
                ? ((-0.2661239f * inverse - 0.2343589f) * inverse + 0.8776956f) * inverse + 0.179910f
                : ((-3.0258469f * inverse + 2.1070379f) * inverse + 0.2226347f) * inverse + 0.240390f;
            float y = t < 4000
                ? ((-0.9549476f * x - 1.3741859f) * x + 2.0913702f) * x - 0.1674887f
                : ((3.0817580f * x - 5.8733867f) * x + 3.7511299f) * x - 0.3700148f;
            float ratioX = x / y;
            float ratioZ = (1f - x - y) / y;
            var rgb = new Color(3.2406f * ratioX - 1.5372f - 0.4986f * ratioZ,
                -0.9689f * ratioX + 1.8758f + 0.0415f * ratioZ,
                0.0557f * ratioX - 0.2040f + 1.0570f * ratioZ);
            float peak = Mathf.Max(rgb.r, Mathf.Max(rgb.g, rgb.b));
            return Color.Lerp(Color.white, rgb / peak, 0.77f);
        }

        private Vector2[] ReadPhotoMatches()
        {
            var weights = new Vector2[stars.Count];
            var matches = Resources.Load<TextAsset>("DeepSky/PlateStarMatches");
            if (!matches)
                return weights;
            using var lines = new StringReader(matches.text);
            for (string line = lines.ReadLine(); line != null; line = lines.ReadLine())
            {
                if (line.Length == 0)
                    continue;
                var row = line.Split('\t');
                int index = int.Parse(row[0], Invariant);
                int plate = DeepSkyTargets.IndexOf(row[1]) + 1;
                if (plate <= 0 || plate >= DeepSkyLayer.MatchSlots || (uint)index >= (uint)stars.Count ||
                    stars[index].Designation != row[3])
                    continue;
                weights[index] = new Vector2(plate, float.Parse(row[4], Invariant));
            }
            return weights;
        }

        internal Mesh CreateStarMesh() => CreateStarMesh(stars.Count,
            index => (stars[index].Direction, stars[index].Magnitude, stars[index].ColorIndex), ReadPhotoMatches());

        internal static Mesh CreateFaintStarMesh(IReadOnlyList<(Vector3 Direction, float Magnitude, float ColorIndex)> records) =>
            CreateStarMesh(records.Count, index => records[index], null);

        private static Mesh CreateStarMesh(int count, Func<int, (Vector3 Direction, float Magnitude, float ColorIndex)> getStar,
            Vector2[] photoSlots)
        {
            bool faint = photoSlots == null;
            var vertices = new Vector3[count * 4];
            var uv = new Vector2[vertices.Length];
            var centers = new List<Vector3>(vertices.Length);
            var photographicMatches = new List<Vector2>(vertices.Length);
            var colors = new Color[vertices.Length];
            var indices = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                var star = getStar(i);
                float strength = StarStrength(star.Magnitude);
                float size = Mathf.Lerp(0.00085f, 0.0035f, strength) * Radius;
                float faintFraction = Mathf.InverseLerp(6.5f, 9.5f, star.Magnitude);
                if (faint)
                    size = Mathf.Lerp(0.00103f, 0.00074f, faintFraction) * Radius;
                Vector3 center = star.Direction * Radius;
                Vector3 right = Vector3.Cross(Vector3.up, star.Direction);
                if (right.sqrMagnitude < 0.000001f)
                    right = Vector3.Cross(Vector3.forward, star.Direction);
                right.Normalize();
                Vector3 up = Vector3.Cross(star.Direction, right) * size;
                right *= size;
                int v = 4 * i;
                vertices[v] = center - right - up;
                vertices[v + 1] = center + right - up;
                vertices[v + 2] = center - right + up;
                vertices[v + 3] = center + right + up;
                uv[v] = Vector2.zero;
                uv[v + 1] = Vector2.right;
                uv[v + 2] = Vector2.up;
                uv[v + 3] = Vector2.one;

                var color = StarColor(star.ColorIndex);
                if (faint)
                {
                    color *= Mathf.Lerp(0.16f, 0.032f, Mathf.Sqrt(faintFraction));
                    color.a = faintFraction;
                }
                else
                    color *= Mathf.Lerp(0.11f, 1.24f, strength);
                for (int corner = 0; corner < 4; corner++)
                {
                    colors[v + corner] = color;
                    centers.Add(center);
                    photographicMatches.Add(faint ? Vector2.zero : photoSlots[i]);
                }

                int t = 6 * i;
                indices[t] = v;
                indices[t + 1] = v + 2;
                indices[t + 2] = v + 1;
                indices[t + 3] = v + 2;
                indices[t + 4] = v + 3;
                indices[t + 5] = v + 1;
            }

            var mesh = new Mesh { name = faint ? "HYG faint stars" : "HYG catalog stars" };
            if (vertices.Length > ushort.MaxValue)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.SetUVs(1, centers);
            mesh.SetUVs(2, photographicMatches);
            mesh.colors = colors;
            mesh.SetIndices(indices, MeshTopology.Triangles, 0);
            return mesh;
        }

        internal Mesh CreateConstellationMesh()
        {
            var lines = new FigureLines();
            foreach (var edge in edges)
                lines.AddArc(stars[edge.x].Direction, stars[edge.y].Direction);
            return lines.CreateMesh(new Color(0.105f, 0.181f, 0.222f), "IAU constellation strokes");
        }

        internal sealed class FigureLines
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Vector3> tangents = new();
            private readonly List<Vector2> strokeCoordinates = new();
            private readonly List<int> indices = new();

            internal void AddArc(Vector3 a, Vector3 b)
            {
                Vector3 plane = Vector3.Cross(a, b);
                float sine = plane.magnitude;
                if (sine < 0.000001f)
                    return;
                float radians = Mathf.Atan2(sine, Vector3.Dot(a, b));
                int intervals = Mathf.Max(2, Mathf.CeilToInt(radians * Mathf.Rad2Deg / 0.75f));
                Vector3 normal = plane / sine;
                for (int i = 0; i <= intervals; i++)
                {
                    float fraction = (float)i / intervals;
                    Vector3 direction = Vector3.Slerp(a, b, fraction);
                    Vector3 tangent = Vector3.Cross(normal, direction);
                    float along = Mathf.Min(fraction, 1f - fraction) * radians;
                    int vertex = vertices.Count;
                    vertices.Add(direction * Radius);
                    vertices.Add(direction * Radius);
                    tangents.Add(tangent);
                    tangents.Add(tangent);
                    strokeCoordinates.Add(new Vector2(-1f, along));
                    strokeCoordinates.Add(new Vector2(1f, along));
                    if (i == 0)
                        continue;
                    indices.Add(vertex - 2);
                    indices.Add(vertex - 1);
                    indices.Add(vertex);
                    indices.Add(vertex);
                    indices.Add(vertex - 1);
                    indices.Add(vertex + 1);
                }
            }

            internal Mesh CreateMesh(Color ink, string name)
            {
                var colors = new Color[vertices.Count];
                Array.Fill(colors, ink);
                var mesh = new Mesh { name = name };
                if (vertices.Count > ushort.MaxValue)
                    mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, strokeCoordinates);
                mesh.SetUVs(1, tangents);
                // Lines never match photographic stars. Do not let Unity reuse the tangent channel.
                mesh.SetUVs(2, new Vector2[vertices.Count]);
                mesh.colors = colors;
                mesh.SetTriangles(indices, 0, false);
                // The lens and stroke width are applied on the GPU, including to a selected figure.
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (Radius * 2f + 1f));
                return mesh;
            }
        }

        internal static Vector3 EquatorialDirection(float raDegrees, float declinationDegrees)
        {
            float ha = raDegrees * Mathf.Deg2Rad;
            float dec = declinationDegrees * Mathf.Deg2Rad;
            float cosDec = Mathf.Cos(dec);
            return new Vector3(Mathf.Cos(ha) * cosDec, Mathf.Sin(dec), Mathf.Sin(ha) * cosDec);
        }

        private static Vector3 HorizonToUnity(AstroVector vector)
        {
            // Astronomy Engine horizontal +X is north, +Y is west, +Z is up.
            return new Vector3((float)-vector.y, (float)vector.z, (float)vector.x);
        }
    }
}
