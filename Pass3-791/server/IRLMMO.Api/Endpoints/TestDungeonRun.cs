
namespace IRLMMO.Api.Endpoints;

internal sealed class AuthoredDungeonProgress(TestDungeonLayout layout, Guid? runId = null)
{
    public DungeonClaims Claims {get;set;}=new();
    public readonly Dictionary<string, Motion> Doors=[];
    public sealed record Motion(bool Open,long At,int Duration,double From,long CloseAt)
    {
        public double Amount(long time)=>From+((Open?1:0)-From)*(Duration==0?1:Math.Clamp((time-At)/(double)Duration,0,1));
    }
    public readonly HashSet<string> Secrets=[];
    public readonly Dictionary<int,SortedSet<int>> Seen=[];
    public int[][]? CachedSpans;
    // Compact render geometry. Seen remains the authority for markers and discovery.
    public readonly Dictionary<int,SortedSet<int>> Sight = [];
    public int[][]? SightSpans;
    public readonly Dictionary<int,SortedSet<int>> WallArt=[];
    public int[][]? WallSpans;
    public long GateRevision;
    public readonly HashSet<TestDungeonLayout.Region> ClearRooms = [];
    public TestDungeonLayout.Cell? Checkpoint;

    public Guid Id { get; } = runId ?? Guid.NewGuid();
    public HashSet<string> Activated { get; } = [];
    public HashSet<string> Open { get; } = layout.Map.Objects.Where(obj => obj.StartsOpen).Select(obj => obj.Id).ToHashSet();
    public HashSet<string> Defeated { get; } = [];
    public Guid? CombatEncounterId { get; set; }
    public string[] CombatPlacements { get; set; } = [];
}

internal sealed partial class TestDungeonRun(TestDungeonLayout layout, AuthoredDungeonProgress? shared = null)
{
    private const double PlayerRadiusCm = 30;
    private const double IndoorWalkCmPerMillisecond = global::IRLMMO.Core.Housing.HomePolicy.IndoorWalkSpeedCmPerSecond / 1000.0;
    private readonly AuthoredDungeonProgress progress = shared ?? new(layout);
    private DateTimeOffset? lastMoveAt;
    private double movementBudgetMs = 100;

    public Guid Id => progress.Id;
    public double XCm { get; private set; } = layout.CenterX(layout.Map.Entrance);
    public double YCm { get; private set; } = layout.CenterY(layout.Map.Entrance);
    public TestDungeonLayout.Cell Position => layout.CellAt(XCm, YCm);
    public int FacingDegrees { get; private set; } = 90;
    public long MoveSequence { get; private set; }
    public HashSet<string> Open => progress.Open;
    public HashSet<string> Defeated => progress.Defeated;
    public bool Completed { get; private set; }
    public Guid? CombatEncounterId { get => progress.CombatEncounterId; set => progress.CombatEncounterId = value; }
    public string[] CombatPlacements { get => progress.CombatPlacements; set => progress.CombatPlacements = value; }
    private DateTimeOffset lastStepAt = DateTimeOffset.MinValue;
    public bool QuestAccepted => Local!=null;
    public bool QuestTurnedIn => Local?.TurnedIn==true;
    public int QuestProgress => Local is {} page ? layout.LocalSteps.Sum(page.Count) : 0;

    // R1 clients still send a cell step during the rolling update.
    public bool Step(int dx, int dy, DateTimeOffset now)
    {
        if (Completed || CombatEncounterId.HasValue || dx is < -1 or > 1 || dy is < -1 or > 1 ||
            Math.Abs(dx) + Math.Abs(dy) != 1 || now < lastStepAt.AddMilliseconds(220))
            return false;
        var destination = new TestDungeonLayout.Cell(Position.X + dx, Position.Y + dy);
        var x = layout.CenterX(destination);
        var y = layout.CenterY(destination);
        if (!CanOccupy(x, y)) return false;
        lastStepAt = now;
        Arrive(x, y);
        return true;
    }

    public bool Move(double directionX, double directionY, int elapsedMs, long sequence, DateTimeOffset now)
        => Move(directionX, directionY, elapsedMs, sequence, now, out _);

    internal bool Move(double directionX, double directionY, int elapsedMs, long sequence, DateTimeOffset now,
        out TestDungeonLayout.Placement? enteredLink)
    {
        enteredLink = null;
        if (Completed || CombatEncounterId.HasValue || sequence <= MoveSequence ||
            !double.IsFinite(directionX) || !double.IsFinite(directionY) ||
            Math.Abs(directionX) > 1 || Math.Abs(directionY) > 1) return false;
        MoveSequence = sequence;
        if (lastMoveAt is { } previous)
            movementBudgetMs = Math.Min(250, movementBudgetMs + Math.Max(0, (now - previous).TotalMilliseconds));
        lastMoveAt = now;
        var magnitude = Math.Sqrt(directionX * directionX + directionY * directionY);
        if (magnitude <= 0.05 || elapsedMs <= 0) return false;
        var allowedMs = Math.Min(Math.Clamp(elapsedMs, 0, 250), movementBudgetMs);
        movementBudgetMs -= allowedMs;
        if (allowedMs <= 0) return false;

        FacingDegrees = ((int)Math.Round(Math.Atan2(directionY, directionX) * 180 / Math.PI) + 360) % 360;
        var distance = allowedMs * IndoorWalkCmPerMillisecond;
        var slices = (int)Math.Ceiling(distance / 15);
        var dx = directionX / Math.Max(1, magnitude) * distance / slices;
        var dy = directionY / Math.Max(1, magnitude) * distance / slices;
        var initialX = XCm;
        var initialY = YCm;
        var before=Warp;
        var cell=Position;
        for (var i = 0; i < slices && !Completed && before==Warp; i++)
        {
            if (CanOccupy(XCm + dx, YCm + dy)) Arrive(XCm + dx, YCm + dy);
            else if (CanOccupy(XCm + dx, YCm)) Arrive(XCm + dx, YCm);
            else if (CanOccupy(XCm, YCm + dy)) Arrive(XCm, YCm + dy);

            // Observe real tile entries, never spawn, polling or the landing of a local warp.
            // Stop at the first usable link even if one movement request spans several tiles.
            if (!layout.Explore || Completed || Warp!=before || Position==cell) continue;
            var previousCell=cell;
            cell=Position;
            foreach (var link in layout.Markers.Values)
            {
                if (link.Kind!=7 || link.Passage?.ToMap==null || !link.Covers(cell) ||
                    link.Covers(previousCell) || !CanCross(link)) continue;
                enteredLink=link;
                return true;
            }
        }
        return XCm != initialX || YCm != initialY;
    }

    private bool CanOccupy(double x, double y) =>
        layout.CanWalk(layout.CellAt(x - PlayerRadiusCm, y - PlayerRadiusCm), Open) &&
        layout.CanWalk(layout.CellAt(x - PlayerRadiusCm, y + PlayerRadiusCm), Open) &&
        layout.CanWalk(layout.CellAt(x + PlayerRadiusCm, y - PlayerRadiusCm), Open) &&
        layout.CanWalk(layout.CellAt(x + PlayerRadiusCm, y + PlayerRadiusCm), Open);

    // Check the actual player footprint and hostile reach. Never fire movement
    // triggers or enter a fight as a side effect of accepting a listing.
    internal bool SafeArrival(IEnumerable<TestDungeonRun> players)
    {
        var start=progress.Checkpoint??layout.Map.Entrance;
        var cells=new Queue<TestDungeonLayout.Cell>();
        var seen=new HashSet<TestDungeonLayout.Cell>{start};
        cells.Enqueue(start);
        while(cells.TryDequeue(out var cell))
        {
            double x=layout.CenterX(cell), y=layout.CenterY(cell);
            if(!CanOccupy(x,y) || cell==layout.Map.Exit || layout.Map.Objects.Any(o=>o.Kind is 7 or 8 && o.Covers(cell)))continue;
            if(layout.Map.Objects.Any(o=>o.Covers(cell)&&layout.Map.Rules.Any(r=>r.Trigger==5&&r.SourceId==o.Id)))continue;
            if(layout.Map.Objects.Any(o=>o.IsHostileEnemy&&!EnemyGone(o.Id)&&layout.WithinReach(x,y,o,o.AggroMeters,Open)))continue;
            if(players.All(r=>Math.Pow(r.XCm-x,2)+Math.Pow(r.YCm-y,2)>=3600))
            {
                XCm=x; YCm=y; return true;
            }
            foreach(var (dx,dy) in new[]{(0,-1),(1,0),(0,1),(-1,0)})
            {
                var n=new TestDungeonLayout.Cell(cell.X+dx,cell.Y+dy);
                if(Math.Abs(n.X-start.X)+Math.Abs(n.Y-start.Y)<=4 && seen.Add(n))cells.Enqueue(n);
            }
        }
        return false;
    }

    private void Arrive(double x, double y)
    {
        var previous = Position;
        XCm = x;
        YCm = y;
        var destination = Position;
        if (previous == destination) return;
        StepOnWaypoint(destination);
        var entered = layout.Map.Objects.Where(obj => obj.Covers(destination) && !obj.Covers(previous)).ToArray();
        foreach (var obj in entered)
        {
            if (layout.Explore && !Ready(obj)) continue;
            if (!layout.Map.Rules.Any(rule => rule.Trigger == 5 && rule.SourceId == obj.Id)) continue;
            progress.Activated.Add(obj.Id);
            if(obj.Kind==3)Record(obj.Id);
            ApplyRules(5, obj.Id);
        }
        Completed = layout.Map.Zone == null && destination == layout.Map.Exit && ObjectivesMet;
        if(Completed){Record("$exit");QuestDirty=true;}
        if(destination==layout.Map.Exit&&!Completed)
        {
            if(layout.Map.Zone==null)Notice("Finish the marked objectives before exiting.");
            else
            {
                var route = layout.Markers.Values.Where(o => o.Kind==7 &&
                    o.Passage is { ToMap: not null, Automatic: false } && Visible(o))
                    .OrderBy(o => Math.Abs(o.Cell.X-destination.X)+Math.Abs(o.Cell.Y-destination.Y)).FirstOrDefault();
                Notice(route==null ? "Use Location to leave this area." :
                    $"Walk onto '{route.Name}' or tap it nearby. Use Location to leave.");
            }
        }
        if(layout.Explore&&!Completed){
            Reveal();
            foreach(var o in entered){
                if(o.Kind==6 && Ready(o) && Visible(o)){Record(o.Id);progress.Checkpoint=o.Cell;if(o.Objective)progress.Claims.Done.Add(o.Id);}
                if(o.Kind==7&&o.Passage?.Automatic==true&&Travel(o))break;
            }
        }
    }

    public bool CanReach(TestDungeonLayout.Placement placement, double metres) =>
        layout.WithinReach(XCm, YCm, placement, metres, Open);

    public TestDungeonLayout.Placement? AggroTarget() => Completed ? null : layout.Map.Objects.FirstOrDefault(obj =>
        obj.IsHostileEnemy && !EnemyGone(obj.Id) && RoomEnemies?.At(obj.Id)==null && CanReach(obj, obj.AggroMeters));

    public TestDungeonLayout.Placement[] GroupFor(TestDungeonLayout.Placement placement) =>
        layout.Map.Objects.Where(obj => obj.IsHostileEnemy && !EnemyGone(obj.Id) &&
            (obj.Id == placement.Id || (placement.EncounterId != null && obj.EncounterId == placement.EncounterId))).ToArray();

    public bool HasActiveLocalQuest => layout.Quest.Id.Length > 0 && QuestAccepted && !QuestTurnedIn;

    public void AcceptQuest(){
        if(layout.Quest.Id.Length==0||QuestAccepted)return;
        var page=progress.Claims.Journals[Viewer]=new();
        if(layout.LocalSteps.All(s=>s.Kind=="killEnemy"))
            foreach(var id in Defeated)page.Apply(layout.LocalSteps,id,false);
        QuestDirty=true;
    }

    public bool TryTurnInQuest()
    {
        if (!HasActiveLocalQuest || QuestProgress < layout.Required) return false;
        QuestDirty=true;
        return Local!.TurnedIn = true;
    }

    public void ResolveCombat(bool victory)
    {
        if (victory)
        {
            foreach (var id in CombatPlacements)
                if (Defeated.Add(id)){
                    Record(id);
                    ApplyRules(1,id);
                    var enemy=layout.Map.Objects.FirstOrDefault(x=>x.Id==id);
                    if(enemy?.EncounterId is {Length:>0} fight&&Won(fight))ApplyRules(3,fight);
                    if(enemy?.Group is {Length:>0} group && !layout.Map.Objects.Any(x=>x.Kind==0&&x.Group==group&&!Defeated.Contains(x.Id)))ApplyRules(2,group);
                }
        }
        if(RoomEnemies!=null && CombatEncounterId is Guid completedEncounter){
            RoomEnemies.Clear(completedEncounter);
            NextLookAt=default;
        }
        CombatEncounterId = null;
        CombatPlacements = [];
    }

    private void ApplyRules(int trigger, string source)
    {
        foreach (var rule in layout.Map.Rules.Where(rule => rule.Trigger == trigger && (trigger==2?rule.Group:rule.SourceId) == source))
            if (rule.RequiredSwitchId is null || progress.Activated.Contains(rule.RequiredSwitchId))
            {
                if(!layout.Explore){Open.Add(rule.TargetId);continue;}
                var obj=layout.Map.Objects.FirstOrDefault(o=>o.Id==rule.TargetId);
                if(obj!=null && Ready(obj))Change(obj,rule.Action==0 || rule.Action==2&&!Desired(obj));
            }
    }
}
