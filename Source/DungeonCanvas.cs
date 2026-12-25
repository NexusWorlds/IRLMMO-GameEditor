using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal sealed class DungeonCanvas : FrameworkElement
{
    private static SolidColorBrush ColorBrush(string value)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        brush.Freeze();
        return brush;
    }

    private static readonly Brush Ink = ColorBrush("#101820");
    private static readonly Brush Floor = ColorBrush("#69716B");
    private static readonly Brush Wall = ColorBrush("#344652");
    private static readonly Brush Prop = ColorBrush("#786252");
    private static readonly Brush RouteOpen = ColorBrush("#4633C995");
    private static readonly Brush RouteLocked = ColorBrush("#88FFB839");
    private static readonly Brush RouteLost = ColorBrush("#ABE52D48");
    private static readonly Brush DoorWarning = ColorBrush("#F8FF60CC");
    private static readonly Brush Block = ColorBrush("#78E05C56");
    private static readonly Brush Accent = ColorBrush("#66DFC5");
    private static readonly Brush AreaPreview = ColorBrush("#3266DFC5");
    private static readonly Brush Enemy = ColorBrush("#FC736B");
    private static readonly Brush Open = ColorBrush("#72B99A");
    private static readonly Brush Closed = ColorBrush("#BEAD65");
    private static readonly Pen Grid = new(ColorBrush("#32404C"), 0.55);
    private static readonly Pen Selected = new(Accent, 2);
    private static readonly Pen EncounterOutline = new(ColorBrush("#FFC471"), 2);
    private static readonly Pen Aggro = new(Enemy, 2);
    private static readonly (DungeonLayer Layer, bool AboveWalls)[] DrawOrder =
    [
        (DungeonLayer.Floor, false), (DungeonLayer.FloorOverlay, false), (DungeonLayer.Shadows, false),
        (DungeonLayer.Walls, false), (DungeonLayer.Shadows, true), (DungeonLayer.Props, false)
    ];
    private const double MinTileSize = 0.5;
    private const double MaxTileSize = 512;
    private const double ZoomStep = 1.25;
    private double size = 30;
    private Point origin = new(20, 20);
    private Point? pan;
    private DungeonCell? last;
    private bool painting;

    internal int ProjectPreview=-1;
    internal DungeonDefinition? Dungeon { get; set; }
    internal double TileSize => size;
    internal MapPosition Position=>new(size,(ActualWidth/2-origin.X)/size,(ActualHeight/2-origin.Y)/size);
    internal void RestorePosition(MapPosition state){
        if(state.Size is <MinTileSize or >MaxTileSize || Dungeon==null || state.X<0 || state.Y<0 ||
            state.X>Dungeon.Width || state.Y>Dungeon.Height){Fit();return;}
        size=state.Size;
        origin=new(ActualWidth/2-state.X*size,ActualHeight/2-state.Y*size);
        RefreshZoom();
    }
    internal bool CanZoomIn => Dungeon is not null && size < MaxTileSize;
    internal bool CanZoomOut => Dungeon is not null && size > MinTileSize;
    internal event Action? ZoomChanged;
    internal (DungeonObject? Marker,bool Valid)? TravelPreview { get; set; }
    internal DungeonCell[] PatrolPreview {get;set;}=[];
    internal DungeonCell? Selection { get; set; }
    internal (DungeonCell Start, DungeonCell End)? PreviewArea { get; set; }
    internal DungeonArea? SelectionArea { get; set; }
    internal DungeonConnectivity? Connectivity { get; set; }
    internal DungeonArea? StitchFirst { get; set; }
    internal DungeonArea? StitchSecond { get; set; }
    internal DungeonCell? StitchFrom { get; set; }
    internal DungeonCell? StitchTo { get; set; }
    internal DungeonConstruction? Construction { get; set; }
    internal DecorationStroke? Scatter { get; set; }
    internal TerrainStroke? TerrainPreview { get; set; }
    internal DungeonArea? TerrainOutline { get; set; }
    internal DungeonArea? ShownRoom { get; set; }
    internal DungeonObject? SelectedObject { get; set; }
    internal IReadOnlySet<string> HighlightedEnemies { get; set; } = new HashSet<string>();
    internal DungeonPlaytest? Playtest { get; set; }
    internal DungeonPlaytest.ObjectState? InteractivePreview { get; set; }
    internal bool ShowCollision { get; set; }
    internal long AnimationMilliseconds { get; set; }
    internal Func<string, int, ImageSource?>? Artwork { get; set; }
    internal Func<DungeonObject, ImageSource?>? ActorImage { get; set; }
    internal Action? BeginStroke { get; set; }
    internal Action<DungeonCell>? SampleCell { get; set; }
    internal Action<DungeonCell, bool>? PressCell { get; set; }
    internal Action<DungeonCell>? HoverCell { get; set; }
    internal Action<bool>? FinishStroke { get; set; }
    internal Action<DungeonCell>? Walk { get; set; }

    internal DungeonCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
    }

    internal void Fit()
    {
        if (Dungeon is not { Width: > 0, Height: > 0 } map || ActualWidth < 60 || ActualHeight < 60)
        {
            RefreshZoom();
            return;
        }
        size = Math.Clamp(Math.Min((ActualWidth - 36) / map.Width, (ActualHeight - 36) / map.Height), MinTileSize, 64);
        origin = new((ActualWidth - size * map.Width) / 2, (ActualHeight - size * map.Height) / 2);
        RefreshZoom();
    }

    internal void Zoom(double steps)
    {
        var viewport = new Rect(RenderSize);
        var focusCell = Playtest?.Player ?? Selection;
        var anchor = focusCell is { } cell ? Center(Bounds(cell)) : Center(viewport);
        ZoomAt(viewport.Contains(anchor) ? anchor : Center(viewport), steps);
    }

    internal void FocusArea(DungeonArea area)
    {
        if (ActualWidth <= 36 || ActualHeight <= 36)
            return;
        size = Math.Clamp(Math.Min((ActualWidth - 36) / area.Width, (ActualHeight - 36) / area.Height), MinTileSize, 64);
        origin = new((ActualWidth - size * area.Width) / 2 - size * area.Start.X,
            (ActualHeight - size * area.Height) / 2 - size * area.Start.Y);
        RefreshZoom();
    }

    internal void CenterOn(DungeonCell cell)
    {
        origin = new(ActualWidth / 2 - size * (cell.X + .5), ActualHeight / 2 - size * (cell.Y + .5));
        InvalidateVisual();
    }

    private void ZoomAt(Point anchor, double steps)
    {
        if (Dungeon is null)
            return;
        var next = Math.Clamp(size * Math.Pow(ZoomStep, steps), MinTileSize, MaxTileSize);
        if (next == size)
            return;
        origin = anchor - (anchor - origin) * (next / size);
        size = next;
        RefreshZoom();
    }

    private void RefreshZoom()
    {
        InvalidateVisual();
        ZoomChanged?.Invoke();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        drawing.DrawRectangle(Ink, null, new Rect(RenderSize));
        if (Dungeon is not { Width: > 0, Height: > 0 } map)
            return;

        var left = (int)Math.Clamp(Math.Floor(-origin.X / size), 0, map.Width);
        var top = (int)Math.Clamp(Math.Floor(-origin.Y / size), 0, map.Height);
        var right = (int)Math.Clamp(Math.Ceiling((ActualWidth - origin.X) / size), 0, map.Width);
        var bottom = (int)Math.Clamp(Math.Ceiling((ActualHeight - origin.Y) / size), 0, map.Height);
        for (var y = top; y < bottom; y++)
        for (var x = left; x < right; x++)
        {
            var cell = new DungeonCell(x, y);
            bool wallOnly=Playtest?.Visible(cell)==false;
            if(wallOnly && Playtest?.WallVisible(cell)!=true)continue;
            var bounds = Bounds(cell);
            if(Playtest!=null && map.Arena!=null){
                var dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
                double Edge(double p)=>Math.Round(p*dpi)/dpi;
                bounds=new Rect(new Point(Edge(bounds.X),Edge(bounds.Y)),new Point(Edge(bounds.Right),Edge(bounds.Bottom)));
            }
            var blocked = false;
            foreach (var (layer, aboveWalls) in DrawOrder)
            {
                if (wallOnly && layer!=DungeonLayer.Walls)continue;
                var tile = TerrainPreview is { } stroke && stroke.Layer == layer && stroke.Pending.TryGetValue(cell,out var pending)
                    ? pending : (Construction?.Draft ?? map).GetTile(cell, layer);
                if (tile is null ||
                    (layer == DungeonLayer.Shadows && tile.ShadowOverWalls != aboveWalls))
                    continue;
                if (tile.AssetId is { } id && Artwork?.Invoke(id, tile.Animation?.At(AnimationMilliseconds, tile.Index) ?? tile.Index) is { } image)
                    drawing.DrawImage(image, bounds);
                else if (layer != DungeonLayer.Shadows)
                    drawing.DrawRectangle(layer switch { DungeonLayer.Floor => Floor, DungeonLayer.Walls => Wall, _ => Prop }, null, bounds);
                blocked |= tile.BlocksMovement;
            }
            if (Playtest==null && Construction==null && Connectivity is {} routes)
            {
                var tint=routes.Open.Contains(cell) ? RouteOpen : routes.Locked.Contains(cell) ? RouteLocked :
                    routes.Isolated.Contains(cell) ? RouteLost : null;
                if (tint!=null) drawing.DrawRectangle(tint,null,bounds);
            }
            if (ShowCollision && blocked)
                drawing.DrawRectangle(Block, null, bounds);
            if (size >= 9 && Playtest==null)
                drawing.DrawRectangle(null, Grid, bounds);
        }

        Playtest?.Fog.Draw(drawing, origin, size, ActualWidth, ActualHeight);
        if(Playtest==null)foreach(var page in map.Stories??[]){
            if(page.Trigger!="area")continue;
            var first=Bounds(new(page.X,page.Y));
            var frame=new Rect(first.X,first.Y,size*page.Width,size*page.Height);
            drawing.DrawRectangle(new SolidColorBrush(Color.FromArgb(34,254,189,82)),new Pen(Brushes.Goldenrod,2),frame);
            Mark(drawing,new(page.X+page.Width/2,page.Y+page.Height/2),"Page "+page.Order,Brushes.DarkGoldenrod);
        }
        if(Playtest==null)foreach(var poi in map.WorldEvents??[]){
            var first=Bounds(new(poi.X,poi.Y));
            var frame=new Rect(first.X,first.Y,size*poi.Width,size*poi.Height);
            var color=poi.Enabled?Colors.DarkTurquoise:Colors.Gray;
            drawing.DrawRectangle(new SolidColorBrush(Color.FromArgb(52,color.R,color.G,color.B)),new Pen(new SolidColorBrush(color),2),frame);
            Mark(drawing,new(poi.X+poi.Width/2,poi.Y+poi.Height/2),poi.Name,Brushes.DarkCyan);
        }
        if(map.ProjectSite is {} site)ProjectDesigner.Draw(drawing,Bounds(new(site.X,site.Y)),site,ProjectPreview);
        if (map.Entrance is { } entrance && Playtest?.Visible(entrance)!=false)
            {
            Mark(drawing, entrance, "IN", Accent);
            if(map.Enabled()&&Playtest==null)foreach(var delta in Exploration.Cross.Skip(1))
                drawing.DrawRectangle(null,new Pen(map.IsWalkable(entrance.Offset(delta))?Accent:Closed,2),Bounds(entrance.Offset(delta)));
        }
        if (map.Exit is { } exit && Playtest?.Visible(exit)!=false)
            Mark(drawing, exit, "OUT", Closed);

        foreach (var obj in Scatter is { } scatter ? map.Objects.Concat(scatter.Props) : map.Objects)
        {
            var state = Playtest?.Objects.GetValueOrDefault(obj.Id) ?? (InteractivePreview?.Prop == obj ? InteractivePreview : null);
            if (state?.Defeated == true || Playtest?.Visible(obj)==false)
                continue;
            var cell = state?.Cell ?? obj.Cell;
            var open = state?.Open ?? obj.StartsOpen;
            var position = state?.PositionAt(AnimationMilliseconds) ?? (X: (double)cell.X, Y: (double)cell.Y);
            var bounds = new Rect(origin.X + position.X * size,
                origin.Y + (position.Y + (double)obj.VerticalOffsetTiles) * size, size, size);
            var blocking = state?.IsBlockingAt(AnimationMilliseconds) ?? (obj.BlocksMovement && (!obj.OpensCollision || !open));
            if(obj.ArenaRole is "spawnA" or "spawnB" or "pile"){
                var center=Center(bounds);
                if(obj.ArenaRole=="pile"){
                    foreach(var (dx,dy) in new[]{(-.18,.10),(.18,.10),(0d,-.17)})
                        drawing.DrawEllipse(Brushes.White,new Pen(Brushes.SteelBlue,.055*size),new(center.X+dx*size,center.Y+dy*size),size*.19,size*.19);
                }else if(Playtest==null)
                    Mark(drawing,cell,obj.ArenaRole=="spawnA"?"A":"B",obj.ArenaRole=="spawnA"?Brushes.DeepSkyBlue:Brushes.Salmon);
                if(ReferenceEquals(obj,SelectedObject))drawing.DrawRectangle(null,Selected,bounds);
                continue;
            }
            var ink = obj.Kind == DungeonObjectKind.Enemy
                ? ((state?.Disposition ?? obj.StartsAs) == DungeonDisposition.Hostile ? Enemy : Accent)
                : obj.Kind == DungeonObjectKind.Gate && open ? Open : Closed;
            if(obj.Kind is DungeonObjectKind.Gate or DungeonObjectKind.Chest && string.IsNullOrEmpty(obj.AssetId) &&
                obj.InteractionVisual is not {Transition:DungeonTransition.Frames} && obj.InteractionVisual?.OpenAssetId==null)
            {
                var amount=state?.Openness(AnimationMilliseconds)??(open?1:0);
                var index=obj.Kind==DungeonObjectKind.Chest?5:DungeonGateArt.Style(obj.Passage?.Style);
                var fit=map.StoneFit(obj);
                var leaf=bounds;
                leaf.Offset(0,fit.Row*size);
                DungeonGateArt.Paint(drawing,leaf,index,map.Facing(obj),(int)(obj.InteractionVisual?.Transition??DungeonTransition.Instant),amount,fit.Facing);
                if(ShowCollision&&blocking)drawing.DrawRectangle(Block,null,bounds);
                continue;
            }
            if (obj.Kind==DungeonObjectKind.Rescue && obj.InteractionVisual?.Transition==DungeonTransition.Fade)
            {
                var opacity=1-(state?.Openness(AnimationMilliseconds) ?? (open?1:0));
                if (opacity>0)
                {
                    drawing.PushOpacity(opacity);
                    var display=size*Math.Clamp((double)obj.Scale,.1,10);
                    var rect=new Rect(bounds.X+(size-display)/2,bounds.Bottom-display,display,display);
                    if (obj.AssetId is {} sheetId)
                    {
                        if(obj.SpriteTiles is {Length:>0} parts)
                        {
                            foreach(var part in parts)
                            {
                                var dest=rect;
                                dest.Offset(part.Offset.X*display,part.Offset.Y*display);
                                if(Artwork?.Invoke(sheetId,part.Animation?.At(AnimationMilliseconds,part.Index)??part.Index) is {} artTile)
                                    drawing.DrawImage(artTile,dest);
                            }
                        }
                        else if(Artwork?.Invoke(sheetId,obj.Animation?.At(AnimationMilliseconds,obj.SpriteIndex)??obj.SpriteIndex) is {} tileArt)
                            drawing.DrawImage(tileArt,rect);
                    }
                    else if(ActorImage?.Invoke(obj) is {} picture) drawing.DrawImage(picture,rect);
                    else Mark(drawing,cell,obj.Passage?.Style=="Pickup"?"Item":"SOS",ink);
                    drawing.Pop();
                }
                if (ShowCollision && blocking) drawing.DrawRectangle(Block,null,bounds);
                continue;
            }
            if (obj.InteractionVisual is { } visual && DrawInteractiveArt(drawing, obj, visual, bounds,
                    state?.Openness(AnimationMilliseconds) ?? (open ? 1 : 0)))
            {
                if (ShowCollision && blocking)
                    foreach (var occupied in obj.Footprint(cell))
                        drawing.DrawRectangle(Block, null, Bounds(occupied));
                continue;
            }
            if (obj.Kind == DungeonObjectKind.Gate)
                drawing.DrawRectangle(ink, null, bounds);
            if (obj.AssetId is { } sheet && obj.SpriteTiles is { Length: > 0 } tiles)
            {
                var display = size * Math.Clamp((double)obj.Scale, .1, 10);
                foreach (var tile in tiles)
                {
                    var area = new Rect(bounds.X + tile.Offset.X * display, bounds.Y + tile.Offset.Y * display, display, display);
                    if (Artwork?.Invoke(sheet, tile.Animation?.At(AnimationMilliseconds, tile.Index) ?? tile.Index) is { } image)
                        drawing.DrawImage(image, area);
                    var occupied = Bounds(new(cell.X + tile.Offset.X, cell.Y + tile.Offset.Y));
                    if (ShowCollision && blocking)
                        drawing.DrawRectangle(Block, null, occupied);
                    if (ReferenceEquals(obj, SelectedObject) && Playtest is null)
                        drawing.DrawRectangle(null, Selected, occupied);
                }
                if(obj.ArenaRole is "blue" or "red" or "clock" or "blueName" or "redName" or "blueScore" or "redScore"){
                    int seconds=map.Arena?.Seconds??0;
                    var (label,value,color)=obj.ArenaRole switch {
                        "blue" or "blueName" or "blueScore"=>(map.Arena?.Team1??"Frostfangs","0",Brushes.DarkBlue),
                        "red" or "redName" or "redScore"=>(map.Arena?.Team2??"Emberbells","0",Brushes.DarkRed),
                        _=>("TIME",$"{seconds/60}:{seconds%60:00}",Brushes.Black)};
                    void Line(string s,double dy,double scale){
                        var text=new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                            new Typeface("Segoe UI Bold"),size*scale,color,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                        var path=text.BuildGeometry(new Point(bounds.X+size-text.Width/2,bounds.Y+dy*size-text.Baseline));
                        drawing.DrawGeometry(Brushes.White,new Pen(Brushes.White,size*.055),path);
                        drawing.DrawGeometry(color,null,path);
                    }
                    if(obj.ArenaRole.EndsWith("Name"))Line(label,.62,.245);
                    else if(obj.ArenaRole.EndsWith("Score"))Line(value,.70,.44);
                    else {Line(label,.43,.245);Line(value,.89,.44);}
                }
                continue;
            }
            var sprite = DungeonHarvestArt.Icon(obj) ?? (obj.AssetId is { } art
                ? Artwork?.Invoke(art, obj.Animation?.At(AnimationMilliseconds, obj.SpriteIndex) ?? obj.SpriteIndex)
                : ActorImage?.Invoke(obj));
            if (sprite is not null)
            {
                var display = size * Math.Clamp((double)obj.Scale, .1, 10);
                drawing.DrawImage(sprite, new Rect(bounds.X + (size - display) / 2, bounds.Bottom - display, display, display));
            }
            else
            {
                var name = obj.Kind switch
                {
                    DungeonObjectKind.Enemy => "E", DungeonObjectKind.Npc => "N", DungeonObjectKind.Quest => "?",
                    DungeonObjectKind.Chest=>"Chest", DungeonObjectKind.Harvest=>"Node", DungeonObjectKind.Rescue=>obj.Passage?.Style=="Pickup"?"Item":"SOS", DungeonObjectKind.Switch => "S", DungeonObjectKind.Gate => "G", DungeonObjectKind.Teleport=>"T", DungeonObjectKind.Landing=>"L", DungeonObjectKind.Checkpoint => "C", _ => "P"
                };
                Mark(drawing, cell, name, ink);
            }
            if (ShowCollision && blocking)
                drawing.DrawRectangle(Block, null, Bounds(cell));
            if (ReferenceEquals(obj, SelectedObject) && obj.Kind == DungeonObjectKind.Enemy &&
                (state?.Disposition ?? obj.StartsAs) == DungeonDisposition.Hostile &&
                !map.Encounters.Any(entry => entry.Id == obj.EncounterId && entry.Start == DungeonEncounterStart.RuleOnly) &&
                map.MetersPerTile > 0 && obj.AggroMeters > 0)
            {
                var radius = Math.Min((double)(obj.AggroMeters / map.MetersPerTile), 10000) * size;
                drawing.DrawEllipse(null, Aggro, Center(bounds), radius, radius);
            }
        }
        if (Playtest is { } test)
        {
            var center = Center(Bounds(test.Player));
            drawing.DrawEllipse(Accent, Selected, center, size * .26, size * .26);
        }
        else
        {
            foreach (var enemy in map.Objects.Where(obj => HighlightedEnemies.Contains(obj.Id)))
                drawing.DrawRectangle(null, EncounterOutline, Bounds(enemy.Cell));
            if (Connectivity!=null && Construction==null)
                foreach (var door in Connectivity.Blocked)
                    drawing.DrawEllipse(DoorWarning,Selected,Center(Bounds(door)),size*.32,size*.32);
            if (StitchFirst is {} a && StitchSecond is {} b)
            {
                drawing.DrawRectangle(null,Selected,AreaBounds(a));
                drawing.DrawRectangle(null,EncounterOutline,AreaBounds(b));
                if (Construction?.Passage is {} route)
                    foreach(var p in route) drawing.DrawRectangle(RouteOpen,null,Bounds(p));
                if (StitchFrom is {} start) Mark(drawing,start,"A",Accent);
                if (StitchTo is {} end) Mark(drawing,end,"B",Closed);
            }
            if (ShownRoom is { } room)
                drawing.DrawRectangle(null, EncounterOutline, AreaBounds(room));
            if (PreviewArea is { } area)
                drawing.DrawRectangle(AreaPreview, Selected, AreaBounds(DungeonArea.Between(area.Start, area.End)));
            else if (SelectionArea is { } selection)
                drawing.DrawRectangle(AreaPreview, Selected, AreaBounds(selection));
            else if (Selection is { } at)
                drawing.DrawRectangle(null, Selected, Bounds(at));
            if(Playtest==null && SelectedObject is {Kind:DungeonObjectKind.Npc or DungeonObjectKind.Enemy} member &&
                PatrolPlan.Leader(map,member) is {Patrol:{} patrolPlan} walker){
                var points=PatrolPreview;
                var color=points.Length>0?Brushes.SpringGreen:Brushes.OrangeRed;
                var routePen=new Pen(color,2.5);
                for(int i=0;i<points.Length-(map.Escort==walker?1:0);i++){
                    var startPin=Center(Bounds(points[i]));var endPin=Center(Bounds(points[(i+1)%points.Length]));
                    drawing.DrawLine(new Pen(Brushes.Black,4),startPin,endPin);
                    drawing.DrawLine(routePen,startPin,endPin);
                }
                int number=1;
                foreach(var pinCell in patrolPlan.Points.Prepend(walker.Cell)){
                    var atPin=Center(Bounds(pinCell));
                    var wait=patrolPlan.Waits?.GetValueOrDefault(number-1);
                    if(wait?.Tile is {} spot){
                        var highlight=new Pen(Brushes.Gold,2){DashStyle=DashStyles.Dash};
                        drawing.DrawLine(highlight,atPin,Center(Bounds(spot)));
                        drawing.DrawRectangle(null,new Pen(Brushes.Gold,3),Bounds(spot));
                    }
                    drawing.DrawEllipse(Brushes.MidnightBlue,wait==null?routePen:new Pen(Brushes.Gold,3),atPin,10,10);
                    var digit=new FormattedText((number++).ToString(),CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                        new Typeface("Segoe UI Bold"),11,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    drawing.DrawText(digit,new Point(atPin.X-digit.Width/2,atPin.Y-digit.Height/2));
                }
            }
            if(TravelPreview is {} travel&&Selection is {} pin){
                foreach(var tile in MapTravel.Arrival(map,pin)){
                    bool conflict=MapTravel.Obstacle(map,tile,travel.Marker)!=null;
                    var tone=conflict?Brushes.OrangeRed:Brushes.SpringGreen;
                    var rect=Bounds(tile);
                    drawing.DrawRectangle(conflict?TravelBlocked:TravelClear,new Pen(tone,1.5),rect);
                    if(conflict){
                        var pen=new Pen(Brushes.DarkRed,2);
                        drawing.DrawLine(pen,rect.TopLeft,rect.BottomRight);
                        drawing.DrawLine(pen,rect.TopRight,rect.BottomLeft);
                    }
                }
                var radius=Math.Max(9,size*.75);
                var centre=Center(Bounds(pin));
                drawing.DrawEllipse(null,new Pen(Brushes.Black,5),centre,radius,radius);
                drawing.DrawEllipse(null,new Pen(travel.Valid?Brushes.SpringGreen:Brushes.OrangeRed,3),centre,radius,radius);
            }
            if (TerrainOutline is { } footprint)
                drawing.DrawRectangle(null, EncounterOutline, AreaBounds(footprint));
        }
    }

    static readonly Brush TravelBlocked=ColorBrush("#BFFF826B"), TravelClear=ColorBrush("#6634EBA0");
    private Rect AreaBounds(DungeonArea area) => Rect.Union(Bounds(area.Start), Bounds(area.End));

    private bool DrawInteractiveArt(DrawingContext drawing, DungeonObject obj, DungeonInteractionVisual visual, Rect bounds, double amountOpen)
    {
        if (amountOpen <= 0)
            return false;
        var display = size * Math.Clamp((double)obj.Scale, .1, 10);
        var spriteBounds = new Rect(bounds.X + (size - display) / 2, bounds.Bottom - display, display, display);
        var openArt = visual.OpenAssetId is { } openId ? Artwork?.Invoke(openId, visual.OpenSpriteIndex) : null;
        if (amountOpen >= 1 && visual.HideWhenOpen)
            return true;

        if (visual.Transition == DungeonTransition.Frames && visual.FrameAssetId is { } sequence && visual.Frames.Length > 0 &&
            (amountOpen < 1 || openArt is null))
        {
            var index = Math.Min((int)(amountOpen * visual.Frames.Length), visual.Frames.Length - 1);
            if (Artwork?.Invoke(sequence, visual.Frames[index]) is { } frame)
            {
                drawing.DrawImage(frame, spriteBounds);
                return true;
            }
        }

        var direction = visual.Transition switch
        {
            DungeonTransition.SlideUp => new Vector(0, -1),
            DungeonTransition.SlideDown => new Vector(0, 1),
            DungeonTransition.SlideLeft => new Vector(-1, 0),
            DungeonTransition.SlideRight => new Vector(1, 0),
            _ => default
        };
        if (openArt is not null)
            drawing.DrawImage(openArt, spriteBounds);
        if ((obj.Display != null ? ActorImage?.Invoke(obj) : DungeonHarvestArt.Icon(obj)) is { } marker)
        {
            if (direction == default && openArt is not null) return true;
            drawing.PushClip(new RectangleGeometry(spriteBounds));
            spriteBounds.Offset(direction * (display * amountOpen));
            drawing.DrawImage(marker, spriteBounds);
            drawing.Pop();
            return true;
        }
        if (direction == default || obj.AssetId is not { } closedId)
            return openArt is not null;

        if (obj.SpriteTiles is { Length: > 0 } pieces)
        {
            var left = pieces.Min(tile => tile.Offset.X);
            var top = pieces.Min(tile => tile.Offset.Y);
            var width = (pieces.Max(tile => tile.Offset.X) - left + 1) * display;
            var height = (pieces.Max(tile => tile.Offset.Y) - top + 1) * display;
            var slide = new Vector(direction.X * width * amountOpen, direction.Y * height * amountOpen);
            drawing.PushClip(new RectangleGeometry(new Rect(bounds.X + left * display, bounds.Y + top * display, width, height)));
            foreach (var piece in pieces)
                if (Artwork?.Invoke(closedId, piece.Animation?.At(AnimationMilliseconds, piece.Index) ?? piece.Index) is { } image)
                    drawing.DrawImage(image, new Rect(bounds.X + piece.Offset.X * display + slide.X,
                        bounds.Y + piece.Offset.Y * display + slide.Y, display, display));
            drawing.Pop();
            return true;
        }

        if (Artwork?.Invoke(closedId, obj.Animation?.At(AnimationMilliseconds, obj.SpriteIndex) ?? obj.SpriteIndex) is not { } closedArt)
            return openArt is not null;
        drawing.PushClip(new RectangleGeometry(spriteBounds));
        spriteBounds.Offset(direction * (display * amountOpen));
        drawing.DrawImage(closedArt, spriteBounds);
        drawing.Pop();
        return true;
    }

    private Rect Bounds(DungeonCell cell) => new(origin.X + cell.X * size, origin.Y + cell.Y * size, size, size);
    private static Point Center(Rect rect) => new(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);

    private void Mark(DrawingContext drawing, DungeonCell cell, string label, Brush brush)
    {
        var center = Center(Bounds(cell));
        drawing.DrawEllipse(brush, null, center, size * .32, size * .32);
        if (size < 15)
            return;
        var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI Semibold"), Math.Clamp(size * .32, 7, 14), Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        drawing.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
    }

    private void Send(Point point, bool force)
    {
        var cell = new DungeonCell((int)Math.Floor((point.X - origin.X) / size),
            (int)Math.Floor((point.Y - origin.Y) / size));
        if (Dungeon?.Contains(cell) != true || (!force && last == cell))
            return;
        last = cell;
        PressCell?.Invoke(cell, force);
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        if (e.ChangedButton == MouseButton.Right && !painting && Playtest == null && size > 0)
        {
            var point = e.GetPosition(this);
            var cell = new DungeonCell((int)Math.Floor((point.X-origin.X)/size),(int)Math.Floor((point.Y-origin.Y)/size));
            if (Dungeon?.Contains(cell) == true) SampleCell?.Invoke(cell);
            e.Handled = true;
            return;
        }
        if (e.ChangedButton == MouseButton.Middle)
            pan = e.GetPosition(this);
        else if (e.ChangedButton == MouseButton.Left)
        {
            painting = true;
            BeginStroke?.Invoke();
            Send(e.GetPosition(this), true);
        }
        else
            return;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var point = e.GetPosition(this);
        if (pan is { } previous)
        {
            origin += point - previous;
            pan = point;
            InvalidateVisual();
        }
        else if (painting && Playtest is null)
            Send(point, false);
        else if (Playtest is null && HoverCell is { } hover)
            hover(new((int)Math.Floor((point.X - origin.X) / size), (int)Math.Floor((point.Y - origin.Y) / size)));
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle)
            pan = null;
        if (e.ChangedButton == MouseButton.Left && painting)
        {
            painting = false;
            if (Playtest is null)
                Send(e.GetPosition(this), false);
            FinishStroke?.Invoke(true);
        }
        if (pan is null && !painting)
            ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        pan = null;
        painting = false;
        FinishStroke?.Invoke(false);
        base.OnLostMouseCapture(e);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        ZoomAt(e.GetPosition(this), e.Delta / 120.0);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Add or Key.OemPlus or Key.Subtract or Key.OemMinus)
        {
            Zoom(e.Key is Key.Add or Key.OemPlus ? 1 : -1);
            e.Handled = true;
            return;
        }
        if (Playtest is null)
            return;
        var step = e.Key switch
        {
            Key.Up or Key.W => new DungeonCell(0, -1), Key.Down or Key.S => new DungeonCell(0, 1),
            Key.Left or Key.A => new DungeonCell(-1, 0), Key.Right or Key.D => new DungeonCell(1, 0), _ => default
        };
        if (step == default)
            return;
        Walk?.Invoke(step);
        e.Handled = true;
    }
}
