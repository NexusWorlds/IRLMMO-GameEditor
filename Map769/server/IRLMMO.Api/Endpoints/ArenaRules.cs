using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;

namespace IRLMMO.Activities;

// Shared between Map Editor, publication validation and the authoritative simulation.
public sealed record ArenaRules
{
    public string Title {get;set;}="Frostlight Snowgrounds";
    public static readonly string[] QueueModes=["teams","duel","solo","guild","practice"];
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string[]? Modes {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? Team1 {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? Team2 {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Extended {get;set;}
    [JsonIgnore] public int Columns=>Rows[0].Length;
    [JsonIgnore] public int Height=>Rows.Length;
    [JsonIgnore] public bool RequiresUpdate=>Extended||Columns!=32||Height!=24||Team1!=null||Team2!=null||Modes!=null;
    public bool Allows(string mode)=>(Modes??QueueModes).Contains(mode);
    public int Seconds {get;set;}=180;
    public int TeamSize {get;set;}=5;
    public int Capacity {get;set;}=5;
    public int PickupMs {get;set;}=850;
    public int CooldownMs {get;set;}=650;
    public int Range {get;set;}=8;
    public int Speed {get;set;}=9;
    public int RunSpeed {get;set;}=4;
    public int FreezeHits {get;set;}=3;
    public int FrozenMs {get;set;}=6000;
    public int RescueMs {get;set;}=1500;
    public int ShieldMs {get;set;}=2000;
    public int WallHits {get;set;}=4;
    public int RebuildSeconds {get;set;}=18;
    public int Completion {get;set;}=2;
    public int Win {get;set;}=2;
    public int First {get;set;}=5;
    public int DailyCap {get;set;}=25;
    public string? Layout {get;set;}
    public string? MapId {get;set;}
    public string[] Rows {get;set;}=DefaultMap();
    static string[] DefaultMap(){
        var left=new[]{
            "################","#...............","#...T...o....T..","#.A...T....#....",
            "#....WW...o#..o.","#..o..W.........","#.A...W..T...WW.","#...............",
            "#...T......o....","#......WW....T..","#..o...W.......o","#.A.........W...",
            "#...........W...","#..o...W.......o","#......WW....T..","#...T......o....",
            "#.A.............","#.....W..T...WW.","#..o..W.........","#....WW...o#..o.",
            "#.A...T....#....","#...T...o....T..","#...............","################"};
        return left.Select(s=>s+new string(s.Reverse().ToArray()).Replace('A','B')).ToArray();
    }
    public void Validate(){
        if(string.IsNullOrWhiteSpace(Title)||Title.Length>40||Title.Any(char.IsControl)||
           Seconds is <60 or >600||TeamSize is <2 or >5||Capacity is <1 or >10||
           PickupMs is <250 or >3000||CooldownMs is <250 or >3000||Range is <3 or >16||
           Speed is <4 or >18||RunSpeed is <2 or >6||FreezeHits is <1 or >6||
           FrozenMs is <2000 or >12000||RescueMs<500||RescueMs>=FrozenMs||
           ShieldMs is <500 or >4000||WallHits is <1 or >20||RebuildSeconds is <5 or >60||
           Completion is <0 or >10||Win is <0 or >10||First is <0 or >20||DailyCap is <0 or >50)
            throw new InvalidDataException("Check the arena title, timers, speeds and reward limits.");
        if(Modes!=null&&(Modes.Length==0||Modes.Any(m=>!QueueModes.Contains(m))||Modes.Distinct().Count()!=Modes.Length))
            throw new InvalidDataException("Choose at least one valid queue mode.");
        if(new[]{Team1,Team2}.Any(s=>s!=null&&(string.IsNullOrWhiteSpace(s)||s.Length>12||s.Any(char.IsControl)))||
            string.Equals(Team1??"Frostfangs",Team2??"Emberbells",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Use distinct team names of 1 to 12 characters.");
        if(Rows is not {Length:>=12 and <=64}||Rows[0] is not {Length:>=12 and <=64}||
            Rows.Any(r=>r==null||r.Length!=Columns||r.Any(c=>!"#.oABTW".Contains(c))))
            throw new InvalidDataException("Use a rectangular arena, 12 to 64 tiles on each side.");
        if(Layout!=null){
            if(Layout.Length is <1 or >48000)throw new InvalidDataException("Reduce the arena map detail to fit the season.");
            using var stream=new MemoryStream(Convert.FromBase64String(Layout));
            using var gzip=new System.IO.Compression.GZipStream(stream,System.IO.Compression.CompressionMode.Decompress);
            using var raw=new MemoryStream();
            byte[] buffer=new byte[8192];
            int count;
            while((count=gzip.Read(buffer))>0){
                if(raw.Length+count>2097152)throw new InvalidDataException("Arena map too large.");
                raw.Write(buffer,0,count);
            }
            using var parsed=System.Text.Json.JsonDocument.Parse(raw.ToArray());
            var map=parsed.RootElement.GetProperty("dungeon");
            if(map.GetProperty("width").GetInt32()!=Columns||map.GetProperty("height").GetInt32()!=Height||
                map.GetProperty("id").GetString()!=MapId)throw new InvalidDataException("Arena map mismatch.");
        }
        var all=string.Concat(Rows);
        if(all.Count(c=>c=='A')!=TeamSize||all.Count(c=>c=='B')!=TeamSize||all.Count(c=>c=='o') is <6 or >64||
           all.Count(c=>c=='W')>100||Rows[0].Any(c=>c!='#')||Rows[^1].Any(c=>c!='#')||Rows.Any(r=>r[0]!='#'||r[^1]!='#'))
            throw new InvalidDataException("Enclose the arena. Place one spawn per team slot, 6–64 piles and up to 100 snow walls.");
        var open=new HashSet<int>();var todo=new Queue<int>();todo.Enqueue(all.IndexOf('A'));
        while(todo.TryDequeue(out int p)){
            if("#TW".Contains(all[p])||!open.Add(p))continue;
            foreach(int step in new[]{1,-1,Columns,-Columns})todo.Enqueue(p+step);
        }
        if(Enumerable.Range(0,all.Length).Any(i=>"ABo".Contains(all[i])&&!open.Contains(i)))
            throw new InvalidDataException("Every spawn and pickup needs a walkable route with all walls intact.");
    }
    public int Credit(int earned,bool winner,bool first)=>Math.Clamp(Completion+(winner?Win:0)+(first?First:0),0,Math.Max(0,DailyCap-earned));
}
