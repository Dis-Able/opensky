using System;
using System.Globalization;

namespace Planetarium
{
    internal enum ClockZoneMode { Observer, Device, Utc }
    internal enum DateField { Year, Month, Day, Hour, Minute }

    internal sealed class ObservationClock
    {
        internal const int FirstYear = 1600;
        internal const int LastYear = 2500;
        private TimeZoneInfo zone;
        private DateTimeOffset? previewUtc;
        private DateTimeOffset windowStart;
        private DateTimeOffset windowEnd;

        internal ObservationClock(TimeZoneInfo zone) => this.zone = zone;

        internal string ZoneLabel { get; private set; } = "设备时区";
        internal bool IsLive => !previewUtc.HasValue;
        internal DateTimeOffset WindowStart => windowStart;
        internal DateTimeOffset WindowEnd => windowEnd;
        internal DateTimeOffset Instant(DateTimeOffset realNow) => previewUtc ?? realNow.ToUniversalTime();
        internal DateTimeOffset Local(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, zone);

        internal string Caption(DateTimeOffset local, DateTimeOffset realNow)
        {
            if (IsLive)
                return "当前时间";
            string format = local.Year == Local(realNow).Year ? "M'月'd'日'" : "yyyy-MM-dd";
            return local.ToString(format, CultureInfo.InvariantCulture);
        }

        internal string ZoneSummary(DateTimeOffset local)
        {
            if (ZoneLabel == "UTC")
                return "UTC";
            string label = ZoneLabel switch
            {
                "设备时区（备用）" => "备用设备时区",
                "设备时区" => ZoneLabel,
                _ when ZoneLabel.EndsWith("（固定）", StringComparison.Ordinal) => "观测地（固定）",
                _ => "观测地时区"
            };
            return label + local.ToString(" 'UTC'zzz", CultureInfo.InvariantCulture);
        }

        internal void SetZone(TimeZoneInfo value, string label, DateTimeOffset realNow)
        {
            ZoneLabel = label;
            if (value.Equals(zone))
                return;
            zone = value;
            OpenWindow(realNow);
        }

        internal void OpenWindow(DateTimeOffset realNow)
        {
            DateTime local = Local(Instant(realNow)).DateTime;
            DateTime noon = local.Date.AddHours(12);
            if (local < noon)
                noon = noon.AddDays(-1);
            windowStart = DayBoundary(noon);
            windowEnd = DayBoundary(noon.AddDays(1));
        }

        internal DateTimeOffset TimeAt(double fraction)
        {
            long ticks = windowEnd.UtcTicks - windowStart.UtcTicks;
            return windowStart.AddTicks((long)Math.Round(ticks * Math.Clamp(fraction, 0, 1)));
        }

        internal float CurrentFraction(DateTimeOffset realNow)
        {
            double ticks = windowEnd.UtcTicks - windowStart.UtcTicks;
            return ticks <= 0 ? 0 : (float)Math.Clamp((Instant(realNow).UtcTicks - windowStart.UtcTicks) / ticks, 0, 1);
        }

        internal bool SetFraction(float fraction)
        {
            var instant = TimeAt(fraction);
            int year = Local(instant).Year;
            if (year < FirstYear || year > LastYear)
                return false;
            instant = instant.AddTicks(-(instant.UtcTicks % TimeSpan.TicksPerSecond));
            if (previewUtc == instant)
                return false;
            previewUtc = instant;
            return true;
        }

        internal void KeepLiveWindowCurrent(DateTimeOffset realNow)
        {
            if (IsLive && (realNow < windowStart || realNow >= windowEnd))
                OpenWindow(realNow);
        }

        internal string Shift(string unit, int amount, DateTimeOffset realNow)
        {
            var instant = Instant(realNow);
            var local = Local(instant);
            if (unit is "分钟" or "小时")
            {
                var shifted = unit == "分钟" ? instant.AddMinutes(amount) : instant.AddHours(amount);
                if (Local(shifted).Year is < FirstYear or > LastYear)
                    return "支持 1600–2500 年";
                previewUtc = shifted;
                OpenWindow(realNow);
                return "";
            }
            DateTime wall = unit switch
            {
                "年" => local.DateTime.AddYears(amount),
                "月" => local.DateTime.AddMonths(amount),
                _ => local.DateTime.AddDays(amount)
            };
            return SetWallTime(wall, null, realNow);
        }

        internal static bool TryStepDate(DateTime wall, DateField field, bool increase, out DateTime adjusted)
        {
            adjusted = wall;
            if (wall.Year is < FirstYear or > LastYear)
                return false;

            // Work in the displayed calendar. SetWallTime resolves the final time in the selected zone.
            int amount = increase ? 1 : -1;
            DateTime next = field switch
            {
                DateField.Year => wall.AddYears(amount),
                DateField.Month => wall.AddMonths(amount),
                DateField.Day => wall.AddDays(amount),
                DateField.Hour => wall.AddHours(amount),
                DateField.Minute => wall.AddMinutes(amount),
                _ => throw new ArgumentOutOfRangeException(nameof(field))
            };
            if (next.Year is < FirstYear or > LastYear)
                return false;
            adjusted = next;
            return true;
        }

        internal string SetWallTime(DateTime wall, bool? later, DateTimeOffset realNow)
        {
            wall = DateTime.SpecifyKind(wall, DateTimeKind.Unspecified);
            if (wall.Year is < FirstYear or > LastYear)
                return "支持 1600–2500 年";
            if (zone.IsInvalidTime(wall))
                return "该时刻因时钟调整而跳过";
            if (zone.IsAmbiguousTime(wall) && !later.HasValue)
                return "时刻重复，请选较早或较晚";
            previewUtc = ToUtc(wall, later == true);
            OpenWindow(realNow);
            return "";
        }

        internal void ReturnToNow(DateTimeOffset realNow)
        {
            previewUtc = null;
            OpenWindow(realNow);
        }

        private DateTimeOffset DayBoundary(DateTime wall)
        {
            while (zone.IsInvalidTime(wall))
                wall = wall.AddMinutes(1);
            return ToUtc(wall, false);
        }

        private DateTimeOffset ToUtc(DateTime wall, bool later)
        {
            TimeSpan offset = zone.GetUtcOffset(wall);
            if (zone.IsAmbiguousTime(wall))
            {
                var offsets = zone.GetAmbiguousTimeOffsets(wall);
                var first = offsets[0] > offsets[1] ? offsets[0] : offsets[1];
                var second = offsets[0] < offsets[1] ? offsets[0] : offsets[1];
                offset = later ? second : first;
            }
            return new DateTimeOffset(wall, offset).ToUniversalTime();
        }
    }
}
