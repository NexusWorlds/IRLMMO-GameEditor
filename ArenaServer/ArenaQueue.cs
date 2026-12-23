using IRLMMO.Activities;
namespace IRLMMO.Api.Endpoints;

internal static class ArenaQueue
{
    // Keep human parties indivisible. Each member must independently confirm this mode.
    internal static (Contestant[] Blue,Contestant[] Red)? Select(string mode,Contestant[] waiting,int cap){
        if(mode=="solo")return waiting.Length<3?null:(waiting.Take(cap*2).ToArray(),[]);
        var byId=waiting.ToDictionary(p=>p.Id);
        if(mode=="duel"){
            // Only pair ungrouped players with each other. Never split a waiting private challenge.
            foreach(var first in waiting){
                if(first.Party.Length==2 && first.Party.Contains(first.Id)){
                    var other=first.Party.FirstOrDefault(id=>id!=first.Id);
                    if(byId.TryGetValue(other,out var mate)&&mate.Id!=first.Id&&mate.Party.SequenceEqual(first.Party))
                        return ([first],[mate]);
                }else if(first.Party.Length==1 && first.Party[0]==first.Id){
                    var opponent=waiting.FirstOrDefault(p=>p.Id!=first.Id&&p.Party.Length==1&&p.Party[0]==p.Id);
                    if(opponent!=null)return ([first],[opponent]);
                }
            }
            return null;
        }
        var groups=waiting.Where(p=>p.Party[0]==p.Id&&p.Party.All(id=>byId.TryGetValue(id,out var mate)&&mate.Party.SequenceEqual(p.Party)))
            .Select(p=>p.Party.Select(id=>byId[id]).ToArray()).ToArray();
        if(mode=="practice"){
            var group=groups.FirstOrDefault(x=>x.Length>=2);
            if(group==null)return null;
            return (group.Where((_,i)=>i%2==0).ToArray(),group.Where((_,i)=>i%2!=0).ToArray());
        }
        if(mode=="guild"){
            foreach(var a in groups.Where(g=>g.Length>=2&&g.Length<=cap&&g.All(x=>x.Guild!=null&&x.Guild==g[0].Guild))){
                var b=groups.FirstOrDefault(g=>g.Length==a.Length&&g[0].Guild!=a[0].Guild&&g.All(x=>x.Guild!=null&&x.Guild==g[0].Guild));
                if(b!=null)return(a,b);
            }
            return null;
        }
        var teams=new Dictionary<(int,int),(Contestant[] Blue,Contestant[] Red)>{[(0,0)]=([],[])};
        foreach(var g in groups){
            foreach(var ((a,b),(left,right)) in teams.ToArray()){
                if(a+g.Length<=cap)teams.TryAdd((a+g.Length,b),([..left,..g],right));
                if(b+g.Length<=cap)teams.TryAdd((a,b+g.Length),(left,[..right,..g]));
            }
            if(teams.ContainsKey((cap,cap)))break;
        }
        for(int i=cap;i>=2;i--)if(teams.TryGetValue((i,i),out var found))return found;
        return null;
    }
}
