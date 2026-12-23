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

    internal Func<SeasonDefinition,Action<string>,Task<string?>>? PublishFestival {get;set;}
    async void PublishSeason(object sender,RoutedEventArgs e)
    {
        try{
            Collect();
            if(doc.Id!="frostlight"||PublishFestival==null)
                throw new InvalidOperationException("Select Frostlight Festival and click New event, or open a saved Frostlight draft.");
            if(doc.Enabled && !Festival().Links.All(doc.Links.Contains))
                throw new InvalidDataException("Restore the required links before enabling Frostlight. A new Frostlight preset contains the complete list.");
            IsEnabled=false;
            var receipt=await PublishFestival(doc,message=>Status.Text=message);
            if(receipt!=null){
                initialPreset=false;
                await LoadSeason(false,true);
            }
            Status.Text=receipt??"Cancelled. Server unchanged.";
        }catch(Exception error){Status.Text=error.Message;}
        finally{IsEnabled=true;}
    }
}

public partial class MainWindow
{
    async Task<string?> SendFestival(SeasonDefinition doc,Action<string> status)
    {
        var panel=new StackPanel();
        var site=new TextBox{Text=editorPortalAddress};
        panel.Children.Add(ExplainRelease(site,"Staff portal","Use your trusted staff portal and the Manage dungeon releases upload code."));
        var code=new PasswordBox{MaxLength=64,Padding=new Thickness(5)};
        panel.Children.Add(ExplainRelease(code,"Dungeon upload code","Get a one-hour code in Dungeon testing. Use the default portal on your trusted LAN or HTTPS."));
        if(dungeonPortal==site.Text)code.Password=dungeonKey;
        site.TextChanged+=(_,_)=>code.Clear();
        var audience=!doc.Enabled?"Disable Frostlight":doc.StaffOnly?"Apply for staff":"Apply for everyone";
        panel.Children.Add(new TextBlock{Text=audience+"\n"+doc.Status(DateTime.UtcNow)+" now (UTC).\n"+
            (doc.Project==null?"Project off. ":doc.Project.Title+" / "+doc.Project.Edition+" / celebration "+doc.Project.CelebrationUtc.ToString("u")+" . ")+(doc.Arena==null?"Snowball Fight off. ":doc.Arena.Title+" enabled. ")+"Applies the schedule, linked maps, Santa, market, world boss, token display and outdoor pack. Existing rewards and balances stay with their owners."+
            (doc.Enabled&&doc.StaffOnly?" Public boss summons remain closed during staff previews.":""),
            TextWrapping=TextWrapping.Wrap,MaxWidth=420,Margin=new Thickness(4,12,4,4)});
        var upload=new CheckBox{Content="Send all 3 maps to Test before applying",Margin=new Thickness(4,4,4,6)};
        if(doc.Enabled && doc.StaffOnly){
            upload.IsEnabled=FestivalMapUpload.HasMaps(dungeonProject);
            panel.Children.Add(upload);
            panel.Children.Add(new TextBlock{MaxWidth=420,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,0,4,10),
                Text=upload.IsEnabled
                    ? "Use Village, Forest and Market from "+Path.GetFileName(draftPath)+". Changed uploads replace server revisions, end their runs and return those maps to Test. Leave unchecked for schedule changes.\n"+FestivalMapUpload.RouteSummary(dungeonProject)
                    : "The current project lacks Frostlight maps. Use Open draft on the main toolbar to open Frostlight Festival.draft.json."});
        }
        panel.Margin=new Thickness(16);
        var dialog=new Window{Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Title="Publish Frostlight",Content=panel,SizeToContent=SizeToContent.WidthAndHeight,ResizeMode=ResizeMode.NoResize};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var send=Button(audience,()=>dialog.DialogResult=true);
        send.IsEnabled=ServerSnapshotClient.IsConnectionKey(code.Password.Trim());
        code.PasswordChanged+=(_,_)=>send.IsEnabled=ServerSnapshotClient.IsConnectionKey(code.Password.Trim());
        buttons.Children.Add(send);
        buttons.Children.Add(new Button{Content="Cancel",IsCancel=true,IsDefault=true,Padding=new Thickness(10,5,10,5)});
        panel.Children.Add(buttons);
        if(dialog.ShowDialog()!=true)return null;
        var portal=ServerSnapshotClient.PortalAddress(site.Text);
        status("Checking the latest published revision...");
        var prior=(await SeasonSync.Read(portal,code.Password.Trim(),doc.Id,false)).Info;
        if(prior.Revision!=doc.ServerRevision)
            throw new InvalidOperationException("This draft is not based on the current publication. Save your local work and use Sync from server before applying changes.");
        if(prior.ChangesJournal(doc)&&MessageBox.Show(this,
            $"The published project is {prior.Title}, edition {prior.Edition} ({(prior.StaffOnly?"staff":"public")}), with {prior.Total:N0} Spirit. "+
            (doc.Project==null?"Publishing will detach it.":"This change selects a separate progress journal.")+
            " Previous contributions remain in the original journal. Continue?",
            "Change community project",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return null;
        var includeMaps=doc.Enabled && doc.StaffOnly && upload.IsChecked==true;
        status(includeMaps ? "Checking the three maps and the festival..." : "Checking the festival...");
        var result=await FestivalMapUpload.Publish(portal,code.Password.Trim(),doc,dungeonProject,baseline,working,
            includeMaps ? FestivalMapUpload.Images(AppContext.BaseDirectory) : null,status);
        dungeonPortal=editorPortalAddress=portal.AbsoluteUri;dungeonKey=code.Password.Trim();
        return result;
    }
}