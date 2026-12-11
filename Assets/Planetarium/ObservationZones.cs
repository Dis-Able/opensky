using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Planetarium
{
    internal sealed class ObservationZones
    {
        private const int Columns = 72;
        private const int Rows = 36;
        private const double Units = 100000;
        private readonly List<Region>[] cells = new List<Region>[Columns * Rows];
        private readonly Dictionary<string, string> windowsIds = new();

        private sealed class Region
        {
            internal string Id;
            internal Vector2Int[][] Rings;
            internal int Left, Right, Bottom, Top;

            internal bool Contains(double x, double y)
            {
                if (x < Left || x > Right || y < Bottom || y > Top || !Inside(Rings[0], x, y))
                    return false;
                for (int i = 1; i < Rings.Length; i++)
                    if (Inside(Rings[i], x, y))
                        return false;
                return true;
            }

            private static bool Inside(Vector2Int[] ring, double x, double y)
            {
                bool inside = false;
                Vector2Int previous = ring[^1];
                foreach (var point in ring)
                {
                    if ((point.y > y) != (previous.y > y) &&
                        x < point.x + (y - point.y) * (previous.x - point.x) / (previous.y - point.y))
                        inside = !inside;
                    previous = point;
                }
                return inside;
            }
        }

        internal ObservationZones(TextAsset asset)
        {
            if (!asset)
                return;

            using var input = new BinaryReader(new MemoryStream(asset.bytes, false));
            int count = input.ReadInt32();
            for (int zone = 0; zone < count; zone++)
            {
                string id = ReadString(input);
                windowsIds[id] = ReadString(input);
                int polygons = input.ReadInt32();
                for (int polygon = 0; polygon < polygons; polygon++)
                    Index(ReadRegion(input, id));
            }
        }

        internal (TimeZoneInfo Zone, string Label) Resolve(double latitude, double longitude, ClockZoneMode mode)
        {
            if (mode == ClockZoneMode.Device)
                return (TimeZoneInfo.Local, "设备时区");
            if (mode == ClockZoneMode.Utc)
                return (TimeZoneInfo.Utc, "UTC");
            string id = FindId(latitude, longitude);
            if (id != null)
            {
                if (TryFindTimeZone(id, out var zone) ||
                    (windowsIds.TryGetValue(id, out var alias) && TryFindTimeZone(alias, out zone)))
                    return (zone, id);
                if (id is "Asia/Shanghai" or "Asia/Urumqi")
                {
                    int offset = id == "Asia/Shanghai" ? 8 : 6;
                    return (TimeZoneInfo.CreateCustomTimeZone(id, TimeSpan.FromHours(offset), id, id),
                        $"观测地 UTC+{offset}（固定）");
                }
            }
            return (TimeZoneInfo.Local, "设备时区（备用）");
        }

        internal string FindId(double latitude, double longitude)
        {
            double x = longitude * Units;
            double y = latitude * Units;
            var candidates = cells[Row(latitude) * Columns + Column(longitude)];
            if (candidates != null)
                foreach (Region region in candidates)
                    if (region.Contains(x, y))
                        return region.Id;

            return null;
        }

        private static bool TryFindTimeZone(string id, out TimeZoneInfo zone)
        {
            zone = null;
            if (string.IsNullOrEmpty(id))
                return false;
            try { zone = TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
            return zone != null;
        }

        private void Index(Region region)
        {
            int firstRow = Row(region.Bottom / Units);
            int lastRow = Row(region.Top / Units);
            int firstColumn = Column(region.Left / Units);
            int lastColumn = Column(region.Right / Units);
            for (int row = firstRow; row <= lastRow; row++)
                for (int column = firstColumn; column <= lastColumn; column++)
                    (cells[row * Columns + column] ??= new List<Region>()).Add(region);
        }

        private static Region ReadRegion(BinaryReader input, string id)
        {
            var result = new Region
            {
                Id = id, Rings = new Vector2Int[input.ReadInt32()][],
                Left = int.MaxValue, Right = int.MinValue, Bottom = int.MaxValue, Top = int.MinValue
            };
            for (int i = 0; i < result.Rings.Length; i++)
            {
                var ring = new Vector2Int[input.ReadInt32()];
                for (int j = 0; j < ring.Length; j++)
                {
                    int x = input.ReadInt32();
                    int y = input.ReadInt32();
                    ring[j] = new Vector2Int(x, y);
                    if (i != 0)
                        continue;
                    result.Left = Math.Min(result.Left, x);
                    result.Right = Math.Max(result.Right, x);
                    result.Bottom = Math.Min(result.Bottom, y);
                    result.Top = Math.Max(result.Top, y);
                }
                result.Rings[i] = ring;
            }
            return result;
        }

        private static int Column(double longitude) => Math.Clamp((int)((longitude + 180) / 5), 0, Columns - 1);
        private static int Row(double latitude) => Math.Clamp((int)((latitude + 90) / 5), 0, Rows - 1);
        private static string ReadString(BinaryReader input) => Encoding.UTF8.GetString(input.ReadBytes(input.ReadInt32()));
    }
}
