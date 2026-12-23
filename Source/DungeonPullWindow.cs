using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private void PullDungeonMaps()
    {
        if(!PersistBeforeSwitch() || draftPath==null)return;
        var path=draftPath;
        var panel=new DockPanel{Margin=new Thickness(16)};
        var fields=new StackPanel();
        DockPanel.SetDock(fields,Dock.Top);panel.Children.Add(fields);
        var address=new TextBox{Text=editorPortalAddress};
        var key=new PasswordBox{MaxLength=68,Padding=new Thickness(5)};
        if(dungeonPortal==address.Text)key.Password=dungeonKey;
        var notice=Hint("Load the current Test, Pre-Release and Published maps. Check the ones you want to edit.");
        var rows=new StackPanel();
        var dialog=new Window{Owner=this,Title="Pull dungeon maps",Content=panel,Width=780,Height=640,
            MinWidth=600,MinHeight=460,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=FontFamily};
        var checks=new List<(CheckBox Box,DungeonReleaseInfo Map)>();
        void Clear(){rows.Children.Clear();checks.Clear();}
        address.TextChanged+=(_,_)=>{key.Clear();Clear();};
        key.PasswordChanged+=(_,_)=>Clear();
        fields.Children.Add(Hint("Destination • "+Path.GetFileName(path)+"\nThis only changes your local draft. Your current draft is backed up first."));
        fields.Children.Add(Labeled("Trusted staff portal address",address));
        fields.Children.Add(Labeled("Dungeon testing code • requires Manage dungeon releases",key));
        var load=new Button{Content="List server maps",IsDefault=true};
        var local=new Button{Content="Import ZIP files…"};
        fields.Children.Add(Buttons(Button("Get dungeon code",()=>{
            try{Process.Start(new ProcessStartInfo(new Uri(ServerSnapshotClient.PortalAddress(address.Text),"DungeonTesting").AbsoluteUri){UseShellExecute=true});}
            catch(Exception ex){notice.Text=ex.Message;}
        }),load,local));
        fields.Children.Add(notice);
        var import=new Button{Content="Pull selected maps"};
        var bottom=new StackPanel();
        bottom.Children.Add(Hint("Maps already in this draft are unchecked. Selecting one replaces that map after confirmation. Existing catalogue records are kept. Older releases may lack editor presets or automatic shadow metadata."));
        bottom.Children.Add(Buttons(Button("Select missing",()=>{foreach(var pair in checks)pair.Box.IsChecked=dungeonProject.Dungeons.All(m=>m.Id!=pair.Map.Id);}),
            Button("Clear selection",()=>{foreach(var pair in checks)pair.Box.IsChecked=false;}),import,new Button{Content="Cancel",IsCancel=true}));
        DockPanel.SetDock(bottom,Dock.Bottom);panel.Children.Add(bottom);
        panel.Children.Add(new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=rows});
        var busy=false;
        dialog.Closing+=(_,args)=>args.Cancel=busy;
        async Task Run(Func<Task> work){
            if(busy)return;
            try{busy=true;panel.IsEnabled=false;await work();}
            catch(Exception ex){notice.Text=ex.Message;}
            finally{busy=false;panel.IsEnabled=true;}
        }
        load.Click+=async (_,_)=>await Run(async ()=>{
            Clear();notice.Text="Loading current releases…";
            var portal=ServerSnapshotClient.PortalAddress(address.Text);
            var code=key.Password.Trim();
            var list=await DungeonDownload.List(portal,code);
            dungeonKey=code;dungeonPortal=editorPortalAddress=portal.AbsoluteUri;
            foreach(var item in list.OrderBy(d=>d.Name)){
                bool exists=dungeonProject.Dungeons.Any(m=>m.Id==item.Id);
                var box=new CheckBox{IsChecked=!exists,Margin=new Thickness(4,7,4,2),
                    Content=new TextBlock{TextWrapping=TextWrapping.Wrap,Text=$"{item.Name}   •   {item.Stage}   •   {item.Revision[..8]}   •   {(exists?"Already in draft":"New")}\n{item.Id}   {item.Details}"}};
                rows.Children.Add(box);checks.Add((box,item));
            }
            notice.Text=$"{list.Length} current releases. Check linked maps together. Route coordinates start at zero.";
        });
        List<DungeonDownload.Source>? selected=null;
        async Task Prepare(IEnumerable<Func<Task<DungeonDownload.Source>>> readers){
            var batch=new List<DungeonDownload.Source>();
            long size=0;
            foreach(var read in readers){
                notice.Text=$"Reading map {batch.Count+1}…";
                var source=await read();
                size+=source.Images.Values.Sum(b=>(long)b.Length)+source.Map.Tiles.Count*160L;
                if(size>256L*1024*1024)throw new InvalidDataException("Choose a smaller batch of maps.");
                batch.Add(source);
            }
            if(batch.Count==0){notice.Text="Select at least one map.";return;}
            var replace=batch.Where(s=>dungeonProject.Dungeons.Any(m=>m.Id==s.Map.Id)).Select(s=>s.Map.Name).ToArray();
            var message=$"Import {batch.Count} map(s) into {Path.GetFileName(path)}?"+
                (replace.Length==0?"":"\n\nReplace these local maps, including any edits?\n"+string.Join("\n",replace))+
                "\n\nA dated backup will be saved in drafts. No server changes.";
            if(MessageBox.Show(dialog,message,"Confirm map import",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                selected=batch;
        }
        import.Click+=async (_,_)=>{
            await Run(async ()=>{
                var portal=ServerSnapshotClient.PortalAddress(address.Text);var code=key.Password.Trim();
                await Prepare(checks.Where(pair=>pair.Box.IsChecked==true).Select(pair=>(Func<Task<DungeonDownload.Source>>)(async ()=>{
                    var bytes=await DungeonDownload.Fetch(portal,code,pair.Map);
                    return await Task.Run(()=>DungeonDownload.Read(bytes,pair.Map.Id));
                })));
            });
            if(selected!=null)dialog.DialogResult=true;
        };
        local.Click+=async (_,_)=>{
            var picker=new OpenFileDialog{Title="Select dungeon exports, including linked maps",Multiselect=true,Filter="Dungeon exports (*.zip)|*.zip"};
            var folder=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","Docs","Frostlight","737"));
            if(Directory.Exists(folder))picker.InitialDirectory=folder;
            if(picker.ShowDialog(dialog)!=true)return;
            await Run(()=>Prepare(picker.FileNames.Select(file=>(Func<Task<DungeonDownload.Source>>)(()=>Task.Run(()=>{
                if(new FileInfo(file).Length>40L*1024*1024)throw new InvalidDataException("ZIP exceeds 40 MiB.");
                return DungeonDownload.Read(File.ReadAllBytes(file));
            })))));
            if(selected!=null)dialog.DialogResult=true;
        };
        if(dialog.ShowDialog()!=true || selected==null || draftPath!=path || !PersistBeforeSwitch())return;
        try{
            var merge=DungeonDownload.Merge(dungeonProject,working,selected,Path.Combine(AppContext.BaseDirectory,"dungeon-assets"),true);
            var backup=storage.NewDraftPath("Before map import");
            File.Copy(path,backup);
            ContentFiles.SaveDraft(path,baseline,merge.Working,graphLayouts,storyboard,null,merge.Project,awards);
            InstallDocument(baseline,merge.Working,path,graphLayouts,storyboard,merge.Project,awards);
            if(NavigateTo(DungeonSection))openDungeonRecord?.Invoke(selected[0].Map);
            Status.Text=$"Imported {selected.Count} map(s) and {merge.Added} missing records. Backup • {Path.GetFileName(backup)}";
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"Map import",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
}