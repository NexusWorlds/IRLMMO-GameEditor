using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace IRLMMO.GameEditor;

internal sealed class LayoutRecovery(string directory)
{
    internal FileInfo[] Files()=>Directory.Exists(directory)?new DirectoryInfo(directory).GetFiles("Combat-*.recovery.json")
        .OrderByDescending(f=>f.LastWriteTimeUtc).ThenByDescending(f=>f.Name).ToArray():[];
    internal string Write(CombatLayout layout,string? document)
    {
        Directory.CreateDirectory(directory);
        string label=string.IsNullOrEmpty(document)?"Untitled":Path.GetFileNameWithoutExtension(document);
        label=label[..Math.Min(40,label.Length)];
        var path=Path.Combine(directory,$"Combat-{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}-{Guid.NewGuid():N}-{label}.recovery.json");
        layout.Save(path);
        // A verified atomic save has completed. Keep eight recent recovery copies.
        foreach(var older in Files().Skip(8).Where(f=>f.FullName!=path && Generated(f.Name)))
            try{older.Delete();}catch(IOException){ }
        return path;
    }
    internal static bool Generated(string name)=>System.Text.RegularExpressions.Regex.IsMatch(name,
        @"^Combat-\d{8}-\d{6}-\d{7}-[0-9a-f]{32}-.+\.recovery\.json$");
    internal static string Label(FileInfo file)=>Generated(file.Name)?file.Name[64..^14]:file.Name;
}

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private LayoutRecovery backups=new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "IRLMMO","GameEditor","Recovery"));
        private readonly DispatcherTimer backupTimer=new(){Interval=TimeSpan.FromSeconds(15)};
        private string lastBackup="";
        private void SetupRecovery()
        {
            backupTimer.Tick+=(_,_)=>TryBackup();
            owner.Loaded+=(_,_)=>backupTimer.Start();
            owner.Closed+=(_,_)=>backupTimer.Stop();
            if(owner.IsLoaded)backupTimer.Start();
        }
        private void TryBackup()
        {
            if(!ready || canvas.IsMouseCaptured)return;
            try{
                var snap=Snapshot();
                if(snap==saved || snap==lastBackup)return;
                backups.Write(layout,documentPath);lastBackup=snap;RecoveryLabel();
            }catch(Exception e){recoveryStatus.Content="Autosave failed";recoveryStatus.ToolTip=e.Message;}
        }
        private void RecoveryLabel()
        {
            try{
                var latest=backups.Files().FirstOrDefault();
                recoveryStatus.Content=latest==null?"Recovery":"Recovery  "+latest.LastWriteTime.ToString("HH:mm");
                recoveryStatus.ToolTip=latest==null?"Changes are backed up every 15 seconds.":$"Latest copy · {VancouverClock.Local(latest.LastWriteTimeUtc):g} Vancouver. Click to recover.";
            }catch(Exception e){recoveryStatus.Content="Check recovery";recoveryStatus.ToolTip=e.Message;}
        }
        private void RestoreCopy(string path)
        {
            Load(path);documentPath=null;saved="";lastBackup=Snapshot();
            Status("Recovered a copy. Save As to keep it under a new name.");
        }
        private void Recovery()
        {
            if(canvas.Fight!=null)return;
            var files=backups.Files();
            var window=new Window{Title="Recover a layout",Width=520,Height=406,Owner=owner,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=System.Windows.Media.Brushes.White};
            var body=new DockPanel{Margin=new(15)};window.Content=body;
            DockAt(body,Readout("Recovery copies",18,"#153D4D",true),Dock.Top);
            DockAt(body,Label("Changed layouts are backed up every 15 seconds. The eight newest copies are kept. Open a copy to review it, then save it under a new name."),Dock.Top);
            var list=new ListBox{Margin=new(4)};
            foreach(var info in files)list.Items.Add($"{VancouverClock.Local(info.LastWriteTimeUtc):G} Vancouver     {LayoutRecovery.Label(info)}");
            list.SelectedIndex=files.Length>0?0:-1;
            var restore=Btn("Open copy","Reopen this copy as an unsaved design.",()=>{if(list.SelectedIndex>=0)window.DialogResult=true;});
            restore.IsEnabled=files.Length>0;
            DockAt(body,Row(restore,Btn("Close","Stay in the editor.",()=>window.Close())),Dock.Bottom);
            if(files.Length==0)DockAt(body,Label("No recovery copies yet."),Dock.Top);
            body.Children.Add(list);
            if(window.ShowDialog()!=true)return;
            // Leaving a dirty document may rotate the oldest copy. Hold the selected file first.
            var temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".recovery.json");
            try{File.Copy(files[list.SelectedIndex].FullName,temp);if(CanLeave())RestoreCopy(temp);}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
}
