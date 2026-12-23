using System.IO;
using System.Text.RegularExpressions;

namespace IRLMMO.Activities;

public sealed record ZoneEventOption(string Id,string Name,int Capacity);
public sealed record ZoneEventSite(string Id,string Name,int X,int Y,int Width=20,int Height=20,
    bool Enabled=true,int MinimumPlayers=1,string Frequency="natural",string[]? Events=null)
{
    public bool Includes(string id)=>Events==null||Events.Contains(id);
    public bool Contains(int x,int y)=>x>=X&&x<X+Width&&y>=Y&&y<Y+Height;
    public static void Validate(ZoneEventSite[] sites,int width,int height,int hardCap){
        if(sites.Length>16)throw new InvalidDataException("Use at most 16 event sites per zone.");
        var seen=new HashSet<string>();
        foreach(var s in sites){
            if(s==null||string.IsNullOrEmpty(s.Id)||!Regex.IsMatch(s.Id,@"\A[A-Za-z0-9_-]{1,64}\z")||!seen.Add(s.Id)||
               string.IsNullOrWhiteSpace(s.Name)||s.Name.Length>60||s.Name.Any(char.IsControl)||
               s.MinimumPlayers<1||s.MinimumPlayers>hardCap||s.Frequency is not ("natural" or "half" or "always")||
               s.Events is {Length:0 or >256}||s.Events?.Any(id=>string.IsNullOrWhiteSpace(id)||id.Length>160)==true)
                throw new InvalidDataException("Check the event site name, player minimum, frequency and event selection.");
            if(s.Width<12||s.Height<12||s.Width>width||s.Height>height||s.X<0||s.Y<0||s.X>width-s.Width||s.Y>height-s.Height)
                throw new InvalidDataException(s.Name+" needs at least 12 × 12 tiles entirely inside the map.");
            if(sites.Any(t=>t!=null&&t.Id!=s.Id&&t.X<s.X+s.Width&&s.X<t.X+t.Width&&t.Y<s.Y+s.Height&&s.Y<t.Y+t.Height))
                throw new InvalidDataException("World event sites cannot overlap.");
        }
    }
    // One connected clearing with a walkable approach from outside the reserved footprint.
    public (int X,int Y)[] Clearing(int width,int height,Func<int,int,bool> open){
        var visited=new HashSet<(int,int)>();
        List<(int,int)> best=[];
        for(int y=Y;y<Y+Height;y++)for(int x=X;x<X+Width;x++){
            if(!visited.Add((x,y))||!open(x,y))continue;
            List<(int,int)> cells=[(x,y)];
            bool access=false;
            for(int i=0;i<cells.Count;i++){
                var (u,v)=cells[i];
                Visit(u+1,v);Visit(u-1,v);Visit(u,v+1);Visit(u,v-1);
            }
            void Visit(int u,int v){
                if(u<0||v<0||u>=width||v>=height)return;
                if(!Contains(u,v)){if(!access&&open(u,v))access=true;return;}
                if(visited.Add((u,v))&&open(u,v))cells.Add((u,v));
            }
            if(access&&cells.Count>best.Count)best=cells;
        }
        if(best.Count<Math.Max(48,Width*Height/3))
            throw new InvalidDataException(Name+" needs a connected walkable clearing with an entrance and at least one third open floor.");
        return best.ToArray();
    }
}
