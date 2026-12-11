using System;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Planetarium
{
    internal enum DeviceLocationStatus
    {
        Waiting,
        PermissionPrompt,
        PermissionDenied,
        PermissionTimeout,
        Locating,
        IpLocating,
        IpFailed,
        Located,
        SystemOff,
        Unavailable,
        TimedOut,
        Expired,
        Inaccurate,
        NoNewFix,
        Suspended,
        Unsupported
    }

    internal enum LocationSource { Device, Network, Ip, Saved }

    internal readonly struct DeviceLocationFix
    {
        private static readonly TimeSpan MaximumAge = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan RecentAge = TimeSpan.FromSeconds(15);
        private const float MaximumAccuracyMeters = 20000f;

        internal readonly double Latitude;
        internal readonly double Longitude;
        internal readonly float AccuracyMeters;
        internal readonly DateTimeOffset Timestamp;
        internal readonly bool Approximate;
        internal readonly bool Cached;
        internal readonly LocationSource Source;
        internal readonly string City;

        private DeviceLocationFix(double latitude, double longitude, float accuracyMeters, DateTimeOffset timestamp,
            bool approximate, bool cached, LocationSource source, string city = "")
        {
            Latitude = latitude;
            Longitude = longitude;
            AccuracyMeters = accuracyMeters;
            Timestamp = timestamp;
            Approximate = approximate;
            Cached = cached;
            Source = source;
            City = city;
        }

        internal bool IsFresh(DateTimeOffset now) => Source != LocationSource.Saved &&
            now - Timestamp <= MaximumAge && Timestamp <= now.AddSeconds(30);

        internal static DeviceLocationStatus Read(double latitude, double longitude, double timestamp,
            float accuracyMeters, DateTimeOffset now, out DeviceLocationFix fix, bool approximate = false,
            LocationSource source = LocationSource.Device)
        {
            fix = default;
            if (!PlanetariumPrototype.ValidCoordinates(latitude, longitude) || !double.IsFinite(timestamp) || timestamp <= 0d)
                return DeviceLocationStatus.Unavailable;

            // Unity location samples can expose Unix seconds, while newer documentation specifies milliseconds.
            double milliseconds = timestamp < 100_000_000_000d ? timestamp * 1000d : timestamp;
            if (milliseconds > now.AddSeconds(30).ToUnixTimeMilliseconds())
                return DeviceLocationStatus.Unavailable;

            var time = DateTimeOffset.FromUnixTimeMilliseconds((long)milliseconds);
            if (now - time > MaximumAge)
                return DeviceLocationStatus.Expired;
            if (!float.IsFinite(accuracyMeters) || accuracyMeters <= 0f || accuracyMeters > MaximumAccuracyMeters)
                return DeviceLocationStatus.Inaccurate;

            fix = new DeviceLocationFix(latitude, longitude, accuracyMeters, time, approximate, now - time > RecentAge, source);
            return DeviceLocationStatus.Located;
        }

        internal static bool TryIp(string response, DateTimeOffset now, out DeviceLocationFix fix)
        {
            fix = default;
            if (string.IsNullOrWhiteSpace(response) || response.Length > 4096)
                return false;
            try
            {
                var json = JObject.Parse(response);
                if (json["success"]?.Type != JTokenType.Boolean || !(bool)json["success"] ||
                    !Number(json["latitude"]) || !Number(json["longitude"]))
                    return false;
                double lat = (double)json["latitude"], lon = (double)json["longitude"];
                if (!PlanetariumPrototype.ValidCoordinates(lat, lon) || (lat == 0 && lon == 0))
                    return false;
                string city = json["city"]?.Type == JTokenType.String ? CleanCity((string)json["city"]) : "";
                fix = new DeviceLocationFix(lat, lon, 0, now, true, false, LocationSource.Ip, city);
                return true;
            }
            catch (Exception ex) when (ex is JsonException or OverflowException or FormatException or InvalidCastException)
            {
                return false;
            }

            static bool Number(JToken value) => value?.Type is JTokenType.Float or JTokenType.Integer;
        }

        private static string CleanCity(string value)
        {
            string city = value?.Trim() ?? "";
            if (city.Length > 64 || city.Contains('|'))
                return "";
            foreach (char ch in city)
                if (char.IsControl(ch) || char.IsSurrogate(ch) || ch == '\u2028' || ch == '\u2029')
                    return "";
            return city;
        }

        // Keep the source flag last so disabling IP lookup can remove either cache format.
        internal string SavedSite() => FormattableString.Invariant(
            $"{Latitude:F2}|{Longitude:F2}|{Timestamp.ToUnixTimeSeconds()}|{City}|{(Source == LocationSource.Ip ? 1 : 0)}");

        internal static DeviceLocationFix? Restore(string value, DateTimeOffset now, bool allowIp, bool allowDevice)
        {
            if (string.IsNullOrEmpty(value))
                return null;
            var fields = value.Split('|');
            if (fields.Length != 4 && fields.Length != 5)
                return null;
            bool fromIp = fields[^1] == "1";
            if ((fromIp ? !allowIp : fields[^1] != "0" || !allowDevice) ||
                !double.TryParse(fields[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double lat) ||
                !double.TryParse(fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double lon) ||
                !PlanetariumPrototype.ValidCoordinates(lat, lon) || !long.TryParse(fields[2], out long seconds) ||
                seconds <= 0 || seconds > now.ToUnixTimeSeconds() + 30)
                return null;
            string city = fromIp && fields.Length == 5 ? CleanCity(fields[3]) : "";
            return new DeviceLocationFix(lat, lon, 0, DateTimeOffset.FromUnixTimeSeconds(seconds), true, true,
                LocationSource.Saved, city);
        }

        internal bool IsBetterThan(DeviceLocationFix? previous)
        {
            if (!previous.HasValue)
                return true;
            var other = previous.Value;
            if (Cached != other.Cached)
                return !Cached;
            return AccuracyMeters < other.AccuracyMeters ||
                (AccuracyMeters == other.AccuracyMeters && Timestamp > other.Timestamp);
        }
    }
}
