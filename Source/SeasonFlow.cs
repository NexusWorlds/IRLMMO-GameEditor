using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.Activities;

namespace IRLMMO.GameEditor;

internal partial class SeasonWorkspace
{
    bool newSeason;
    internal SeasonDefinition CurrentSeason=>doc;
    internal bool Pending=>dirty||loadingSeason;
    internal Dictionary<string,SeasonRead> Publications { get; init; }=new();
    internal string? PreferredId {get;init;}
    internal Action<string>? RememberId {get;init;}
    static SeasonDefinition Copy(SeasonDefinition value)=>JsonSerializer.Deserialize<SeasonDefinition>(
        JsonSerializer.SerializeToUtf8Bytes(value,JsonSerializerOptions.Web),JsonSerializerOptions.Web)!;

    internal void StartPreset(int index,DateTime now){
        var start=VancouverClock.Local(now).Date;
        var id=new[]{"frostlight","valentines","easter","halloween","custom","christmas"}[index];
        if(index==4){
            int number=2;
            while(Publications.ContainsKey(id))id="custom_"+number++;
        }
        var next=index==0?Festival():new SeasonDefinition{Id=id,Title=((ComboBoxItem)Preset.Items[index]).Content.ToString()!,Snow=index==5?60:0};
        next.Enabled=true;
        next.StaffOnly=true;
        next.StartsUtc=VancouverClock.ToUtc(start);
        next.EndsUtc=VancouverClock.ToUtc(start.AddDays(14));
        Publications.TryGetValue(id,out var existing);
        var previous=existing?.Event??(doc.Id==id&&doc.ServerRevision!=null?doc:null);
        next.ServerRevision=previous?.ServerRevision;
        next.MapPlan=previous?.MapPlan;
        if(next.MapPlan!=null)next.Links.RemoveAll(l=>l.Kind=="Dungeon");
        if(index==0){
            var year=start.Year;
            var light=new DateTimeOffset(VancouverClock.ToUtc(new DateTime(year,12,25)));
            if(start.Month==12&&now<light){
                next.EndsUtc=VancouverClock.ToUtc(new DateTime(year+1,1,2));
            }else light=new DateTimeOffset(VancouverClock.ToUtc(start.AddDays(7)));
            next.Project=new(){Edition=year.ToString(),CelebrationUtc=light};
            next.GuildProject=new(){Edition=year.ToString()};
            // Retain authored art and an attached arena on annual rollover. Never edit the map draft.
            if(previous!=null)next.Art=new(previous.Art);
            if(LocalEvents?.GetValueOrDefault(id) is {} local) previous=local;
            if(previous!=null){
                var preserved=Copy(previous);
                next.FestivalQuests=preserved.FestivalQuests;
                next.QuestBook=preserved.QuestBook;
                next.MarketOffers=preserved.MarketOffers;
            }
            SeasonalQuests.Prepare(next,snapshot(),true);
            next.Arena=ArenaProject?.Invoke()?.Workspace?.PublishedQueues!=null?null:previous?.Arena??DefaultArena();
        }
        next.Validate();
        ShowEvent(next,null);
        Preset.SelectedIndex=index;
        newSeason=true;
        dirty=true;
        if(existing!=null)guildSnapshot=GuildCheck.Capture(existing);
        UpdateGuildStatus();
        Status.Text=previous==null?"Defaults loaded locally. Review the audience, then choose Publish now.":
            "Defaults loaded locally. Publishing replaces the previous settings. Keeping the same edition and audience resumes progress.";
    }

    ArenaRules DefaultArena(){
        var project=ArenaProject?.Invoke();
        if(project!=null&&project.Dungeons.FirstOrDefault(x=>x.Id=="frostlight_snowgrounds"&&x.Arena!=null) is {} authored)
            return DungeonFiles.CompileArena(authored,project);
        using var input=typeof(SeasonWorkspace).Assembly.GetManifestResourceStream("season.snowgrounds")!;
        return JsonSerializer.Deserialize<ArenaRules>(input,JsonSerializerOptions.Web)??throw new InvalidDataException("Missing default Snowgrounds.");
    }

    void UpdateSeasonHeader(){
        var id=EventId.Text.Trim();
        var frost=id=="frostlight";
        var linked=doc.ServerRevision!=null&&!newSeason;
        PublishNow.IsEnabled=!initialPreset||dirty||newSeason;
        PushSettings.Visibility=linked?Visibility.Visible:Visibility.Collapsed;
        PublishNow.Visibility=linked?Visibility.Collapsed:Visibility.Visible;
        EventId.IsReadOnly=doc.ServerRevision!=null;
        foreach(var tab in new[]{CommunityTab,GuildTab,InvitationTab,ActivityTab,QuestTab})
            tab.Visibility=frost?Visibility.Visible:Visibility.Collapsed;
        SeasonTitle.Text=$"{EventName.Text}    /    {(EnabledFlag.IsChecked==true?(Staff.IsChecked==true?"Staff only":"Public"):"Disabled")}    /    "+
            (linked?"Editing published settings":newSeason?"New draft":"Local draft");
        SeasonHint.Text=linked?"Sync settings sends edits. Use the main editor sync to receive changes. ":
            newSeason?"Review dates and audience, then Publish now. ":"Choose a preset and Start new event, or use the main sync and Open synced event. ";
        if(frost)SeasonHint.Text+=$"Tree {(doc.Project==null?"off":doc.Project.Edition)}   /   Guild {(doc.GuildProject==null?"automatic":doc.GuildProject.Edition)}   /   Arena {(ArenaProject?.Invoke()?.Workspace?.PublishedQueues!=null?"queues":doc.Arena==null?"off":"on")}";
        else SeasonHint.Text+="Set locations in Maps & entry. Weather and outdoor artwork are optional.";
    }

    internal void AcceptIncoming(SeasonRead read){
        if(read.Event==null)return;
        int tab=Tabs.SelectedIndex;
        ShowEvent(Copy(read.Event),null);
        Preset.SelectedIndex=read.Info.Id switch{"frostlight"=>0,"valentines"=>1,"easter"=>2,"halloween"=>3,"christmas"=>5,_=>4};
        if(tab>=0&&((TabItem)Tabs.Items[tab]).Visibility==Visibility.Visible)Tabs.SelectedIndex=tab;
        guildSnapshot=GuildCheck.Capture(read);
        DisplayProgress(read.Info);
        UpdateGuildStatus();
        RememberId?.Invoke(read.Info.Id);
        Status.Text=$"Loaded published settings from {VancouverClock.Local(read.Info.AsOfUtc):yyyy-MM-dd HH:mm} Vancouver. Sync settings sends your changes.";
    }
    internal void ReceiveMainSync(string note){
        if(Pending||file!=null){
            guildSnapshot=Publications.TryGetValue(EventId.Text.Trim(),out var fresh)?GuildCheck.Capture(fresh):null;
            UpdateGuildStatus();
            Status.Text=note+" Local edits kept. Use Open synced event to switch copies.";
        }else if(!OpenLatest()){
            guildSnapshot=null;
            UpdateGuildStatus();
            Status.Text=note+" Current local settings kept.";
        }
    }
    internal bool OpenLatest(){
        var preferred=initialPreset?PreferredId:doc.Id;
        if(!Pending && LocalEvents!=null && (preferred!=null && LocalEvents.ContainsKey(preferred)||preferred==null&&LocalEvents.Count>0)){
            OpenLocal(preferred??LocalEvents.Keys.First());
            return true;
        }
        if(!Publications.TryGetValue(initialPreset?PreferredId??doc.Id:doc.Id,out var match))
            match=Publications.Values.OrderByDescending(r=>r.Event!.Status(DateTime.UtcNow).StartsWith("Active")).FirstOrDefault();
        if(match==null||Pending)return false;
        AcceptIncoming(match);
        return true;
    }

    void PickSynced(object sender,RoutedEventArgs args){
        var menu=new ContextMenu{PlacementTarget=(Button)sender};
        if(LocalEvents!=null)foreach(var entry in LocalEvents.Values.OrderBy(x=>x.Id)){
            var local=new MenuItem{Header=entry.Title+"   /   Pending edits"};
            local.Click+=(_,_)=>{if(CanLeave())OpenLocal(entry.Id);};
            menu.Items.Add(local);
        }
        foreach(var read in Publications.Values.OrderBy(x=>x.Info.Id)){
            var item=new MenuItem{Header=$"{read.Event!.Title}   /   {read.Info.Id}   /   {read.Event.Status(DateTime.UtcNow)}"};
            item.Click+=(_,_)=>{if(CanLeave()){if(LocalEvents?.ContainsKey(read.Info.Id)==true)OpenLocal(read.Info.Id);else AcceptIncoming(read);}};
            menu.Items.Add(item);
        }
        if(menu.Items.Count==0)menu.Items.Add(new MenuItem{Header="No synced events. Use the main sync or More > Reload from server.",IsEnabled=false});
        menu.IsOpen=true;
    }
    void SeasonTools(object sender,RoutedEventArgs args){
        var menu=new ContextMenu{PlacementTarget=(Button)sender};
        void Add(string name,RoutedEventHandler act){
            var item=new MenuItem{Header=name};item.Click+=(_,_)=>act(sender,args);menu.Items.Add(item);
        }
        Add("Reload from server",PullSeason);
        Add("Export season",Export);
        if(EventId.Text.Trim()=="frostlight"&&ArenaProject?.Invoke()?.Workspace?.PublishedQueues==null)Add("Legacy arena attachment",EditArena);
        var review=new MenuItem{Header="Review publication and map options"};
        review.Click+=PublishSeason;
        menu.Items.Add(review);
        menu.IsOpen=true;
    }
}

public partial class MainWindow
{
    Dictionary<string,SeasonRead> seasonsById=new();

    internal static Dictionary<string,SeasonRead>? ExtractSeasons(ContentSnapshot snapshot,List<string>? deferred=null){
        if(snapshot.AdditionalFields==null||!snapshot.AdditionalFields.Remove("seasonalEvents",out var list))return null;
        var result=new Dictionary<string,SeasonRead>();
        foreach(var item in list.EnumerateArray()){
            var info=item.GetProperty("info").Deserialize<SeasonStatus>(JsonSerializerOptions.Web)??throw new InvalidDataException();
            if(!info.Published||info.Revision?.Length!=64)throw new InvalidDataException("Invalid season revision.");
            var archive=item.GetProperty("archive");
            if(archive.ValueKind==JsonValueKind.Null&&deferred!=null){deferred.Add(info.Id);continue;}
            var doc=SeasonSync.Decode(archive.GetBytesFromBase64(),info);
            result.Add(info.Id,new(info,doc));
        }
        return result;
    }

    string SyncSeasonalSnapshot(ContentSnapshot snapshot,bool offline,List<string>? deferred=null){
        seasonsById.Clear();
        try{
            var list=ExtractSeasons(snapshot,deferred??new());
            if(list==null)return "Seasonal settings unavailable. Check server 760 and release permissions, or use More > Reload from server.";
            foreach(var row in list)seasonsById.Add(row.Key,row.Value);
            return $"{(offline?"Cached":"Synced")} {list.Count} seasonal event(s).";
        }catch(Exception ex){
            return "Could not load seasonal events. "+ex.Message;
        }
    }
    string? recentSeason;
    SeasonWorkspace OpenSeasons()=>new(androidDirectory,storage.DraftsDirectory,()=>working){
        ReadSeason=ReadSeasonFromPortal,PublishFestival=SendFestival,ArenaProject=()=>dungeonProject,QueueManager=()=>ManageQueues(),
        Publications=seasonsById,PreferredId=recentSeason,LocalEvents=State.Edits,
        RememberId=id=>{recentSeason=State.RecentEvent=id;},
        WorkspaceChanged=()=>draftDirty=true
    };
}
