using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public sealed record PatrolWait(int Seconds=0,int Nearby=0,DungeonCell? Tile=null,string? Switch=null,
    string? Gate=null,string? Enemy=null,string? Encounter=null,bool Once=false,string? Line=null)
{
    internal bool Empty=>Seconds==0&&Nearby==0&&Tile==null&&Switch==null&&Gate==null&&Enemy==null&&Encounter==null;
    internal string Description=>string.Join(" + ",new[]{Seconds>0?Seconds+"s":null,Nearby>0?"within "+Nearby+" tiles":null,
        Tile is {} p?"step on "+p:null,Switch!=null?"switch":null,Gate!=null?"gate":null,
        Enemy!=null?"enemy":null,Encounter!=null?"fight":null,Line!=null?"dialogue":null}.OfType<string>());
}
public sealed class PatrolPlan
{
    public bool Loop {get;set;}
    public List<DungeonCell> Points {get;set;}=[];
    public int StepMs {get;set;}=1000;
    // Key 0 is the closing leg of a loop. Other keys are destination waypoint indices.
    public Dictionary<int,int> LegMs {get;set;}=[];
    // Null on old maps so unchanged plans keep their original serialized form.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<int,PatrolWait>? Waits {get;set;}
    internal void SetWait(int key,PatrolWait wait){
        if(wait.Empty){Waits?.Remove(key);if(Waits?.Count==0)Waits=null;}
        else (Waits??=[])[key]=wait;
    }
    internal void SwapStops(int i,int j){
        (Points[i-1],Points[j-1])=(Points[j-1],Points[i-1]);
        var a=Waits?.GetValueOrDefault(i);var b=Waits?.GetValueOrDefault(j);
        SetWait(i,b??new());SetWait(j,a??new());
        LegMs.Remove(i,out int first);LegMs.Remove(j,out int second);
        if(first>0)LegMs[j]=first;if(second>0)LegMs[i]=second;
    }
    internal void RemoveStop(int key){
        Points.RemoveAt(key-1);
        LegMs=LegMs.Where(k=>k.Key!=key).ToDictionary(k=>k.Key>key?k.Key-1:k.Key,k=>k.Value);
        Waits=Waits?.Where(k=>k.Key!=key).ToDictionary(k=>k.Key>key?k.Key-1:k.Key,k=>k.Value);
        if(Waits?.Count==0)Waits=null;
    }
    internal PatrolPlan Shift(int dx,int dy)=>new(){Loop=Loop,Waits=Waits?.ToDictionary(p=>p.Key,p=>p.Value with{Tile=p.Value.Tile?.Offset(new(dx,dy))}),StepMs=StepMs,LegMs=new(LegMs),Points=Points.Select(p=>new DungeonCell(p.X+dx,p.Y+dy)).ToList()};

    internal static DungeonObject[] Formation(DungeonDefinition map,DungeonObject leader)=>
        leader.Kind==DungeonObjectKind.Enemy && leader.EncounterId is {Length:>0} encounter
        ? map.Objects.Where(o=>o.Kind==DungeonObjectKind.Enemy&&o.EncounterId==encounter).ToArray()
        : [leader];
    internal static DungeonObject Leader(DungeonDefinition map,DungeonObject member)=>
        member.Patrol!=null?member:Formation(map,member).FirstOrDefault(m=>m.Patrol!=null)??member;

    // Expand each leg along connected floor tiles. A route can never cut a corner through a wall.
    internal DungeonCell[] Path(DungeonDefinition map,DungeonObject npc,out string? problem,List<int>? times=null,Dictionary<int,int>? stops=null)
    {
        problem=null;
        times?.Clear();stops?.Clear();
        if(StepMs is <500 or >4000 || LegMs.Values.Any(ms=>ms is <500 or >4000)){
            problem="Choose a walking speed between 0.25 and 2 times normal.";return [];
        }
        int destination=0;
        var team=Formation(map,npc);
        if(npc.Kind==DungeonObjectKind.Enemy){
            if(team.Any(m=>m!=npc&&m.Patrol!=null)){
                problem="Only one member of a Fight together encounter can lead a patrol. Remove the extra route.";return [];
            }
            if(team.Any(m=>m.StartsAs!=DungeonDisposition.Hostile||m.BlocksMovement)||
                map.Encounters.Any(e=>e.Id==npc.EncounterId&&e.Start==DungeonEncounterStart.RuleOnly)){
                problem="Choose hostile, non-blocking enemies in an Aggro or engage encounter.";return [];
            }
            if(team.Select(m=>m.Cell).Distinct().Count()!=team.Length){problem="Place each patrol member on its own tile.";return [];}
        }
        if(npc.Kind is not (DungeonObjectKind.Npc or DungeonObjectKind.Enemy)||npc.BlocksMovement||Points.Count is <1 or >48){
            problem="Use a non-blocking actor with 1 to 48 additional waypoints.";return [];
        }
        bool escort=map.Escort==npc;
        if(escort&&Loop){problem="An escort must end at its final point.";return [];}
        var opened=new HashSet<string>();
        var blocked=map.Objects.Where(o=>o!=npc && (o.BlocksMovement||o.Kind==DungeonObjectKind.Gate)&&(!escort||o.Kind!=DungeonObjectKind.Gate))
            .SelectMany(o=>o.Footprint(o.Cell)).ToHashSet();
        var gates=escort?map.Objects.Where(o=>o.Kind==DungeonObjectKind.Gate).SelectMany(o=>o.Footprint(o.Cell).Select(c=>(c,o.Id))).ToLookup(p=>p.c,p=>p.Id):null;
        bool Walk(DungeonCell p)=>map.IsWalkable(p)&&!blocked.Contains(p)&&(gates==null||!gates.Contains(p)||gates[p].All(opened.Contains));
        if(Waits!=null)foreach(var (point,w) in Waits){
            bool Has(string? id,DungeonObjectKind kind)=>id==null||map.Objects.Any(o=>o.Id==id&&o.Kind==kind&&
                (kind!=DungeonObjectKind.Enemy||!team.Contains(o)&&o.StartsAs==DungeonDisposition.Hostile));
            if(point<0||point>Points.Count||w==null||w.Empty||w.Seconds is <0 or >3600||w.Nearby is <0 or >100||
                w.Line is {} text&&(!escort||string.IsNullOrWhiteSpace(text)||text.Length>116||text.Any(char.IsControl))||
                w.Tile is {} spot&&!Walk(spot)||!Has(w.Switch,DungeonObjectKind.Switch)||!Has(w.Gate,DungeonObjectKind.Gate)||
                !Has(w.Enemy,DungeonObjectKind.Enemy)||w.Encounter!=null&&
                (!map.Encounters.Any(e=>e.Id==w.Encounter)||!map.Objects.Any(o=>o.Kind==DungeonObjectKind.Enemy&&o.EncounterId==w.Encounter)||
                team.Any(o=>o.Kind==DungeonObjectKind.Enemy&&o.EncounterId==w.Encounter))){
                problem=$"Check the wait at point {point+1}. Pick an open tile and valid targets outside this patrol.";return [];
            }
        }
        if(team.Length>1){
            var connected=new HashSet<DungeonCell>{npc.Cell};
            var pending=new Queue<DungeonCell>();
            pending.Enqueue(npc.Cell);
            while(pending.TryDequeue(out var c)){
                foreach(var delta in Directions){
                    var next=c.Offset(delta);
                    if(Walk(next)&&connected.Add(next))pending.Enqueue(next);
                }
            }
            if(team.Any(m=>!connected.Contains(m.Cell))){
                problem="Place all patrol members on connected open floor.";return [];
            }
        }
        var path=new List<DungeonCell>{npc.Cell};
        if(stops!=null)stops[0]=0;
        foreach(var goal in Loop?Points.Append(npc.Cell):Points.AsEnumerable()){
            if(escort&&Waits?.GetValueOrDefault(destination)?.Gate is {} gate)opened.Add(gate);
            var start=path[^1];
            if(!Walk(start)||!Walk(goal)||start==goal){
                problem=$"Check {start} to {goal}. Each stop needs a different, open floor tile. The return is automatic.";return [];
            }
            var queue=new Queue<DungeonCell>();
            var back=new Dictionary<DungeonCell,DungeonCell>{{start,start}};
            queue.Enqueue(start);
            while(queue.TryDequeue(out var p)&&!back.ContainsKey(goal)){
                foreach(var dir in Directions){
                    var next=new DungeonCell(p.X+dir.X,p.Y+dir.Y);
                    if(!back.ContainsKey(next)&&Walk(next)){back[next]=p;queue.Enqueue(next);}
                }
            }
            if(!back.ContainsKey(goal)){problem=$"No open path from {start} to {goal}. Move a stop, clear the route or bring the group closer together.";return [];}
            var leg=new Stack<DungeonCell>();
            for(var p=goal;p!=start;p=back[p])leg.Push(p);
            destination++;
            int ms=LegMs.GetValueOrDefault(destination>Points.Count?0:destination,StepMs);
            times?.AddRange(Enumerable.Repeat(ms,leg.Count));
            path.AddRange(leg);
            if(stops!=null&&destination<=Points.Count)stops[destination]=path.Count-1;
            if(path.Count>513){problem="Shorten the route to 512 steps including the return.";return [];}
        }
        if(escort)times?.Add(StepMs);
        else if(Loop)path.RemoveAt(path.Count-1);
        else {
            path.AddRange(path.Skip(1).SkipLast(1).Reverse().ToArray());
            if(times!=null)times.AddRange(times.AsEnumerable().Reverse().ToArray());
        }
        if(path.Count>512){problem="Shorten the route to 512 steps including the return.";return [];}
        return path.ToArray();
    }
    static readonly DungeonCell[] Directions=[new(1,0),new(0,1),new(-1,0),new(0,-1)];
}

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        void AddPatrolPoint(DungeonDefinition dungeon,DungeonObject npc,DungeonCell cell){
            npc=PatrolPlan.Leader(dungeon,npc);
            var plan=npc.Patrol??new PatrolPlan();
            plan.Points.Add(cell);
            plan.Path(dungeon,npc,out var error);
            if(error!=null){plan.Points.RemoveAt(plan.Points.Count-1);status.Text=error;return;}
            npc.Patrol=plan;
            Changed();RenderInspector();
            status.Text=$"Stop {plan.Points.Count+1} added. Click another tile or choose Done.";
        }
        StackPanel WaypointEditor(DungeonDefinition dungeon,DungeonObject npc){
            var panel=new StackPanel();
            npc=PatrolPlan.Leader(dungeon,npc);
            bool escort=dungeon.Escort==npc;
            bool enemy=npc.Kind==DungeonObjectKind.Enemy;
            if(enemy){
                var team=PatrolPlan.Formation(dungeon,npc);
                panel.Children.Add(owner.Hint(team.Length==1?
                    "Solo patrol. To patrol as a group, set Fight together in to the same encounter for each enemy. Place them near each other first.":
                    $"Group patrol with {team.Length} enemies. {npc.Name} leads. Members walk independently behind the leader. Each enemy can spot a player from its own position."));
            }
            panel.Children.Add(owner.Hint(npc.Name+" starts at point 1. Choose + Waypoint, then click each stop on the map. Choose Done when finished."));
            panel.Children.Add(Buttons(owner.Button("+ Waypoint",()=>{Mode(Tool.Waypoint);}),
                owner.Button("Done",()=>{Mode(Tool.Select);status.Text="Route finished. Select a point to review it.";})));
            if(escort)panel.Children.Add(owner.Hint("One-way story escort. Add a Gate open wait before crossing each gate. Your guide stays at the last point."));
            else panel.Children.Add(owner.Hint("Reverse walks back through the same stops. Loop walks from the last stop to point 1. Do not add point 1 again. "+(enemy?"Combat stops the patrol.":"Talking pauses this NPC for the entire instance.")));
            var plan=npc.Patrol;
            if(plan==null){panel.Children.Add(owner.Hint(enemy?"No patrol yet. Select + Waypoint to start.":"Standing still. To change what this NPC says, open the linked NPC record and choose Local speech."));return panel;}
            panel.Children.Add(owner.Button("Clear route",()=>{
                if(MessageBox.Show(owner,"Remove all waypoints for "+npc.Name+"?","Clear route",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                npc.Patrol=null;Mode(Tool.Select);Changed();RenderInspector();
            }));
            void Save(){
                if(plan.Points.Count==0){npc.Patrol=null;Mode(Tool.Select);}
                Changed();RenderInspector();
            }
            var mode=new ComboBox{ItemsSource=new[]{"Reverse","Loop"},SelectedIndex=plan.Loop?1:0,Margin=new Thickness(4)};
            mode.SelectionChanged+=(_,ev)=>{ev.Handled=true;if(mode.SelectedIndex>=0){plan.Loop=mode.SelectedIndex==1;Save();}};
            if(!escort)panel.Children.Add(mode);
            var speeds=new[]{4000,2000,1500,1250,1000,800,667,500};
            var names=new[]{"0.25x","0.5x","0.67x","0.8x","1x","1.25x","1.5x","2x"};
            ComboBox Speed(int? leg){
                int current=leg is int key?plan.LegMs.GetValueOrDefault(key):plan.StepMs;
                var options=leg==null?names:new[]{"Default"}.Concat(names).ToArray();
                var choice=new ComboBox{ItemsSource=options,MinWidth=84,Margin=new Thickness(3),
                    SelectedIndex=Array.IndexOf(speeds,current)+(leg==null?0:1)};
                choice.SelectionChanged+=(_,ev)=>{
                    ev.Handled=true;
                    if(choice.SelectedIndex<0)return;
                    if(leg==null)plan.StepMs=speeds[choice.SelectedIndex];
                    else if(choice.SelectedIndex==0)plan.LegMs.Remove(leg.Value);
                    else plan.LegMs[leg.Value]=speeds[choice.SelectedIndex-1];
                    Save();
                };
                return choice;
            }
            panel.Children.Add(owner.Hint("Walking speed for the route. At 1x, walking one tile takes one second."));
            panel.Children.Add(Speed(null));
            panel.Children.Add(owner.Hint("Each speed below applies on the way to that stop. Default uses the route speed. Reverse retraces each stretch at its original speed."));
            var times=new List<int>();
            var steps=plan.Path(dungeon,npc,out var error,times);
            panel.Children.Add(owner.Hint(error??(escort?$"{steps.Length-1} steps along the green route.":$"{steps.Length} steps in {times.Sum()/1000.0:0.#} seconds per circuit. The green line shows the complete route.")));
            panel.Children.Add(owner.Hint("Wait rules apply before departure, including the start. All selected requirements must be met. Waiting enemies can still chase players."));
            panel.Children.Add(owner.Button("1   Start "+npc.Cell,()=>canvas.CenterOn(npc.Cell)));
            panel.Children.Add(WaitEditor(dungeon,npc,plan,0));
            for(int index=0;index<plan.Points.Count;index++){
                int i=index;
                void Move(int j){if(j<0||j>=plan.Points.Count)return;plan.SwapStops(i+1,j+1);Save();}
                var row=Buttons(owner.Button($"{i+2}   {plan.Points[i]}",()=>canvas.CenterOn(plan.Points[i])),
                    owner.Button("Up",()=>Move(i-1)),owner.Button("Down",()=>Move(i+1)),owner.Button("Remove",()=>{
                        plan.RemoveStop(i+1);Save();
                    }));
                row.Children.Add(Speed(i+1));
                panel.Children.Add(row);
                panel.Children.Add(WaitEditor(dungeon,npc,plan,i+1));
            }
            if(plan.Loop){panel.Children.Add(owner.Hint("Return to point 1"));panel.Children.Add(Speed(0));}
            return panel;
        }
    }
}
