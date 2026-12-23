using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace IRLMMO.Activities;

// Shared by the editor and the server. Maps are identified by their stable ID, never by display name.
public sealed record SeasonMap(string Id,bool Permanent=false);
public sealed record SeasonMapPlan(SeasonMap[] Maps,string? Entry,string? ProjectMap=null,string[]? Closed=null)
{
    // Only old archives and the initial preset rely on these defaults.
    public static SeasonMapPlan Defaults(string eventId)=>eventId=="frostlight"?
        new([new("frostlight_bellrunner"),new("frostlight_forest"),new("frostlight_market_preview")],
            "frostlight_bellrunner","frostlight_bellrunner"):new([],null);

    [JsonIgnore] public IEnumerable<string> Ids=>Maps.Select(m=>m.Id);
    [JsonIgnore] public IEnumerable<string> Restricted=>Maps.Where(m=>!m.Permanent).Select(m=>m.Id).Concat(Closed??[]);
    public bool Contains(string id)=>Maps.Any(m=>m.Id==id);

    public void Validate(bool enabled){
        if(Maps==null||Maps.Any(m=>m==null)||Maps.Length>128||(Closed?.Length??0)>512)
            throw new InvalidDataException("Check the seasonal map list.");
        var ids=Ids.Concat(Closed??[]).ToArray();
        if(ids.Any(id=>id==null||!Regex.IsMatch(id,@"\A[A-Za-z0-9_.:-]{1,128}\z"))||
            ids.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=ids.Length)
            throw new InvalidDataException("Use a unique valid ID for each seasonal map.");
        if(Entry!=null&&!Contains(Entry)||enabled&&Maps.Length>0&&Entry==null)
            throw new InvalidDataException("Choose one linked shared map as the Festival entrance.");
        if(ProjectMap!=null&&!Contains(ProjectMap))
            throw new InvalidDataException("Choose a linked community project map.");
    }

    public string? CheckLayout(string id,bool shared){
        if(!shared&&(id==Entry||id==ProjectMap))
            return "Use an Event or Adventure Zone map for the Festival entrance and community project.";
        return null;
    }

    public string? Conflict(SeasonMapPlan other){
        var overlap=Restricted.Intersect(other.Ids.Concat(other.Closed??[]))
            .Concat(other.Restricted.Intersect(Ids)).FirstOrDefault();
        return overlap==null?null:$"Map {overlap} is reserved by another event. Only permanent maps can be shared.";
    }

    public bool Allows(string id,bool open,bool staffOnly,bool tester){
        if(Closed!=null&&Array.IndexOf(Closed,id)>=0)return false;
        foreach(var map in Maps)
            if(map.Id==id)return map.Permanent||open&&(!staffOnly||tester);
        return true;
    }

    // A detached seasonal map stays closed until the author deliberately reassigns it.
    public SeasonMapPlan Replace(SeasonMap[] maps,string? entry,string? project,SeasonMapPlan published){
        var closed=published.Restricted.Except(maps.Select(m=>m.Id)).ToArray();
        return new(maps,entry,project,closed.Length==0?null:closed);
    }
}
