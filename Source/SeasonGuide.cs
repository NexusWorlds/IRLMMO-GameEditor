using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IRLMMO.Activities;

namespace IRLMMO.GameEditor;

internal partial class SeasonWorkspace
{
    internal static string GuildSummary(GuildProjectRules? project)=>project==null
        ? "Automatic Snowman on server 761 when enabled"
        : $"Guild project / {project.Title} / edition {project.Edition} / temporary courtyard {(project.TemporaryCourt?"on":"off")}";

    // Sync loads the editable object into the form. Freeze the values used for comparison first.
    sealed record GuildCheck(SeasonStatus Info, string Summary, string? Settings, string Advice)
    {
        internal static string CompareKey(GuildProjectRules? project,bool enabled,bool staff,DateTime? start,DateTime? end)
            =>JsonSerializer.Serialize(new { project,enabled,staff,start,end });

        internal static GuildCheck Capture(SeasonRead result){
            var info=result.Info;
            if(!info.Published)return new(info,"No published season at this portal.",null,"Verify the portal before publishing a new season.");
            if(result.Event is not {} season)return new(info,"Guild settings unknown.",null,"Use Check published settings to read the full event.");
            var now=info.AsOfUtc.UtcDateTime;
            var summary=$"{GuildSummary(season.GuildProject)} / {season.Status(now)}";
            var advice=new List<string>();
            if(season.GuildProject==null)advice.Add("This server did not confirm a guild site. Check server 761 and the Frostlight calendar.");
            if(!season.Enabled)advice.Add("Enable event is off. Check Schedule & snowfall before publishing.");
            if(now<season.StartsUtc)advice.Add($"Opens {VancouverClock.Display(season.StartsUtc):yyyy-MM-dd HH:mm} Vancouver.");
            if(now>=season.EndsUtc)advice.Add($"Closed {VancouverClock.Display(season.EndsUtc):yyyy-MM-dd HH:mm} Vancouver. Check the end date and year.");
            if(season.StaffOnly)advice.Add("Staff access requires a staff role, MFA and Dungeon Testing permission on the playing account.");
            if(advice.Count==0)advice.Add("Calendar open to everyone. Test the star with Edit Mode off. Player access and progress are checked in game.");
            return new(info,summary,CompareKey(season.GuildProject,season.Enabled,season.StaffOnly,season.StartsUtc,season.EndsUtc),string.Join(" ",advice));
        }
    }
    GuildCheck? guildSnapshot;
    void UpdateGuildStatus(){
        UpdateSeasonHeader();
        var enabled=EnabledFlag.IsChecked==true;
        var staff=Staff.IsChecked==true;
        GuildLocal.Text=$"Local draft   /   {GuildSummary(doc.GuildProject)}   /   {(enabled?"enabled":"disabled")}   /   {(staff?"staff only":"public")}";
        GuildAdvice.Text="";
        if(EventId.Text.Trim()!="frostlight"){
            GuildRemote.Text="The Snowman belongs to Frostlight.";
            return;
        }
        if(guildSnapshot is not {} check){
            GuildRemote.Text="Published settings unknown. Check the server before you edit.";
            return;
        }
        GuildRemote.Text=$"Published   /   {check.Summary}\nChecked {VancouverClock.Local(check.Info.AsOfUtc):yyyy-MM-dd HH:mm:ss} Vancouver";
        GuildAdvice.Text=check.Advice;
        if(check.Settings==null)return;
        if(doc.ServerRevision!=check.Info.Revision)
            GuildAdvice.Text+=" Different base revision. Save your work, reload and reapply edits before publishing.";
        try{
            var local=GuildCheck.CompareKey(doc.GuildProject,enabled,staff,Date(Start,StartTime,doc.StartsUtc),Date(End,EndTime,doc.EndsUtc));
            GuildRemote.Text+=local==check.Settings&&invalidGuildInputs.Count==0
                ?"   /   Guild settings and schedule match."
                :"   /   Guild settings or schedule differ.";
        }catch(InvalidDataException error){GuildAdvice.Text+=" "+error.Message;}
    }

    Expander closedHelp=null!;
    void ShowClosedHelp(object sender,RoutedEventArgs args){
        Tabs.SelectedItem=GuideTab;
        closedHelp.IsExpanded=true;
        GuideScroll.UpdateLayout();
        GuideScroll.ScrollToVerticalOffset(closedHelp.TranslatePoint(new Point(),GuideTopics).Y+GuideTopics.TranslatePoint(new Point(),GuideScroll).Y+GuideScroll.VerticalOffset);
    }

    void BuildSeasonGuide(){
        Expander Topic(string title,bool expanded,params (string Heading,string Body)[] entries){
            var body=new StackPanel{Margin=new Thickness(22,2,12,12)};
            foreach(var (heading,text) in entries){
                body.Children.Add(new TextBlock{Text=heading,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,9,0,2),Foreground=Brushes.Teal});
                body.Children.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=14});
            }
            var topic=new Expander{Header=new TextBlock{Text=title,FontSize=16,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap},
                Content=body,IsExpanded=expanded,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                Padding=new Thickness(10),Margin=new Thickness(0,0,0,8),Background = WebsiteTheme.Card,BorderBrush=Brushes.LightGray,BorderThickness=new Thickness(1)};
            GuideTopics.Children.Add(topic);
            return topic;
        }
        Topic("Every seasonal event",true,
            ("Start new event","Pick a preset and choose Start new event. Defaults are enabled for staff from today in Vancouver. Review the audience and dates. Custom needs a unique ID and a name. Each event uses a single outdoor pack. Schedule events in separate windows."),
            ("Publish now","Send the new season with Publish now. A Dungeon testing code with Manage dungeon releases authorizes publication. Leave Staff only selected for tests. Public play requires clearing Staff only and sending the change."),
            ("Change a running event","Choose Connect to server > Pull current content to receive events on server 760 or later. Large packs may need a Dungeon testing code. Open synced event selects one. Adjust any settings, then choose Sync settings to send them. Keep project IDs and editions to continue progress. Clear Enable event and sync to close early."),
            ("Keep a local copy","Edits autosave to your workspace. Use Workspace > Create recovery copy before replacing any local changes. More > Export season creates a server package."),
            ("What the preset includes","Every season has dates, audience, weather and artwork. Frostlight also includes its linked content, Tree, Snowman and arena. New themes begin with original outdoor artwork. Replace images in Seasonal artwork before publishing your own look."));
        Topic("Frostlight   /   Set up and verify the Snowman",false,
            ("1   Start from the right copy","Your seasonal edits autosave in the main workspace. In Guild project, Check published settings reads the server without replacing your work. Reload from server loads the whole published season into the editor. Use the same staff portal and a Dungeon testing code with Manage dungeon releases."),
            ("2   Check the calendar","In Schedule & snowfall, keep the event ID frostlight. Select Enable event, choose Staff only or public and set the Vancouver dates. The start counts and the end does not. A blank date leaves that side open. Check schedule tests the draft using this PC's clock."),
            ("3   Review the automatic site","Frostlight automatically shows the first mound at the star for eligible guilds. No placement or delivery is needed. Guild project lets you change the edition, targets, guardian and trophy. Guild courtyard snow controls weather only."),
            ("4   Publish and read it back","Use Workspace to create a recovery copy. Export season creates a local ZIP. Use Publish now for a new event or Sync settings for changes. Check both project editions and the audience first. With a valid code, changes can apply immediately. Leave map uploads unchecked for settings changes. In Guild project, check the published settings and Vancouver time again."),
            ("5   Test on Android, then Desktop","Use a guild member. Open Social > Guild Hall, enter the courtyard and turn Edit Mode off. Approach the painted star and tap or click it, or choose Courtyard star in the hall menu. The mound should already be visible at zero deliveries. Pack and deliver snow to advance construction."));
        closedHelp=Topic("The project is closed, or the star looks empty",false,
            ("Read the published copy","Choose Guild project > Check published settings. Confirm the same portal you published to and check the timestamp. A failed read means the state is unknown. Renew the Dungeon testing code if necessary. Community project > Refresh progress checks the Tree only."),
            ("Missing or disabled","Server 761 supplies the Snowman even for older enabled Frostlight publications. Check your server build and reload the settings. If disabled, check Enable event. Review the entire season before publishing again."),
            ("Scheduled or ended","Check both years and the exact Vancouver times. Wait for the opening or correct the intended dates and republish. Extending the same run uses the same Edition."),
            ("Active for staff","Sign in to the game with MFA, a staff role and Dungeon Testing permission. The editor upload code alone cannot grant access in game. Clearing Staff only and publishing opens the entire festival to the public during the calendar window."),
            ("Active for everyone","Confirm that the editor and game use the same server. Re-enter the courtyard. Check guild membership, temporary access below guild level 12 and Edit Mode. Move older furniture covering the star. Verify Snowman support on GameServer 761, Android 761 and Desktop 0.0.168 or later. The editor cannot verify an individual session."));
        Topic("Close the festival and return next year",false,
            ("Archive the final version","Save a dated copy of the season and the associated workspace. Let the Vancouver end pass, or clear Enable event and publish to close early. Verify access on both clients. Closing Frostlight hides the site. Previously earned trophies remain with the guild."),
            ("Resume or start fresh","Use the main sync first. Keep the event and project IDs stable. Keep Edition to resume the same run. For a fresh year, change Guild project > Edition, for example 2026 to 2027. Set the Tree's Edition separately in Community project and update Celebration (Vancouver) within the new window. Changing the dates alone reuses progress."),
            ("Test before public release","Staff and public progress and trophies are separate. Testers spend real items and earn real XP and tokens. Use a separate test server if players are already in the festival. Switching the live season to Staff only hides the whole event from ordinary players."),
            ("Reopen","Review the calendar, audience, projects, activities, artwork and map releases. Enable and publish. Repeat the read-back and in-game checks above. Test two guilds to verify separate progress. Save a fresh copy after publishing."));
        Topic("Gathering, crafting and visual stages",false,
            ("Supply the guild","Pack two snow at the star every two minutes. Craft frames at the anvil, scarves at the tailoring workbench, hats at the tanning station and hearts at the alchemy station. Players can trade or auction parts. Sync Recipes to review current costs and XP."),
            ("Size the requirements","The first accepted delivery locks targets for that guild. Count recent active accounts, up to 120. Snow equals Base snow plus Snow per account times that count. Split two parts plus two per account across frame, scarf, hat and heart in that order. Defaults for two accounts are 24 snow, two frames, two scarves, one hat and one heart."),
            ("Read the stages","Stage 1 appears automatically. Stage 2 begins at half the required snow. Finish the snow and frame for stage 3, scarf for 4, hat for 5 and heart for 6. Stage 7 is combat. Out-of-order deliveries count and can skip a visual step. Stage labels and artwork are independent."));
        Topic("Awakening, rewards and permanent trophies",false,
            ("Start the fight","At stage 6, gather at the star and choose Ready. A ready member must choose Awaken within the window. Refresh to check the roster. A solo member can start. Regroup after a wipe. The default guardian uses the animated Yeti. Raid level changes apply during combat only."),
            ("Check the rewards","Builder tokens pay once per account per edition on the first accepted delivery. Guild XP applies to each unit delivered. A contributing human must finish the fight. First win tokens pay once, then later wins pay at most once per Vancouver day. Allow time for settlement."),
            ("Keep the trophy","The guild earns one trophy per edition on its first qualifying win. The name and art are saved at victory. Below guild level 12 the leader receives mail and the guild keeps ownership. Once unlocked, an owner or officer can display public trophies on four plinths. Staff trophies stay in test storage."));
        Topic("Tree, village, arena and artwork",false,
            ("Community project","Add Great Frostlight Tree if needed. Place its matching marker using Map Editor > Event in the village. Review donations, gift thresholds and Celebration (Vancouver). Use Simulate opening to check goals. The guild star needs no map marker."),
            ("Maps and Snowball Fight","In Maps & entry, check each map. Seasonal access closes at the end of the event. Permanent maps keep normal access. Choose one shared Festival entrance and a matching tree site. Create onward travel with Linked maps. Send edited maps to Test during a staff preview. Publish their releases before opening the event to everyone. Attach Snowball Fight separately and check the village marshal."),
            ("Appearance and links","Review Festival appearance, then compare originals and replacements in Seasonal artwork. Use original clears an override. In Activities & rewards, link records created in their own editors. Keep required Frostlight links. "));
    }
}
