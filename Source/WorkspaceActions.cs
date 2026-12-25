using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private bool verifiedSession;
    private WorkspaceState State=>dungeonProject.Workspace??=new();

    void AcceptMapUpload(string id,byte[] sent,string stage,string revision){
        // Use the exact bytes covered by the receipt, even if the user kept editing during upload.
        var published=DungeonDownload.Read(sent,id);
        State.Maps[id]=MapBaseline.Create(published.Map,stage,revision);
        draftDirty=true;
        PersistDraftQuietly();
    }

    int PendingCount(){
        var changes=ContentFiles.Compare(baseline,working);
        int count=changes.Count+State.Changes(dungeonProject).Count();
        if(CapturePending()!=null&&!changes.Any(c=>c.Id==recordEdit?.Id))count++;
        var before=SnapshotAwards(baseline);
        count+=awards.Count(a=>WorkspaceState.Hash(a)!=WorkspaceState.Hash(before.Find(b=>b.Key==a.Key)))
            +before.Count(b=>awards.All(a=>a.Key!=b.Key));
        return count;
    }
    string WorkspaceSummary(){
        var lines=State.Changes(dungeonProject).ToList();
        return "MAPS AND SEASONS   /   "+(lines.Count==0?"No pending changes":string.Join("\n",lines))+
            "\n\nMAP CATALOGUE\n"+string.Join("\n",dungeonProject.Dungeons.Select(m=>
                $"{m.Name}   /   {State.Maps.GetValueOrDefault(m.Id)?.Stage??"Local"}"));
    }

    void WorkspaceMenu(object sender,RoutedEventArgs args){
        var menu=new ContextMenu{PlacementTarget=(Button)sender};
        void Add(string label,Action action){
            var item=new MenuItem{Header=label};
            item.Click+=(_,_)=>RunFileAction(action);
            menu.Items.Add(item);
        }
        Add("Review changes",()=>ReviewClick(sender,args));
        Add("Discard pending changes…",DiscardWorkspace);
        menu.Items.Add(new Separator());
        Add("Create recovery copy",()=>{
            if(!PersistBeforeSwitch())return;
            storage.Backup("Manual");
            Status.Text="Saved recovery copy in "+storage.RecoveryDirectory;
        });
        Add("Restore backup…",()=>{
            var pick=new OpenFileDialog{InitialDirectory=storage.RecoveryDirectory,
                Filter="Editor workspace or legacy draft|*.draft.json",Title="Restore into this workspace"};
            if(pick.ShowDialog(this)!=true||!ConfirmWorkspace("Restore this backup into the current workspace?"))return;
            _=ContentFiles.OpenDraft(pick.FileName);
            if(draftPath!=null&&!PersistBeforeSwitch())return;
            storage.Backup("Before recovery");
            verifiedSession=false;
            OpenDraft(pick.FileName);
            PersistDraft();
            Status.Text="Recovery copy restored. Connect to verify server changes.";
        });
        Add("Import map archives…",PullDungeonMaps);
        menu.IsOpen=true;
    }

    bool ConfirmWorkspace(string text)=>MessageBox.Show(this,text+
        "\nA recovery copy will be saved first. This does not change the server.","Editor workspace",
        MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;

    void DiscardWorkspace(){
        if(!ConfirmWorkspace("Discard pending records, maps and seasonal changes and restore the last downloaded versions?")||
            !PersistBeforeSwitch())return;
        storage.Backup("Before discard");
        var restored=State.Maps.Values.Select(m=>m.Restore()).ToList();
        State.Edits.Clear();State.Queues=null;State.NpcFinders.Clear();
        dungeonProject.Dungeons.Clear();
        dungeonProject.Dungeons.AddRange(restored);
        InstallDocument(baseline,ContentFiles.Copy(baseline),storage.WorkspacePath,graphLayouts,storyboard,dungeonProject,SnapshotAwards(baseline));
        PersistDraft();
        Status.Text="Restored the last downloaded versions.";
    }
}
