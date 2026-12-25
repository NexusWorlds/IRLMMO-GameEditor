namespace IRLMMO.GameEditor;

internal sealed partial class DungeonPlaytest
{
    private readonly DungeonDefinition dungeon;
    private readonly Dictionary<string,(int Count,long Next,long Day)> claims=[];
    private readonly HashSet<string> objectives=[];
    internal bool AssumeInventory { get; set; }
    private readonly HashSet<DungeonCell> seen=[];
    private readonly List<(int,int,int)> sight=[];
    private readonly HashSet<DungeonArea> clearRooms=[];
    internal readonly DungeonFog Fog=new();
    private readonly HashSet<string> discovered=[];
    internal bool Visible(DungeonCell c)=>dungeon.FogRadius<=0||seen.Contains(c);
    internal bool Visible(DungeonObject o)=>Visible(o.Cell)&&Unlocked(o)&&(o.Passage is not {} p ||
        ((p.DiscoverTiles==0||discovered.Contains(o.Id))&&(!p.HideUntilReady||Meets(p))));
    private bool Meets(Passage p)=>(AssumeInventory||(string.IsNullOrEmpty(p.Key)&&string.IsNullOrEmpty(p.Quest)))&&
        (string.IsNullOrEmpty(p.Switch)||Objects.TryGetValue(p.Switch,out var s)&&s.Activated)&&
        (string.IsNullOrEmpty(p.Encounter)||Objects.Values.Where(x=>x.Prop.EncounterId==p.Encounter).All(x=>x.Cleared));
    private readonly HashSet<DungeonCell> wallArt=[];
    internal bool WallVisible(DungeonCell c)=>wallArt.Contains(c);
    private bool HasWall(DungeonCell c)=>dungeon.GetTile(c,DungeonLayer.Walls)!=null;
    private readonly HashSet<DungeonCell> shutGates=[];
    private DungeonCell? sightFrom;
    private bool Opaque(DungeonCell c)=>dungeon.GetTile(c,DungeonLayer.Floor)==null ||
        dungeon.GetTile(c,DungeonLayer.Walls)?.BlocksMovement==true || shutGates.Contains(c);
    private void Reveal()
    {
        int r=Math.Clamp(dungeon.FogRadius,0,24);
        if (r > 0) {
            var gates=Objects.Values.Where(s=>s.HidesSight(TimeMilliseconds))
                .SelectMany(s=>s.Prop.Footprint(s.Cell)).ToHashSet();
            bool sameDoors=shutGates.SetEquals(gates);
            if(!sameDoors) { shutGates.Clear(); shutGates.UnionWith(gates); }
            if(sightFrom!=Player || !sameDoors) {
                int count = seen.Count;
                var bounds=dungeon.Rooms.Where(room=>room.Area.Contains(Player))
                    .OrderBy(room=>room.Area.Width*room.Area.Height).FirstOrDefault()?.Area;
                var doors=Objects.Values.Where(s=>s.Prop.Kind==DungeonObjectKind.Gate)
                    .SelectMany(s=>s.Prop.Footprint(s.Cell)).ToHashSet();
                void Remember(DungeonCell at){
                    if(seen.Add(at))
                        DungeonSight.WallArt(at,HasWall(at) || doors.Contains(at),HasWall,c=>wallArt.Add(c));
                }
                DungeonSight.Circle(Player,r,dungeon.Width,dungeon.Height,Opaque,
                    c=>bounds?.Contains(c)??true,c=>doors.Contains(c) && !Opaque(c),Remember);
                bool changed = seen.Count != count;
                if(changed)sight.Add((Player.Y,Player.X,Player.X));
                foreach(var room in dungeon.Rooms) {
                    var area=room.Area;
                    if(!room.NoFog || !area.Contains(Player))continue;
                    if(sameDoors && sightFrom is {} last && area.Contains(last) && last.DistanceTo(Player)==1 && !Opaque(last))continue;
                    if(!dungeon.Contains(area.Start) || !dungeon.Contains(area.End))continue;
                    changed|=clearRooms.Add(area);
                    DungeonSight.Room(Player,area.Start,area.End,Opaque,Remember);
                }
                if(changed){
                    var coverage=seen.Concat(wallArt).Distinct().GroupBy(c=>c.Y).SelectMany(row=>{
                        var spans=new List<(int,int,int)>();
                        int first=-1,last=-2;
                        foreach(int x in row.Select(c=>c.X).Order()){
                            if(x!=last+1){if(first>=0)spans.Add((row.Key,first,last));first=x;}
                            last=x;
                        }
                        if(first>=0)spans.Add((row.Key,first,last));
                        return spans;
                    }).ToArray();
                    Fog.Apply(r,sight.ToArray(),clearRooms.Select(a=>(a.Start.X,a.Start.Y,a.End.X,a.End.Y)).ToArray(),coverage);
                }
                sightFrom=Player;
            }
        }
        foreach(var o in dungeon.Objects)
            if(o.Passage is {DiscoverTiles:>0} p && o.Cell.DistanceTo(Player)<=p.DiscoverTiles &&
               (r==0 || DungeonSight.Clear(Player,o.Cell,Opaque)))discovered.Add(o.Id);
    }
    internal Func<DungeonObject,bool>? CrossMap { get; set; }
    internal bool Arrive(DungeonCell cell)
    {
        if(!CanWalk(cell)||Exited||PendingFight!=null)return false;
        Player=cell;Reveal();CheckPosition();Message="Arrived at "+dungeon.Name;return true;
    }
    private bool Travel(DungeonObject o)
    {
        if(o.Passage is {ToMap:not null} remote){
            if(Meets(remote)&&CrossMap?.Invoke(o)==true)return true;
            Message="Passage unavailable";return false;
        }
        if(dungeon.Destination(o) is not {} dest)return false;
        var source=o.Kind==DungeonObjectKind.Teleport?o:dest;
        if((o==source&&!Visible(source))||!Meets(source.Passage!)||!CanWalk(dest.Cell)){Message="Passage unavailable";return false;}
        Player=dest.Cell;Reveal();Log($"Travelled to {dest.Name}");Message=$"Arrived at {dest.Name}";return true;
    }
    private readonly Dictionary<string, DungeonEncounter> encounters;
    private readonly HashSet<string> walkOnSources;
    private readonly Queue<string> queuedEncounters = new();
    private readonly Queue<string> ruleLog = new();
    private CheckpointState? checkpoint;
    private HashSet<DungeonRule>? analyzedRules;
    internal IReadOnlyDictionary<string, ObjectState> Objects { get; }
    internal DungeonCell Player { get; private set; }
    internal IReadOnlyList<DungeonObject> PendingEnemies { get; private set; } = [];
    internal DungeonObject? PendingFight => PendingEnemies.FirstOrDefault();
    internal bool Exited { get; private set; }
    internal string Message { get; private set; } = "";
    internal long TimeMilliseconds { get; private set; }
    internal IReadOnlyCollection<string> RuleLog => ruleLog;
    internal string CheckpointName => checkpoint?.Name ?? "Entrance";

    internal DungeonPlaytest(DungeonDefinition dungeon, DungeonCell start) : this(dungeon, start, "Entrance") { }

    internal DungeonPlaytest(DungeonDefinition dungeon, DungeonCell start, string name, bool survey=false)
    {
        this.dungeon = dungeon;
        encounters = dungeon.Encounters.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
        walkOnSources = dungeon.Rules.Where(rule => rule.Trigger == DungeonTrigger.WalkOn)
            .Select(rule => rule.SourceId).ToHashSet(StringComparer.Ordinal);
        Player = start;
        Objects = dungeon.Objects.ToDictionary(prop => prop.Id, prop => new ObjectState(prop));
        if (survey) return;
        SaveCheckpoint(name);
        CheckPosition();
    }

    internal bool CanWalk(DungeonCell cell) => dungeon.IsWalkable(cell) &&
        !Objects.Values.Any(state => state.IsBlockingAt(TimeMilliseconds) && state.Prop.Covers(state.Cell, cell));

    internal bool AdvanceTime(long now)
    {
        var animating = Objects.Values.Any(state => state.IsAnimating(TimeMilliseconds));
        var openedPassage = animating && PendingFight is null && !Exited && Objects.Values.Any(state =>
            (state.Prop.OpensCollision && state.IsBlockingAt(TimeMilliseconds) && !state.IsBlockingAt(now)) ||
            (state.HidesSight(TimeMilliseconds) && !state.HidesSight(now)));
        TimeMilliseconds = now;
        foreach (var state in Objects.Values)
            if (state.RespawnAt is long due && due <= now)
            {
                state.RespawnAt = null;
                state.Defeated = false;
                animating = true;
            }
        foreach(var (id,claim) in claims)
            if(Objects[id] is {} obj && obj.Open && now>=claim.Next && CanRepeat(obj.Prop,UsesInPeriod(obj.Prop,claim))){
                obj.SetOpen(false,now,true);animating=true;
            }
        bool gateClosed=false;
        foreach(var state in Objects.Values)
            if(state.Open && state.Prop.Passage is {CloseSeconds:>0} p && now>=state.OpenedAt+p.CloseSeconds*1000L &&
               !state.Prop.Covers(state.Cell,Player)){state.SetOpen(false,now);animating=true;gateClosed|=state.Prop.Kind==DungeonObjectKind.Gate;}
        if (openedPassage)
            CheckPosition();
        else if (gateClosed) Reveal();
        return animating;
    }

    internal void Jump(DungeonCell cell, string name)
    {
        Player = cell;
        Exited = false;
        PendingEnemies = [];
        SaveCheckpoint(name);
        Message = $"Jumped to {name}";
        Log(Message);
        CheckPosition();
    }

    internal void RestartCheckpoint()
    {
        if (checkpoint is not { } saved)
            return;
        Player = saved.Cell;
        Exited = false;
        PendingEnemies = [];
        queuedEncounters.Clear();
        foreach (var id in saved.QueuedEncounters)
            queuedEncounters.Enqueue(id);
        foreach (var (id, state) in saved.Objects)
            if(!claims.ContainsKey(id))Objects[id].Restore(state);
        ruleLog.Clear();
        Message = $"Restarted at {saved.Name}";
        Log(Message);
        CheckPosition();
    }

    private void SaveCheckpoint(string name) => checkpoint = new(Player, name, queuedEncounters.ToArray(),
        Objects.ToDictionary(pair => pair.Key, pair => pair.Value.Snapshot()));

    private sealed record CheckpointState(DungeonCell Cell, string Name, string[] QueuedEncounters,
        Dictionary<string, ObjectSnapshot> Objects);

    private void Log(string message)
    {
        if (ruleLog.Count == 200)
            ruleLog.Dequeue();
        ruleLog.Enqueue(message);
    }

    internal void Move(DungeonCell delta)
    {
        if (PendingFight is not null || Exited || Math.Abs(delta.X) + Math.Abs(delta.Y) != 1)
            return;
        var next = new DungeonCell(Player.X + delta.X, Player.Y + delta.Y);
        if (!CanWalk(next))
        {
            Message = "Movement blocked";
            return;
        }
        var previous = Player;
        Player = next;
        if (walkOnSources.Count > 0)
        {
            var entered = Objects.Values.Where(state => !state.Defeated && walkOnSources.Contains(state.Prop.Id) &&
                !state.Prop.Covers(state.Cell, previous) && state.Prop.Covers(state.Cell, next)).ToArray();
            foreach (var state in entered)
                Activate(state, DungeonTrigger.WalkOn);
        }
        Reveal();
        if(dungeon.Objects.FirstOrDefault(o=>o.Kind==DungeonObjectKind.Teleport && o.Passage?.ToMap!=null &&
            o.Interactable && o.Covers(o.Cell,Player) && !o.Covers(o.Cell,previous) && Visible(o) && Meets(o.Passage)) is {} link &&
            Travel(link))return;
        if(dungeon.Objects.FirstOrDefault(o=>o.Cell==Player&&o.Kind==DungeonObjectKind.Teleport&&o.Passage?.Automatic==true) is {} portal)Travel(portal);
        var marker = Objects.Values.FirstOrDefault(state => state.Prop.Kind == DungeonObjectKind.Checkpoint && state.Cell == Player);
        if (marker is not null && checkpoint?.Cell != Player)
        {
            objectives.Add(marker.Prop.Id);
            SaveCheckpoint(marker.Prop.Name);
            Log($"Checkpoint reached: {marker.Prop.Name}");
        }
        CheckPosition();
    }

    // The editor player stands at cell centres. Match the runtime's two-tile circle and corner checks.
    private bool InInteractionRange(ObjectState state) => state.Prop.Footprint(state.Cell).Any(target =>
    {
        int dx = target.X - Player.X, dy = target.Y - Player.Y;
        if (dx * dx + dy * dy > 4) return false;
        if (!state.Prop.RequiresLineOfSight) return true;
        if (dx != 0 && dy != 0)
            return CanWalk(new(Player.X, target.Y)) && CanWalk(new(target.X, Player.Y));
        return Math.Abs(dx) + Math.Abs(dy) < 2 || CanWalk(new(Player.X + dx / 2, Player.Y + dy / 2));
    });

    // Preview time starts at midnight. A new day resets the personal quota, not the cooldown.
    private int UsesInPeriod(DungeonObject prop,(int Count,long Next,long Day) claim) =>
        dungeon.Kind==MapKind.AdventureZone && prop.Kind==DungeonObjectKind.Harvest && prop.Prize?.Personal==true &&
        TimeMilliseconds/86400000L!=claim.Day ? 0 : claim.Count;

    private bool CanRepeat(DungeonObject prop,int count) => prop.Kind switch {
        DungeonObjectKind.Harvest => prop.Prize?.AllowsHarvest(count,dungeon.Kind==MapKind.AdventureZone)==true,
        DungeonObjectKind.Chest => dungeon.Kind==MapKind.AdventureZone && prop.Prize?.ChestPolicy is "daily" or "timed",
        DungeonObjectKind.Rescue => prop.Passage?.RespawnSeconds>0,
        _ => false
    };

    internal bool Interact(string id)
    {
        if (PendingFight is not null || Exited || !Objects.TryGetValue(id, out var state) ||
            (!CanInteract(state)&&state.Prop.Kind!=DungeonObjectKind.Landing) || !Visible(state.Prop) || !InInteractionRange(state))
            return false;

        if(state.Prop.Kind is DungeonObjectKind.Teleport or DungeonObjectKind.Landing){var moved=Travel(state.Prop);CheckPosition();return moved;}
        if(state.Prop.Passage is {} p&&!Meets(p)){Message="Requirements not met";return false;}
        if(state.Prop.IsReward){
            var prize=state.Prop.Prize;
            var old=claims.GetValueOrDefault(id);
            bool node=state.Prop.Kind==DungeonObjectKind.Harvest && prize!=null;
            bool adventure=dungeon.Kind==MapKind.AdventureZone;
            bool personalChest=state.Prop.Kind==DungeonObjectKind.Chest && adventure;
            int cooldown=node ? prize!.HarvestDelay(adventure) : state.Prop.Passage?.RespawnSeconds??0;
            int uses=UsesInPeriod(state.Prop,old);
            bool depleted=uses>0 && !CanRepeat(state.Prop,uses);
            if(depleted||old.Next>TimeMilliseconds){Message="Already used or regenerating";return false;}
            claims[id]=(uses+1,personalChest && prize!=null ? prize.ChestPolicy=="daily" ? (TimeMilliseconds/86400000L+1)*86400000L : prize.ChestReadyAt(TimeMilliseconds) : TimeMilliseconds+cooldown*1000L,TimeMilliseconds/86400000L);
            objectives.Add(id);
            state.SetOpen(true,TimeMilliseconds);
            if(!personalChest || old.Count==0) Activate(state);
            if(prize!=null&&state.Prop.Kind==DungeonObjectKind.Harvest)
                Log($"Preview · {prize.Profession} minigame · live rewards depend on gathering level and score.");
            else if(prize!=null&&prize.Error(false)==null){
                var drops=prize.Draw(l=>AssumeInventory||l.Quest.Length==0,Random.Shared.Next);
                Log($"Preview · {prize.Gold} gold · "+string.Join(", ",drops.Select(x=>$"{x.Quantity} × {x.Line.Item}")));
            }
            CheckPosition();return true;
        }
        if(state.Prop.Kind==DungeonObjectKind.Gate&&!dungeon.Rules.Any(r=>r.SourceId==id&&r.Trigger==DungeonTrigger.Interact||r.TargetId==id))
            state.SetOpen(!state.Open,TimeMilliseconds);
        Activate(state);
        CheckPosition();
        return true;
    }

    internal bool Engage(string id)
    {
        if (PendingFight is not null || Exited || !Objects.TryGetValue(id, out var state) || !ReadyForAggro(state) ||
            state.Cell.DistanceTo(Player) > 1)
            return false;
        StartFight(state, "Engaged");
        return true;
    }

    internal bool ChooseReply(string placementId, string scriptId, string replyId)
    {
        if (PendingFight is not null || Exited || !Objects.TryGetValue(placementId, out var source) || !source.Activated ||
            !CanInteract(source) || !InInteractionRange(source))
            return false;
        Fire(DungeonTrigger.DialogueChoice, rule => rule.SourceId == placementId &&
            rule.DialogueScriptId == scriptId && rule.DialogueChoiceId == replyId);
        CheckPosition();
        return PendingFight is not null;
    }

    internal void ResolveFight()
    {
        if (PendingFight is null)
            return;
        FinishFight();
        CheckPosition();
    }

    private void FinishFight()
    {
        var enemies = PendingEnemies;
        PendingEnemies = [];
        foreach (var enemy in enemies)
            Defeat(Objects[enemy.Id]);
    }

    private bool Won(string id)=>Objects.Values.Any(s=>s.Prop.EncounterId==id)&&Objects.Values.Where(s=>s.Prop.EncounterId==id).All(s=>s.Cleared);
    private bool Unlocked(DungeonObject o)=>EncounterOf(o) is not {} e ||
        ((e.AfterSwitch==null||Objects.TryGetValue(e.AfterSwitch,out var lever)&&lever.Activated)&&
         (e.AfterEncounter==null||Won(e.AfterEncounter)));
    private DungeonEncounter? Outstanding()=>encounters.Values.FirstOrDefault(e=>e.Required&&!Won(e.Id));
    private bool ReadyToFight(ObjectState state) => Unlocked(state.Prop) && state.Prop.Kind == DungeonObjectKind.Enemy &&
        !state.Defeated && state.Disposition == DungeonDisposition.Hostile;

    private DungeonEncounter? EncounterOf(DungeonObject enemy) => enemy.EncounterId is { } id
        ? encounters.GetValueOrDefault(id) : null;

    private bool ReadyForAggro(ObjectState state) => ReadyToFight(state) &&
        EncounterOf(state.Prop)?.Start != DungeonEncounterStart.RuleOnly;

    private void StartFight(ObjectState leader, string trigger)
    {
        var encounter = EncounterOf(leader.Prop);
        PendingEnemies = encounter is null ? [leader.Prop] : [leader.Prop, .. Objects.Values
            .Where(state => state != leader && state.Prop.EncounterId == encounter.Id && ReadyToFight(state))
            .Select(state => state.Prop)];
        Message = dungeon.Zone!=null ? string.Join(", ",PendingEnemies.Select(enemy=>$"{enemy.Name} · Scaled · {enemy.Difficulty}"))
            : encounter is null ? $"{trigger}: {leader.Prop.Name} · level {leader.Prop.Level}"
            : $"{trigger}: {encounter.Name} · {string.Join(", ", PendingEnemies.Select(enemy => $"{enemy.Name} (Lv {enemy.Level})"))}";
        Log(Message);
    }

    private bool StartQueuedEncounter()
    {
        while (queuedEncounters.TryDequeue(out var id))
        {
            var leader = Objects.Values.FirstOrDefault(state => state.Prop.EncounterId == id && ReadyToFight(state));
            if (leader is null)
                continue;
            StartFight(leader, "Encounter started");
            return true;
        }
        return false;
    }

    // Tests access in cardinal steps using the same collision and event rules as playtest.
    internal HashSet<DungeonCell> Reachable() => ReachableIgnoring(null);

    internal HashSet<DungeonCell> PotentialRoute() => ReachableIgnoring(null,true);

    private HashSet<DungeonCell> ReachableIgnoring(ObjectState? ignored, bool unlock=false)
    {
        var blocked = Objects.Values.Where(state => state != ignored && (!unlock || !state.Prop.OpensCollision) && state.IsBlockingAt(TimeMilliseconds))
            .SelectMany(state => state.Prop.Footprint(state.Cell)).ToHashSet();
        var reached = new HashSet<DungeonCell> { Player };
        var links=dungeon.Objects.Where(o=>o.Kind is DungeonObjectKind.Teleport or DungeonObjectKind.Landing).ToLookup(o=>o.Cell);
        var queue = new Queue<DungeonCell>();
        queue.Enqueue(Player);
        while (queue.TryDequeue(out var cell))
        {
            foreach(var source in links[cell])
                if(dungeon.Destination(source) is {} dest && (source.Passage??dest.Passage) is {} route && (unlock || Meets(route)) && !blocked.Contains(dest.Cell)&&dungeon.IsWalkable(dest.Cell)&&reached.Add(dest.Cell))queue.Enqueue(dest.Cell);
            foreach (var step in Steps)
            {
                var next = new DungeonCell(cell.X + step.X, cell.Y + step.Y);
                if (!blocked.Contains(next) && dungeon.IsWalkable(next) && reached.Add(next))
                    queue.Enqueue(next);
            }
        }
        return reached;
    }

    internal bool CanProveRoute() => AnalyzeProgression().ExitReachable;

    internal DungeonProgressionReport AnalyzeProgression()
    {
        analyzedRules = [];
        var reachable = Reachable();
        var seen = new HashSet<DungeonCell>(reachable);
        // Analysis applies each eligible rule once. Authored branches and repeated toggles can need manual verification.
        for (var pass = 0; pass <= Objects.Count + dungeon.Rules.Count; pass++)
        {
            if (PendingFight is not null)
                FinishFight();
            while (StartQueuedEncounter())
                FinishFight();
            reachable = Reachable();
            seen.UnionWith(reachable);

            var progressed = false;
            foreach (var state in Objects.Values)
            {
                if (!state.Defeated && walkOnSources.Contains(state.Prop.Id) && CanEnter(state, reachable))
                {
                    var wasActivated = state.Activated;
                    var ruleCount = analyzedRules.Count;
                    Activate(state, DungeonTrigger.WalkOn);
                    progressed |= !wasActivated || ruleCount != analyzedRules.Count;
                }
                if (!CanReach(state, reachable))
                    continue;

                if (ReadyForAggro(state))
                {
                    StartFight(state, "Engaged");
                    FinishFight();
                    progressed = true;
                }
                else if (CanInteract(state) && (state.Prop.Passage is not {} path || Meets(path)))
                {
                    var wasActivated = state.Activated;
                    var ruleCount = analyzedRules.Count;
                    Activate(state);
                    Fire(DungeonTrigger.DialogueChoice, rule => rule.SourceId == state.Prop.Id);
                    progressed |= !wasActivated || ruleCount != analyzedRules.Count;
                }
            }
            if (!progressed)
                break;
        }
        var fired = analyzedRules;
        analyzedRules = null;
        var warnings = new List<string>();
        foreach(var state in Objects.Values.Where(s=>s.Prop.IsReward||s.Prop.Objective))
            if(state.Prop.Kind==DungeonObjectKind.Checkpoint?!seen.Contains(state.Cell):!CanReach(state,seen)||!state.Activated)
                warnings.Add($"Unreachable marker · {state.Prop.Name} at {state.Cell}. Check paths and conditions.");
        var exitReachable = dungeon.Exit is { } exit && seen.Contains(exit) && Outstanding()==null;
        if (!exitReachable)
            warnings.Add("The exit could not be reached from the entrance with the simulated rules.");
        foreach (var (rule, index) in dungeon.Rules.Select((rule, index) => (rule, index + 1)))
        {
            if (fired.Contains(rule))
                continue;
            if (rule.Trigger is DungeonTrigger.Interact or DungeonTrigger.DialogueChoice or DungeonTrigger.WalkOn &&
                Objects.TryGetValue(rule.SourceId, out var source) && !CanReachTrigger(rule, source, seen))
            {
                var target = Objects.GetValueOrDefault(rule.TargetId);
                var blockedBy = rule.Action is DungeonAction.Open or DungeonAction.Toggle && target?.IsBlockingAt(TimeMilliseconds) == true &&
                    CanReachTrigger(rule, source, ReachableIgnoring(target))
                    ? $" '{target.Prop.Name}' blocks the route to its own trigger." : "";
                var access = rule.Trigger == DungeonTrigger.WalkOn ? "could not be walked onto" : "could not be reached";
                warnings.Add($"Rule {index}: '{source.Prop.Name}' at {source.Cell} {access}.{blockedBy}");
            }
            else if (rule.RequiredSwitchId is { Length: > 0 } id && Objects.TryGetValue(id, out var prerequisite) && !prerequisite.Activated)
                warnings.Add($"Rule {index}: its required switch '{prerequisite.Prop.Name}' was never activated.");
        }
        foreach (var encounter in encounters.Values)
            if (Objects.Values.Any(state => state.Prop.EncounterId == encounter.Id && !state.Cleared))
                warnings.Add($"Encounter '{encounter.Name}' was never cleared. Check its start rule, access and hostility settings.");
        return new(exitReachable, warnings);
    }

    private static bool CanReach(ObjectState state, HashSet<DungeonCell> reachable) =>
        state.Prop.Footprint(state.Cell).Any(cell => reachable.Contains(cell) || Steps.Any(step => reachable.Contains(cell.Offset(step))));

    private static bool CanReachTrigger(DungeonRule rule, ObjectState state, HashSet<DungeonCell> reachable) =>
        rule.Trigger == DungeonTrigger.WalkOn ? CanEnter(state, reachable) : CanReach(state, reachable);

    private static bool CanEnter(ObjectState state, HashSet<DungeonCell> reachable) =>
        state.Prop.Footprint(state.Cell).Any(cell => reachable.Contains(cell) && Steps.Any(step =>
        {
            var neighbor = cell.Offset(step);
            return reachable.Contains(neighbor) && !state.Prop.Covers(state.Cell, neighbor);
        }));

    private static readonly DungeonCell[] Steps = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    private static bool CanInteract(ObjectState state) =>
        !state.Defeated && (state.Prop.Interactable || state.Prop.Kind is DungeonObjectKind.Npc or DungeonObjectKind.Quest or DungeonObjectKind.Switch)
        && (state.Prop.Kind != DungeonObjectKind.Enemy || state.Disposition != DungeonDisposition.Hostile);

    private void Activate(ObjectState state, DungeonTrigger trigger = DungeonTrigger.Interact)
    {
        state.Activated = true;
        if(analyzedRules!=null&&state.Prop.Kind==DungeonObjectKind.Gate&&!dungeon.Rules.Any(r=>r.TargetId==state.Prop.Id))state.SetOpen(true,TimeMilliseconds,true);
        if (state.Prop.Kind == DungeonObjectKind.Switch && state.Prop.InteractionVisual is not null && !dungeon.Rules.Any(rule =>
                rule.Trigger == trigger && rule.SourceId == state.Prop.Id && rule.TargetId == state.Prop.Id &&
                rule.Action is DungeonAction.Open or DungeonAction.Close or DungeonAction.Toggle))
            state.SetOpen(true, TimeMilliseconds, analyzedRules is not null);
        Message = trigger == DungeonTrigger.WalkOn ? $"Walked onto {state.Prop.Name}" : $"Interacted with {state.Prop.Name}";
        Fire(trigger, rule => rule.SourceId == state.Prop.Id);
    }

    private void Defeat(ObjectState state)
    {
        state.Defeated = true;
        var enemy = state.Prop;
        if (dungeon.Kind == MapKind.AdventureZone)
        {
            int seconds = EncounterOf(enemy)?.RespawnDelay ?? enemy.RespawnDelay;
            state.RespawnAt = seconds > 0 ? TimeMilliseconds + seconds * 1000L : null;
        }
        if (state.Cleared) return;
        state.Cleared = true;
        Message = $"{enemy.Name} defeated in preview";
        Fire(DungeonTrigger.EnemyDefeated, rule => rule.SourceId == enemy.Id);
        if (!string.IsNullOrWhiteSpace(enemy.Group) &&
            Objects.Values.Where(value => value.Prop.Kind == DungeonObjectKind.Enemy && value.Prop.Group == enemy.Group).All(value => value.Cleared))
            Fire(DungeonTrigger.GroupDefeated, rule => rule.Group == enemy.Group);
        if (EncounterOf(enemy) is { } encounter && Objects.Values
            .Where(value => value.Prop.Kind == DungeonObjectKind.Enemy && value.Prop.EncounterId == encounter.Id).All(value => value.Cleared))
            Fire(DungeonTrigger.EncounterDefeated, rule => rule.SourceId == encounter.Id);
    }

    private void Fire(DungeonTrigger trigger, Func<DungeonRule, bool> match)
    {
        for (var index = 0; index < dungeon.Rules.Count; index++)
        {
            var rule = dungeon.Rules[index];
            if (rule.Trigger != trigger || !match(rule) || analyzedRules?.Contains(rule) == true)
                continue;
            if (rule.RequiredSwitchId is { Length: > 0 } required &&
                (!Objects.TryGetValue(required, out var prerequisite) || !prerequisite.Activated))
            {
                if (analyzedRules is null)
                    Log($"Rule {index + 1} waiting for {prerequisite?.Prop.Name ?? required}");
                continue;
            }

            if (rule.Action == DungeonAction.StartEncounter)
            {
                if (encounters.ContainsKey(rule.TargetId) && !queuedEncounters.Contains(rule.TargetId))
                {
                    queuedEncounters.Enqueue(rule.TargetId);
                    analyzedRules?.Add(rule);
                    Log($"Rule {index + 1} · {trigger} → Start {encounters[rule.TargetId].Name}");
                }
                continue;
            }
            if (!Objects.TryGetValue(rule.TargetId, out var target) || target.Prop.Passage is {} requiredPath&&!Meets(requiredPath))
                continue;

            switch (rule.Action)
            {
                case DungeonAction.Open: target.SetOpen(true, TimeMilliseconds, analyzedRules is not null); break;
                case DungeonAction.Close: target.SetOpen(false, TimeMilliseconds, analyzedRules is not null); break;
                case DungeonAction.Toggle: target.SetOpen(!target.Open, TimeMilliseconds, analyzedRules is not null); break;
                case DungeonAction.Move: target.MoveTo(rule.Destination, TimeMilliseconds, analyzedRules is not null); break;
                case DungeonAction.SetDisposition: target.Disposition = rule.Disposition; break;
            }
            Message = $"{target.Prop.Name}: {rule.Action}";
            analyzedRules?.Add(rule);
            Log($"Rule {index + 1} · {trigger} → {rule.Action} {target.Prop.Name}");
        }
    }

    private void CheckPosition()
    {
        Reveal();
        if (StartQueuedEncounter())
            return;
        if (Player == dungeon.Exit)
        {
            if(dungeon.Objects.FirstOrDefault(o=>o.Objective&&!objectives.Contains(o.Id)) is {} needed){Message="Finish first · "+needed.Name;return;}
            if(Outstanding() is {} fight){Message="Defeat "+fight.Name+" first";return;}
            Exited = true;
            Message = "Exit reached";
            return;
        }
        foreach (var enemy in Objects.Values)
        {
            if (!ReadyForAggro(enemy))
                continue;

            var dx = (double)(enemy.Cell.X - Player.X);
            var dy = (double)(enemy.Cell.Y - Player.Y);
            if (Math.Sqrt(dx * dx + dy * dy) * (double)dungeon.MetersPerTile > (double)enemy.Prop.AggroMeters ||
                (enemy.Prop.RequiresLineOfSight && Obstructed(enemy.Cell)))
                continue;

            StartFight(enemy, "Aggro");
            return;
        }
    }

    private bool Obstructed(DungeonCell target)
    {
        var dx = target.X - Player.X;
        var dy = target.Y - Player.Y;
        var samples = Math.Max(Math.Abs(dx), Math.Abs(dy)) * 2;
        for (var n = 1; n < samples; n++)
        {
            var cell = new DungeonCell(Player.X + (int)Math.Round(dx * (double)n / samples),
                Player.Y + (int)Math.Round(dy * (double)n / samples));
            if (cell != Player && cell != target && !CanWalk(cell))
                return true;
        }
        return false;
    }

}

internal sealed record DungeonProgressionReport(bool ExitReachable, IReadOnlyList<string> Warnings);
