using UnityEngine;
using UnityEngine.Rendering;

namespace Planetarium
{
    internal static class HipsGeometry
    {
        private static readonly int[] Ring = { 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4 };
        private static readonly int[] Longitude = { 1, 3, 5, 7, 0, 2, 4, 6, 1, 3, 5, 7 };

        internal static Vector3 Direction(int order, int pixel, float u, float v)
        {
            Decode(order, pixel, out int face, out int ix, out int iy);
            float side = 1 << order;
            // HiPS JPEG columns follow HEALPix y. Rows from the JPEG top follow HEALPix x.
            float x = (ix + 1f - v) / side;
            float y = (iy + u) / side;
            float ring = Ring[face] - x - y;
            float r;
            float z;
            if (ring < 1f)
            {
                r = ring;
                z = 1f - r * r / 3f;
            }
            else if (ring > 3f)
            {
                r = 4f - ring;
                z = -1f + r * r / 3f;
            }
            else
            {
                r = 1f;
                z = (2f - ring) * (2f / 3f);
            }
            if (r < 0.00001f)
                return z > 0f ? Vector3.up : Vector3.down;
            float ra = (Longitude[face] + (x - y) / r) * (Mathf.PI / 4f);
            float radius = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            return new Vector3(radius * Mathf.Cos(ra), z, radius * Mathf.Sin(ra));
        }

        internal static Vector4 ParentTransform(int order, int pixel, int parentOrder)
        {
            Decode(order, pixel, out _, out int x, out int y);
            int parts = 1 << (order - parentOrder);
            float scale = 1f / parts;
            return new Vector4(scale, scale, (y % parts) * scale, (parts - 1 - x % parts) * scale);
        }

        internal static int PixelAt(int order, Vector3 direction)
        {
            int side = 1 << order;
            float z = Mathf.Clamp(direction.y, -1f, 1f);
            float quadrant = Mathf.Repeat(Mathf.Atan2(direction.z, direction.x) * (2f / Mathf.PI), 4f);
            int face, x, y;
            if (Mathf.Abs(z) <= 2f / 3f)
            {
                int ascending = Mathf.FloorToInt(side * (0.5f + quadrant - 0.75f * z));
                int descending = Mathf.FloorToInt(side * (0.5f + quadrant + 0.75f * z));
                int a = ascending >> order;
                int d = descending >> order;
                face = a == d ? a | 4 : a < d ? a : d + 8;
                x = descending & (side - 1);
                y = side - 1 - (ascending & (side - 1));
            }
            else
            {
                int sector = Mathf.Min(3, (int)quadrant);
                float offset = quadrant - sector;
                float radius = side * Mathf.Sqrt(3f * (1f - Mathf.Abs(z)));
                int a = Mathf.Min(side - 1, (int)(offset * radius));
                int d = Mathf.Min(side - 1, (int)((1f - offset) * radius));
                face = z >= 0f ? sector : sector + 8;
                x = z >= 0f ? side - 1 - d : a;
                y = z >= 0f ? side - 1 - a : d;
            }
            int index = face << (2 * order);
            for (int i = 0; i < order; i++)
                index |= ((x >> i) & 1) << (2 * i) | ((y >> i) & 1) << (2 * i + 1);
            return index;
        }

        internal static int[] Neighbors(int order, int pixel)
        {
            Vector3 centre = Direction(order, pixel, .5f, .5f);
            int Across(float u, float v)
            {
                Vector3 edge = Direction(order, pixel, u, v);
                return PixelAt(order, (edge + .08f * (edge - centre)).normalized);
            }
            return new[] { Across(0f, .5f), Across(1f, .5f), Across(.5f, 0f), Across(.5f, 1f) };
        }

        private static void Decode(int order, int pixel, out int face, out int x, out int y)
        {
            face = pixel >> (2 * order);
            x = 0;
            y = 0;
            for (int i = 0; i < order; i++)
            {
                x |= ((pixel >> (2 * i)) & 1) << i;
                y |= ((pixel >> (2 * i + 1)) & 1) << i;
            }
        }

        internal static Mesh CreateMesh(int order, int pixel)
        {
            // Match the depth of the deep-sky plates. Render queue controls composition.
            const int divisions = 16;
            const int row = divisions + 1;
            var vertices = new Vector3[row * row];
            var uv = new Vector2[vertices.Length];
            var indices = new int[6 * divisions * divisions];
            int index = 0;
            for (int y = 0; y < row; y++)
            {
                for (int x = 0; x < row; x++)
                {
                    int corner = y * row + x;
                    uv[corner] = new Vector2((float)x / divisions, (float)y / divisions);
                    vertices[corner] = Direction(order, pixel, uv[corner].x, uv[corner].y) * 45f;
                    if (x == divisions || y == divisions)
                        continue;
                    indices[index++] = corner;
                    indices[index++] = corner + row;
                    indices[index++] = corner + 1;
                    indices[index++] = corner + 1;
                    indices[index++] = corner + row;
                    indices[index++] = corner + row + 1;
                }
            }
            var mesh = new Mesh { name = $"DSS2 Norder{order} Npix{pixel}", vertices = vertices, uv = uv };
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
