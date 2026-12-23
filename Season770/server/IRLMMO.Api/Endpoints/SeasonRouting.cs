using System.Security.Claims;
using IRLMMO.Activities;
using IRLMMO.Infrastructure.Data;

namespace IRLMMO.Api.Endpoints;

internal static partial class SeasonPublication
{
    static readonly SeasonMapPlan Legacy=SeasonMapPlan.Defaults("frostlight");
    static readonly SeasonMapPlan Empty=SeasonMapPlan.Defaults("");
    internal static SeasonMapPlan Locations(Definition d)=>d.MapPlan??(d.Id=="frostlight"?Legacy:Empty);
    internal static Published? Festival(DateTimeOffset now)=>
        outdoor.FirstOrDefault(p=>p.Calendar.Open(now)&&Locations(p.Info).Entry!=null);
    internal static bool NeedsStaff=>outdoor.Any(p=>p.Info.StaffOnly&&p.Info.Enabled&&Locations(p.Info).Maps.Length!=0);
    internal static bool IsEntry(string id)=>Festival(DateTimeOffset.UtcNow) is {} p&&Locations(p.Info).Entry==id;

    internal static bool FrostlightLocation(string id)=>outdoor.Any(p=>p.Info.Id=="frostlight"&&Locations(p.Info).Contains(id));
    internal static bool TreeLocation(string id)=>outdoor.Any(p=>p.Info.Id=="frostlight"&&Locations(p.Info).ProjectMap==id);
    internal static bool SolidTree(string id)=>outdoor.Any(p=>p.Info.Id=="frostlight"&&Locations(p.Info).ProjectMap==id&&
        (!p.Info.StaffOnly||Locations(p.Info).Maps.Any(m=>m.Id==id&&!m.Permanent)));

    internal static bool Allowed(PublishedDungeon map,DateTimeOffset now,bool tester){
        var published=outdoor;
        bool reserved=map.Layout.Map.EventMap||Legacy.Contains(map.Id);
        foreach(var season in published){
            var plan=Locations(season.Info);
            if(!plan.Allows(map.Id,season.Calendar.Open(now),season.Info.StaffOnly,tester))return false;
            if(plan.Contains(map.Id))reserved=false;
        }
        return !reserved;
    }

    internal static async Task<bool> Access(ClaimsPrincipal principal,IrlmmoDbContext db,Guid user,
        PublishedDungeon map,DateTimeOffset now,CancellationToken ct){
        if(Allowed(map,now,false))return true;
        return Allowed(map,now,true)&&principal.HasClaim("mfa","true")&&TestDungeonEndpoints.HasStaffRole(principal)
            &&await DungeonReleases.For(db,user,ct)!=DungeonReleases.Access.None;
    }

    internal static async Task<bool> FestivalVisible(ClaimsPrincipal principal,IrlmmoDbContext db,Guid user,DateTimeOffset now,CancellationToken ct){
        if(Festival(now) is not {} p)return false;
        return !p.Info.StaffOnly||principal.HasClaim("mfa","true")&&TestDungeonEndpoints.HasStaffRole(principal)
            &&await DungeonReleases.For(db,user,ct)!=DungeonReleases.Access.None;
    }
}

internal sealed partial class TestDungeonRun
{
    internal bool ShowFrostlight {get;set;}
}
