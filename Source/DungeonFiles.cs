using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

internal sealed partial class DungeonImages(string directory)
{
    private readonly Dictionary<string, string> libraryPaths = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BitmapSource> sheets = new(StringComparer.Ordinal);

    internal void RegisterLibrarySheet(DungeonAsset asset, string path) => libraryPaths[asset.Id] = path;
    private readonly Dictionary<(string, int), BitmapSource> tiles = new();

    internal DungeonAsset Import(string source, int width = 0, int height = 0)
    {
        var extension = Path.GetExtension(source).ToLowerInvariant();
        if (extension is not (".png" or ".jpg" or ".jpeg"))
            throw new InvalidDataException("Choose a PNG or JPEG image.");

        var bytes = File.ReadAllBytes(source);
        using var input = new MemoryStream(bytes, writable: false);
        BitmapSource image;
        try
        {
            image = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        }
        catch (Exception error) when (error is NotSupportedException or FormatException or InvalidOperationException)
        {
            throw new InvalidDataException("The selected image could not be decoded.", error);
        }
        if (image.PixelWidth <= 0 || image.PixelHeight <= 0)
            throw new InvalidDataException("The image has invalid dimensions.");

        width = width == 0 ? image.PixelWidth : width;
        height = height == 0 ? image.PixelHeight : height;
        if (width < 1 || height < 1 || image.PixelWidth % width != 0 || image.PixelHeight % height != 0)
            throw new InvalidDataException("Tile width and height must divide the sheet dimensions evenly.");

        if ((long)(image.PixelWidth / width) * (image.PixelHeight / height) > 4096)
            throw new InvalidDataException("A sheet can contain up to 4,096 frames. Check the tile dimensions or split the artwork.");

        return StoreSheet(image, bytes, Path.GetFileNameWithoutExtension(source), extension, width, height);
    }

    private DungeonAsset StoreSheet(BitmapSource image, byte[] bytes, string name, string extension, int width, int height)
    {
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var file = hash + extension;
        var id = $"{hash}_{width}x{height}";
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, file);
        if (!File.Exists(target))
            ContentFiles.WriteAtomic(target, temporary => File.WriteAllBytes(temporary, bytes));
        image.Freeze();
        sheets[id] = image;
        return new(id, name, file, width, height, image.PixelWidth / width, image.PixelHeight / height, hash);
    }

    internal string? PathFor(DungeonAsset asset)
    {
        if (string.IsNullOrWhiteSpace(asset.File) || asset.File != Path.GetFileName(asset.File))
            return null;
        var local = Path.Combine(directory, asset.File);
        return File.Exists(local) ? local : libraryPaths.GetValueOrDefault(asset.Id) ?? local;
    }

    internal BitmapSource? Tile(DungeonAsset? asset, int index)
    {
        if (asset is null || index < 0 || index >= asset.Count || asset.Columns < 1)
            return null;
        if (tiles.TryGetValue((asset.Id, index), out var cached))
            return cached;
        try
        {
            if (!sheets.TryGetValue(asset.Id, out var image))
            {
                if (PathFor(asset) is not { } path || !File.Exists(path))
                    return null;
                image = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                image.Freeze();
                sheets[asset.Id] = image;
            }

            var frame = new CroppedBitmap(image, new Int32Rect(index % asset.Columns * asset.TileWidth,
                index / asset.Columns * asset.TileHeight, asset.TileWidth, asset.TileHeight));
            frame.Freeze();
            tiles[(asset.Id, index)] = frame;
            return frame;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    internal static string? DefaultSheet()
    {
        const string suffix = @"2dhandpainted_dungeontileset\Assets\64x64\Dungeon@64x64.png";
        var roots = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "art"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "art")),
            @"D:\_Projects\IRLMMO\IRLMMO.GameEditor\art"
        };
        return roots.Select(root => Path.Combine(root, suffix)).FirstOrDefault(File.Exists);
    }
}

internal static partial class DungeonFiles
{
    internal static void ExportWalk(DungeonDefinition dungeon,DungeonObject leader,System.Text.Json.Nodes.JsonObject item)
    {
        if(leader.Patrol is {} patrol){
            var times=new List<int>();
            var stops=new Dictionary<int,int>();
            var steps=patrol.Path(dungeon,leader,out var problem,times,stops);
            if(problem!=null)throw new InvalidDataException(leader.Name+" - "+problem);
            item["walkPath"]=JsonSerializer.SerializeToNode(steps,Json);
            if(patrol.Waits is {Count:>0} waits){
                var expanded=waits.OrderBy(p=>p.Key).SelectMany(p=>{
                    int step=stops[p.Key];
                    int[] visits=dungeon.Escort!=leader&&!patrol.Loop&&p.Key>0&&p.Key<patrol.Points.Count?[step,steps.Length-step]:[step];
                    return visits.Select(index=>new{index,point=p.Key,wait=p.Value});
                }).OrderBy(p=>p.index).ToArray();
                item["walkStops"]=JsonSerializer.SerializeToNode(expanded,Json);
            }
            if(times.Any(ms=>ms!=1000))item["walkTimes"]=JsonSerializer.SerializeToNode(times,Json);
        }
    }
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    internal static List<string> Check(DungeonDefinition dungeon, DungeonProject project, ContentSnapshot content, DungeonImages images)
    {
        var issues = new List<string>();
        if(dungeon.Arena!=null){
            try{ DungeonFiles.CompileArena(dungeon,project); }
            catch(InvalidDataException error){issues.Add(error.Message);}
        }
        else if(dungeon.Objects.Any(o=>o.ArenaRole!=null))issues.Add("Use arena props on arena maps only.");
        if(!dungeon.CombatTools&&dungeon.HasCombat)issues.Add("Enable combat or remove enemies and encounters.");
        if(dungeon.Escort is {} escort&&StoryRoutes.Validate(dungeon,escort) is {} routeIssue)issues.Add(routeIssue);
        if(dungeon.Stories!=null)try{dungeon.ValidateStories();}catch(InvalidDataException ex){issues.Add(ex.Message);}
        if(dungeon.WorldEvents!=null)try{ZoneEventDesigner.Validate(dungeon,project);}catch(InvalidDataException ex){issues.Add(ex.Message);}
        if(dungeon.ProjectSite is {} site && ProjectDesigner.Error(dungeon,site) is {} errorSite)issues.Add(errorSite);
        issues.AddRange(MapTravel.Errors(dungeon,project));
        if(dungeon.Id=="frostlight_bellrunner")
            CheckVillageDaily(dungeon,content,issues);
        if(dungeon.FrostlightTokens<0||dungeon.FrostlightTokens!=0&&dungeon.Kind!=MapKind.Dungeon)
            issues.Add("Enter a non-negative Frostlight token reward on a dungeon.");
        if(dungeon.CombatLevel is <0 or >50 || (dungeon.CombatLevel!=0||!string.IsNullOrEmpty(dungeon.FirstClearItem))&&dungeon.Kind!=MapKind.Dungeon)
            issues.Add("Use combat sync (1–50) and first-clear rewards on dungeons only.");
        if(!string.IsNullOrEmpty(dungeon.FirstClearItem)&&!content.Items.Any(i=>i.Id==dungeon.FirstClearItem&&i.Category!="companions"))
            issues.Add("Choose an existing item. Use a pet cage or present for companions.");
        foreach(var battle in dungeon.Encounters){
            if(battle.Victory is not {} prize)continue;
            if(dungeon.Kind!=MapKind.Dungeon||prize.BaseXp is <0 or >1000000||
               prize.Tokens is <0 or >10000||prize.ChancePercent is <0 or >100||
               (prize.ItemId!=null)!=(prize.ChancePercent>0)||
               prize.ItemId!=null&&!content.Items.Any(i=>i.Id==prize.ItemId&&i.Category!="companions"&&i.Id!=dungeon.FirstClearItem))
                issues.Add(battle.Name+" needs valid personal victory rewards. Choose a repeatable item with a chance of 1 to 100 percent.");
        }
        foreach(var e in dungeon.Encounters.Where(e=>e.Victory!=null||e.AfterEncounter!=null||e.AfterSwitch!=null||e.Required||e.Pattern!=null)){
            if(dungeon.Kind!=MapKind.Dungeon||e.Start!=DungeonEncounterStart.AggroOrEngage)
                issues.Add(e.Name+" needs a dungeon with aggro or manual engagement.");
            if(dungeon.Objects.Any(o=>o.EncounterId==e.Id&&o.Kind==DungeonObjectKind.Enemy&&o.StartsAs!=DungeonDisposition.Hostile))
                issues.Add(e.Name+" needs hostile enemies.");
            if(e.Pattern!=null&&(e.Pattern is not ("barrage" or "repair" or "winter")||dungeon.Objects.Count(o=>o.EncounterId==e.Id)!=1))
                issues.Add(e.Name+" needs one enemy for its rotation.");
            if(e.AfterSwitch!=null&&!dungeon.Objects.Any(o=>o.Id==e.AfterSwitch&&o.Kind==DungeonObjectKind.Switch&&o.Interactable))
                issues.Add(e.Name+" needs an interactive switch.");
            var visited=new HashSet<string>{e.Id};
            var key=e.AfterEncounter;
            while(key!=null){
                if(!visited.Add(key)||dungeon.Encounters.FirstOrDefault(x=>x.Id==key) is not {} previous){
                    issues.Add(e.Name+" has a missing or circular wave prerequisite.");break;
                }
                key=previous.AfterEncounter;
            }
        }
        var encounterIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var encounter in dungeon.Encounters)
        {
            if (string.IsNullOrWhiteSpace(encounter.Id) || !encounterIds.Add(encounter.Id) ||
                string.IsNullOrWhiteSpace(encounter.Name) || !Enum.IsDefined(encounter.Start))
                issues.Add("Every encounter needs a unique ID, a name, and a valid start setting.");
            if (!dungeon.Objects.Any(obj => obj.Kind == DungeonObjectKind.Enemy && obj.EncounterId == encounter.Id))
                issues.Add($"{encounter.Name} needs at least one enemy placement.");
            if (encounter.Start == DungeonEncounterStart.RuleOnly && !dungeon.Rules.Any(rule =>
                    rule.Action == DungeonAction.StartEncounter && rule.TargetId == encounter.Id))
                issues.Add($"{encounter.Name} needs a rule that starts it.");
        }
        if (string.IsNullOrWhiteSpace(dungeon.Name))
            issues.Add("Give the map a name.");
        if (dungeon.Width is < 1 or > 1024 || dungeon.Height is < 1 or > 1024 || dungeon.MetersPerTile is < 0.1m or > 100m)
            issues.Add("Use dimensions from 1 to 1024 tiles and a tile size from 0.1 to 100 metres.");
        if (dungeon.MinimumRecommendedLevel < 1 || dungeon.MaximumRecommendedLevel < dungeon.MinimumRecommendedLevel ||
            dungeon.RecommendedPartySize < 1 || dungeon.TargetMinutes < 1 || dungeon.RewardGold < 0 || dungeon.RewardExperience < 0)
            issues.Add("Check the recommended level range, party size, duration and rewards.");
        issues.AddRange(DungeonQuestRules.Errors(content,project,dungeon));
        issues.AddRange(DungeonTreasure.Errors(dungeon,content));
        issues.AddRange(Exploration.Errors(dungeon,content));
        if (dungeon.PartyPolicy?.Error() is {} issue) issues.Add(issue);
        CheckMarker("Entrance", dungeon.Entrance);
        CheckMarker("Exit", dungeon.Exit);
        if (dungeon.Entrance.HasValue && dungeon.Entrance == dungeon.Exit)
            issues.Add("Place the exit on a different tile from the entrance.");

        var overlaysWithoutFloor = dungeon.Tiles.Count(tile => tile.Layer == DungeonLayer.FloorOverlay &&
            dungeon.GetTile(tile.Cell, DungeonLayer.Floor) is null);
        if (overlaysWithoutFloor > 0)
            issues.Add($"{overlaysWithoutFloor} floor overlay tiles need floor underneath.");

        var tilesOutside = dungeon.Tiles.Count(tile => !dungeon.Contains(tile.Cell));
        if (tilesOutside > 0)
            issues.Add($"{tilesOutside} painted tiles lie outside the map.");
        if (dungeon.IndexedTiles.Count != dungeon.Tiles.Count)
            issues.Add("More than one tile occupies the same cell and layer.");

        if (dungeon.Tiles.Any(tile => tile.Animation is not null && tile.AssetId is null) ||
            dungeon.Objects.Any(obj => (obj.Animation is not null || obj.SpriteTiles is { Length: > 0 }) && obj.AssetId is null))
            issues.Add("Every animation and assembled object needs an artwork sheet.");

        foreach (var id in UsedArt(dungeon))
        {
            var asset = project.Assets.FirstOrDefault(item => item.Id == id);
            if (asset is null || images.Tile(asset, 0) is null)
            {
                issues.Add($"Missing artwork {asset?.Name ?? id}.");
                continue;
            }
            if (dungeon.Tiles.Any(tile => tile.AssetId == id && (tile.Index < 0 || tile.Index >= asset.Count ||
                    tile.Animation?.IsValid(asset.Count) == false)) ||
                dungeon.Objects.Any(obj => obj.AssetId == id && (obj.SpriteIndex < 0 || obj.SpriteIndex >= asset.Count ||
                    obj.Animation?.IsValid(asset.Count) == false ||
                    obj.SpriteTiles?.Any(tile => tile.Index < 0 || tile.Index >= asset.Count ||
                        tile.Animation?.IsValid(asset.Count) == false) == true)) ||
                dungeon.Objects.Any(obj => obj.InteractionVisual is { } visual &&
                    ((visual.OpenAssetId == id && (visual.OpenSpriteIndex < 0 || visual.OpenSpriteIndex >= asset.Count)) ||
                     (visual.FrameAssetId == id && visual.Frames.Any(frame => frame < 0 || frame >= asset.Count)))))
                issues.Add($"A tile or object uses an invalid frame or animation in {asset.Name}.");
        }

        var objects = dungeon.Objects.GroupBy(item => item.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        if (objects.Count != dungeon.Objects.Count || objects.ContainsKey(""))
            issues.Add("One or more objects have duplicate or missing IDs.");
        if (dungeon.Rules.Select(rule => rule.Id).Distinct(StringComparer.Ordinal).Count() != dungeon.Rules.Count)
            issues.Add("Two or more rules have the same ID.");
        var voices=content.Npcs.Where(n=>n.LocalRemarks is {Length:>0}).Select(n=>n.Id).ToHashSet();
        if(dungeon.Objects.Count(o=>PatrolPlan.Leader(dungeon,o).Patrol!=null || o.Kind==DungeonObjectKind.Npc && o.ContentId!=null && voices.Contains(o.ContentId))>32)
            issues.Add("Use at most 32 moving or speaking actors on one map.");
        foreach (var obj in dungeon.Objects)
        {
            if (obj.FinderService is { } service)
            {
                if (dungeon.Zone == null || obj.Kind != DungeonObjectKind.Npc || !obj.Interactable ||
                    !content.Npcs.Any(n => n.Id == obj.ContentId && n.Enabled))
                    issues.Add(obj.Name+" needs an enabled, interactive NPC on an event or adventure map for Dungeon Finder.");
                if (!project.Dungeons.Any(m => m.Kind == MapKind.Dungeon && m.Id == service.DungeonId))
                    issues.Add(obj.Name+" needs a valid Dungeon Finder destination.");
                if (service.MinimumLevel is < 1 or > 50 || string.IsNullOrWhiteSpace(service.Title) || service.Title.Length > 60 ||
                    string.IsNullOrWhiteSpace(service.Introduction) || service.Introduction.Length > 600)
                    issues.Add(obj.Name+" needs a Dungeon Finder title, introduction and minimum level from 1 to 50.");
            }
            if(obj.Kind==DungeonObjectKind.Npc && content.Npcs.FirstOrDefault(n=>n.Id==obj.ContentId)?.SpeechIntervalSeconds is <5 or >600)
                issues.Add(obj.Name+" - enter 5 to 600 seconds between remarks.");
            if(obj.Kind==DungeonObjectKind.Npc && content.Npcs.FirstOrDefault(n=>n.Id==obj.ContentId)?.LocalRemarks is {} remarks &&
                (remarks.Length>64||remarks.Any(l=>string.IsNullOrWhiteSpace(l)||l.Length>160||l.Any(char.IsControl))))
                issues.Add(obj.Name+" - use up to 64 local lines of 160 printable characters each.");
            if(obj.Patrol is {} patrol){
                patrol.Path(dungeon,obj,out var problem);
                if(problem!=null)issues.Add(obj.Name+" - "+problem);
            }
            if (obj.Display is {} display && (obj.Kind != DungeonObjectKind.Rescue || obj.AssetId != null ||
                images.RescueSprite(display,content) == null))
                issues.Add($"{obj.Name} at {obj.Cell} needs a valid NPC or item picture. Check the Android art folder or choose new artwork.");
            if (obj.InteractionVisual?.Transition == DungeonTransition.Fade && obj.Kind != DungeonObjectKind.Rescue)
                issues.Add($"{obj.Name} uses Fade, which is only supported for Rescue and Quest item placements.");
            var footprint = obj.Footprint(obj.Cell).ToArray();
            if (obj.PlacementBlocker(dungeon, obj.Cell) is { } blocker)
                issues.Add($"{obj.Name} at tile {blocker.Cell}. {DescribeTileAccess(dungeon, blocker.Cell, blocker.Access)}");
            if (obj.SpriteTiles is { Length: > 0 } sprites && (footprint.Distinct().Count() != footprint.Length ||
                sprites.Any(tile => tile.Offset.X < 0 || tile.Offset.Y < 0 || tile.Offset.X >= dungeon.Width || tile.Offset.Y >= dungeon.Height)))
                issues.Add($"{obj.Name} has an invalid sprite footprint.");
            if (obj.BlocksMovement && (!obj.OpensCollision || !obj.StartsOpen) &&
                footprint.Any(cell => cell == dungeon.Entrance || cell == dungeon.Exit))
                issues.Add($"{obj.Name} blocks the entrance or exit.");
            if (obj.Scale is < 0.1m or > 10m)
                issues.Add($"{obj.Name} needs a visual scale between 0.1× and 10×.");
            if (obj.VerticalOffsetTiles is < -1m or > 1m)
                issues.Add($"{obj.Name} needs a vertical artwork offset from one tile up to one tile down.");
            if (obj.InteractionVisual is { } visual && (!obj.HasInteractiveStates || !Enum.IsDefined(visual.Transition) ||
                visual.PassableAtPercent is < 0 or > 100 || visual.DurationMilliseconds is < 0 or > 10000 ||
                (visual.Transition != DungeonTransition.Instant && visual.DurationMilliseconds < 16) ||
                (visual.Transition == DungeonTransition.Frames && (visual.FrameAssetId is null || visual.Frames.Length is < 2 or > 256))))
                issues.Add($"{obj.Name} has an invalid state transition. Check its duration, collision threshold and frame sequence.");
            if (obj.EncounterId is { } encounterId && (obj.Kind != DungeonObjectKind.Enemy || !encounterIds.Contains(encounterId)))
                issues.Add($"{obj.Name} refers to an invalid enemy encounter.");
            switch (obj.Kind)
            {
                case DungeonObjectKind.Enemy:
                    if (dungeon.Kind == MapKind.AdventureZone &&
                        (dungeon.Encounters.FirstOrDefault(e=>e.Id==obj.EncounterId)?.RespawnDelay ?? obj.RespawnDelay) is < 0 or > 86400)
                        issues.Add($"{obj.Name} needs a respawn delay from 0 to 86400 seconds.");
                    if (!content.Enemies.Any(enemy => enemy.Id == obj.ContentId))
                        issues.Add($"{obj.Name} refers to an enemy missing from the draft.");
                    if (string.IsNullOrWhiteSpace(obj.Name) || !Enum.IsDefined(obj.Difficulty) || (dungeon.Zone==null && obj.Level < 1) ||
                        obj.AggroMeters < 0 || obj.HealthMultiplier <= 0 || obj.AttackMultiplier < 0 ||
                        obj.ArmorMultiplier < 0 || obj.SpellPowerMultiplier < 0 || obj.MagicResistanceMultiplier < 0)
                        issues.Add($"{obj.Name} has invalid encounter settings.");
                    if (obj.DialogueNpcId is { } speaker && !content.Npcs.Any(npc => npc.Id == speaker))
                        issues.Add($"{obj.Name} refers to a dialogue NPC missing from the draft.");
                    break;
                case DungeonObjectKind.Npc when !content.Npcs.Any(npc => npc.Id == obj.ContentId):
                    issues.Add($"{obj.Name} refers to an NPC missing from the draft.");
                    break;
                case DungeonObjectKind.Quest when !content.Quests.Any(quest => quest.Id == obj.ContentId):
                    issues.Add($"{obj.Name} refers to a quest missing from the draft.");
                    break;
            }
        }

        foreach (var npc in PlacedLocalQuestGivers(dungeon, content))
        foreach (var link in npc.Quests)
        {
            if (!content.Quests.Any(quest => quest.Id == link.TargetId))
                issues.Add($"{npc.Name} refers to a quest missing from the draft ({link.TargetId}).");
        }

        foreach (var reward in dungeon.Rewards)
            if (reward.Quantity < 1 || !content.Items.Any(item => item.Id == reward.ItemId))
                issues.Add("Every reward needs a valid item and positive quantity.");

        foreach (var rule in dungeon.Rules)
        {
            var source = objects.GetValueOrDefault(rule.SourceId);
            var target = objects.GetValueOrDefault(rule.TargetId);
            var label = $"Rule {dungeon.Rules.IndexOf(rule) + 1}";
            var validTrigger = rule.Trigger switch
            {
                DungeonTrigger.Interact => source is not null && (source.Interactable || source.Kind is
                    DungeonObjectKind.Npc or DungeonObjectKind.Quest or DungeonObjectKind.Switch),
                DungeonTrigger.EnemyDefeated => source?.Kind == DungeonObjectKind.Enemy,
                DungeonTrigger.GroupDefeated => !string.IsNullOrWhiteSpace(rule.Group) &&
                    objects.Values.Any(obj => obj.Kind == DungeonObjectKind.Enemy && obj.Group == rule.Group),
                DungeonTrigger.EncounterDefeated => encounterIds.Contains(rule.SourceId),
                DungeonTrigger.DialogueChoice => source is not null && DungeonDialogue.ValidReply(content, source, rule),
                DungeonTrigger.WalkOn => source is not null,
                _ => false
            };
            var moveBlocker = rule.Action == DungeonAction.Move ? target?.PlacementBlocker(dungeon, rule.Destination) : null;
            var validAction = rule.Action switch
            {
                DungeonAction.Open or DungeonAction.Close or DungeonAction.Toggle => target?.HasInteractiveStates == true,
                DungeonAction.Move => target is not null && moveBlocker is null,
                DungeonAction.SetDisposition => target?.Kind == DungeonObjectKind.Enemy,
                DungeonAction.StartEncounter => encounterIds.Contains(rule.TargetId),
                _ => false
            };
            if (moveBlocker is { } destination)
                issues.Add($"{label} moves {target!.Name} onto tile {destination.Cell}. {DescribeTileAccess(dungeon, destination.Cell, destination.Access)}");
            if (!validTrigger || (!validAction && moveBlocker is null) || (rule.RequiredSwitchId is { Length: > 0 } condition &&
                objects.GetValueOrDefault(condition)?.Kind != DungeonObjectKind.Switch))
                issues.Add($"{label} needs a valid trigger, action, and condition.");
        }
        if(issues.Count==0 && (dungeon.UsesPrizes()||dungeon.Encounters.Any(e=>e.Required)) && dungeon.Entrance is {} start){
            var run=new DungeonPlaytest(dungeon,start){AssumeInventory=true};
            var path=run.AnalyzeProgression();
            if(!path.ExitReachable)issues.Add("Connect the entrance to the exit with walkable tiles, gates or linked portals.");
            issues.AddRange(path.Warnings.Where(w=>w.StartsWith("Unreachable marker")));
        }
        return issues;

        void CheckMarker(string name, DungeonCell? marker)
        {
            if (marker is not { } cell)
            {
                issues.Add($"Place the {name.ToLowerInvariant()} on a walkable floor tile.");
                return;
            }
            var access = dungeon.TileAccess(cell);
            if (access != DungeonTileAccess.Walkable)
                issues.Add($"{name} at tile {cell}. {DescribeTileAccess(dungeon, cell, access)}");
        }
    }

    internal static string DescribeTileAccess(DungeonDefinition dungeon, DungeonCell cell, DungeonTileAccess access) => access switch
    {
        DungeonTileAccess.OutsideMap => "This tile is outside the map.",
        DungeonTileAccess.MissingFloor when dungeon.GetTile(cell, DungeonLayer.Walls) is not null =>
            "The Walls layer has artwork here, but there is no Floor tile. If this is meant to be walkable, put the floor art on the Floor layer and remove the Walls tile here.",
        DungeonTileAccess.MissingFloor => "There is no Floor tile here. Paint one on the Floor layer or move the placement to walkable floor.",
        DungeonTileAccess.BlockedFloor => "The Floor tile blocks movement. Check that tile's collision or choose walkable floor.",
        DungeonTileAccess.BlockedFloorOverlay => "The Floor overlay tile blocks movement. Check its tile collision setting.",
        DungeonTileAccess.BlockedWall => "A tile on the Walls layer blocks movement. Remove it if this is a floor tile or keep it for a wall and move the placement.",
        DungeonTileAccess.BlockedProp => "A tile on the Props layer blocks movement. Check its tile collision setting or move the placement.",
        _ => "This tile is walkable."
    };

    internal static void Export(string path, DungeonDefinition dungeon, DungeonProject project,
        ContentSnapshot baseline, ContentSnapshot content, DungeonImages images)
    {
        var issues = Check(dungeon, project, content, images);
        if (issues.Count > 0)
            throw new InvalidDataException(string.Join(Environment.NewLine, issues));

        var book=project.Workspace?.Queues??project.Workspace?.PublishedQueues;
        var extras=Array.Empty<string>();
        if(book!=null){
            var queues=dungeon.Objects.Where(n=>(int)n.Kind==1&&n.Interactable&&n.ContentId!=null)
                .Select(n=>book.Services.GetValueOrDefault(n.ContentId!)).ToHashSet();
            var ids=book.Queues.Where(q=>queues.Contains(q.Id)).SelectMany(q=>q.Maps).ToHashSet();
            extras=project.Dungeons.Where(m=>ids.Contains(m.Id)&&m.Arena!=null).SelectMany(UsedArt).Except(UsedArt(dungeon)).ToArray();
        }
        var assets = UsedArt(dungeon).Concat(extras).Select(id => project.Assets.Single(asset => asset.Id == id)).ToArray();
        var links = Dependencies(dungeon, content);
        var keys = links.Select(link => (link.Category, link.Record.Id)).ToHashSet();
        var enhancedEncounters = dungeon.Encounters.Count > 0 || dungeon.Objects.Any(obj => obj.Difficulty != DungeonDifficulty.Medium) ||
            dungeon.Rules.Any(rule => rule.Trigger == DungeonTrigger.DialogueChoice);
        var statefulObjects = dungeon.Objects.Any(obj => obj.InteractionVisual is not null || (obj.Kind != DungeonObjectKind.Gate && obj.StartsOpen)) ||
            dungeon.Rules.Any(rule => rule.Action is DungeonAction.Open or DungeonAction.Close or DungeonAction.Toggle &&
                dungeon.Objects.Any(obj => obj.Id == rule.TargetId && obj.Kind != DungeonObjectKind.Gate));
        bool tasks=content.Quests.Any(q=>DungeonQuestRules.References(q,dungeon))||
            dungeon.Objects.Any(o=>o.Kind==DungeonObjectKind.Rescue&&(o.Passage?.Style=="Pickup"||o.Passage?.RespawnSeconds>0));
        var formatVersion = MapTravel.Linked(dungeon)?10:tasks?9:dungeon.UsesPrizes() ? 8 : dungeon.Enabled() || statefulObjects || dungeon.Rules.Any(r=>r.Trigger is not (DungeonTrigger.EnemyDefeated or DungeonTrigger.WalkOn) || r.Action!=DungeonAction.Open) ? 7 : dungeon.Objects.Any(obj => obj.VerticalOffsetTiles != 0m) ? 6 :
            dungeon.Rules.Any(rule => rule.Trigger == DungeonTrigger.WalkOn) ? 5 : statefulObjects ? 4 : enhancedEncounters ? 3 : 2;
        if (!string.IsNullOrWhiteSpace(dungeon.UnlockQuestId) && !content.Quests.Any(quest => quest.Id == dungeon.UnlockQuestId))
            throw new InvalidDataException("Select an Unlock Quest from this content snapshot before exporting.");
        var layout = JsonSerializer.SerializeToNode(dungeon, Json)!.AsObject();
        if(dungeon.Escort is {} guide){
            if(StoryRoutes.Validate(dungeon,guide) is {} problem)throw new InvalidDataException(problem);
            var node=layout["escort"]!.AsObject();
            node.Remove("patrol");
            ExportWalk(dungeon,guide,node);
        }
        if(dungeon.EventMap!=true)layout.Remove("eventMap");
        layout.Remove("eventCombat");
        // Generated shadows are standard tiles at runtime. Ownership only matters in a draft.
        if (dungeon.Tiles.Any(t=>t.GeneratedShadow))
            foreach (var tile in layout["tiles"]!.AsArray()) tile!.AsObject().Remove("generatedShadow");
        if (dungeon.Kind != MapKind.AdventureZone && layout["encounters"] is System.Text.Json.Nodes.JsonArray encounters)
            foreach (var encounter in encounters) encounter!.AsObject().Remove("respawnSeconds");
        var placements=layout["objects"]!.AsArray();
        for(int i=0;i<dungeon.Objects.Count;i++){
            var obj=dungeon.Objects[i];
            if ((dungeon.Kind != MapKind.AdventureZone || obj.Kind != DungeonObjectKind.Chest) &&
                placements[i]!["prize"] is System.Text.Json.Nodes.JsonObject reward) { reward.Remove("zoneChestSeconds"); reward.Remove("zoneChestPolicy"); }
            if (dungeon.Kind != MapKind.AdventureZone || obj.Kind != DungeonObjectKind.Enemy || obj.EncounterId != null)
                placements[i]!.AsObject().Remove("respawnSeconds");
            if(dungeon.Kind==MapKind.AdventureZone&&obj.Kind==DungeonObjectKind.Enemy)placements[i]!["level"]=1; // Initial client placeholder, replaced by the viewer or combat level.
            if(obj.Kind is not (DungeonObjectKind.Npc or DungeonObjectKind.Enemy))continue;
            var leader=PatrolPlan.Leader(dungeon,obj);
            var npc=obj.Kind==DungeonObjectKind.Npc?content.Npcs.FirstOrDefault(n=>n.Id==obj.ContentId):null;
            var item=placements[i]!.AsObject();
            if(leader!=obj){item["patrolLeader"]=leader.Id;continue;}
            ExportWalk(dungeon,leader,item);
            if(npc?.LocalRemarks is {Length:>0} lines){
                if(lines.Length>64||lines.Any(l=>string.IsNullOrWhiteSpace(l)||l.Length>160))
                    throw new InvalidDataException(obj.Name+" - use up to 64 local lines of 160 characters each.");
                item["sayLines"]=JsonSerializer.SerializeToNode(lines,Json);
                if(npc.SpeechIntervalSeconds is int seconds)item["sayEvery"]=seconds;
            }
        }
        for(int i=0;i<dungeon.Objects.Count;i++)
            if(dungeon.Objects[i] is {Kind:DungeonObjectKind.Harvest,Prize:{} node})
                placements[i]!["prize"]=JsonSerializer.SerializeToNode(node with {Lines=[],Minimum=0,Maximum=0,Duplicates=false,ZoneHarvestLimit=dungeon.Kind==MapKind.AdventureZone?node.ZoneHarvestLimit:0},Json);
        var generated = images.RescueAssets(dungeon, content, layout, assets);
        if (DungeonHarvestArt.PrepareExport(dungeon, layout, assets) is {} harvest) generated.Add(harvest);
        var exportAssets = assets.Concat(generated.Select(entry => entry.Asset)).ToArray();
        layout.Remove("enemyPresets");
        if(dungeon.Enabled()){layout["explorationEnabled"]=true;}else layout.Remove("rooms");
        if (!enhancedEncounters)
            layout.Remove("encounters");

        ContentFiles.WriteAtomic(path, temporary =>
        {
            using(var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
            var definition = JsonSerializer.SerializeToNode(new { formatVersion,
                kind = "handcrafted", dungeon = layout, assets = exportAssets, admission = string.IsNullOrWhiteSpace(dungeon.UnlockQuestId) ? "private" : "questUnlock", enemyLevelPolicy = dungeon.Kind==MapKind.AdventureZone?"activeClass":"placementFixed", rewardPolicy = formatVersion>=8?"instance":"fixed" }, Json)!.AsObject();
            if(extras.Length>0)definition["arenaSheets"]=JsonSerializer.SerializeToNode(extras);
            if (enhancedEncounters)
                definition["enemyDifficultyProfiles"] = JsonSerializer.SerializeToNode(DungeonEnemyDifficulty.Profiles.Select(profile => new
                {
                    id = (int)profile.Difficulty, name = profile.Difficulty.ToString(), profile.Health, profile.AttackPower,
                    profile.SpellPower, profile.Armor, profile.MagicResistance
                }), Json);
            if(formatVersion>=7){
                using var entry=archive.CreateEntry("dungeon.json").Open();
                JsonSerializer.Serialize(entry,definition,new JsonSerializerOptions(Json){WriteIndented=false});
            }else Write(archive, "dungeon.json", definition);
            // Keep editable metadata in the staff archive only, separate from the player layout.
            using(var source=archive.CreateEntry("authoring.json").Open())
                JsonSerializer.Serialize(source,dungeon,JsonSerializerOptions.Web);
            Write(archive, "linked-content.json", new
            {
                worldDungeonQuests = DungeonQuestRules.World(dungeon,content).Select(q=>DungeonQuestRules.ExportWorld(q,content)),
                definitions = links.Select(link => new { link.Category, id = link.Record.Id, record = ContentFiles.SerializeRecord(link.Record) }),
                changes = ContentFiles.Compare(baseline, content).Where(change => keys.Contains((change.Category, change.Id)))
                    .Select(ExportInstructions.Describe).ToArray()
            });
            Write(archive, "integration.json", new
            {
                baseRevision = baseline.Revision,
                scope = "Private server package. Send to Test uploads a replacement revision. Only permitted staff can release it from the floating panel.",
                dungeonQuests = "Format 9 requires the Dungeon Quests server update. Quest items track progress only. Keep the full ZIP server-side.",
                treasure = "Harvest nodes require Dungeon Gathering on the server, Android 696 and Windows 0.0.104. Chest tables and party objectives remain server controlled. Keep this file out of player packs.",
                exploration = "Format 7 uses server-authorized area music, party exploration, animated doors and linked markers. Install Editor Pass 2 before publishing. Clients use Location for nearby interactions and checkpoint travel. A key checks possession without consuming an item.",
                enemyLootDistribution = "Each enemy loot row uses groupRoll by default. On a successful drop, award the rolled quantity to one eligible player for groupRoll or each eligible player for everyone.",
                assets = "Load referenced images from assets/ using each asset's tile dimensions. Tile frame indices are zero-based.",
                tileLayers = "Draw floor (0), floor overlay (3), shadows (4) with shadowOverWalls false, walls (1), shadows with shadowOverWalls true, then props (2). Shadows do not affect collision. Walkability needs a base floor. Floor overlays are walkable by default and can use a collision override. impassableTerrain marks default blocking ground. A floor overlay with walkableSurface can carry movement over impassable terrain, while explicit floor collision and walls or props still apply.",
                assembledObjects = "Objects may have spriteTiles. Draw each index from the object's asset atlas at its offset relative to cell, the top-left anchor. Move every occupied cell with the anchor. If blocksMovement is true, apply it to every occupied cell. Missing offsets leave gaps. Each sprite tile may have its own animation sequence, played on the shared map clock. For a single sprite use spriteIndex.",
                artworkOffset = "Apply verticalOffsetTiles (default 0) to the placement's artwork in map tile units after determining its position and sprite scale. Positive values move artwork down. Apply the same offset to every frame and piece. Collision, occupied tiles and walk-on rules continue to use the original cell and footprint.",
                animation = "A tile or object can contain animation.frames and animation.frameMilliseconds. Read the frame indices from its own atlas and loop in order at that interval. For seamless multi-tile effects, use a shared clock for all placements in the instance. Animation is cosmetic. Use index or spriteIndex as the static fallback. Wall family and wallFaceOf are editor hints. Wall caps and faces are already separate positioned tiles; render their exported indices and use their collision settings.",
                interactionStates = "Gates, switches and props can take Open, Close and Toggle actions. The base artwork is closed and openAssetId/openSpriteIndex describe the open artwork. hideWhenOpen may hide the object. Transition 0 is instant, 1–4 slide up/down/left/right, 5 samples frames from frameAssetId in opening order and reverses them to close, and 6 fades a rescue or quest item away on collection. durationMilliseconds is the full animation or prop movement time. The server makes a blocking gate or object with openClearsCollision passable at passableAtPercent of the opening; closing restores collision immediately. Move changes collision to the destination as the image starts animating. Play the transition from the server's state timestamp. A switch with interactionVisual uses the open state after use unless an explicit self-targeted state rule handles it.",
                server = new[]
                {
                    "Load dungeon.json as an immutable authored layout. Allocate independent run state for each party.",
                    "Use grid cells and metresPerTile for movement and collision. Evaluate gates, triggers, enemy disposition and rewards on the server.",
                    "Resolve linked definitions by contentId and use the placement name as the enemy display name. Calculate combat stats at the fixed placement level with the linked enemy's live archetype. Multiply by the placement difficulty profile (Medium when omitted), then apply its custom multipliers. Attending players' levels and roster size do not rescale these stats.",
                    "Use encounterId to group placements into one fight. Encounter start 0 allows aggro from any hostile member or manual engage, and 1 requires StartEncounter (action 5). Join all living hostile members. EncounterDefeated (trigger 3) fires when every placement in that encounter is defeated. Keep existing group-defeat tags and per-enemy defeat rules. Start/defeat encounter rules reference the encounter ID via targetId/sourceId respectively.",
                    "DialogueChoice (trigger 4) matches the acting placement's sourceId and a validated dialogue reply's dialogueScriptId and dialogueChoiceId. Apply the dungeon rule after the server accepts the selected reply.",
                    "WalkOn (trigger 5) matches sourceId after an accepted player movement step from outside to inside the placement's current footprint. Capture all entered placements before applying rules. Trigger once per entry, including re-entry after leaving. Ignore spawning, checkpoint jumps and movement between cells of the same footprint. Mark the source activated for existing switch prerequisites. Evaluate before checking for an encounter or exit.",
                    "Allow higher-level entrants and use the authored rewards. Verify the entrance, conditional gates, exit and one-time rewards."
                },
                android = "Render the authored tile layers and sprites through the existing 2D dungeon view. Use the usual movement, NPC dialogue and combat interface.",
                integrationPoints = new
                {
                    server = new[]
                    {
                        "server/IRLMMO.Api/Contracts/DungeonPresentationDefinitionContracts.cs",
                        "server/IRLMMO.Api/Endpoints/DungeonPresentationDefinitionEndpoints.cs",
                        "server/IRLMMO.Api/Endpoints/AuthenticatedGameWorldEndpoints.Dungeons.cs",
                        "server/IRLMMO.Api/Endpoints/CreatureEndpoints.Dungeons.cs",
                        "server/IRLMMO.Api/Endpoints/DungeonProgressionEndpoints.cs"
                    },
                    android = new[] { "DungeonController.kt", "DungeonPresentationOverlayView.kt", "DungeonTileSet.kt", "DungeonEnemyPopulation.kt", "GameplayDungeonApiExtensions.kt" }
                        .Select(file => "app/src/main/java/com/nexusworlds/irlmmo/" + file)
                }
            });
            foreach (var art in generated)
            {
                using var output = archive.CreateEntry("assets/" + art.Asset.File).Open();
                output.Write(art.Data);
            }
            foreach (var asset in assets.DistinctBy(item => item.File))
            {
                var source = images.PathFor(asset)!;
                var data = File.ReadAllBytes(source);
                if (!string.Equals(Convert.ToHexString(SHA256.HashData(data)), asset.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Artwork changed on disk: {asset.Name}. Reimport it before exporting.");
                using var output = archive.CreateEntry("assets/" + asset.File).Open();
                output.Write(data);
            }
            }
            using var verification=ZipFile.OpenRead(temporary);
            if(verification.Entries.Sum(entry=>entry.Length)>40L*1024*1024) throw new InvalidDataException("The server limit is 40 MiB uncompressed. Reduce the number of painted tiles or atlas sizes.");
        });
    }

    internal static IReadOnlyList<(string Category, ContentRecord Record)> Dependencies(DungeonDefinition dungeon, ContentSnapshot content)
    {
        var links = new List<(string Category, ContentRecord Record)>();
        foreach (var obj in dungeon.Objects)
        {
            var record = obj.Kind switch
            {
                DungeonObjectKind.Enemy => (ContentRecord?)content.Enemies.FirstOrDefault(item => item.Id == obj.ContentId),
                DungeonObjectKind.Npc => content.Npcs.FirstOrDefault(item => item.Id == obj.ContentId),
                DungeonObjectKind.Quest => content.Quests.FirstOrDefault(item => item.Id == obj.ContentId),
                _ => null
            };
            if (record is not null)
                links.Add((obj.Kind.ToString().ToLowerInvariant(), record));
            if (obj.DialogueNpcId is { } speaker && content.Npcs.FirstOrDefault(npc => npc.Id == speaker) is { } dialogue)
                links.Add(("npc", dialogue));
        }
        foreach (var quest in LocalQuests(dungeon, content))
        {
            links.Add(("quest", quest));
            foreach (var rule in quest.Conditions.Concat(quest.Objectives).Concat(quest.Rewards))
            {
                if (rule.Kind is ("item" or "hasItem" or "collectItem")
                    && content.Items.FirstOrDefault(item => item.Id == rule.Target) is { } item)
                    links.Add(("item", item));
            }
        }
        foreach(var fight in dungeon.Encounters)
            if(fight.Victory?.ItemId is {} prizeId&&content.Items.FirstOrDefault(i=>i.Id==prizeId) is {} prize)links.Add(("item",prize));
        if(!string.IsNullOrEmpty(dungeon.FirstClearItem)&&content.Items.FirstOrDefault(i=>i.Id==dungeon.FirstClearItem) is {} first)links.Add(("item",first));
        foreach (var reward in dungeon.Rewards)
            if (content.Items.FirstOrDefault(item => item.Id == reward.ItemId) is { } item)
                links.Add(("item", item));
        foreach (var rule in dungeon.Rules.Where(rule => rule.Trigger == DungeonTrigger.DialogueChoice))
            if (dungeon.Objects.FirstOrDefault(obj => obj.Id == rule.SourceId) is { } source &&
                DungeonDialogue.Speaker(content, source) is { } npc && DungeonDialogue.Scripts(content, npc)
                    .FirstOrDefault(script => script.Id == rule.DialogueScriptId) is StoryDialogue chapter)
                links.Add(("story_dialogue", chapter));
        return links.DistinctBy(link => (link.Category, link.Record.Id)).ToArray();
    }

    internal static IEnumerable<Quest> LocalQuests(DungeonDefinition dungeon, ContentSnapshot content)
    {
        var givers = PlacedLocalQuestGivers(dungeon, content).ToArray();
        var giverIds = givers.Select(npc => npc.Id).ToHashSet(StringComparer.Ordinal);
        // The live snapshot also lists quests registered by published adventure maps.
        // Preserve ownership only for a map-scoped exchange linked by its local giver.
        var prefix="adventure."+dungeon.Id+".";
        bool MapExchange(Quest q) => dungeon.Zone!=null && q.Id.StartsWith(prefix,StringComparison.Ordinal)
            && q.OfferNpcId.StartsWith(prefix,StringComparison.Ordinal)
            && q.Objectives is [{Kind:"inventory_items"}]
            && givers.Any(g=>g.Id==q.OfferNpcId && g.Quests.Any(link=>link.TargetId==q.Id));
        return content.Quests.Where(quest => DungeonQuestRules.Uses(quest)?DungeonQuestRules.References(quest,dungeon)&&DungeonQuestRules.Local(quest,dungeon):giverIds.Contains(quest.OfferNpcId)
            && quest.OfferNpcId == quest.TurnInNpcId && (quest.AdditionalFields?.ContainsKey("server") != true || MapExchange(quest)));
    }

    private static void CheckVillageDaily(DungeonDefinition dungeon,ContentSnapshot content,List<string> issues)
    {
        const string santa="adventure.frostlight_bellrunner.santa";
        const string daily="adventure.frostlight_bellrunner.heart_of_frostlight";
        var quest=LocalQuests(dungeon,content).FirstOrDefault(q=>q.Id==daily);
        if(quest==null || quest.OfferNpcId!=santa || quest.TurnInNpcId!=santa ||
           !dungeon.Objects.Any(o=>o.Kind==DungeonObjectKind.Npc && o.ContentId==santa && o.Interactable) ||
           !content.Npcs.Any(n=>n.Id==santa && n.Quests.Any(link=>link.TargetId==daily))){
            issues.Add("Frostlight Village needs Santa and The Heart of Frostlight. Open the Frostlight Festival draft or restore Santa's quest link before uploading.");
            return;
        }
        string[] ingredients=["frostlight.winterberry_sprig","frostlight.rimeglass_shard","frostlight.solstice_ember"];
        if(quest.Cadence!="Daily" || !quest.MailOverflowRewards || quest.Experience!=0 || quest.Gold!=0 ||
           quest.MinimumActiveClassLevel!=0 || quest.RotationGroup!=null ||
           quest.Objectives is not [{Kind:"inventory_items",Amount:3}] ||
           quest.Conditions.Count!=3 || !ingredients.All(id=>quest.Conditions.Any(c=>c.Kind=="hasItem"&&c.Target==id&&c.Amount==1)) ||
           quest.Rewards is not [{Kind:"item",Target:"frostlight.idol",Amount:1}] ||
           !ingredients.Append("frostlight.idol").All(id=>content.Items.Any(i=>i.Id==id)))
            issues.Add("Restore the approved Heart of Frostlight daily exchange with three reagents, one idol and mail overflow before uploading.");
    }

    private static IEnumerable<Npc> PlacedLocalQuestGivers(DungeonDefinition dungeon, ContentSnapshot content)
    {
        var placedNpcIds = dungeon.Objects.Where(obj => obj.Kind == DungeonObjectKind.Npc)
            .Select(obj => obj.ContentId).ToHashSet(StringComparer.Ordinal);
        return content.Npcs.Where(npc => placedNpcIds.Contains(npc.Id) && npc.Placements is null or { Count: 0 });
    }

    internal static IEnumerable<string> UsedArt(DungeonDefinition dungeon) =>
        dungeon.Tiles.Select(tile => tile.AssetId).Concat(dungeon.Objects.Select(obj => obj.AssetId))
            .Concat(dungeon.Objects.SelectMany(obj => new[] { obj.InteractionVisual?.OpenAssetId, obj.InteractionVisual?.FrameAssetId }))
            .OfType<string>().Distinct(StringComparer.Ordinal);

    private static void Write<T>(ZipArchive archive, string name, T data)
    {
        using var stream = archive.CreateEntry(name).Open();
        JsonSerializer.Serialize(stream, data, Json);
    }
}
