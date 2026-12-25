using System.IO;
using System.Text.Json;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using IRLMMO.Activities;
using IRLMMO.GameEditor;

internal partial class SceneCheck {
    static void CheckGuild(string root,string output){
        Directory.CreateDirectory(output);
        var layout=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"Projects.editor.json"));
        var courtyard=layout.Nodes.Single(n=>n.When=="Guild courtyard");
        var roles=CombatLayout.Walk([courtyard]).ToDictionary(n=>n.Binding);
        Check(new[]{"build","raid","help","prize"}.All(tab=>roles["ui.tabs"].Children.Contains(roles["ui."+tab])&&
            roles["ui."+tab].States.ContainsKey("Selected")),"four editable project tabs");
        foreach(int id in Enumerable.Range(0,5)){
            var row=CombatLayout.Walk(roles["ui.part"+id].Children).ToArray();
            string cost=roles["ui.guideCost"+id].Text;
            Check(roles["ui.guideHow"+id].Text.Length>50,"obtaining material "+id);
            if(id==0)Check(cost=="2 Packed Snow every 2 minutes","snow cooldown");
            else{
                var recipe=GuildProjectRules.Recipes[id-1];
                Check(cost==$"{recipe.A} \u00d7 {TreeRecipe.ItemName(recipe.First)} + {recipe.B} \u00d7 {TreeRecipe.ItemName(recipe.Second)}","guide recipe "+id);
            }
            Check(layout.Images.ContainsKey(roles["ui.icon"+id].Art),"guild material art "+id);
            Check(new[]{"material","amount","icon","bag","rail","progress","option"}.All(k=>row.Contains(roles["ui."+k+id])),"material row "+id);
        }
        Check(roles.ContainsKey("ui.hero")&&roles.ContainsKey("ui.progress")&&roles.ContainsKey("ui.strand"),"festive project header");
        Console.WriteLine("PASS editable guild project, illustration, meters, tabs and five material rows");
        var bosses=AuditVisual.ReadAll(root).Where(x=>x.Boss&&x.VariantOf==null).ToArray();
        Check(bosses.Length==30,"bosses");
        var board=new UniformGrid{Columns=5,Rows=3,Background=new SolidColorBrush(Color.FromRgb(17,34,52))};
        foreach(var boss in bosses){
            var meta=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,boss.AssetRoot,"creature.json")));
            var source=meta.RootElement.GetProperty("source").GetProperty("package").GetString();
            if(source!="2D Minimal - Boss Monsters 2.zip")continue;
            foreach(var (key,count) in new[]{("idle",24),("walk",32),("attack",16),("skill",28),("dead",28)}){
                var a=boss.Animations[key];var sheet=boss.Sheet(key)!;
                Check(a.FrameCount==count&&a.FrameWidth==256&&a.FrameHeight==256&&a.Columns==8&&
                    sheet.PixelWidth==2048&&sheet.PixelHeight==256*((count+7)/8)&&a.DurationMs==(int)Math.Round(count*1000.0/12),boss.DisplayName+"/"+key);
            }
            var cell=new StackPanel();
            cell.Children.Add(new Image{Source=boss.Portrait(),Height=204,Width=224});
            cell.Children.Add(new TextBlock{Text=boss.DisplayName,Foreground=Brushes.Wheat,FontWeight=FontWeights.SemiBold,TextAlignment=TextAlignment.Center,FontSize=18});
            board.Children.Add(cell);
        }
        Check(board.Children.Count==15,"new boss roster");
        Shot(board,1200,750,Path.Combine(output,"Boss-Monsters-2.png"));
        var r=new GuildProjectRules();r.Validate();
        foreach(var n in new[]{1,2,5,10,25,50,100,120}){
            var need=r.Goals(n);
            Check(need[0]==8+8*n&&need.Skip(1).Sum()==2+2*n&&need.All(q=>q>=1),"population");
            Check(r.Stage(need,need)==6,"complete");
            var parts=new int[5];
            Check(r.Stage(parts,need)==0,"empty");
            parts[0]=1;Check(r.Stage(parts,need)==1,"mound");
            for(int i=0;i<5;i++){parts[i]=need[i];Check(r.Stage(parts,need)==2+i,"stage "+i);}
            parts[0]=0;Check(r.Stage(parts,need)==0,"pre-delivery");
        }
        var doc=SeasonWorkspace.Festival();
        Check(doc.GuildProject==null,"legacy archive without guild settings");
        doc.Enabled=true;
        var legacy=Path.Combine(output,"old-enabled.zip");
        doc.Export(legacy);
        var bytes=File.ReadAllBytes(legacy);
        var infoOld=new SeasonStatus("frostlight",true,Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)),true,true,null,null,null,0,0,0,0,DateTimeOffset.UtcNow);
        Check(SeasonSync.Decode(bytes,infoOld).GuildProject==null&&
            SeasonSync.Decode(bytes,infoOld with {EffectiveGuildEdition="2026"}).GuildProject?.Edition=="2026","server confirms default guild site");
        doc.Enabled=false;
        r.StageArt[2]="item.home.furniture.frostlight_sapling";
        doc.GuildProject=r;
        var androidRoot=Path.GetFullPath(Path.Combine(root,"../../../.."));
        var catalogue=new IconCatalogue(androidRoot);
        for(int i=0;i<GuildProjectRules.Materials.Length;i++){
            var key=i==0?"inventory.frostlight.snow":GuildProjectRules.Recipes[i-1].Icon;
            var icon=catalogue.Find(key);
            Check(icon?.Thumbnail!=null && icon.Artwork!=null,"guild workshop thumbnail "+key);
            string file=Path.Combine(androidRoot,"app","src","main","res","drawable-nodpi",icon!.Key+".png");
            Check(File.ReadAllBytes(file).SequenceEqual(Convert.FromBase64String(layout.Images[roles["ui.icon"+i].Art])),"matched artwork "+key);
        }
        Console.WriteLine("PASS all five guild catalogue thumbnails and courtyard icons match");
        var screen=new SeasonWorkspace(androidRoot,output,()=>new ContentSnapshot());
        screen.StartPreset(0,new DateTime(2026,12,22,0,0,0,DateTimeKind.Utc));
        Shot(screen,1120,750,Path.Combine(output,"Start.png"));
        var now=new DateTime(2026,12,22,0,0,0,DateTimeKind.Utc);
        var list=new List<object>();
        for(int i=0;i<6;i++){
            screen.StartPreset(i,now);
            var preset=screen.CurrentSeason;
            Check(preset.Enabled&&preset.StaffOnly&&preset.Status(now)=="Active for staff","staff defaults");
            if(i==0){
                var expected=SeasonWorkspace.Festival().Links.ToHashSet();
                Check(expected.Count==41,"Base Frostlight links");
                foreach(var key in new[]{"bramble.frostlight.invitation","festival.sprigs","festival.boughs","festival.rally","festival.workshop","festival.crew","festival.trail"}){
                    Check(preset.QuestBook?.Pages.ContainsKey(key)==true,"Missing editor quest "+key);
                    expected.Add(new SeasonLink("Quest",key));
                }
                Check(preset is {Arena.Layout:not null,Project.Edition:"2026",GuildProject.Edition:"2026"}&&
                    preset.Links.Count==expected.Count&&expected.SetEquals(preset.Links),"Frostlight defaults and quest links");
            }
            else Check(preset is {Arena:null,Project:null,GuildProject:null,Links.Count:0},"isolated theme");
            var zip=Path.Combine(output,preset.Id+".zip");
            preset.Export(zip,"");
            var archive=File.ReadAllBytes(zip);
            var rev=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(archive));
            var info=new SeasonStatus(preset.Id,true,rev,true,true,preset.Project?.Key,preset.Project?.Edition,preset.Project?.Title,0,0,0,0,now);
            list.Add(new{info,archive});
        }
        var snapshot=new ContentSnapshot{AdditionalFields=new(){["seasonalEvents"]=JsonSerializer.SerializeToElement(list,JsonSerializerOptions.Web)}};
        var incoming=MainWindow.ExtractSeasons(snapshot)!;
        var response=Path.Combine(output,"server.json");
        if(File.Exists(response)){
            using var server=JsonDocument.Parse(File.ReadAllBytes(response));
            var back=new ContentSnapshot{AdditionalFields=new(){["seasonalEvents"]=server.RootElement.GetProperty("seasonalEvents")}};
            var all=MainWindow.ExtractSeasons(back)!;
            Check(all.Count==6&&all["frostlight"].Event?.GuildProject?.Edition=="2026","server snapshot roundtrip");
            Console.WriteLine("PASS server response read back into the editor");
        }
        Check(incoming.Count==6&&snapshot.AdditionalFields.Count==0,"main sync isolates events");
        var reader=new SeasonWorkspace(androidRoot,output,()=>new()){
            Publications=incoming,ReadSeason=(_,_,_)=>Task.FromResult<SeasonRead?>(incoming["frostlight"])};
        Check(reader.OpenLatest()&&reader.PushSettings.Visibility==Visibility.Visible,"read published");
        reader.CurrentSeason.GuildProject!.Title="Local edit";
        reader.Staff.IsChecked=false;
        reader.LoadSeason(true,false,true).GetAwaiter().GetResult();
        Check(reader.GuildRemote.Text.Contains("differ")&&reader.GuildAdvice.Text.Contains("MFA")&&reader.CurrentSeason.GuildProject.Title=="Local edit"&&
            incoming["frostlight"].Event!.GuildProject!.Title!="Local edit","read-only diagnosis");
        reader.Tabs.SelectedIndex=2;
        Shot(reader,960,650,Path.Combine(output,"Check.png"));
        reader.StartPreset(0,now.AddYears(1));
        Check(reader.CurrentSeason is {Project.Edition:"2027",GuildProject.Edition:"2027",ServerRevision:not null}&&reader.Pending&&!reader.OpenLatest(),"rollover and draft preservation");
        reader.ReceiveMainSync("Server sync");
        Check(reader.CurrentSeason.GuildProject!.Edition=="2027","main sync kept edits");
        var sendCount=0;
        var publisher=new SeasonWorkspace(androidRoot,output,()=>new()){ReadSeason=(_,_,_)=>Task.FromResult<SeasonRead?>(incoming["frostlight"])};
        publisher.PublishFestival=(draft,_,review)=>{
            sendCount++;
            draft.ServerRevision=incoming["frostlight"].Info.Revision;
            return Task.FromResult<string?>("Server confirmed");
        };
        publisher.StartPreset(0,now);
        publisher.PublishNow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(sendCount==1&&publisher.PushSettings.Visibility==Visibility.Visible&&!publisher.Pending,"new publication switches to settings");
        publisher.PushSettings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(sendCount==2&&!publisher.Pending,"send settings");
        screen.ShowEvent(doc,null);
        var tabs=(TabControl)screen.FindName("Tabs");
        tabs.SelectedIndex=2;
        var host=(StackPanel)screen.FindName("GuildProjectHost");
        var choices=host.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<StackPanel>())
            .SelectMany(p=>p.Children.OfType<ComboBox>()).ToArray();
        Check(choices.Length==8&&choices[1].SelectedIndex>0,"editor artwork menus");
        Check(host.Children.OfType<ComboBox>().Single().SelectedItem is AuditVisual {VisualAssetKey:"enemy.boss.yeti"},"editor Yeti");
        Shot(screen,1280,1060,Path.Combine(output,"Guild-Project-Editor.png"));
        tabs.SelectedIndex=6;
        Shot(screen,1120,750,Path.Combine(output,"Guide.png"));
        var path=Path.Combine(output,"test-guild.zip");
        doc.Export(path);
        using var z=ZipFile.OpenRead(path);
        using var definition=JsonDocument.Parse(z.GetEntry("definition.json")!.Open());
        Check(definition.RootElement.GetProperty("guildProject").GetProperty("visual").GetString()=="enemy.boss.yeti","export");
        Check(definition.RootElement.GetProperty("guildProject").GetProperty("stageArt")[2].GetString()==r.StageArt[2],"stage artwork export");
        Console.WriteLine("PASS 15 bosses, 75 animation grids, 8 populations, stages, automatic guild settings and export");
    }
}
