using VancouverClock = IRLMMO.Authoring.VancouverClock;
using System.Security.Claims;
using System.Text.Json;
using IRLMMO.Activities;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Housing;
using IRLMMO.Core.Party;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Party;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal static partial class DungeonFinderEndpoints
{
    internal static async Task<(Contestant Actor,string Look,ArenaOffer? Offer)> ArenaSeat(ClaimsPrincipal principal,
        AuthenticatedCharacterContextResolver resolver,IrlmmoDbContext db,string mode,ArenaPool pool,string spawn,CancellationToken ct){
        var auth=await resolver.ResolveSelectedAsync(principal,ct);
        if(!auth.Success)throw new HubException("Sign in again.");
        var c=auth.Context!.Character;
        if(spawn==""&&(!await SeasonPublication.Visible(principal,db,c.UserId,DateTimeOffset.UtcNow,ct)||!SeasonPublication.FrostlightLocation(FestivalVillage)))throw new HubException("Frostlight is closed.");
        var party=await RosterAsync(db,c.Id,ct);
        if(!party.IsValid||!party.HumanIds().Contains(c.Id))throw new HubException("Check your party.");
        var guild=await db.GuildMembers.AsNoTracking().Where(x=>x.CharacterId==c.Id)
            .Select(x=>(Guid?)x.GuildId).FirstOrDefaultAsync(ct);
        if(mode=="guild"&&guild==null)throw new HubException("Join a guild first.");
        if(mode=="practice"&&party.HumanIds().Length<2)throw new HubException("Practice needs two or more humans in your party.");
        await DungeonFinderRegistry.Gate.WaitAsync(ct);
        try{
            await DungeonFinderRegistry.LoadAsync(db,ct);
            if(!DungeonFinderRegistry.Assigned.TryGetValue(c.Id,out var run)||spawn==""&&run.Dungeon.Id!=FestivalVillage||
               !run.Arrived.TryGetValue(c.Id,out var member)||member.Completed||member.CombatEncounterId!=null||!run.Roster.ContainsKey(c.Id))
                throw new HubException("Return to the arena marshal first.");
            ArenaOffer? offer=null;
            if(spawn!=""){
                offer=member.LiveOffer;
                if(offer==null||offer.Pool!=pool||offer.Spawn!=spawn||!ReferenceEquals(offer.Host,run.Dungeon))
                    throw new HubException("Speak to the arena marshal again.");
                var n=run.Dungeon.Layout.Map.Objects.FirstOrDefault(x=>x.Id==spawn&&x.Kind==1&&x.Interactable&&x.ContentId==offer.Npc);
                long now=Environment.TickCount64;
                if(n==null||!member.InInteractionRange(TestDungeonEndpoints.At(n,n.WalkPath==null?0:
                    NpcPatrolClock.For((object?)member.RoomEnemies??run,n.Id,now).Read(now))))
                    throw new HubException("Move closer to the arena marshal.");
                if(offer.Staff&&(!principal.HasClaim("mfa","true")||!TestDungeonEndpoints.HasStaffRole(principal)||
                    await DungeonReleases.For(db,c.UserId,ct)==DungeonReleases.Access.None))throw new HubException("Verify staff access again.");
            }
            return (new(c.Id,c.Name,mode=="solo"?[c.Id]:party.HumanIds().Order().ToArray(),guild),run.Arrived[c.Id].Look?.Values.GetProperty("effectiveAppearance").GetRawText() ?? run.Roster[c.Id].Appearance,offer);
        }finally{DungeonFinderRegistry.Gate.Release();}
    }
}

internal sealed class ArenaHub(ArenaService games,IServiceScopeFactory services) : Hub
{
    public Task Join(string mode)=>Enrol(null,"",mode);
    public Task JoinQueue(string queueId,string spawn,string mode){
        if(string.IsNullOrWhiteSpace(queueId)||string.IsNullOrWhiteSpace(spawn))throw new HubException("Choose a queue.");
        return Enrol(queueId,spawn,mode);
    }
    async Task Enrol(string? queueId,string spawn,string mode){
        var pool=queueId==null&&ArenaDirectory.Live==null?ArenaDirectory.Legacy:ArenaDirectory.Live?.Find(queueId);
        if(pool==null)throw new HubException("Queue unavailable. Speak to the marshal again.");
        var selected=pool.Maps[0];
        if(queueId!=null||selected.Layout is not null){
            var headers=Context.GetHttpContext()?.Request.Headers;
            string version=headers?["X-IRLMMO-Version"].ToString()??"";
            bool supported=headers?["X-IRLMMO-Platform"].ToString() switch {
                "android"=>int.TryParse(version,out var code)&&code>=(queueId!=null?768:selected.RequiresUpdate?767:743),
                "windows"=>Version.TryParse(version,out var client)&&client>=new Version(0,0,queueId!=null?177:selected.RequiresUpdate?176:153),
                _=>false
            };
            if(!supported)throw new HubException("Update the game to play this arena.");
        }
        if(mode is not ("duel" or "teams" or "solo" or "guild" or "practice"))throw new HubException("Choose an arena mode.");
        await using var scope=services.CreateAsyncScope();
        var seat=await DungeonFinderEndpoints.ArenaSeat(Context.User!,
            scope.ServiceProvider.GetRequiredService<AuthenticatedCharacterContextResolver>(),
            scope.ServiceProvider.GetRequiredService<IrlmmoDbContext>(),mode,pool,spawn,Context.ConnectionAborted);
        games.Join(Context.ConnectionId,seat.Actor,seat.Look,mode,pool,seat.Offer);
    }
    public void Control(string action,double x,double y,int pile)=>games.Control(Context.ConnectionId,new(x,y,action,pile));
    public void Leave()=>games.Disconnect(Context.ConnectionId,true);
    public override Task OnDisconnectedAsync(Exception? error){games.Disconnect(Context.ConnectionId,false);return Task.CompletedTask;}
}

internal sealed class ArenaService(IHubContext<ArenaHub> hub,IServiceScopeFactory scopes,ILogger<ArenaService> log):BackgroundService
{
    internal static ArenaRules? Current {
        get=>ArenaDirectory.Legacy?.Maps[0];
        set=>ArenaDirectory.Legacy=value==null?null:new(new("snowgrounds","Snowball Fight","frostlight",[]),[value]);
    }
    internal static ArenaService? Active;
    internal object? ChatRoom(Guid id){lock(gate)return seats.GetValueOrDefault(id)?.Game;}
    internal bool Busy(Guid id){lock(gate)return seats.ContainsKey(id);}
    sealed class Seat(Contestant who,string look,string mode,string client,ArenaPool pool,ArenaOffer? offer){
        internal readonly Contestant Who=who;
        internal readonly string Look=look,Mode=mode;
        internal readonly ArenaPool Pool=pool;
        internal readonly ArenaOffer? Offer=offer;
        internal string Client=client;
        internal ArenaMatch? Game;
        internal int Index,Absent,Age;
        internal bool Intro=true;
        internal long LastMove,LastAction;
    }
    readonly object gate=new();
    readonly Dictionary<Guid,Seat> seats=[];
    readonly Dictionary<string,Seat> connected=[];
    readonly List<ArenaMatch> matches=[];
    internal void Join(string client,Contestant who,string look,string mode,ArenaPool selected,ArenaOffer? offer){
        lock(gate){
            if(!ArenaDirectory.Current(selected)||!selected.Modes.Contains(mode)||offer?.Open==false)throw new HubException("That queue is closed. Reopen the arena.");
            if(connected.ContainsKey(client))throw new HubException("Already queued.");
            if(seats.TryGetValue(who.Id,out var old)){
                if(old.Mode!=mode||old.Pool!=selected)throw new HubException("Already in another queue.");
                if(old.Client!="")throw new HubException("Already playing on another connection.");
                old.Client=client;old.Absent=0;old.Intro=true;connected[client]=old;return;
            }
            var rules=selected.Maps[0];
            if(offer==null&&!Frostlight.Active(DateTimeOffset.UtcNow,true))throw new HubException("Snowgrounds closed.");
            if(mode=="duel"&&who.Party.Length>2)throw new HubException("For 1v1, queue alone or in a two-player party.");
            if(who.Party.Length>(mode=="practice"?2:1)*rules.TeamSize)throw new HubException("This party is too large for the arena.");
            if(mode=="guild"&&who.Party.Length<2)throw new HubException("Queue with a party of guildmates.");
            var s=new Seat(who,look,mode,client,selected,offer);
            connected[client]=seats[who.Id]=s;
        }
    }
    internal void Control(string client,ArenaInput command){
        lock(gate){
            if(!connected.TryGetValue(client,out var s)||s.Game==null)return;
            ref long last=ref (command.Action=="move"?ref s.LastMove:ref s.LastAction);
            long now=Environment.TickCount64;if(now-last<30)return;last=now;
            s.Game.Input(s.Index,command);
        }
    }
    internal void Disconnect(string client,bool leave){
        lock(gate){
            if(!connected.Remove(client,out var s))return;
            s.Client="";
            if(s.Game==null){seats.Remove(s.Who.Id);return;}
            var p=s.Game.Players[s.Index];p.Move=default;p.Pile=-1;p.Collect=0;
            if(leave){p.Left=true;seats.Remove(s.Who.Id);}
        }
    }
    record Packet(string[] Targets,string Method,object Data);
    static Task Deliver(IHubContext<ArenaHub> hub,Packet p,CancellationToken ct)=>
        hub.Clients.Clients(p.Targets).SendAsync(p.Method,JsonSerializer.Serialize(p.Data,JsonSerializerOptions.Web),ct);
    void Form(List<Packet> packets){
        foreach(var s in seats.Values.Where(x=>x.Game==null).ToArray()){
            if(!ArenaDirectory.Current(s.Pool)||!(s.Offer?.Open??Frostlight.Active(DateTimeOffset.UtcNow,true))){
                packets.Add(new([s.Client],"Closed","Festival settings changed. Reopen the arena."));
                Disconnect(s.Client,true);continue;
            }
            s.Age++;
        }
        foreach(var group in seats.Values.Where(s=>s.Game==null).GroupBy(s=>(s.Pool,s.Mode)).ToArray()){
            var waiting=group.OrderByDescending(s=>s.Age).ToArray();
            var rules=waiting[0].Pool.Maps[0];
            var choice=ArenaQueue.Select(group.Key.Mode,waiting.Select(s=>s.Who).ToArray(),rules.TeamSize);
            if(choice==null||group.Key.Mode=="teams"&&choice.Value.Blue.Length<rules.TeamSize&&waiting[0].Age<8){
                packets.Add(new(waiting.Select(s=>s.Client).ToArray(),"Waiting",new{count=waiting.Length,mode=group.Key.Mode}));
                continue;
            }
            var game=new ArenaMatch(group.Key.Pool.Next(group.Key.Mode),group.Key.Mode,choice.Value.Blue,choice.Value.Red);
            matches.Add(game);
            for(int i=0;i<game.Players.Length;i++){
                var seat=seats[game.Players[i].Who.Id];seat.Game=game;seat.Index=i;
            }
        }
    }
    protected override async Task ExecuteAsync(CancellationToken ct){
        Active=this;using var tick=new PeriodicTimer(TimeSpan.FromMilliseconds(50));int frame=0;
        while(await tick.WaitForNextTickAsync(ct)){
            var packets=new List<Packet>();
            var ends=new List<(ArenaMatch Game,Seat[] Roster)>();
            lock(gate){
                if(++frame%20==0)Form(packets);
                foreach(var game in matches.ToArray()){
                    var roster=game.Players.Select(p=>seats.GetValueOrDefault(p.Who.Id)).OfType<Seat>().Where(s=>s.Game==game).ToArray();
                    bool full=false;
                    foreach(var s in roster){
                        var p=game.Players[s.Index];
                        if(s.Client==""){
                            if((s.Absent+=50)>15000){p.Left=true;seats.Remove(s.Who.Id);}
                        }else{
                            p.Active+=50;
                            if(s.Intro){
                                packets.Add(new([s.Client],"StartRound",new{me=s.Index,mode=s.Mode,rules=game.Rules,
                                    actors=game.Players.Select(x=>new{name=x.Who.Name,appearance=seats.GetValueOrDefault(x.Who.Id)?.Look??"{}"}).ToArray()}));
                                s.Intro=false;full=true;
                            }
                        }
                    }
                    if(game.Players.All(p=>p.Left)){matches.Remove(game);continue;}
                    game.Tick();
                    if(full||frame%2==0||game.Done)packets.Add(new(roster.Select(s=>s.Client).Where(x=>x!="").ToArray(),"Frame",game.State(full)));
                    if(!game.Done)continue;
                    matches.Remove(game);
                    foreach(var s in roster){seats.Remove(s.Who.Id);connected.Remove(s.Client);}
                    ends.Add((game,roster));
                }
            }
            try{
                foreach(var packet in packets)if(packet.Targets.Length!=0)await Deliver(hub,packet,ct);
            }catch(Exception ex)when(!ct.IsCancellationRequested){log.LogWarning(ex,"Arena frame delivery failed");}
            foreach(var (game,roster) in ends)_=Settle(game,roster,ct);
        }
    }
    async Task Settle(ArenaMatch game,Seat[] roster,CancellationToken ct){
        var now=DateTimeOffset.UtcNow;
        foreach(var s in roster){
            var p=game.Players[s.Index];bool exhibition=s.Pool.Queue.Season!="frostlight";bool eligible=!exhibition&&game.Eligible(p);long credit=0;
            if(eligible)for(int i=0;i<3;i++){
                try{
                    await using var scope=scopes.CreateAsyncScope();
                    credit=await Pay(scope.ServiceProvider.GetRequiredService<IrlmmoDbContext>(),game,p,now,ct);break;
                }catch(Exception ex){credit=-1;log.LogError(ex,"Arena receipt {Match} for {Character}",game.Id,p.Who.Id);}
            }
            if(s.Client!="")try{await Deliver(hub,new([s.Client],"Reward",new{credit,eligible,exhibition}),ct);}
            catch(Exception ex){log.LogWarning(ex,"Arena result delivery failed");}
        }
    }
    static async Task<long> Pay(IrlmmoDbContext db,ArenaMatch game,ArenaMatch.Player p,DateTimeOffset now,CancellationToken ct){
        const string source="frostlight_arena";
        var id=p.Who.Id;var day=VancouverClock.Midnight(now);var next=VancouverClock.Midnight(now,1);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var rows=await db.CurrencyLedgerEntries.AsNoTracking().Where(x=>x.CharacterId==id&&x.CurrencyType==Frostlight.Currency&&
            x.SourceType==source&&(x.ClientActionId==game.Id||x.CreatedAt>=day&&x.CreatedAt<next))
            .Select(x=>new{x.ClientActionId,x.Amount}).ToListAsync(ct);
        if(rows.FirstOrDefault(x=>x.ClientActionId==game.Id) is {} prior)return prior.Amount;
        var amount=game.Rules.Credit((int)rows.Sum(x=>x.Amount),game.Winner==p.Team,rows.Count==0);
        await FestivalJournal.Record(db,id,"match",game.Id.ToString("D"),now,ct);
        if(game.Winner==p.Team)await FestivalJournal.Record(db,id,"win",game.Id.ToString("D"),now,ct);
        await ProjectService.Match(db,id,game.Id,game.Winner==p.Team,now,ct);
        await new IRLMMO.Infrastructure.Guilds.GuildProgressionService(db).StageExperienceContributionAsync(id,game.Winner==p.Team?100:50,"snowgrounds",game.Id.ToString(),game.Id,now,ct);
        if(amount==0){await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return 0;}
        var wallet=await db.CharacterCurrencyBalances.SingleOrDefaultAsync(x=>x.CharacterId==id&&x.CurrencyType==Frostlight.Currency,ct);
        if(wallet==null){
            wallet=new CharacterCurrencyBalanceEntity{CharacterId=id,CurrencyType=Frostlight.Currency};
            db.CharacterCurrencyBalances.Add(wallet);
        }
        FrostlightWallet.Stage(db,wallet,amount,game.Id,source,game.Id.ToString("D"),now);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return amount;
    }
}
