using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

internal partial class SeasonWorkspace
{
    internal static SeasonDefinition Festival()=>new(){
        Id="frostlight",Title="Frostlight Festival",Enabled=false,StaffOnly=true,
        Links=[
            new("Dungeon","frostlight_bellrunner"),
            new("Dungeon","frostlight_forest"),
            new("Dungeon","frostlight_market_preview"),
            new("NPC","adventure.frostlight_bellrunner.santa"),
            new("Quest","adventure.frostlight_bellrunner.heart_of_frostlight"),
            new("Vendor","adventure.frostlight_market_preview.merchant"),
            new("World boss","kragthorn"),
            new("Currency","frostlight"),
            new("Reward item","frostlight.idol"),
            new("Reward item","frostlight.winterberry_sprig"),
            new("Reward item","frostlight.rimeglass_shard"),
            new("Reward item","frostlight.solstice_ember"),
            new("Reward item","world_boss_pet_cage_pip"),
            new("Reward item","companion_pet_pip"),
            new("Reward item","frostlight_warrior_ring"),
            new("Reward item","frostlight_paladin_ring"),
            new("Reward item","frostlight_dark_knight_ring"),
            new("Reward item","frostlight_hunter_ring"),
            new("Reward item","frostlight_bard_ring"),
            new("Reward item","frostlight_chloromancer_ring"),
            new("Reward item","frostlight_mage_ring"),
            new("Reward item","frostlight_priest_ring"),
            new("Reward item","frostlight_necromancer_ring"),
            new("Reward item","frostlight_warlock_ring"),
            new("Reward item","item.home.furniture.frostlight_gifts"),
            new("Reward item","item.home.furniture.frostlight_stool"),
            new("Reward item","item.home.furniture.frostlight_sapling"),
            new("Reward item","item.home.furniture.frostlight_stockings"),
            new("Reward item","item.home.furniture.frostlight_star"),
            new("Reward item","item.home.furniture.frostlight_garland"),
            new("Reward item","item.home.furniture.frostlight_icicles"),
            new("Reward item","item.home.furniture.frostlight_lights"),
            new("Reward item","item.home.furniture.frostlight_bell_wreath"),
            new("Reward item","item.home.furniture.frostlight_ice_wreath"),
            new("Reward item","item.home.furniture.frostlight_pine"),
            new("Reward item","item.home.furniture.frostlight_snowman"),
            new("Reward item","item.home.furniture.frostlight_tree"),
            new("Reward item","item.home.furniture.frostlight_antlers"),
            new("Reward item","item.home.furniture.frostlight_tapestry"),
            new("Reward item","item.home.furniture.frostlight_sleigh"),
            new("Reward item","item.home.furniture.frostlight_tree_grand")
        ]
    };

    internal Func<SeasonDefinition,Action<string>,bool,Task<string?>>? PublishFestival {get;set;}
    async void PublishSeason(object sender,RoutedEventArgs e)
    {
        try{
            Collect();
            if(PublishFestival==null)
                throw new InvalidOperationException("Open Seasonal Events from the main editor to publish.");
            if(doc.Id=="frostlight" && doc.Enabled && !Festival().Links.Where(l=>l.Kind!="Dungeon").All(doc.Links.Contains))
                throw new InvalidDataException("Restore the required links before enabling Frostlight. A new Frostlight preset contains the complete list.");
            SaveToWorkspace();
            publishingSeason=true;
            IsEnabled=false;
            bool review=(newSeason&&doc.ServerRevision!=null)||sender is MenuItem;
            var receipt=await PublishFestival(doc,message=>Status.Text=message,review);
            if(receipt!=null){
                initialPreset=false;
                newSeason=false;
                dirty=false;
                RememberId?.Invoke(doc.Id);
                LocalEvents?.Remove(doc.Id);
                WorkspaceChanged?.Invoke();
                Publications[doc.Id]=new(new(doc.Id,true,doc.ServerRevision,doc.Enabled,doc.StaffOnly,
                    doc.Project?.Key,doc.Project?.Edition,doc.Project?.Title,0,0,0,0,DateTimeOffset.UtcNow),Copy(doc));
                guildSnapshot=null;
                RefreshSeasonMaps();
                UpdateGuildStatus();
                await LoadSeason(true,true,inspectOnly:true);
                if(guildSnapshot?.Info.Revision!=doc.ServerRevision||guildSnapshot==null)
                    receipt+=" Read-back unconfirmed. Use the main sync to check the latest revision.";
            }
            Status.Text=receipt??"Cancelled. Server unchanged.";
        }catch(Exception error){Status.Text=error.Message;}
        finally{publishingSeason=false;IsEnabled=true;}
    }
}

public partial class MainWindow
{
    async Task<string?> SendFestival(SeasonDefinition doc,Action<string> status,bool review)
    {
        try{return await ApplySeason(doc,status,review);}
        catch(UnauthorizedAccessException){
            dungeonKey="";
            if(review)throw;
            return await ApplySeason(doc,status,true);
        }
    }

    async Task<string?> ApplySeason(SeasonDefinition doc,Action<string> status,bool review)
    {
        if(State.PublishedQueues!=null)doc.Arena=null;
        var panel=new StackPanel();
        var site=new TextBox{Text=editorPortalAddress};
        panel.Children.Add(ExplainRelease(site,"Staff portal","Use your trusted staff portal and the Manage dungeon releases upload code."));
        var code=new PasswordBox{MaxLength=64,Padding=new Thickness(5)};
        panel.Children.Add(ExplainRelease(code,"Dungeon upload code","Get a one-hour code in Dungeon testing. Use the default portal on your trusted LAN or HTTPS."));
        if(dungeonPortal==site.Text)code.Password=dungeonKey;
        site.TextChanged+=(_,_)=>code.Clear();
        var frost=doc.Id=="frostlight";
        var audience=!doc.Enabled?"Disable event":doc.StaffOnly?"Apply for staff":"Apply for everyone";
        panel.Children.Add(new TextBlock{Text=doc.Title+" / "+doc.Id+"\n"+audience+"\n"+doc.Status(DateTime.UtcNow)+" now (Vancouver time).\n"+
            (frost?(doc.Project==null?"Community Tree off":$"Community Tree / {doc.Project.Title} / {doc.Project.Edition} / celebration {VancouverClock.Local(doc.Project.CelebrationUtc):yyyy-MM-dd HH:mm} Vancouver")+"\n"+
            SeasonWorkspace.GuildSummary(doc.GuildProject)+"\n"+
            (State.PublishedQueues!=null?"Arena services managed in Arena queues":doc.Arena==null?"Snowball Fight off":doc.Arena.Title+" enabled")+"\n"+
            $"The whole festival shares this calendar and audience. Existing rewards and balances stay with their owners."+
            (doc.Enabled&&doc.StaffOnly?" Public access closes. Staff tests use real inventory, XP and tokens.":""):$"Outdoor art and weather / {doc.Art.Count} replacements. Only one outdoor pack can be active."),
            TextWrapping=TextWrapping.Wrap,MaxWidth=420,Margin=new Thickness(4,12,4,4)});
        var pending=FestivalMapUpload.PendingMaps(doc,dungeonProject);
        var upload=new CheckBox{Content=$"Send {pending.Length} new or edited maps to Test first",Margin=new Thickness(4,4,4,6)};
        if(doc.Plan.Maps.Length>0||doc.Plan.Closed?.Length>0){
            panel.Children.Add(new TextBlock{MaxWidth=420,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,10),
                Text=FestivalMapUpload.Summary(doc,dungeonProject)});
            if(doc.Enabled&&doc.StaffOnly&&pending.Length>0){
                upload.IsEnabled=FestivalMapUpload.HasMaps(dungeonProject,doc);
                panel.Children.Add(upload);
                panel.Children.Add(new TextBlock{MaxWidth=420,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,0,4,10),
                    Text="Uploads end active runs and return changed maps to Test, including permanent maps. Unchecked uses server releases.\n"+
                        string.Join(", ",pending.Select(m=>m.Name))});
            }
        }
        if(review&&doc.ServerRevision!=null)
            panel.Children.Add(new TextBlock{Text="Applying this draft replaces settings for this event ID. The current edition and audience determine which progress you will see.",TextWrapping=TextWrapping.Wrap,MaxWidth=420,Margin=new Thickness(4,4,4,10)});
        panel.Margin=new Thickness(16);
        var dialog=new Window{Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Title="Publish seasonal event",MaxHeight=SystemParameters.WorkArea.Height*0.9,
            Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},SizeToContent=SizeToContent.WidthAndHeight,ResizeMode=ResizeMode.NoResize};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var send=Button(audience,()=>dialog.DialogResult=true);
        send.IsEnabled=ServerSnapshotClient.IsConnectionKey(code.Password.Trim());
        code.PasswordChanged+=(_,_)=>send.IsEnabled=ServerSnapshotClient.IsConnectionKey(code.Password.Trim());
        buttons.Children.Add(send);
        buttons.Children.Add(new Button{Content="Cancel",IsCancel=true,IsDefault=true,Padding=new Thickness(10,5,10,5)});
        panel.Children.Add(buttons);
        // An ordinary settings change can use the current upload session directly.
        var known=seasonsById.GetValueOrDefault(doc.Id);
        bool quick=doc.ServerRevision!=null&&known?.Info.Revision==doc.ServerRevision&&
            known.Info.Enabled==doc.Enabled&&known.Info.StaffOnly==doc.StaffOnly&&
            known.Event?.StartsUtc==doc.StartsUtc&&known.Event?.EndsUtc==doc.EndsUtc&&
            known.Event?.GuildProject?.Key==doc.GuildProject?.Key&&known.Event?.GuildProject?.Edition==doc.GuildProject?.Edition&&
            !known.Info.ChangesJournal(doc)&&send.IsEnabled;
        if(doc.ServerRevision==null&&doc.StaffOnly&&doc.Enabled&&send.IsEnabled)quick=true;
        if((review||!quick||pending.Length>0||WorkspaceState.Hash(known?.Event?.MapPlan)!=WorkspaceState.Hash(doc.MapPlan))&&dialog.ShowDialog()!=true)return null;
        var portal=ServerSnapshotClient.PortalAddress(site.Text);
        status("Checking the latest published revision...");
        var before=await SeasonSync.Read(portal,code.Password.Trim(),doc.Id,true);
        var prior=before.Info;
        if(prior.Revision!=doc.ServerRevision)
            throw new InvalidOperationException("This draft is not based on the current publication. Save your local work and use More > Reload from server before applying changes.");
        if(before.Event?.GuildProject is {} old&&(doc.GuildProject?.Key!=old.Key||doc.GuildProject?.Edition!=old.Edition||doc.StaffOnly!=prior.StaffOnly)
            &&MessageBox.Show(this,$"This switches away from {old.Title}, edition {old.Edition}. Its progress and trophies stay with that edition and audience. Continue?",
            "Change guild project",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return null;
        if(prior.ChangesJournal(doc)&&MessageBox.Show(this,
            $"The published project is {prior.Title}, edition {prior.Edition} ({(prior.StaffOnly?"staff":"public")}), with {prior.Total:N0} Spirit. "+
            (doc.Project==null?"Publishing will detach it.":"This change selects a separate progress journal.")+
            " Previous contributions remain in the original journal. Continue?",
            "Change community project",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return null;
        var includeMaps=doc.Enabled && doc.StaffOnly && upload.IsChecked==true;
        status(includeMaps ? "Checking selected maps and event settings..." : "Checking the festival...");
        var result=await FestivalMapUpload.Publish(portal,code.Password.Trim(),doc,dungeonProject,baseline,working,
            includeMaps ? FestivalMapUpload.Images(AppContext.BaseDirectory) : null,status,confirmedMap:AcceptMapUpload);
        if(doc.Arena is {MapId:{} arenaId,Layout:not null} && dungeonProject.Dungeons.FirstOrDefault(m=>m.Id==arenaId) is {} source){
            // Only acknowledge the attached layout. Editing the map after attaching it must stay pending.
            try{
                var compiled=DungeonFiles.CompileArena(source,dungeonProject);
                if(WorkspaceState.Hash(compiled)==WorkspaceState.Hash(doc.Arena))
                    State.Maps[arenaId]=MapBaseline.Create(source,"Season",doc.ServerRevision!);
            }catch(InvalidDataException){/* Unattached changes remain local. */}
        }
        dungeonPortal=editorPortalAddress=portal.AbsoluteUri;dungeonKey=code.Password.Trim();
        return result;
    }
}