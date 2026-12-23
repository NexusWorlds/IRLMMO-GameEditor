global using VancouverClock = IRLMMO.Authoring.VancouverClock;
using System;
using System.Globalization;

namespace IRLMMO.Authoring;

// BC retained UTC-7 after the March 2026 transition. Older Windows and Linux
// tzdata can still schedule November rollbacks. Use zone history before then.
public static class VancouverClock
{
    static readonly DateTimeOffset Change = new(2026,3,8,10,0,0,TimeSpan.Zero);
    static readonly TimeSpan Pacific = TimeSpan.FromHours(-7);
    static readonly Lazy<TimeZoneInfo> History = new(()=>TimeZoneInfo.FindSystemTimeZoneById("America/Vancouver"));
    public static DateTimeOffset Local(DateTimeOffset utc) => utc>=Change
        ? utc.ToOffset(Pacific) : TimeZoneInfo.ConvertTime(utc,History.Value);
    public static DateTime? Display(DateTime? utc) => utc.HasValue ? Local(utc.Value).DateTime : null;
    public static DateTime ToUtc(DateTime local,DateTime? original=null)
    {
        local=DateTime.SpecifyKind(local,DateTimeKind.Unspecified);
        if(original.HasValue && Display(original) is DateTime before &&
            before.Ticks/TimeSpan.TicksPerMinute==local.Ticks/TimeSpan.TicksPerMinute) return original.Value;
        if(local>=new DateTime(2026,3,8,3,0,0))return new DateTimeOffset(local,Pacific).UtcDateTime;
        if(History.Value.IsInvalidTime(local)||History.Value.IsAmbiguousTime(local))
            throw new ArgumentException("Select a unique Vancouver time outside the clock change.");
        return TimeZoneInfo.ConvertTimeToUtc(local,History.Value);
    }
    public static DateTimeOffset Midnight(DateTimeOffset now,int days=0) => new(ToUtc(Local(now).Date.AddDays(days)));
    public static long Boundary(long ms,int days=0)=>Midnight(DateTimeOffset.FromUnixTimeMilliseconds(ms),days).ToUnixTimeMilliseconds();
    public static string Day(DateTimeOffset utc)=>Local(utc).ToString("yyyyMMdd",CultureInfo.InvariantCulture);
}
