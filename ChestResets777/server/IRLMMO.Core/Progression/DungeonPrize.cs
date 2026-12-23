using System;
using System.Collections.Generic;
using System.Linq;

namespace IRLMMO.Authoring;

public sealed record PrizeLine
{
    public string Item {get;set;}="";
    public int Low {get;set;}=1;
    public int High {get;set;}=1;
    public int Weight {get;set;}=1;
    public bool Guaranteed {get;set;}
    public bool Each {get;set;}
    public string Quest {get;set;}="";
}

public sealed record DungeonPrize
{
    public int Minimum {get;set;}=1;
    public int Maximum {get;set;}=1;
    public bool Duplicates {get;set;}
    public int Gold {get;set;}
    public string Profession {get;set;}="";
    public int Level {get;set;}=1;
    public int Charges {get;set;}=1;
    public int Respawn {get;set;}
    // Older published zones carry finite dungeon charges. Only an explicit zone limit
    // should deplete a renewable node. Preserve the dungeon values when switching types.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int ZoneHarvestLimit {get;set;}
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ZoneChestSeconds {get;set;}
    [System.Text.Json.Serialization.JsonIgnore]
    public int ChestDelay { get => ZoneChestSeconds ?? 1800; set => ZoneChestSeconds = value == 1800 ? null : value; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string ChestPolicy => ZoneChestPolicy ?? (ChestDelay == 0 ? "daily" : "timed");
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ZoneChestPolicy {get;set;}
    public long ChestReadyAt(long opened) => ChestPolicy switch {
        "daily" => VancouverClock.Boundary(opened,1),
        "once" => long.MaxValue,
        "timed" when ChestDelay is >= 1 and <= 86400 => opened + ChestDelay * 1000L,
        _ => throw new InvalidOperationException("Invalid chest reset policy.")
    };
    [System.Text.Json.Serialization.JsonIgnore]
    public int ZoneDelay { get => Respawn == 0 ? 120 : Respawn; set => Respawn = value; }
    public bool AllowsHarvest(int index, bool adventure)
        => index >= 0 && (adventure ? ZoneHarvestLimit == 0 || index < ZoneHarvestLimit : index < Charges);
    public int HarvestDelay(bool adventure) => adventure ? ZoneDelay : Respawn;
    public bool Personal {get;set;}
    public string Pool {get;set;}="";
    public int Active {get;set;}=1;
    public List<PrizeLine> Lines {get;set;}=[];
    public DungeonPrize Copy()=>this with {Lines=Lines.Select(l=>l with {}).ToList()};
    public string? Error(bool node)
    {
        if (!node && (ChestPolicy is not ("daily" or "once" or "timed") ||
            ChestDelay is < 0 or > 86400 || ChestPolicy == "timed" && ChestDelay == 0))
            return "Choose Daily, Once ever or a timed delay from 1 to 86400 seconds.";
        if (node && ZoneHarvestLimit is < 0 or > 1000)
            return "Choose 0 for unlimited harvests or a zone limit from 1 to 1000.";
        // Earlier maps could include other professions with authored drops. Keep those maps loadable.
        if(node && Profession is "mining" or "herbalism")
        {
            if(Level is <1 or >50 || Charges is <1 or >1000 || Respawn is <0 or >86400 || Active<1 || Pool.Length>60 || Gold!=0)
                return "Check profession level (1–50), active count, harvest limit (1–1000) and delay (0–86400 seconds).";
            return null;
        }
        if(Minimum<0||Maximum<Minimum||Maximum>25||Gold is <0 or >1000000||Lines.Count>50)
            return "Choose 0–25 random draws, up to 50 entries and 0–1,000,000 gold.";
        if(node && (string.IsNullOrWhiteSpace(Profession)||Level is <1 or >1000||Charges is <1 or >1000
            || Respawn is <0 or >86400 || Active<1 || Pool.Length>60 || Gold!=0))
            return "Check profession, level, active count, harvest limit (1–1000) and delay (0–86400 seconds).";
        if(!node && (Personal||Charges!=1||Respawn!=0||Pool.Length>0||Profession.Length>0))
            return "Use chest settings instead of gathering settings on a chest.";
        if(Lines.Any(l=>string.IsNullOrWhiteSpace(l.Item)||l.Low<1||l.High<l.Low||l.High>999||l.Weight is <1 or >100000))
            return "Choose an item, 1–999 quantity and 1–100000 weight per entry.";
        if(!Duplicates && Lines.Select(l=>l.Item).Distinct().Count()!=Lines.Count)
            return "Combine repeated items or enable duplicates.";
        var random=Lines.Count(l=>!l.Guaranteed);
        if(Maximum>0 && (random==0||!Duplicates&&random<Maximum))
            return "Add enough weighted items for the maximum draw count or allow repeats.";
        if(Maximum==0 && random>0)return "Random entries need a positive maximum.";
        if(Maximum==0 && Lines.Count==0 && Gold==0)return "Add an item or gold.";
        return null;
    }
    // Guaranteed rewards are additional. Filter quest-ineligible rows before sampling.
    public IEnumerable<(PrizeLine Line,int Quantity)> Draw(Func<PrizeLine,bool> eligible,Func<int,int> next)
    {
        var valid=Lines.Where(eligible).ToList();
        int Count(PrizeLine l)=>l.Low+next(l.High-l.Low+1);
        foreach(var l in valid.Where(x=>x.Guaranteed))yield return (l,Count(l));
        var pool=valid.Where(x=>!x.Guaranteed).ToList();
        int draws=Minimum+next(Maximum-Minimum+1);
        while(draws-->0 && pool.Count>0){
            int ticket=next(pool.Sum(l=>l.Weight));
            int index=pool.FindIndex(l=>(ticket-=l.Weight)<0);
            var pick=pool[index];
            yield return (pick,Count(pick));
            if(!Duplicates)pool.RemoveAt(index);
        }
    }
}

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
    public static string Day(DateTimeOffset utc)=>Local(utc).ToString("yyyyMMdd",System.Globalization.CultureInfo.InvariantCulture);
}
