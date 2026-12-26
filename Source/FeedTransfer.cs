using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    sealed partial class ReleaseCentre
    {
        string transferFile="",feedMessage="";
        void Transfer()
        {
            Title("Transfer & verify","CLIENT PACKS   /   Send one signed Feed ZIP for Android and Windows. World data, app updates and version policies have separate release steps.");
            if(transferFile=="" && lastFolder!="" && Directory.Exists(Path.Combine(lastFolder,"Feed")))
                transferFile=Directory.EnumerateFiles(Path.Combine(lastFolder,"Feed"),"Both-*.zip").FirstOrDefault()??"";
            Step("1    Choose a signed release","Generate release fills this in automatically. Choose an existing combined ZIP to resume an interrupted upload. The original ZIP stays on this PC.");
            var file=ExplainRelease(new TextBox{Text=transferFile,IsReadOnly=true,TextWrapping=TextWrapping.Wrap},
                "Selected transfer","Only the signed content ZIP goes to staging. Your editor drafts, notes and signing keys stay here.");
            body.Children.Add(file);
            var input=new StackPanel();
            input.Children.Add(Buttons(ActionButton("Choose Feed ZIP","Pick the intact Both-…zip inside a generated Feed folder. Do not select a Windows installer.",()=>{
                var dlg=new OpenFileDialog{Title="Select signed content ZIP",Filter="Combined client content|Both-*.zip|ZIP files|*.zip"};
                if(Directory.Exists(Destination))dlg.InitialDirectory=Destination;
                if(dlg.ShowDialog(owner)==true){transferFile=dlg.FileName;feedMessage="";Draw();}
            }),ActionButton("Open latest Feed","Open the most recent output from this session.",()=>Open(Path.Combine(lastFolder,"Feed")),enabled:lastFolder!=""&&Directory.Exists(Path.Combine(lastFolder,"Feed"))),
                ActionButton("All releases","Open saved release folders, notes and UI exports.",()=>Open(Directory.CreateDirectory(Destination).FullName))));
            body.Children.Add(input);
            Step("2    Connect to the Staff Portal","Open Editor snapshot → Create pack code. Owners can grant Publish client packs under Roles → Administrator. The code is valid for 15 minutes and stays in this page only.");
            var url=ExplainRelease(new TextBox{Text=owner.editorPortalAddress},"Staff Portal address","Use your HTTPS portal or a trusted private network. Include the port and check the host before entering the code.");
            var code=ExplainRelease(new PasswordBox{MaxLength=64,Padding=new Thickness(4)},"Client pack code","Paste a fresh pack code. If it expires, return here with another code and upload the same file to resume.");
            var fields=new StackPanel();
            fields.Children.Add(owner.Labeled("Staff Portal address",url));
            fields.Children.Add(owner.Labeled("Client pack code",code));
            body.Children.Add(fields);
            Step("3    Validate, review and publish","Upload & validate stages a private copy. Review both builds and the full replacement list before confirming. An empty list restores bundled content on that platform. Existing players check at login.");
            var status=Text(feedMessage,14,true);
            var controls=new StackPanel();
            var cancel=ActionButton("Cancel transfer","Stop before publication. Resume later with the same ZIP and staff account.",()=>running?.Cancel());
            cancel.Visibility=Visibility.Collapsed;
            async Task Execute(string action)
            {
                if(Busy)return;
                using var task=new CancellationTokenSource();
                running=task;
                controls.IsEnabled=input.IsEnabled=fields.IsEnabled=false;
                cancel.Visibility=Visibility.Visible;
                bool sent=false,confirmed=false;
                Uri? attempted=null;
                void Show(string value)
                {
                    feedMessage=value;
                    status.Text=value;
                    StatusMessage(value.Split('\n')[0]);
                }
                try
                {
                    var portal=ServerSnapshotClient.PortalAddress(url.Text);
                    using var client=new FeedClient(portal,code.Password.Trim());
                    attempted=portal;
                    var ct=task.Token;
                    bool Current()=>!closed && index==2 && body.Children.Contains(status);
                    if(action!="upload")
                    {
                        Show(action=="verify"?"Reading manifests and checking every referenced download through the API…":"Checking the active feed…");
                        var observed=await client.Check(action,ct);
                        if(action is "verify" or "status"){
                            owner.editorPortalAddress=portal.AbsoluteUri;
                            ReleaseObservation.Remember(portal,action=="verify"?"Downloads verified":"Status checked",observed);
                        }
                        Show(observed.Message);
                        return;
                    }
                    if(!File.Exists(transferFile))throw new InvalidDataException("Choose the signed ZIP in Feed or generate a release first.");
                    var progress=new Progress<string>(line=>{if(running==task && !sent)Show(line);});
                    var review=await client.Stage(transferFile,progress,ct);
                    ct.ThrowIfCancellationRequested();
                    if(!Current()){Show("Staged only. Choose Upload & validate to review again.");return;}
                    Show(review.Message);
                    if(!ConfirmPacks(portal,review))
                    {
                        Show("Staged only. Live content is unchanged. Upload the same ZIP to review again or discard the staged copy.");
                        return;
                    }
                    sent=true;
                    cancel.Visibility=Visibility.Collapsed;
                    Show("Publishing the reviewed Android and Windows catalogues…");
                    var receipt=await client.Publish(review,ct);
                    confirmed=true;
                    owner.editorPortalAddress=portal.AbsoluteUri;
                    ReleaseObservation.Remember(portal,"Published · verify again",receipt with {Android=review.Android,Windows=review.Windows});
                    Show($"Published revision {receipt.Revision}. Verifying both download routes…");
                    var checkedFeed=await client.Check("verify",ct);
                    if(checkedFeed.Revision!=receipt.Revision)
                        throw new InvalidDataException("The live revision has changed since publication.");
                    ReleaseObservation.Remember(portal,"Downloads verified",checkedFeed);
                    Show("Published revision "+receipt.Revision+". "+checkedFeed.Message);
                }
                catch(Exception ex)
                {
                    if(attempted!=null && (action is "status" or "verify" || sent && !confirmed))
                    {
                        owner.editorPortalAddress=attempted.AbsoluteUri;
                        ReleaseObservation.Remember(attempted,sent?"Publication uncertain":"Check incomplete",new FeedResult(""));
                    }
                    var prefix=confirmed?"Published. Verification is incomplete. Run Verify downloads. ":
                        sent?"Check live status before retrying. Publication may have finished. ":"";
                    Show(prefix+(ex is OperationCanceledException?"Operation cancelled or timed out.":ex.Message));
                }
                finally
                {
                    running=null;
                    cancel.Visibility=Visibility.Collapsed;
                    controls.IsEnabled=input.IsEnabled=fields.IsEnabled=true;
                    if(closed)Discard();
                    else if(index>=0 && !body.Children.Contains(status))Draw();
                }
            }
            controls.Children.Add(Buttons(
                ActionButton("Upload & validate","Upload in 4 MiB blocks. A connection failure can resume. Check both signatures, all hashes, file names, build compatibility and revision order before a separate confirmation.",()=>_=Execute("upload"),true),
                ActionButton("Live status","Read active build numbers and pack lists without changing anything. Use this after an interrupted publication.",()=>_=Execute("status")),
                ActionButton("Verify downloads","Re-read both active manifests and all referenced pieces via the game API. Test the public connection from a device as well.",()=>_=Execute("verify")),
                ActionButton("Discard staged","Remove your pending upload only. Published files and local ZIPs stay available.",()=>_=Execute("discard"))));
            body.Children.Add(controls);body.Children.Add(cancel);body.Children.Add(status);
            Step("After publication","Return to login, accept the update and restart each client if prompted. Check the changed screen, art or sound. Log in again to confirm caching. To restore earlier content, prepare the intended files and sign a newer revision.");
            var fallback=new StackPanel();
            fallback.Children.Add(owner.Hint("Copy the intact signed ZIP to staging on the GameServer PC. In Release Manager → Game content, validate the ZIP, review both versions, publish and test the downloads. Use one publishing tool at a time."));
            body.Children.Add(new Expander{Header="Manual transfer with Release Manager",Content=fallback});
        }

        bool ConfirmPacks(Uri portal,FeedResult review)
        {
            var dialog=new Window{Owner=owner,Title="Review client packs",Width=650,Height=565,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Background = WebsiteTheme.Panel};
            var panel=new DockPanel{Margin=new Thickness(18)};
            var header=Text($"{portal.Authority}   ·   Revision {review.Revision}",18,true);
            DockPanel.SetDock(header,Dock.Top);panel.Children.Add(header);
            var bottom=new StackPanel();
            var approve=ExplainRelease(new CheckBox{Content="I confirmed these app builds are distributed and the replacement list is complete.",Margin=new Thickness(0,12,0,10)},
                "Check both releases","Verify the Play rollout and the Windows version. Content packages cannot distribute application code.");
            bottom.Children.Add(approve);
            var publish=ActionButton("Publish client packs","Replace both catalogues. The server rechecks the staged ZIP and current manifests. World records stay unchanged.",()=>dialog.DialogResult=true,true,false);
            approve.Checked+=(_,_)=>publish.IsEnabled=true;
            approve.Unchecked+=(_,_)=>publish.IsEnabled=false;
            bottom.Children.Add(Buttons(publish,ActionButton("Cancel","Keep the staged copy without publishing.",()=>dialog.DialogResult=false)));
            DockPanel.SetDock(bottom,Dock.Bottom);panel.Children.Add(bottom);
            panel.Children.Add(new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                Text=review.Message+"\n\nFile hash\n"+review.Hash+"\n\nAfter publishing, verify the downloads before updating related server records."});
            dialog.Content=panel;
            return dialog.ShowDialog()==true;
        }
    }
}
