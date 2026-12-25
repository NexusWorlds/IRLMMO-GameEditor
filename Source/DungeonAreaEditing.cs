namespace IRLMMO.GameEditor;

internal sealed class DungeonAreaContent(DungeonArea area, DungeonTile[] tiles, DungeonObject[] objects,
    DungeonEncounter[] encounters, DungeonRule[] rules, DungeonRoom[] rooms, IReadOnlySet<string> groups)
{
    internal DungeonArea Area { get; } = area;
    private bool ContainsSite(IRLMMO.Activities.ProjectSite site)=>Area.Contains(new(site.X,site.Y))&&Area.Contains(new(site.X+site.Width-1,site.Y+site.Height-1));
    internal IEnumerable<DungeonTile> SmartWalls => tiles.Where(tile => tile.WallFamily is not null);

    internal static DungeonAreaContent? Capture(DungeonDefinition dungeon, DungeonArea area, out string error)
    {
        error = "";
        var touched = dungeon.Objects.Where(obj => obj.Footprint(obj.Cell).Any(area.Contains)).ToArray();
        if (touched.Any(obj => obj.Footprint(obj.Cell).Any(cell => !area.Contains(cell))))
        {
            error = "Expand the rectangle to include the whole footprint of each selected object.";
            return null;
        }
        if (dungeon.IndexedTiles.Any(tile => tile.WallFaceOf is { } anchor && area.Contains(tile.Cell) != area.Contains(anchor)))
        {
            error = "Expand the rectangle to include both parts of each selected smart wall.";
            return null;
        }

        var selectedTiles = dungeon.IndexedTiles.Where(tile => area.Contains(tile.Cell)).Select(tile => CopyTile(tile, default)).ToArray();
        var selectedObjects = touched.Select(obj => obj.CopyPlacement(obj.Id, obj.Cell, obj.EncounterId, obj.Group)).ToArray();
        var objectIds = touched.Select(obj => obj.Id).ToHashSet(StringComparer.Ordinal);
        var completeEncounters = dungeon.Encounters.Where(encounter => touched.Any(obj => obj.EncounterId == encounter.Id) &&
            dungeon.Objects.All(obj => obj.EncounterId != encounter.Id || objectIds.Contains(obj.Id))).ToArray();
        var encounterIds = completeEncounters.Select(encounter => encounter.Id).ToHashSet(StringComparer.Ordinal);
        var completeGroups = dungeon.Objects.Where(obj => obj.Kind == DungeonObjectKind.Enemy && obj.Group.Length > 0)
            .GroupBy(obj => obj.Group, StringComparer.Ordinal).Where(group => group.All(obj => objectIds.Contains(obj.Id)))
            .Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        var internalRules = dungeon.Rules.Where(rule =>
        {
            var source = rule.Trigger switch
            {
                DungeonTrigger.EncounterDefeated => encounterIds.Contains(rule.SourceId),
                DungeonTrigger.GroupDefeated => completeGroups.Contains(rule.Group),
                _ => objectIds.Contains(rule.SourceId)
            };
            var target = rule.Action == DungeonAction.StartEncounter ? encounterIds.Contains(rule.TargetId) : objectIds.Contains(rule.TargetId);
            return source && target && (rule.RequiredSwitchId is not { Length: > 0 } prerequisite || objectIds.Contains(prerequisite)) &&
                (rule.Action != DungeonAction.Move || area.Contains(rule.Destination));
        }).Select(rule => CopyRule(rule, rule.Id, rule.SourceId, rule.TargetId, rule.RequiredSwitchId, rule.Group, default)).ToArray();
        var selectedRooms = dungeon.Rooms.Where(room => area.Contains(room.Area.Start) && area.Contains(room.Area.End)).ToArray();
        return new(area, selectedTiles, selectedObjects, completeEncounters.Select(encounter => new DungeonEncounter
            { Id = encounter.Id, Name = encounter.Name, Start = encounter.Start, RespawnSeconds = encounter.RespawnSeconds,
          AfterEncounter=encounter.AfterEncounter,AfterSwitch=encounter.AfterSwitch,Pattern=encounter.Pattern,Required=encounter.Required,Victory=encounter.Victory }).ToArray(), internalRules, selectedRooms, completeGroups);
    }

    internal string? CheckDestination(DungeonDefinition dungeon, DungeonCell destination, bool moving, out int overwrittenTiles)
    {
        overwrittenTiles = 0;
        if(!dungeon.CombatTools&&objects.Any(o=>o.Kind==DungeonObjectKind.Enemy))return "Enable combat before placing enemies.";
        if(dungeon.Arena==null&&objects.Any(o=>o.ArenaRole!=null))return "Use arena props only in arenas.";
        var delta = Delta(destination);
        var areaAtDestination = Area.Offset(delta);
        if (!dungeon.Contains(areaAtDestination.Start) || !dungeon.Contains(areaAtDestination.End))
            return "The entire rectangle must fit inside the map.";
        if (moving && delta == default)
            return "Choose a different top-left tile.";

        if(dungeon.ProjectSite is {} site){
            var reserve=new DungeonArea(new(site.X,site.Y),new(site.X+site.Width-1,site.Y+site.Height-1));
            bool Touches(DungeonArea a)=>a.Start.X<=reserve.End.X&&a.End.X>=reserve.Start.X&&a.Start.Y<=reserve.End.Y&&a.End.Y>=reserve.Start.Y;
            if(moving&&Touches(Area)&&!ContainsSite(site))return "Select the full project marker before moving its tiles.";
            if((!moving||!ContainsSite(site))&&Touches(areaAtDestination))return "Keep the community project clear of pasted tiles.";
            if(moving&&ContainsSite(site)&&dungeon.Objects.Any(o=>!Area.Contains(o.Cell)&&o.Footprint(o.Cell).Any(reserve.Offset(delta).Contains)))
                return "The new project area overlaps another object.";
        }
        var incoming = objects.SelectMany(obj => obj.Footprint(obj.Cell.Offset(delta))).ToHashSet();
        var movingIds = moving ? objects.Select(obj => obj.Id).ToHashSet(StringComparer.Ordinal) : [];
        var overlap = dungeon.Objects.FirstOrDefault(obj => !movingIds.Contains(obj.Id) && obj.Footprint(obj.Cell).Any(incoming.Contains));
        if (overlap is not null)
            return $"'{overlap.Name}' already occupies a target tile. Choose another destination.";

        foreach (var tile in tiles)
        {
            var next = tile.Cell.Offset(delta);
            if (dungeon.GetTile(next, tile.Layer) is not null && (!moving || !Area.Contains(next)))
                overwrittenTiles++;
        }
        return null;
    }

    internal DungeonArea Move(DungeonDefinition dungeon, DungeonCell destination)
    {
        var delta = Delta(destination);
        dungeon.ReplaceTiles(tiles.Select(tile => (tile.Cell, tile.Layer)), tiles.Select(tile => CopyTile(tile, delta)).ToArray());
        var movingIds = objects.Select(obj => obj.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var obj in dungeon.Objects.Where(obj => movingIds.Contains(obj.Id)))
        {
            obj.Cell = obj.Cell.Offset(delta);
            obj.Patrol=obj.Patrol?.Shift(delta.X,delta.Y);
        }
        if(dungeon.Stories!=null)dungeon.Stories=dungeon.Stories.Select(p=>p.Trigger=="area"&&
            Area.Contains(new(p.X,p.Y))&&Area.Contains(new(p.X+p.Width-1,p.Y+p.Height-1))
            ? p with{X=p.X+delta.X,Y=p.Y+delta.Y}:p).ToArray();
        if(dungeon.ProjectSite is {} marker&&ContainsSite(marker)){
            marker.X+=delta.X;marker.Y+=delta.Y;
        }
        foreach (var rule in dungeon.Rules.Where(rule => rule.Action == DungeonAction.Move && Area.Contains(rule.Destination)))
            rule.Destination = rule.Destination.Offset(delta);
        var roomIds = rooms.Select(room => room.Id).ToHashSet(StringComparer.Ordinal);
        for (var index = 0; index < dungeon.Rooms.Count; index++)
            if (roomIds.Contains(dungeon.Rooms[index].Id))
                dungeon.Rooms[index] = dungeon.Rooms[index] with { Area = dungeon.Rooms[index].Area.Offset(delta) };
        if (dungeon.Entrance is { } entrance && Area.Contains(entrance))
            dungeon.Entrance = entrance.Offset(delta);
        if (dungeon.Exit is { } exit && Area.Contains(exit))
            dungeon.Exit = exit.Offset(delta);
        return Area.Offset(delta);
    }

    internal DungeonArea Paste(DungeonDefinition dungeon, DungeonCell destination, Func<string> makeId, Action<Dictionary<string,string>>? remap=null)
    {
        var delta = Delta(destination);
        dungeon.ReplaceTiles([], tiles.Select(tile => CopyTile(tile, delta)).ToArray());
        var objectIds = objects.ToDictionary(obj => obj.Id, _ => makeId(), StringComparer.Ordinal);
        remap?.Invoke(objectIds);
        var encounterIds = encounters.ToDictionary(encounter => encounter.Id, _ => makeId(), StringComparer.Ordinal);
        var groupIds = groups.ToDictionary(group => group, group => $"{group} ({makeId()})", StringComparer.Ordinal);
        foreach (var encounter in encounters)
            dungeon.Encounters.Add(new DungeonEncounter { Id = encounterIds[encounter.Id], Name = encounter.Name, Start = encounter.Start, RespawnSeconds = encounter.RespawnSeconds,
                AfterEncounter=encounterIds.GetValueOrDefault(encounter.AfterEncounter??""),
                AfterSwitch=objectIds.GetValueOrDefault(encounter.AfterSwitch??""), Pattern=encounter.Pattern,Required=encounter.Required,Victory=encounter.Victory });
        foreach (var obj in objects)
            {
            dungeon.Objects.Add(obj.CopyPlacement(objectIds[obj.Id], obj.Cell.Offset(delta),
                obj.EncounterId is { } id ? encounterIds.GetValueOrDefault(id) : null, groupIds.GetValueOrDefault(obj.Group, "")));
            if(dungeon.Objects[^1].Patrol is {Waits:{} waits} patrol){
                string? Ref(string? id)=>id==null?null:objectIds.GetValueOrDefault(id,id);
                patrol.Waits=waits.ToDictionary(row=>row.Key,row=>row.Value with{
                    Switch=Ref(row.Value.Switch),Gate=Ref(row.Value.Gate),Enemy=Ref(row.Value.Enemy),
                    Encounter=row.Value.Encounter is {} fight?encounterIds.GetValueOrDefault(fight,fight):null});
            }
            if(dungeon.Objects[^1].Passage is {} p){
                p.Landing=objectIds.GetValueOrDefault(p.Landing,p.Landing);
                p.Switch=objectIds.GetValueOrDefault(p.Switch,p.Switch);
                p.Encounter=encounterIds.GetValueOrDefault(p.Encounter,p.Encounter);
            }
        }
        foreach (var rule in rules)
        {
            var source = rule.Trigger switch
            {
                DungeonTrigger.EncounterDefeated => encounterIds[rule.SourceId],
                DungeonTrigger.GroupDefeated => "",
                _ => objectIds[rule.SourceId]
            };
            var target = rule.Action == DungeonAction.StartEncounter ? encounterIds[rule.TargetId] : objectIds[rule.TargetId];
            dungeon.Rules.Add(CopyRule(rule, makeId(), source, target,
                rule.RequiredSwitchId is { Length: > 0 } requirement ? objectIds[requirement] : null,
                groupIds.GetValueOrDefault(rule.Group, ""), delta));
        }
        foreach (var room in rooms)
        {
            var name = dungeon.Rooms.Any(existing => existing.Name == room.Name) ? $"{room.Name} (copy)" : room.Name;
            dungeon.Rooms.Add(new DungeonRoom(makeId(), name, room.Area.Offset(delta)){Music=room.Music,NoFog=room.NoFog});
        }
        return Area.Offset(delta);
    }

    private DungeonCell Delta(DungeonCell destination) => new(destination.X - Area.Start.X, destination.Y - Area.Start.Y);

    private static DungeonTile CopyTile(DungeonTile tile, DungeonCell delta) => new()
    {
        Cell = tile.Cell.Offset(delta), Layer = tile.Layer, AssetId = tile.AssetId, Index = tile.Index,
        WallFamily = tile.WallFamily, WallFaceOf = tile.WallFaceOf?.Offset(delta),
        Animation = tile.Animation is { } animation ? animation with { Frames = [.. animation.Frames] } : null,
        CollisionOverride = tile.CollisionOverride, ImpassableTerrain = tile.ImpassableTerrain,
        WalkableSurface = tile.WalkableSurface, ShadowOverWalls = tile.ShadowOverWalls, GeneratedShadow = tile.GeneratedShadow
    };

    private static DungeonRule CopyRule(DungeonRule rule, string id, string source, string target, string? prerequisite, string group,
        DungeonCell delta) => new()
    {
        Id = id, Trigger = rule.Trigger, SourceId = source, DialogueScriptId = rule.DialogueScriptId, DialogueChoiceId = rule.DialogueChoiceId,
        Group = group, RequiredSwitchId = prerequisite, Action = rule.Action, TargetId = target,
        Destination = rule.Action == DungeonAction.Move ? rule.Destination.Offset(delta) : rule.Destination, Disposition = rule.Disposition
    };
}
