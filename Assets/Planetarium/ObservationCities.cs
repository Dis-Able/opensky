using System;
using System.Globalization;
using UnityEngine;

namespace Planetarium
{
    internal static class ObservationCities
    {
        private const double Radians = Math.PI / 180;
        private const double MaxDistanceKm = 80;
        private const double EarthRadiusKm = 6371;
        private static readonly string Table = Resources.Load<TextAsset>("ObservationCities")?.text ?? "";

        // Sorted latitude, longitude, name. Scan only on a site change, without splitting
        // the whole table into strings or sending the observer's coordinates to a service.
        internal static string Nearest(double latitude, double longitude, out double distanceKm)
        {
            distanceKm = double.NaN;
            if (!PlanetariumPrototype.ValidCoordinates(latitude, longitude))
                return "";

            double limit = MaxDistanceKm / EarthRadiusKm;
            double best = Math.Pow(Math.Sin(limit / 2), 2);
            double cosLatitude = Math.Cos(latitude * Radians);
            ReadOnlySpan<char> nearest = default;
            var rows = Table.AsSpan();
            while (!rows.IsEmpty)
            {
                int end = rows.IndexOf('\n');
                var row = end < 0 ? rows : rows.Slice(0, end);
                rows = end < 0 ? default : rows.Slice(end + 1);
                int tab = row.IndexOf('\t');
                if (tab < 0 || !Read(row.Slice(0, tab), out double lat))
                    continue;
                double north = (lat - latitude) * Radians;
                if (north < -limit)
                    continue;
                if (north > limit)
                    break;
                row = row.Slice(tab + 1);
                tab = row.IndexOf('\t');
                if (tab < 0 || !Read(row.Slice(0, tab), out double lon))
                    continue;
                double east = (lon - longitude) * Radians;
                double sinY = Math.Sin(north / 2);
                double sinX = Math.Sin(east / 2);
                double distance = sinY * sinY + cosLatitude * Math.Cos(lat * Radians) * sinX * sinX;
                if (distance < best)
                {
                    nearest = row.Slice(tab + 1).Trim();
                    best = distance;
                }
            }
            if (!nearest.IsEmpty)
                distanceKm = 2 * EarthRadiusKm * Math.Asin(Math.Sqrt(best));
            return nearest.ToString();
        }

        private static bool Read(ReadOnlySpan<char> value, out double number) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }
}
