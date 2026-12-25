using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.Authoring;
using IRLMMO.Publishing;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

internal static class QuickRelease
{
    internal static async Task<WorldHistory> Publish(string revision,WorldEdit[] edits,Func<WorldRequest,Task<byte[]>> send){
        if(edits.Length==0)throw new InvalidOperationException("Empty release.");
        var note=$"Game Editor | {edits.Length} changes to "+string.Join(", ",edits.Select(e=>e.Kind).Distinct());
        var proposal=JsonSerializer.Deserialize<WorldPreview>(await send(new("preview",revision,edits,note)),WorldReview.Json);
        if(proposal==null||proposal.Revision!=revision||string.IsNullOrWhiteSpace(proposal.Ticket)||
            !JsonElement.DeepEquals(JsonSerializer.SerializeToElement(edits),JsonSerializer.SerializeToElement(proposal.Changes)))
            throw new InvalidDataException("The server preview differs from this workspace. Nothing was published.");
        try{
            var result=JsonSerializer.Deserialize<WorldHistory>(await send(new("publish",Ticket:proposal.Ticket)),WorldReview.Json);
            if(result==null||result.Number<=0||result.Count!=edits.Length)throw new InvalidDataException("Missing or inconsistent receipt.");
            return result;
        }catch(Exception ex){
            throw new InvalidDataException("Publication unconfirmed. Check server history before retrying. "+ex.Message,ex);
        }
    }

    internal static RecordChange[] Manual(ContentSnapshot original,ContentSnapshot working,DungeonProject project){
        var (world,_)=ContentFiles.WorldChanges(original,working,project.Dungeons);
        return world.Where(c=>WorldReview.ReviewWorld(c,original,working)?.Reason!=null).ToArray();
    }

    internal static void Bundle(string file,Dictionary<string,byte[]> parts){
        if(parts.Count==0)throw new InvalidOperationException("No files to hand off.");
        ContentFiles.WriteAtomic(file,tmp=>{
            using var zip=ZipFile.Open(tmp,ZipArchiveMode.Create);
            foreach(var (name,bytes) in parts){
                using var output=zip.CreateEntry(name).Open();
                output.Write(bytes);
            }
        });
    }
}

public partial class MainWindow
{
    bool exporting;
    string lastExport="";
    string worldCode="",worldPortal="";
    DateTimeOffset codeExpires;

    async void SaveExportClick(object sender,RoutedEventArgs e){
        if(exporting)return;
        var centre=releaseCentre??=new(this);
        if(centre.Working){Status.Text="A pack build is already running.";return;}
        if(!SaveDraft())return;
        var root=(FrameworkElement)Content;
        var results=new List<string>{"Workspace saved."};
        var errors=new List<string>();
        var parts=new Dictionary<string,byte[]>();
        exporting=true;
        root.IsEnabled=false;
        try{
            Status.Text="Checking saved changes and pack inputs...";
            var groups=WorldReview.Build(baseline,working,dungeonProject.Dungeons,awards);
            var direct=WorldReview.Combine(groups.Where(g=>g.Reason==null));
            var manual=QuickRelease.Manual(baseline,working,dungeonProject);
            if(manual.Length>0){
                string temp=Path.Combine(ExportFolder,"Manual.changes.json");
                try{
                    ContentFiles.Export(temp,baseline,working,manual);
                    parts["Manual.changes.json"]=File.ReadAllBytes(temp);
                }catch(Exception ex){errors.Add("Manual export failed. "+ex.Message);}
            }
            if(!direct.Any(x=>x.Kind=="achievement")&&WorkspaceState.Hash(awards)!=WorkspaceState.Hash(SnapshotAwards(baseline)))
                parts["Achievements.json"]=JsonSerializer.SerializeToUtf8Bytes(awards,AwardJson);
            try{
                if(EditorHost.Content is FurnitureWorkshop furniture)furniture.SaveForExport();
                foreach(var name in new[]{"Furniture.server.json","Collection.furniture.json"}){
                    var path=Path.Combine(ExportFolder,name);
                    if(File.Exists(path))parts[name]=File.ReadAllBytes(path);
                }
            }catch(Exception ex){errors.Add("Furniture export failed. "+ex.Message);}
            try{
                foreach(var screen in uiWindows)screen?.StageChanges(ExportFolder);
                radialDesigner?.StageChanges(ExportFolder);
                if(tutorialWorkspace?.StageChanges() is {} path)StageLayout(path);
                await centre.PrepareChanges(results);
            }catch(PackBuildRequired ex){
                errors.Add("Pack feed pending. "+ex.Message);
                var p=ReleaseProjects.Open(androidDirectory);
                var handoff=new {android=p.Android,windows=p.Windows,reason=ex.Message,
                    layouts=Directory.GetFiles(LayoutFolder,"*.json").Select(Path.GetFileName).Order().ToArray()};
                parts["Client-build.json"]=JsonSerializer.SerializeToUtf8Bytes(handoff,JsonSerializerOptions.Web);
                foreach(var file in Directory.GetFiles(LayoutFolder,"*.json"))
                    parts["Layouts/"+Path.GetFileName(file)]=File.ReadAllBytes(file);
            }catch(Exception ex){
                errors.Add("Pack feed was not created. "+ex.Message);
            }

            if (direct.Length>0){
                try{await PublishSavedWorld(direct,results);}
                catch(Exception ex){worldCode="";errors.Add("World update. "+ex.Message);}
            }
            try{await PublishSavedMaps(results,errors);}
            catch(Exception ex){errors.Add("Maps and events. "+ex.Message);}

            if(parts.Count>0){
                var identity=WorkspaceState.Hash(new{manual,files=parts.Where(p=>p.Key!="Manual.changes.json")
                    .Select(p=>new {p.Key,hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(p.Value))})});
                var history=Path.Combine(ExportFolder,"manual-receipt.json");
                var previous=File.Exists(history)?JsonSerializer.Deserialize<PackReceipt>(File.ReadAllBytes(history)):null;
                if(previous!=null&&await Task.Run(()=>previous.Matches(identity))){
                    results.Add("Manual changes already exported. Give this file to ChatGPT.\n"+previous.Zip);
                }else{
                    var picker=new SaveFileDialog{Title="Save this ZIP and give it to ChatGPT for manual integration",
                        Filter="Manual update (*.zip)|*.zip",FileName="IRLMMO-Manual-Update.zip"};
                    if(picker.ShowDialog(this)==true){
                        QuickRelease.Bundle(picker.FileName,parts);
                        var saved=new PackReceipt(identity,picker.FileName,PackReceipt.HashFile(picker.FileName));
                        ContentFiles.WriteAtomic(history,tmp=>File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(saved)));
                        results.Add("Give this file to ChatGPT for manual integration.\n"+picker.FileName);
                    }else errors.Add("Manual handoff cancelled. Changes remain local.");
                }
            }
        }catch(Exception ex){errors.Add(ex.Message);}
        finally{
            root.IsEnabled=true;
            exporting=false;
            try{PersistDraft();RefreshFooter();}catch(Exception ex){errors.Add("Workspace update failed. "+ex.Message);}
        }
        lastExport=string.Join("\n\n",results.Concat(errors));
        Status.Text=errors.Count>0?"Save & Export needs attention.":"Save & Export finished.";
        centre.RefreshOverview();
        var panel=new DockPanel{Margin=new(18)};
        var close=new Button{Content="Done",IsDefault=true,IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,12,0,0)};
        DockPanel.SetDock(close,Dock.Bottom);panel.Children.Add(close);
        panel.Children.Add(new TextBox{Text=lastExport,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,MaxHeight=430,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new(10)});
        var dialog=new Window{Owner=this,Title=Status.Text,Content=panel,Width=580,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        close.Click+=(_,_)=>dialog.Close();dialog.ShowDialog();
    }

    string? AskCode(Uri portal,bool world,string summary,bool confirm, MapUploadChoice[]? choices=null){
        string saved=world?(worldPortal==portal.AbsoluteUri&&DateTimeOffset.UtcNow<codeExpires?worldCode:""):
            dungeonPortal==portal.AbsoluteUri?dungeonKey:"";
        if(!confirm && choices==null && ServerSnapshotClient.IsConnectionKey(saved))return saved;
        var panel=new StackPanel{Margin=new(18)};
        var dialog=new Window{Title=world?"Publish world changes":"Publish map changes",Owner=this,Width=530,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,SizeToContent=SizeToContent.Height,Content=panel};
        panel.Children.Add(Hint(portal.AbsoluteUri));
        panel.Children.Add(new ScrollViewer{Content=Hint(summary),MaxHeight=235,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var key=new PasswordBox{MaxLength=64,Password=saved,Margin=new(0,6,0,8)};
        panel.Children.Add(Labeled(world?"Publishing code from Editor snapshot":"Upload code from Dungeon testing",key));
        var run=Button(world?"Publish to live world":"Send to server",()=>dialog.DialogResult=true);
        void RefreshSend()=>run.IsEnabled=ServerSnapshotClient.IsConnectionKey(key.Password.Trim()) &&
            (choices==null || choices.Any(option=>option.Send));
        if(choices!=null){
            var list=new StackPanel();
            foreach(var choice in choices){
                var box=new CheckBox{Content=choice.Label, IsEnabled=choice.Error==null, IsChecked=choice.Send,
                    Margin=new Thickness(0,6,0,4)};
                box.Checked+=(_,_)=>{choice.Send=true;RefreshSend();};
                box.Unchecked+=(_,_)=>{choice.Send=false;RefreshSend();};
                list.Children.Add(box);
                if(choice.Error!=null)list.Children.Add(Hint(choice.Error));
            }
            panel.Children.Insert(2,new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                MaxHeight=Math.Min(270,SystemParameters.WorkArea.Height*0.32)});
        }
        RefreshSend();
        key.PasswordChanged+=(_,_)=>RefreshSend();
        var row=new WrapPanel();row.Children.Add(run);row.Children.Add(new Button{Content="Skip",IsCancel=true});panel.Children.Add(row);
        return dialog.ShowDialog()==true?key.Password.Trim():null;
    }

    async Task PublishSavedWorld(WorldEdit[] direct,List<string> results){
        if(baseline.Source!="IRLMMO GameServer"||baseline.AdditionalFields?.ContainsKey("worldRelease")!=true)
            throw new InvalidOperationException("Connect to the GameServer and refresh the snapshot first.");
        var portal=ServerSnapshotClient.PortalAddress(editorPortalAddress);
        var art=WorldReview.CheckPackInputs(direct,androidDirectory,
            direct.Any(x=>x.Kind=="item"&&x.Field is "create" or "iconKey")?GetIconCatalogue():null);
        bool catalogue=direct.Any(c=>c.Kind=="achievement");
        if(catalogue&&AwardIssue() is {} issue)throw new InvalidDataException(issue);
        var key=AskCode(portal,true,$"Publish {direct.Length} edits to the live world for all players?"+
            (catalogue?" This includes the entire achievement catalogue.":"")+
            (art.Count>0?" Verify that players have the referenced art. New pack files need separate publication.":""),
            catalogue||art.Count>0);
        if(key==null)throw new InvalidOperationException("Skipped. Changes remain local.");
        Status.Text="Validating and publishing world changes...";
        Task<byte[]> Send(WorldRequest request)=>WorldReview.Send(portal,key,request);
        var receipt=await QuickRelease.Publish(baseline.Revision,direct,Send);
        results.Add($"Server confirmed world release #{receipt.Number} with {receipt.Count} edits.");
        if(key!=worldCode||worldPortal!=portal.AbsoluteUri)codeExpires=DateTimeOffset.UtcNow.AddMinutes(10);
        worldCode=key;worldPortal=portal.AbsoluteUri;
        ReleaseObservation.World(portal,receipt.Number);
        try{
            var payload=await Send(new("snapshot"));
            using var stream=new MemoryStream(payload,false);
            var snapshot=ContentFiles.OpenSnapshot(stream);
            UseServerSnapshot(snapshot,direct);
            lastSync=storage.CacheSnapshot(payload);cachedRevision=snapshot.Revision;
        }catch(Exception ex){throw new InvalidOperationException("Published, but refresh failed. Reconnect before retrying. "+ex.Message,ex);}
    }
}
