using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.Activities;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    sealed class LocationTransport : HttpMessageHandler {
        public List<string> Calls=[];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
            var bytes=await request.Content!.ReadAsByteArrayAsync(ct);
            using var zip=new ZipArchive(new MemoryStream(bytes));
            var header=zip.GetEntry("definition.json");
            using var data=JsonDocument.Parse((header??zip.GetEntry("dungeon.json")!).Open());
            var meta=header==null?data.RootElement.GetProperty("dungeon"):data.RootElement;
            var id=meta.GetProperty("id").GetString()!;
            Calls.Add(id);
            if(header!=null){
                Check(meta.GetProperty("schema").GetInt32()==2,"New map schema");
                Check(meta.GetProperty("mapPlan").GetProperty("entry").GetString()=="snow_bridge","Entry sent");
                File.WriteAllBytes("event-maps.zip",bytes);
            }else Check(meta.GetProperty("eventMap").GetBoolean(),"Unassigned event map must default closed");
            var revision=Convert.ToHexStringLower(SHA256.HashData(bytes));
            return new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{id,name=id,stage=header==null?"Test":"Staff only",revision}))};
        }
    }

    static void CheckLocations(){
        var project=new DungeonProject{Workspace=new()};
        DungeonDefinition Add(string id,string name,MapKind kind){
            var map=new DungeonDefinition{Id=id,Name=name,Width=12,Height=12,Entrance=new(2,2),Exit=new(10,10)};
            Check(map.ChangeType(kind,project)==null,"Type");
            for(int x=0;x<12;x++)for(int y=0;y<12;y++)
                map.Paint(new(x,y),DungeonLayer.Floor,new(){Cell=new(x,y),Layer=DungeonLayer.Floor});
            project.Dungeons.Add(map);
            return map;
        }
        var ridge=Add("ridge","North Ridge",MapKind.AdventureZone);
        var bridge=Add("snow_bridge","Snow Bridge",MapKind.Event);
        bridge.Zone=new(20,40,false);
        Add("vault","Sealed Vault",MapKind.Dungeon);
        Add("arena","Sparring Ring",MapKind.Arena);
        project.Workspace.Maps[ridge.Id]=MapBaseline.Create(ridge,"Published",new string('a',64));
        var page=new SeasonWorkspace(null,Environment.CurrentDirectory,()=>new()){ArenaProject=()=>project,LocalEvents=new()};
        var doc=new SeasonDefinition{Id="solstice",Title="Solstice",Enabled=true,StaffOnly=true};
        page.ShowEvent(doc,null);
        page.MapsTab.IsSelected=true;
        Check(!page.Pending&&doc.MapPlan==null,"Navigation must be clean");
        DockPanel Row(string id)=>page.MapRows.Children.OfType<Border>().Select(b=>(DockPanel)b.Child)
            .Single(r=>r.Children.OfType<CheckBox>().Single().ToolTip.ToString()==id);
        void Toggle(string id){
            var c=Row(id).Children.OfType<CheckBox>().Single();c.IsChecked=!c.IsChecked;c.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Toggle(ridge.Id);
        Row(ridge.Id).Children.OfType<ComboBox>().Single().SelectedIndex=1;
        Toggle(bridge.Id);
        page.EntryPicker.SelectedValue=bridge.Id;
        Check(doc.Plan.Entry==bridge.Id&&doc.Plan.Maps[0].Permanent&&doc.Plan.Maps.Length==2,"UI selection");
        Check(page.EntryPicker.Items.Count==2&&page.MapRows.Children.Count==3,"Exclude arenas and private entrances");
        Shot(page,1190,750,"season-maps.png");
        page.SaveToWorkspace();
        Check(page.LocalEvents[doc.Id].Plan.Entry==bridge.Id,"Persist season maps");
        var transport=new LocationTransport();
        void Send()=>FestivalMapUpload.Publish(new Uri("https://portal.invalid/"),new string('A',64),doc,project,new(),new(),
            new DungeonImages(Environment.CurrentDirectory),Console.WriteLine,transport).GetAwaiter().GetResult();
        Send();
        Check(transport.Calls.SequenceEqual(["snow_bridge","solstice"]),"Skip unchanged and unlinked maps");
        var info=new SeasonStatus(doc.Id,true,doc.ServerRevision,true,true,null,null,null,0,0,0,0,DateTimeOffset.UtcNow);
        var restored=SeasonSync.Decode(File.ReadAllBytes("event-maps.zip"),info);
        Check(WorkspaceState.Hash(restored.Plan)==WorkspaceState.Hash(doc.Plan),"Round trip");
        page.Publications[doc.Id]=new(info,restored);
        Toggle(bridge.Id);
        Check(doc.Plan.Entry==ridge.Id&&doc.Plan.Closed!.Contains(bridge.Id),"Detached map stays closed");
        doc.Export("detached.zip");
        Check(doc.Plan.Allows(ridge.Id,false,true,false)&&!doc.Plan.Allows(bridge.Id,true,false,true),"Detached and year-round access");
        Toggle(bridge.Id);
        Check(doc.Plan.Closed==null,"Reattach");
        doc.MapPlan=new([new("vault")],"vault");
        try{Send();throw new Exception("Invalid entrance");}catch(InvalidDataException){}
        doc.MapPlan=new([new("missing")],"missing");
        try{Send();throw new Exception("Missing accepted");}catch(InvalidDataException){}
        Check(transport.Calls.Count==2,"Rejected before any writes");
        var frost=SeasonWorkspace.Festival();
        frost.Export("legacy.zip");
        frost.MapPlan=new([new(bridge.Id),new(ridge.Id,true)],bridge.Id,bridge.Id,SeasonMapPlan.Defaults("frostlight").Ids.ToArray());
        frost.Links.RemoveAll(l=>l.Kind=="Dungeon");frost.Export("custom-frost.zip");
        Console.WriteLine("PASS map catalogue UI, access, entry, workspace, selective publication, sync, detach and invalid selection");
    }
}
