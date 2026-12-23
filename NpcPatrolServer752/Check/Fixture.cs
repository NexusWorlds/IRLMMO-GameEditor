namespace IRLMMO.Api.Endpoints;
// Standalone tile fixture. Only this check project compiles these test doubles.
internal sealed class TestDungeonLayout{
    public readonly record struct Cell(int X,int Y);
    public sealed record Placement(string Id,Cell Cell,Cell[]? WalkPath,string? PatrolLeader=null){
        public int Kind=>0;
        public bool Covers(Cell p)=>p==Cell;
        public int[]? WalkTimes=>null;
        public double AggroMeters=>5;
    }
    public sealed record Level(Placement[] Objects,double MetersPerTile=1);
    public Placement[] AmbientNpcs=[
        new("chief",new(3,4),[new(3,4),new(4,4),new(5,4),new(6,4),new(6,5),new(6,6),new(6,5),new(6,4),new(5,4),new(4,4)]),
        new("member",new(2,4),null,"chief")];
    public Level Map=>new(AmbientNpcs);
    public bool CanWalk(Cell c,IReadOnlySet<string> open)=>c.X>=0&&c.Y>=0&&c.X<20&&c.Y<20&&c!=new Cell(5,5);
    public bool HasLineOfSight(Cell a,Cell b,IReadOnlySet<string> open)=>a.Y==b.Y||a.X==b.X||a.X>5&&b.X>5;
}
internal sealed class TestDungeonRun{
    public readonly HashSet<string> Open=[],Defeated=[];
    public Guid? CombatEncounterId=>null;
    public string[] CombatPlacements=>[];
    public double XCm,YCm;
    public TestDungeonLayout.Cell Position=>new((int)(XCm/100),(int)(-YCm/100));
    public TestDungeonRun? RoomEnemies=>null;
    public object? At(string id)=>null;
}
