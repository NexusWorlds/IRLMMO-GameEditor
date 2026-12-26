using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.Authoring;
using IRLMMO.Publishing;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    sealed partial class ReleaseCentre
    {
        private void WorldPage()
        {
            Title("Publish world","DIRECT TO SERVER   /   Send supported world changes directly to the GameServer. The server checks the selection before you confirm. Publication affects all players.");
            var snapshot=owner.baseline;
            bool ready=snapshot.Source=="IRLMMO GameServer" && snapshot.AdditionalFields?.ContainsKey("worldRelease")==true;
            if(!ready)Callout("Connect to the updated server first","Install World Publishing on the GameServer PC once. Then use Connect to server with a fresh read-only key, or use Refresh snapshot below with a publishing code. Draft changes are reconciled on refresh.",true);
            else Callout("Editing "+snapshot.Revision,"Checked rows go into one transaction. A conflict rejects the whole selection. Unchecked and manual changes stay in the draft. No artwork, map ZIP or client code is sent.");
            if(ready && !WorldReview.Expanded(snapshot))
                Callout("Basic world publishing","Install World Publishing R3 and refresh the snapshot for more NPC, quest, item and enemy fields. Existing fields still work.",true);
            if(WorldReview.CanCreate(snapshot))
                Callout("Create world records","Select linked NPCs, shops, quests, items and enemies together. New NPCs appear in generated world cells. Spawn-eligible enemies enter the world pool. Preview checks shared pack inputs. Verify the installed client packs before confirming. Rollback disables new records and stops new quest offers. It preserves player history.");
            else if(WorldReview.Expanded(snapshot))
                Callout("Install World Creation R4 and refresh for new records","NPC interaction, quest schedules and quantities, item settings and creature profiles are available for review.",false);
            if(WorldReview.CanCreate(snapshot))
                Callout(WorldReview.VisualsEnabled(snapshot)?"Equipment visuals · R5 ready":"Equipment visuals · draft only",
                    WorldReview.VisualsEnabled(snapshot)?"Worn art updates apply to every copy of an item when clients refresh their equipment. Publish replacement assets before assigning a new look.":
                    "Install Equipment Visuals R5 on the GameServer and refresh this snapshot to publish styles. Other R4 edits still work.",!WorldReview.VisualsEnabled(snapshot));
            Step("1    Get a publishing code","In the Staff Portal open Editor snapshot → Create publishing code. Paste the ten-minute code below. Refresh clears the box. Paste the same code again while it is valid. Owners manage Publish world content under Roles → Administrator.");
            var address=ExplainRelease(new TextBox{Text=owner.editorPortalAddress},"Staff Portal","Enter the portal base address, including its port. Use HTTPS or your trusted private server connection. Check the destination before entering a code.");
            var key=ExplainRelease(new PasswordBox{MaxLength=64},"World publishing code","Paste the 64 characters. A new code replaces your previous one. It is kept only on this page and never saved in the draft.");
            body.Children.Add(owner.Labeled("Staff Portal address",address));
            body.Children.Add(owner.Labeled("Publishing code",key));
            address.TextChanged+=(_,_)=>key.Clear();
            var status=Text("",14,true);
            var logArea=new StackPanel();
            var checks=new List<(CheckBox Box,WorldGroup Group)>();
            var note=ExplainRelease(new TextBox{MaxLength=240},"Release note","Say what changed and where to test it. This single line is saved in history with the time and your staff account ID. Never enter codes here.");
            var list=new StackPanel();
            var counter=Text("",13,true);
            var actions=new StackPanel();
            bool sending=false;
            void Count()=>counter.Text=$"{checks.Count(t=>t.Box.IsChecked==true)} of {checks.Count} eligible groups selected";
            async Task Execute(string action)
            {
                if(sending || Busy)return;
                bool submitted=false;
                string receipt="";
                try
                {
                    var portal=ServerSnapshotClient.PortalAddress(address.Text);
                    var secret=key.Password.Trim();
                    if(!ServerSnapshotClient.IsConnectionKey(secret))throw new InvalidDataException("Paste your world publishing code first.");
                    if(action!="history" && (!owner.CommitEdits() || !owner.PersistBeforeSwitch()))return;
                    if(action=="preview" && !ready)throw new InvalidDataException("Refresh the snapshot first.");
                    string artNotice="";
                    var edits=WorldReview.Combine(checks.Where(t=>t.Box.IsChecked==true).Select(t=>t.Group));
                    if(action=="preview")
                    {
                        if(edits.Length==0)throw new InvalidDataException("Select at least one eligible change.");
                        if(string.IsNullOrWhiteSpace(note.Text))throw new InvalidDataException("Add a release note.");
                        WorldReview.CheckLinkedCreates(edits,checks.SelectMany(t=>t.Group.Edits));
                        var preview=job?.Preview;
                        var packs=WorldReview.CheckPackInputs(edits,owner.androidDirectory,
                            edits.Any(x=>x.Kind=="item" && x.Field is "create" or "iconKey")?owner.GetIconCatalogue():null,
                            preview==null?null:Path.Combine(job!.Folder,"IRLMMO.Android"));
                        artNotice=WorldReview.ArtStatus(packs,preview,preview==null?null:ReleaseProjects.Open(owner.androidDirectory));
                        if(edits.Any(c=>c.Kind=="achievement") && owner.AwardIssue() is {} issue)throw new InvalidDataException(issue);
                    }
                    sending=true;
                    actions.IsEnabled=false;
                    list.IsEnabled=false;
                    address.IsEnabled=key.IsEnabled=note.IsEnabled=false;
                    status.Text="Checking the live server…";
                    logArea.Children.Clear();
                    Task<byte[]> Send(WorldRequest request)=>WorldReview.Send(portal,secret,request);
                    bool Current()=>!closed && index==3 && ReferenceEquals(snapshot,owner.baseline) && body.Children.Contains(status);
                    if(action=="history")
                    {
                        var history=JsonSerializer.Deserialize<WorldHistory[]>(await Send(new("history")),WorldReview.Json)!;
                        status.Text=history.Length==0?"No world releases yet.":$"Latest {history.Length} releases";
                        foreach(var entry in history)
                            logArea.Children.Add(Text($"#{entry.Number}   {VancouverClock.Local(entry.Published):g} Vancouver   ·   {entry.Count} edits   ·   {entry.Note}\nStaff account {entry.Actor}",13));
                        return;
                    }
                    if(action is "preview" or "rollback")
                    {
                        var request=new WorldRequest(action,snapshot.Revision,action=="preview"?edits:null,note.Text.Trim());
                        var proposal=JsonSerializer.Deserialize<WorldPreview>(await Send(request),WorldReview.Json)!;
                        if(!Current())return;
                        if(action=="preview" && (proposal.Revision!=snapshot.Revision ||
                            !JsonElement.DeepEquals(JsonSerializer.SerializeToElement(edits),JsonSerializer.SerializeToElement(proposal.Changes))))
                            throw new InvalidDataException("The returned preview differs from the selection. Nothing was published.");
                        status.Text="Server validation passed. Review the live changes.";
                        if(!ConfirmWorld(proposal,portal,action=="rollback",artNotice))
                        {
                            status.Text="Review cancelled. No changes published.";
                            return;
                        }
                        submitted=true;
                        status.Text="Publishing the reviewed changes…";
                        var result=JsonSerializer.Deserialize<WorldHistory>(await Send(new("publish",Ticket:proposal.Ticket)),WorldReview.Json)!;
                        owner.editorPortalAddress=portal.AbsoluteUri;
                        ReleaseObservation.World(portal,result.Number);
                        receipt=$"World release #{result.Number} saved. {result.Count} edits. {result.Note}";
                        status.Text=receipt+" Refreshing your snapshot…";
                    }
                    if(!Current())return;
                    var payload=await Send(new("snapshot"));
                    using var stream=new MemoryStream(payload,false);
                    var updated=ContentFiles.OpenSnapshot(stream);
                    if(!Current())return;
                    owner.lastSync=owner.storage.CacheSnapshot(payload);
                    owner.cachedRevision=updated.Revision;
                    owner.editorPortalAddress=portal.AbsoluteUri;
                    key.Clear();
                    owner.UseServerSnapshot(updated,action=="preview" ? edits : null);
                    owner.RefreshFooter();
                    owner.Status.Text=receipt+" Snapshot "+updated.Revision+" loaded.";
                    MessageBox.Show(owner,(receipt==""?"Snapshot refreshed.":receipt)+"\n\nCheck the affected records in the game. Reopen Publish world to review remaining differences.", "Publish world");
                    if(!closed && index==3)Draw();
                }
                catch(Exception ex)
                {
                    string extra=receipt!=""?receipt+" Refresh the snapshot before continuing. ":
                        submitted?"Check History before retrying. The server may already have committed this release. ":"";
                    status.Text=extra+ex.Message;
                    if(!closed)MessageBox.Show(owner,status.Text,"Publish world",MessageBoxButton.OK,MessageBoxImage.Warning);
                }
                finally
                {
                    sending=false;
                    actions.IsEnabled=list.IsEnabled=address.IsEnabled=key.IsEnabled=note.IsEnabled=true;
                }
            }
            actions.Children.Add(Buttons(
                ActionButton("Refresh snapshot","Download current world data with your publishing code. The editor saves the current draft and merges unconfirmed edits. This clears the code.",()=>_=Execute("snapshot")),
                ActionButton("History","Read the last 25 confirmed world releases. Use this after a timeout before attempting another publish.",()=>_=Execute("history")),
                ActionButton("Review rollback","Review the inverse of the most recent release. Confirming creates another audited revision. New achievements are disabled. Earned rewards and player progress stay intact.",()=>_=Execute("rollback"))));
            body.Children.Add(actions);
            body.Children.Add(status);
            body.Children.Add(logArea);
            Step("2    Choose records","Expand a record to inspect every field. Select only the records that belong together. Achievements replace the full catalogue and must be explicitly selected. Changes to existing characters and rewards are not retroactive.");
            var groups=WorldReview.Build(snapshot,owner.working,owner.dungeonProject.Dungeons,owner.awards);
            if(groups.Count==0)body.Children.Add(owner.Hint("No changes against this snapshot. Save a world edit and return here."));
            if(ready)
            {
                foreach(var group in groups.Where(g=>g.Reason==null))
                {
                    var box=ExplainRelease(new CheckBox{Content=RouteName(group)+"   ·   "+group.Edits.Length+(group.Edits.Length==1?" edit":" edits"),Margin=new(4,6,4,6)},
                        "Include this record","All displayed fields for this record are sent together. Expand the arrow to review the original and proposed values.");
                    checks.Add((box,group));
                    box.Checked+=(_,_)=>Count();
                    box.Unchecked+=(_,_)=>Count();
                    var expand=new Expander{Header=box};
                    expand.Expanded+=(_,_)=>expand.Content??=ReviewText(group.Edits);
                    list.Children.Add(expand);
                }
                if(checks.Count>0)
                {
                    Bar(ActionButton("Select eligible","Include all direct changes except the complete achievement catalogue. Review dependencies before publishing.",()=>{
                        foreach(var t in checks)t.Box.IsChecked=t.Group.Edits[0].Kind!="achievement";
                    }),ActionButton("Clear selection","Keep the edits in the draft without sending them.",()=>{foreach(var t in checks)t.Box.IsChecked=false;}));
                    Count();
                    body.Children.Add(counter);
                    body.Children.Add(list);
                    Step("3    Check and publish","Preview checks your selected values and dependencies on the server. Nothing is written until you confirm in the next window. Refreshing after publication saves a new draft if other edits remain.");
                    body.Children.Add(owner.Labeled("Release note",note));
                    Bar(ActionButton("Preview on server","Compare current live values, validate references and inspect the final before and after list. You can cancel at the confirmation window.",()=>_=Execute("preview"),true));
                }
            }
            foreach(var blocked in groups.Where(g=>g.Reason!=null))
                Callout(blocked.Caption,blocked.Reason!,true);
            Callout("Other release routes","Use Individual exports for permanent deletions, scripted encounters, custom actions and new game logic. Use Send to Test for dungeon-only content. Prepare content handles client .irlpak files separately.");
        }

        static TextBox ReviewText(WorldEdit[] changes)=>new()
        {
            Text=string.Join("\n\n",changes.Select(WorldReview.Describe)),IsReadOnly=true,MaxHeight=440,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,TextWrapping=TextWrapping.Wrap,Padding=new(10)
        };

        bool ConfirmWorld(WorldPreview preview,Uri portal,bool undo,string artNotice)
        {
            var dialog=new Window{Owner=owner,Title=undo?"Review rollback":"Review world release",
                Width=Math.Min(760,SystemParameters.WorkArea.Width),Height=Math.Min(670,SystemParameters.WorkArea.Height),
                WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var panel=new DockPanel{Margin=new(20)};
            var awardChange=preview.Changes.FirstOrDefault(c=>c.Kind=="achievement");
            string notice="";
            if(awardChange!=null)
            {
                if(!undo && awardChange.Before.GetArrayLength()==0)
                    notice="\nThis publishes the entire initial achievement catalogue. Rolling back this release will disable all entries in that catalogue.";
                if(undo && awardChange.After.EnumerateArray().All(row=>!row.GetProperty("enabled").GetBoolean()))
                    notice="\nWarning — this rollback disables every achievement in the published catalogue.";
                var historical=awardChange.After.EnumerateArray().Count(a=>
                    a.TryGetProperty("enabled",out var enabled) && enabled.GetBoolean() &&
                    (a.TryGetProperty("gold",out var gold) && gold.GetInt64()>0 ||
                     a.TryGetProperty("itemId",out var item) && !string.IsNullOrEmpty(item.GetString())) &&
                    (!a.TryGetProperty("mailOnFirstSync",out var sync) || sync.ValueKind!=System.Text.Json.JsonValueKind.False));
                if(historical>0)notice+="\n"+historical+" achievements allow mail for past progress on first sync. Recipient counts are unavailable.";
            }
            var heading=Text((undo?"Rollback":"Publish")+"   ·   "+portal.Host+"   ·   "+preview.Revision+
                "\n"+preview.Note+"\nThis changes live content for all players. Previous rewards and player progress are kept."+notice+artNotice,15,true);
            DockPanel.SetDock(heading,Dock.Top);panel.Children.Add(heading);
            var cancel=ActionButton("Cancel","Close without publishing. The draft remains available.",()=>dialog.DialogResult=false);
            cancel.IsCancel=true;
            var accept=ActionButton(undo?"Confirm rollback":"Publish to live world","Commit exactly the reviewed changes and refresh the snapshot. If anything changed, the server will reject this preview.",()=>dialog.DialogResult=true,true);
            var buttons=Buttons(cancel,accept);
            DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
            panel.Children.Add(ReviewText(preview.Changes));
            dialog.Content=panel;
            return dialog.ShowDialog()==true;
        }
    }
}
