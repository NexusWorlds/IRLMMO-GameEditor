using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private const int LibrarySection=11,AuditSection=12;
    private ArtScan? artScan;
    private UsageSource[]? sources;
    private readonly HashSet<string> reservations=new(StringComparer.OrdinalIgnoreCase);
    private static string ReservationFile=>Path.Combine(AppContext.BaseDirectory,"drafts","reserved-assets.json");
    private bool scanning;
    private string scanText="Preparing art catalogue";
    private LibraryView? library;
    private async Task RefreshArt(bool force=false)
    {
        if(scanning)return;
        scanning=true;
        var android=androidDirectory;
        void Report(string text){
            scanText=text;
            if(activeSection is LibrarySection or AuditSection && library!=null)library.Footer.Text=text+"    |    "+(File.Exists(SourceReader.Overrides)?"Imported":"Bundled")+" server references + workspace";
        }
        try{
            Report("Reading art catalogue...");
            var progress=new Progress<string>(Report);
            var result=await Task.Run(()=>ArtScan.Run(ArtScan.DefaultPath,android,force,((IProgress<string>)progress).Report));
            artScan=result;
            sources=null;
            iconCatalogueDirectory=null;
            Report(result.Summary);
            if(activeSection is LibrarySection or AuditSection)RefreshLibrary();
        }catch(Exception ex) when(ex is not OutOfMemoryException){Report("Art catalogue unavailable / "+ex.Message);}
        finally{scanning=false;}
        if(android!=androidDirectory)await RefreshArt(true);
    }
    private void StartAudit()
    {
        try{
            if(File.Exists(ReservationFile))reservations.UnionWith(JsonSerializer.Deserialize<string[]>(File.ReadAllText(ReservationFile))??[]);
        }catch(Exception ex) when(ex is not OutOfMemoryException){Status.Text=ex.Message;}
        _=RefreshArt();
    }
    private ContentAudit Audit()
    {
        if(sources==null){
            var list=new List<UsageSource>();
            try{
                list.AddRange(SourceReader.Read(File.Exists(SourceReader.Overrides)?SourceReader.Overrides:Path.Combine(AppContext.BaseDirectory,"UsageSources.json")));
                list.AddRange(SourceReader.Client(androidDirectory));
            }catch(Exception ex) when(ex is not OutOfMemoryException){Status.Text="Incomplete usage data / "+ex.Message;}
            sources=list.ToArray();
        }
        return new(working,dungeonProject,recordEdit,GetIconCatalogue(),androidDirectory,artScan,sources,reservations,storyboard);
    }
    private void ImportSources()
    {
        var picker=new OpenFileDialog{Title="Choose the server usage export",Filter="Usage sources|*.json"};
        if(picker.ShowDialog(this)!=true)return;
        try{
            var data=SourceReader.Read(picker.FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(SourceReader.Overrides)!);
            File.WriteAllBytes(SourceReader.Overrides,JsonSerializer.SerializeToUtf8Bytes(data));
            sources=null;
            RefreshLibrary();
            Status.Text=$"Loaded {data.Length} server references.";
        }catch(Exception ex) when(ex is not OutOfMemoryException){ReportError(ex);}
    }
    private void RefreshLibrary(){
        if(activeSection is not (LibrarySection or AuditSection))return;
        var old=library;
        EditorHost.Content=BuildLibrary(activeSection==AuditSection,old?.Usage.SelectedItem as string,old?.Kind.SelectedItem as string,old?.Category.SelectedItem as string,old?.Current?.Key);
        if(old!=null && library!=null){
            if(library.Pack.Items.Contains(old.Pack.SelectedItem))library.Pack.SelectedItem=old.Pack.SelectedItem;
            library.Query.Text=old.Query.Text;
        }
    }
    private void SetReserved(AuditRow row){
        var next=new HashSet<string>(reservations,StringComparer.OrdinalIgnoreCase);
        if(!next.Remove(row.Key))next.Add(row.Key);
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(ReservationFile)!);
            File.WriteAllBytes(ReservationFile,JsonSerializer.SerializeToUtf8Bytes(next));
            reservations.Clear();reservations.UnionWith(next);
            row.Reserved=reservations.Contains(row.Key);
            RefreshLibrary();
        }catch(Exception ex) when(ex is not OutOfMemoryException){ReportError(ex);}
    }
    private FrameworkElement BuildLibrary(bool dashboard,string? usage=null,string? type=null,string? category=null,string? key=null)
    {
        var audit=Audit();
        var rows=audit.Rows.Values.Where(r=>dashboard||r.Kind is "Avatar" or "Icon" or "LayerLab").ToArray();
        var view=library=new LibraryView(dashboard?"Game content":"Browse art",rows,UseRow,Visit,!dashboard,
            usage??(dashboard?"Unused":"All"),category,key==null?null:audit.Rows.GetValueOrDefault(key),type);
        view.Footer.Text=scanText+"    |    "+(File.Exists(SourceReader.Overrides)?"Imported":"Bundled")+" server references + workspace";
        view.Tool("Rescan art",()=>_=RefreshArt(true));
        view.Tool("Load server references",ImportSources);
        if(artScan is {Warnings.Count:>0})view.Tool("Scan warnings",()=>ShowText("Artwork",string.Join("\n",artScan.Warnings)));
        view.Tool("Boss avatars",()=>Filter("Avatar","All","Boss avatars"));
        view.Tool("Pet avatars",()=>Filter("Avatar","All","Pet avatars"));
        view.Tool("Class pets",()=>{Filter("Avatar","All");view.Query.Text="Class pet";});
        ExplainRelease(view.Tool("LayerLab",()=>Filter("LayerLab","All")),"Avatar layers","Browse individual LayerLab skins. Select a row to see the style number, preview, equipment and NPC references.");
        ExplainRelease(view.Tool("Unused gear",()=>Filter("LayerLab","No item use")),"No equipment references","Equipment art with no item assigned in this draft. NPC-only use is marked. Choose Unused by items and NPCs to hide NPC gear. Reserved art stays hidden.");
        view.Tool("Unused icons",()=>Filter("Icon","Unused"));
        var reserve=view.Tool("Reserve",()=>{if(view.Current is {} row)SetReserved(row);},true);
        var item=view.Tool("New item",()=>{if(view.Current is {} row)NewFromIcon(row,false);},true);
        var ability=view.Tool("New ability",()=>{if(view.Current is {} row)NewFromIcon(row,true);},true);
        var variation=view.Tool("New variation",()=>{if(view.Current?.Value is AuditVisual v && androidDirectory!=null)RunFileAction(()=>{
            var editor=new VariationWindow(androidDirectory,v.VisualAssetKey){Owner=this};
            if(editor.ShowDialog()==true){sources=null;RefreshLibrary();Status.Text=editor.Saved;}
        });},true);
        view.Tool("Appearance sandbox",()=>{if(androidDirectory!=null)RunFileAction(()=>new LookSandbox(androidDirectory,AvatarLayer.Load(androidDirectory)){Owner=this}.ShowDialog());},true);
        var effects=view.Tool("Animated effects",()=>{if(view.Current is {} row)RunFileAction(()=>CreatureEffects(row));},true);
        var cage=view.Tool("Open cage",()=>{if(view.Current!=null && Caged(view.Current) is {} row)Visit(row);},true);
        AuditRow? Caged(AuditRow r)=>Companion(r)?.UsedBy.Select(x=>x.Source).FirstOrDefault(x=>x?.Value is Item {Category:"pet_cage"});
        void Select(AuditRow? r){
            variation.Visibility=effects.Visibility=r?.Value is AuditVisual?Visibility.Visible:Visibility.Collapsed;
            reserve.IsEnabled=r!=null;
            reserve.Content=r?.Reserved==true?"Release":"Reserve";
            item.Visibility=ability.Visibility=r?.Kind=="Icon"?Visibility.Visible:Visibility.Collapsed;
            ability.IsEnabled=working.Classes.Count>0;
            cage.Visibility=r!=null&&Caged(r)!=null?Visibility.Visible:Visibility.Collapsed;
            view.Accept.Content=r?.Value switch{
                AuditVisual {ActorKind:"companion"}=>r!=null&&Companion(r)!=null?"Open pet":"Create pet and cage",
                AuditVisual v=>v.Boss?"Create boss":"Create enemy",
                AvatarLayer=>"View on avatar",PackGraphic=>"Import into Android",IconAsset=>"Open icon details",_=>"Open record"};
        }
        view.Changed=Select;Select(view.Current);
        void Filter(string kind,string state,string? group=null){
            view.Clear.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            view.Kind.SelectedItem=kind;view.Usage.SelectedItem=state;
            if(group!=null)view.Category.SelectedItem=group;
        }
        if(!dashboard)return view;
        var panel=new DockPanel{Background = WebsiteTheme.Panel};
        var totals=new UniformGrid{Rows=1,Margin=new Thickness(8,4,8,4)};
        DockPanel.SetDock(totals,Dock.Top);panel.Children.Add(totals);panel.Children.Add(view);
        foreach(var name in new[]{"Unused","Active","Unassigned","Unplaced","Unreachable","Broken","Reserved","Unknown"}){
            var b=Button(name+"\n"+rows.Count(r=>r.Matches(name)).ToString("N0"),()=>Filter("All",name));
            b.Background = WebsiteTheme.Card;b.Foreground = WebsiteTheme.Solid(0xE6EDF9);b.BorderBrush = WebsiteTheme.Gold;b.Margin=new Thickness(2);b.Padding=new Thickness(2,6,2,6);
            b.ToolTip=name switch{
                "Unused"=>"Includes available art, unused definitions, unassigned, unplaced and unreachable entries.",
                "Unknown"=>"Known data is insufficient. Check server references before reusing.",
                "Unreachable"=>"Referenced, but no enabled path from a known game source.",
                "Unplaced"=>"Enemy or NPC without a known world placement.",
                "Unassigned"=>"Artwork with no known owner.",
                "Reserved"=>"Set aside locally. Hidden from unused results.",_=>name};
            totals.Children.Add(b);
        }
        return panel;
    }
    private static AuditRow? Companion(AuditRow r)=>r.Value is AuditVisual{ActorKind:"companion"}?
        r.UsedBy.Select(x=>x.Source).FirstOrDefault(x=>x?.Value is Item {Category:"companions"}):null;
    private void UseRow(AuditRow r)
    {
        switch(r.Value){
            case PackGraphic:
                if(MessageBox.Show(this,"Add "+r.Name+" to the Android drawable catalogue?","Import graphic",MessageBoxButton.YesNo,
                    MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes&&ImportIcon(r)!=null)RefreshLibrary();
                break;
            case AuditVisual {ActorKind:"companion"}:
                if(Companion(r) is {} pet)Visit(pet);else CreatePetPair(r);
                break;
            case AuditVisual v:
                if(NavigateTo(EnemiesSection))BeginNewRecord(new Enemy{Id=NewId("enemy"),Name=r.Name,
                    VisualAssetKey=r.Id,Rank=v.Boss?"boss":"standard",IsWorldSpawnEligible=false,
                    Stats=new EnemyStats{Scaling=working.EnemyBaseStatsByLevel is {Count:>0}?new EnemyScaling{ArchetypeId="brawler"}:null}});
                break;
            case AvatarLayer layer: ShowLayer(layer);break;
            case IconAsset: ShowText(r.Name,r.Id+"\n"+r.Info+"\n"+r.Detail+"\n"+string.Join("\n",r.UsedBy.Select(x=>x.Text)));break;
            default:Visit(r);break;
        }
    }
    private void CreatePetPair(AuditRow r)
    {
        var slug=r.Id["pet.".Length..];
        var id="companion_pet_"+slug;
        var cageId="world_boss_pet_cage_"+slug;
        if(working.Items.Any(i=>i.Id==id||i.Id==cageId)){
            Status.Text="A matching pet or cage already exists. Check the item catalogue.";return;
        }
        var icon="companion."+r.Id;
        if(NavigateTo(ItemSection))BeginNewRecord(new Item{Id=id,Name=r.Name,IconKey=icon,Category="companions"},
            saved=>working.Items.Add(new Item{Id=cageId,Name="Caged "+saved.Name,IconKey=icon,Category="pet_cage"}));
    }
    private void NewFromIcon(AuditRow r,bool ability)
    {
        var target=ability?ChooseRecord("Choose class",working.Classes) as PlayerClass:null;
        if(ability&&target==null)return;
        var icon=ImportIcon(r);
        if(icon==null)return;
        if(target==null){
            if(NavigateTo(ItemSection))BeginNewRecord(new Item{Id=NewId("item"),Name=r.Name,IconKey=icon,
                Category=r.Category switch{"Weapons"=>"weapons","Armour & shields"=>"equipment","Jewellery"=>"jewelry",
                    "Tools"=>"profession_tool","Crafting materials"=>"crafting_material","Potions & food"=>"consumables",_=>"miscellaneous"}});
        }else if(NavigateTo((int)CatalogueKind.PlayerClass,target.Id)&&recordEdit is PlayerClass player){
            var ab=new ClassAbility{Id=NewId("ability"),ClassId=player.Id,Name=r.Name,IconKey=icon,AcquisitionSource="baseline",Category="combat",TargetRule="enemy_single",FormationReach="any"};
            player.Abilities.Add(ab);
            RenderRecordCard();SelectCardTab("Abilities");
            if(classAbilityTable!=null)classAbilityTable.SelectedItem=ab;
        }
    }
    private void Visit(AuditRow row)
    {
        switch(row.Value){
            case EnemyAbility:
                if(row.UsedBy.Select(x=>x.Source?.Value).OfType<Enemy>().FirstOrDefault() is {} enemy)OpenSourceRecord(enemy);
                break;
            case ContentRecord c:OpenSourceRecord(c);break;
            case DungeonDefinition d:RunAfterAdvancedEditor(()=>{if(NavigateTo(DungeonSection))openDungeonRecord?.Invoke(d);});break;
            default:Inspect(row);break;
        }
    }
    private void Inspect(AuditRow row)
    {
        var dlg=WindowFor("Where used");
        AuditRow? next=null;
        void Go(AuditRow r){if(r==row)return;next=r;dlg.DialogResult=true;}
        var view=new LibraryView("Where used",new[]{row}.Concat(row.UsedBy.Select(l=>l.Source).OfType<AuditRow>()).Distinct(),Go,Go,initial:row);
        view.Changed=selected=>view.Accept.Visibility=selected==null||selected==row?Visibility.Collapsed:Visibility.Visible;
        view.Accept.Visibility=Visibility.Collapsed;
        view.Tool("Close",dlg.Close);
        view.Footer.Text="Select a reference to open its source.";
        dlg.Content=view;dlg.ShowDialog();
        if(next!=null)Visit(next);
    }
    private Window WindowFor(string title)=>new(){Title=title,Owner=EditorDialogOwner,Width=Math.Min(SystemParameters.WorkArea.Width,1120),
        Height=Math.Min(SystemParameters.WorkArea.Height,790),MinHeight=510,MinWidth=760,WindowStartupLocation=WindowStartupLocation.CenterOwner};
    private AuditRow? PickRows(string title,IEnumerable<AuditRow> rows,AuditRow? current=null,bool tiles=false,string? category=null,
        Action<LibraryView,Window,Action<AuditRow>>? configure=null)
    {
        var dlg=WindowFor(title);
        dlg.PreviewKeyDown+=(_,args)=>{if(args.Key==System.Windows.Input.Key.Escape){args.Handled=true;dlg.Close();}};
        AuditRow? picked=null;
        void Choose(AuditRow r){picked=r;dlg.DialogResult=true;}
        var view=new LibraryView(title,rows,Choose,null,tiles,"All",category,current);
        view.Accept.Content="Choose";
        view.Footer.Text=tiles?"Double-click to choose. Selecting pack art for a game record imports one drawable.  "+scanText:
            "Type any part of a name or ID. Double-click to choose.";
        configure?.Invoke(view,dlg,Choose);
        view.Tool("Cancel",dlg.Close).IsCancel=true;
        dlg.Content=view;dlg.ShowDialog();
        return picked;
    }
    private ContentRecord? PickRecord(string title,IEnumerable<ContentRecord> records,string? current=null)
    {
        var graph=Audit();
        var choices=records.Select(r=>(record:r,row:graph.Record(r)??ContentAudit.Describe(r))).ToArray();
        var selected=PickRows(title,choices.Select(r=>r.row),choices.FirstOrDefault(x=>x.record.Id==current).row);
        return choices.FirstOrDefault(x=>x.row==selected).record;
    }
    private AuditRow? PickGraphic(string context,string current,string category)
    {
        var graph=Audit();
        return PickRows("Choose icon / "+context,graph.Rows.Values.Where(x=>x.Kind=="Icon"),graph.Icon(current),true,category);
    }
    private string? ImportIcon(AuditRow row)
    {
        if(row.Value is not PackGraphic graphic)return row.Id;
        if(androidDirectory==null){Status.Text="Locate the Android project first.";return null;}
        try{
            var dir=Path.Combine(androidDirectory,"app","src","main","res-catalogue","drawable-nodpi");
            if(!System.Text.RegularExpressions.Regex.IsMatch(graphic.Id,@"^pack_[a-z0-9_]+$"))throw new InvalidDataException("Invalid drawable ID.");
            var image=ArtScan.Load(graphic);
            Directory.CreateDirectory(dir);
            ArtScan.Save(image,Path.Combine(dir,graphic.Id+".png"),graphic.Category=="Backgrounds"?2048:256);
            iconCatalogueDirectory=null;
            if(GetIconCatalogue()?.Find(graphic.Id)==null)throw new InvalidDataException("Android catalogue could not read the imported image.");
            Status.Text="Imported "+graphic.Id+".png";
            return graphic.Id;
        }catch(Exception ex) when(ex is not OutOfMemoryException){ReportError(ex);return null;}
    }
}
