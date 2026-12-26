using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed record Delivery(string Name,string File,string Android,string Windows,string Server,
        string Steps,string Verify,string Detail="",Action? Run=null,string ActionName="Open editor");

    private FrameworkElement DeploymentPage()
    {
        var (changes,local)=ContentFiles.WorldChanges(baseline,working,dungeonProject.Dungeons);
        var issues=ContentFiles.Validate(working);
        issues.AddRange(DungeonQuestRules.Errors(working,dungeonProject));
        var routes=new List<Delivery>();
        var mapRoutes=new List<Delivery>();
        var packRoutes=new List<Delivery>();
        var eligible=WorldReview.Build(baseline,working,dungeonProject.Dungeons,awards)
            .Where(g=>g.Reason==null).Select(g=>g.Caption).ToHashSet();
        const string unchanged="No client update";
        const string service="Rebuild and deploy API";
        const string serverPath="IRLMMO.GameServer / server / ";
        const string review="Review integration";
        const string world="IRLMMO-Content.changes.json";
        const string deploy="Apply reviewed changes on the server PC. Run server tests and build the API before deploying. Refresh the editor snapshot and verify the revision.";
        routes.Add(new($"Backup  ·  all {changes.Count} world changes",world,"Check individual changes","Check individual changes","Review package",
            "Try Publish world first for supported live records. For unsupported structures, export the baseline diff. Each record below shows its owner, field paths and checks. The JSON requires integration into the listed targets. "+deploy,
            $"Baseline {baseline.Revision} • {local} dungeon-only records travel inside their ZIP. Storyboard notes stay in the draft.",
            issues.Count==0?"World links validated.":string.Join("\n",issues),ExportWorld,"Export world changes"));
        foreach(var change in changes.Select(ExportInstructions.Describe).Where(x=>!eligible.Contains(x.Category+" / "+x.Id)))
        foreach(var i in change.Instructions??[])
        {
            var t=i.Target;
            bool editor=i.Scope=="editor-only",unknown=i.Scope=="review",client=t.Repository=="IRLMMO.Android";
            var fieldNames=string.Join("\n",i.Fields.Select(f=>$"{f.Operation} {f.Path}   {f.Before} → {f.After}"));
            routes.Add(new($"{change.Operation} • {change.Category} / {change.Id}",world+" → "+t.Repository+" / "+t.File,
                editor?unchanged:client?"Play build":unknown?review:unchanged,
                editor?unchanged:client?"Check Windows binding":unknown?review:unchanged,
                editor?"Editor draft":unknown?review:i.Scope=="server-data"?"Server data / migration":service,
                i.Apply+(editor||unknown?"":" "+deploy),i.Verify,
                string.Join("  ·  ",new[]{i.Scope,t.Symbol,t.Table,t.Column,t.Selector,t.JsonPath}.Where(x=>!string.IsNullOrEmpty(x)))+"\n"+fieldNames,
                ExportWorld,"Export all world changes"));
        }
        var seed=SnapshotAwards(baseline).ToDictionary(a=>a.Key);
        var edits=awards.Where(a=>!seed.TryGetValue(a.Key,out var old)||JsonSerializer.Serialize(old)!=JsonSerializer.Serialize(a))
            .Select(a=>a.Key+" • "+a.Title).Concat(seed.Keys.Except(awards.Select(a=>a.Key)).Select(k=>"Omitted • "+k));
        routes.Add(new("Backup  ·  Achievements",serverPath+"IRLMMO.Core/Progression/Achievements.json",unchanged,unchanged,service,
            "Use Publish world for live achievement updates. For a manual release, replace the bundled catalogue with your validated export. Disable retired definitions explicitly. "+deploy,
            "Test both scopes, hidden rows and prerequisites. Check one reward mail after repeated refreshes.",
            (AwardIssue()??"Valid")+"\nChanges from the snapshot or bundled defaults\n"+string.Join("\n",edits),ExportAwards,"Export Achievements.json"));
        string MapReport(DungeonDefinition? map)
        {
            if(map==null)return "Create or open a dungeon to see package checks.";
            var report=new List<string>{map.PartyPolicy?.Summary()??"Legacy matching • five seats"};
            if(string.IsNullOrWhiteSpace(map.UnlockQuestId))report.Add("No quest gate. Publishing makes this dungeon available to all players.");
            if(map.PartyPolicy?.Error() is {} reason)report.Add(reason);
            if(map.Rules.Any(r=>r.Trigger==DungeonTrigger.DialogueChoice || r.Action is not (DungeonAction.Open or DungeonAction.Close or DungeonAction.Toggle)))
                report.Add("Keep this ZIP private. Dialogue-choice triggers, moving props, disposition changes and forced encounters are preview-only.");
            if(map.Rewards.Count!=0 || map.RewardGold!=0 || map.RewardExperience!=0)
                report.Add("Do not deploy fixed completion rewards until the server supports them.");
            var missions=working.Quests.Where(q=>DungeonQuestRules.References(q,map)).ToArray();
            if(missions.Length>0 || map.Objects.Any(o=>o.Passage?.Style=="Pickup"||o.Passage?.RespawnSeconds>0)){
                report.Add("Format 9 · Install Dungeon Quests after Pass 3. Use Android 693 and Windows 0.0.101 or later. The dungeon ZIP includes these quests. Publish world NPCs and reward items first.");
                foreach(var q in missions)report.Add((DungeonQuestRules.Local(q,map)?"Local · ":"World · ")+q.Name);
                report.AddRange(DungeonQuestRules.Errors(working,dungeonProject,map));
            }
            else if(map.UsesPrizes()){
                report.Add($"Pass 3 · {map.Objects.Count(o=>o.Kind==DungeonObjectKind.Chest)} chests, {map.Objects.Count(o=>o.Kind==DungeonObjectKind.Harvest)} nodes, {map.Objects.Count(o=>o.Objective)} required objectives. Publish referenced items and quests first.");
                report.Add("Install Pass 3 on the server. Distribute Android 691 through Play and Windows 0.0.99 through the desktop updater. Gate artwork ships with the clients. Never place dungeon ZIPs, quest conditions or drop tables in signed player packs.");
                report.Add("Verify two simultaneous opens, one loot roll per shared draw, full bags, late entry, gathering and the objective exit.");
            }
            else if(map.Enabled()||map.Objects.Any(o=>o.InteractionVisual!=null))report.Add("Use Editor Pass 2, Android 690 and Windows 0.0.98. Check portal conditions, discovery, door timing and checkpoint arrival with two players.");
            if(map.Encounters.Any(x=>x.Start!=DungeonEncounterStart.AggroOrEngage))
                report.Add("This API cannot load rule-only encounters.");
            return string.Join("\n",report);
        }
        foreach(var map in dungeonProject.Dungeons.Cast<DungeonDefinition?>().DefaultIfEmpty())
            mapRoutes.Add(new("Dungeon • "+(map?.Name??"New map"),"Staff portal / DungeonUpload",
                "Filtered map on entry","Filtered map on entry","Current server revision",
                "Use Send to Test in the Map Editor. Get a dungeon upload code from the staff portal with Manage dungeon releases. A new upload replaces the previous revision and sets it to Test. Test and Pre-Release are staff only. Confirm Publish in the floating panel to make it available in the Wanted Board. Only a configured unlock quest restricts publication to qualifying players. Future uploads need no rebuild.",
                "Check quest gating, type, role minimum, a decline and a late arrival on both clients.",
                MapReport(map),()=>{if(NavigateTo(6)&&map!=null)openDungeonRecord?.Invoke(map);},"Open Map Editor"));
        void ServerFile(string title,string file,string step,string verify,int section)=>
            routes.Add(new(title,serverPath+"IRLMMO.Core/"+file,unchanged,unchanged,service,step+" "+deploy,verify,Run:()=>NavigateTo(section)));
        ServerFile("Mercenary contracts","Party/Mercenaries.json","Export settings and replace the embedded roster.","Verify prices, time limits and active hires.",9);
        ServerFile("NPC discoveries","Gameplay/NpcDiscoveries.json","Export the discovery graph. Validate NPC and quest IDs.","Test discovery and unlock ordering.",0);
        ServerFile("World boss loot","Gameplay/WorldBossLootOverrides.json","Integrate approved loot overrides for this boss alone.","Verify party rolls, tiers and other bosses.",5);
        ServerFile("Enemy loot backup","Gameplay/EnemyLootOverrides.json","Integrate the approved enemy loot rules.","Check distribution and quantities.",5);
        void Layout(string title,string file,int section)=>packRoutes.Add(new(title,"IRLMMO.Android/app/src/main/assets/ui/"+file,
            "Signed content for compatible builds","Signed content for compatible builds","Transfer & verify",
            "Export the screen, then choose Prepare content. Check its platform label or use Add UI exports. Preview both builds, generate a release and open Transfer & verify to publish its signed ZIP. New controls or code require both builds first.",
            "Check target build numbers, revision, download and restart. Compare the scene and actions on both platforms.",Run:()=>NavigateTo(section)));
        Layout("Shared UI & combat","<screen>.editor.json or Combat.layout.json",10);
        Layout("Radial menus","RadialMenu.editor.json",10);
        Layout("Tutorials","Tutorials.json (course drafts stay in the editor)",13);
        if(androidDirectory!=null)
        {
            var runtime=Path.Combine(androidDirectory,"app","src","main","assets","ui");
            if(Directory.Exists(runtime))
            foreach(var source in Directory.EnumerateFiles(AppContext.BaseDirectory,"*.json")
                .Where(f=>f.EndsWith(".editor.json") || Path.GetFileName(f) is "Tutorials.json" or "Combat.layout.json"))
            {
                var name=Path.GetFileName(source);
                var destination=Path.Combine(runtime,name);
                if(!File.Exists(destination))continue;
                bool same;
                try{same=System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(source)),
                      System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(destination)));}
                catch(JsonException){same=false;}
                if(!same)Layout("Compare UI • "+name,name,name=="Tutorials.json"?13:10);
            }
        }
        routes.Add(new("Legacy inventory export","IRLMMO-Inventory-618.layout.json","Legacy 618 only","No update","No update",
            "Combined export covers legacy layers only. Save Inventory and Character separately for current clients.","Check current dialogs in the shared UI editor."));
        routes.Add(new("Code & new bindings","Play AAB  +  Windows update ZIP","Build and publish on Play","Build new executable","Release Manager • versions",
            "Bump each client independently. Test Android and build the Play bundle. Run Build-Desktop.ps1 -Test and prepare the Windows update. Publish compatible server changes first. Set minimum versions only after both downloads are available.",
            "Verify clean install, upgrade, login and signed content compatibility."));
        routes.Add(new("Local workspace","*.draft.json","No update","No update","No update","Save a draft to retain edits, graph positions and storyboard planning.","Reopen a copy before replacing a draft."));
        var search=new TextBox();
        var list=new ListBox{DisplayMemberPath="Name",HorizontalContentAlignment=HorizontalAlignment.Stretch};
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        var left=new DockPanel{Margin=new Thickness(10)};
        var body=new StackPanel();
        var details=Page(body);
        var centre=releaseCentre??=new ReleaseCentre(this);
        var filter=Labeled("Find change, file or target",search);
        var active=routes;
        var menu=centre.Attach(body,details,list,filter,tab=>{
            active=tab==6?mapRoutes:tab==7?packRoutes:routes;
            if(search.Text.Length!=0)search.Clear();else Filter();
        });
        DockPanel.SetDock(menu,Dock.Top);left.Children.Add(menu);
        ExplainRelease(search,"Filter individual exports","Search by record, file, Android, Windows or server target. Clear the box to show all entries.");
        ExplainRelease(list,"Release destinations","Only entries in the selected release section are shown. Search by name or destination.");
        DockPanel.SetDock(filter,Dock.Top);left.Children.Add(filter);left.Children.Add(list);
        list.SelectionChanged+=(_,_)=>{
            if(list.SelectedItem is not Delivery r)return;
            centre.Route();body.Children.Clear();
            string destination=active==packRoutes?"CLIENT PACKS   /   .irlpak":active==mapRoutes?"DIRECT TO SERVER   /   Dungeon testing":"MANUAL   /   Integration & backups";
            body.Children.Add(new TextBlock{Text=destination,FontWeight=FontWeights.Bold,Foreground=Brush(active==packRoutes?"#A3CEFF":active==mapRoutes?"#91EDAE":"#FFCF85")});
            body.Children.Add(new TextBlock{Text=r.Name,FontSize=21,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap});
            body.Children.Add(Hint(r.File));
            foreach(var (label,value) in new[]{("Android",r.Android),("Windows",r.Windows),("Server",r.Server)})
                body.Children.Add(new Border{Background=value==unchanged?WebsiteTheme.Card:WebsiteTheme.Control,CornerRadius=new(6),Margin=new(0,6,0,0),Padding=new(12),
                    Child=new TextBlock{Foreground = WebsiteTheme.Solid(0xE6EDF9),Text=label+"     "+value,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap}});
            body.Children.Add(Label("Apply"));body.Children.Add(Hint(r.Steps));
            body.Children.Add(Label("Verify"));body.Children.Add(Hint(r.Verify));
            if(r.Run!=null)body.Children.Add(Buttons(ExplainRelease(Button(r.ActionName,r.Run),r.ActionName,r.Steps)));
            if(r.Detail!="")body.Children.Add(new TextBox{Text=r.Detail,IsReadOnly=true,TextWrapping=TextWrapping.Wrap});
        };
        void Filter(){list.ItemsSource=active.Where(r=>($"{r.Name} {r.File} {r.Server} {r.Android} {r.Windows}").Contains(search.Text,StringComparison.OrdinalIgnoreCase)).ToList();list.SelectedIndex=0;}
        search.TextChanged+=(_,_)=>{Filter();if(list.Items.Count==0){centre.Route();body.Children.Clear();body.Children.Add(Hint("No matching exports. Clear the search or select Prepare content."));}};
        centre.Select();return SplitWorkspace(left,details);
    }
}
