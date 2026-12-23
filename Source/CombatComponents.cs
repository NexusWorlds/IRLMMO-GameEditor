using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private string componentFolder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "IRLMMO","GameEditor","Components");

        private static void FreshIds(List<LayoutPart> roots)
        {
            var nodes=CombatLayout.Walk(roots).ToList();
            var ids=nodes.ToDictionary(p=>p.Id,p=>Guid.NewGuid().ToString("N"));
            foreach(var p in nodes){
                p.Id=ids[p.Id];
                if(ids.TryGetValue(p.MenuTarget,out var newTarget))p.MenuTarget=newTarget;
            }
        }

        private void SaveComponent(string file)
        {
            var p=canvas.Selected??throw new InvalidOperationException("Select a layer first.");
            if(canvas.Others.Count>0)throw new InvalidOperationException("Group your selection first with Ctrl+G.");
            var nodes=CombatLayout.Walk([p]).ToList();
            var images=nodes.Select(n=>n.Art).Where(key=>key!="").Distinct().ToDictionary(k=>k,k=>layout.Images[k]);
            var samples=new Dictionary<string,string>();
            foreach(var n in nodes){
                if(canvas.ViewOf(n) is not {} v)continue;
                if(n.Kind=="Text")samples[n.Id]=canvas.Caption(v);
                if(n.Kind=="Image" && canvas.Picture(v) is {} key && layout.Images.TryGetValue(key,out var art)){
                    images[key]=art;samples[n.Id]=key;
                }
            }
            var component=new CombatLayout{Format=layout.Format,Version=5,Screen=layout.Screen,Nodes=[p],Images=images,ComponentPreview=samples};
            component.Save(file);
        }

        private void InsertComponent(string file,bool inside)
        {
            if(canvas.Clean)return;
            var component=CombatLayout.Open(file);
            bool shared=component.Screen!=layout.Screen;
            if(component.Nodes.Count!=1)throw new InvalidDataException("Choose a component containing one root.");
            var parent=inside?canvas.Selected:null;
            if(inside && (parent==null || parent.Locked))throw new InvalidOperationException("Select an unlocked parent.");
            var part=component.Nodes.Single();
            if(shared)AdaptComponent(component,layout.Screen);
            if(inventory)part.When=inside?"Always":canvas.Preview.State;
            if(!CanInsert(parent,part))return;
            var branch=CombatLayout.Walk([part]).ToList();
            var keys=branch.Select(n=>n.Art).Where(k=>k!="").Distinct().ToList();
            var images=new Dictionary<string,string>(layout.Images);
            foreach(var key in keys)
            {
                string data=component.Images[key];
                if((images.TryGetValue(key,out var existing) && existing!=data) || shared && !images.ContainsKey(key)){
                    string replacement=images.FirstOrDefault(e=>e.Value==data).Key??"graphic_"+Guid.NewGuid().ToString("N");
                    foreach(var n in branch.Where(x=>x.Art==key))n.Art=replacement;
                    images[replacement]=data;
                }
                else images[key]=data;
            }
            if(images.Values.Sum(v=>v.Length)>44000000)throw new InvalidDataException("Layout image limit reached.");
            component.Images=images;
            var decoded=component.Decode();
            FreshIds(component.Nodes);
            var list=parent?.Children??layout.Nodes;
            int overlay=parent==null?list.FindIndex(n=>n.Id=="post_dim"):-1;
            Edit(()=>{
                layout.Images=images;canvas.Art=decoded;
                if(overlay>=0 && !canvas.Preview.Modal)list.Insert(overlay,part);else list.Add(part);
                canvas.Others.Clear();canvas.Selected=part;
            },true);
            if(shared)Status("Inserted an independent copy. Choose Game element to connect controls on this screen.");
            if(branch.Any(p=>p.MenuAction!="" && !items.Keys.Any(t=>t.Menu && t.Id==p.MenuTarget)))
                Status("Component added. Choose a destination for the external menu button.");
            canvas.Focus();
        }

        // Preserve the artwork and visible example when the receiving screen has a different data model.
        private static void AdaptComponent(CombatLayout component,string target)
        {
            var branch=CombatLayout.Walk(component.Nodes).ToList();
            var ids=branch.Select(n=>n.Id).ToHashSet();
            foreach(var n in branch){
                if(component.ComponentPreview?.TryGetValue(n.Id,out var sample)==true){
                    if(n.Kind=="Text" && sample!=null && sample.Length<=4000)n.Text=sample;
                    if(n.Kind=="Image" && sample!=null && component.Images.ContainsKey(sample))n.Art=sample;
                }
                else if(n.Kind=="Text" && n.Text.Contains("{value}"))n.Text=n.Text.Replace("{value}",n.Name);
                n.Binding="";n.When="Always";n.Condition="";
                if(n.Repeat!=""){n.Repeat="";n.Wp=0;n.Hp=0;n.W=76;n.H=76;}
                if(n.MenuAction!="" && !ids.Contains(n.MenuTarget)){n.MenuAction="";n.MenuTarget="";}
                if(n.Flow=="stack" && target=="CombatEncounterActivity"){
                    double y=0;
                    foreach(var child in n.Children){child.Y+=y;y=child.Y+child.H;}
                    n.Flow=null;
                }
            }
            component.Screen=target;
        }

        private static CombatCanvas ComponentExample(string file){
            var doc=CombatLayout.Open(file);
            if(doc.Nodes.Count!=1)throw new InvalidDataException("Select a saved component.");
            AdaptComponent(doc,"CharacterEditor");
            var root=doc.Nodes[0];
            root.X=root.Y=0;root.Ax=root.Ay=50;root.Menu=false;
            var view=new CombatCanvas{Roots=doc.Nodes,Art=doc.Decode(),Clean=true,
                Preview=new(State:"Avatar & Gear",Width:388,Height:246)};
            view.Compose();
            if(view.VisibleParts.FirstOrDefault() is {} first && first.Box.Height>240){
                view.Preview=view.Preview with{Height=(int)Math.Min(1200,first.Box.Height+20)};
                view.Compose();
            }
            return view;
        }

        private void Templates()
        {
            if(canvas.Clean){Status("Uncheck Preview to edit components.");return;}
            Run(()=>ComponentGallery().ShowDialog());
        }

        private Window ComponentGallery()
        {
                Directory.CreateDirectory(componentFolder);
                var body=new StackPanel{Margin=new(16)};
                var dialog=new Window{Title="Reusable components",Owner=owner.IsLoaded?owner:null,Content=body,Width=705,
                    SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize};
                body.Children.Add(Label("Shared across all interfaces",true));
                var list=new ListBox{Height=256,Width=228,Margin=new(3),DisplayMemberPath="Name"};
                var preview=new Viewbox{Width=394,Height=246,Stretch=System.Windows.Media.Stretch.Uniform};
                var holder=new Border{Child=preview,Margin=new(6),Background=CombatCanvas.Brush("#10161E")};
                body.Children.Add(Row(list,holder));
                var nested=Tick("Insert inside selected layer",false,"Otherwise add a top-level layer.",_=>{});
                nested.IsEnabled=canvas.Selected is {Locked:false};
                var detail=Label("Select a component to preview it.");
                detail.TextWrapping=TextWrapping.Wrap;
                body.Children.Add(detail);
                string PathFor(string name)
                {
                    if(name.Length is 0 or >60 || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || name.Trim('.')=="")
                        throw new InvalidDataException("Enter a valid component name, up to 60 characters.");
                    return Path.Combine(componentFolder,name+".json");
                }
                void Populate(string? path=null){
                    var starter=Directory.EnumerateFiles(AppContext.BaseDirectory,"Shared-*.component.json")
                        .OrderBy(f=>f).Select(f=>new ComponentEntry("◆  "+Path.GetFileName(f)[7..^15].Replace('-',' '),f,true));
                    var mine=Directory.EnumerateFiles(componentFolder,"*.json").OrderBy(f=>f)
                        .Select(f=>new ComponentEntry(Path.GetFileNameWithoutExtension(f),f,false));
                    var entries=starter.Concat(mine).ToList();
                    list.ItemsSource=entries;
                    if(entries.Count>0)list.SelectedIndex=Math.Max(0,entries.FindIndex(e=>e.File==path));
                }
                var add=Btn("Insert copy","Insert an editable copy in the active view.",()=>Run(()=>{
                    if(list.SelectedItem is not ComponentEntry entry)return;
                    InsertComponent(entry.File,nested.IsChecked==true);dialog.Close();
                }));
                var remove=Btn("Delete…","Remove a saved component only.",()=>Run(()=>{
                    if(list.SelectedItem is not ComponentEntry{Starter:false} entry)return;
                    if(MessageBox.Show(dialog,"Delete "+entry.Name+"?","Components",MessageBoxButton.YesNo)==MessageBoxResult.Yes){
                        File.Delete(entry.File);Populate();
                    }
                }));
                list.SelectionChanged+=(_,_)=>{
                    preview.Child=null;add.IsEnabled=remove.IsEnabled=false;
                    if(list.SelectedItem is not ComponentEntry entry)return;
                    remove.IsEnabled=!entry.Starter;
                    try{
                        preview.Child=ComponentExample(entry.File);add.IsEnabled=true;
                        detail.Text=entry.Starter?"Starter design. Use Game element to assign actions after inserting.":
                            "Copies keep their own edits. Between interfaces, data and actions become static examples. Rebind them in Game element.";
                    }catch(Exception ex){detail.Text=ex.Message;}
                };
                Populate();body.Children.Add(Row(add,remove,nested));
                body.Children.Add(Label("Save selected layer and children",true));
                var name=new TextBox{Text=canvas.Selected?.Name??"",Margin=new(3),Width=310,MaxLength=60,Padding=new(5)};
                var save=Btn("Save component","Use an existing name to replace a saved component.",()=>Run(()=>{
                    var file=PathFor(name.Text.Trim());
                    if(File.Exists(file) && MessageBox.Show(dialog,"Replace this saved component?","Components",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                    SaveComponent(file);Populate(file);
                }));
                save.IsEnabled=canvas.Selected!=null && canvas.Others.Count==0;
                body.Children.Add(Row(name,save));
                body.Children.Add(Label("Select a panel or group multiple layers with Ctrl+G before saving."));
                return dialog;
        }
        private record ComponentEntry(string Name,string File,bool Starter);


        private void MenuPicker(LayoutPart p)
        {
            if(p.Kind=="Meter")return;
            if(p.Kind=="Panel")fields.Children.Add(Tick("Custom menu panel",p.Menu,
                "Visible while editing. Starts closed in Preview. Open it from another layer.",v=>Edit(()=>p.Menu=v,true)));
            var targets=items.Keys.Where(n=>n.Menu && n!=p).ToList();
            if(targets.Count==0 && p.MenuAction=="")return;
            fields.Children.Add(Label("Menu action"));
            string[] verbs=["None","Open","Close","Toggle"];
            fields.Children.Add(Options(verbs,Math.Max(0,Array.IndexOf(verbs,p.MenuAction)),"A menu action replaces the normal click in Preview.",i=>Edit(()=>{
                p.MenuAction=i==0?"":verbs[i];
                if(i==0)p.MenuTarget="";
                else if(p.MenuTarget=="" && targets.Count>0)p.MenuTarget=targets[0].Id;
            })));
            if(p.MenuAction!=""){
                string[] labels=["Choose menu…",..targets.Select((n,i)=>(i+1)+". "+n.Name)];
                fields.Children.Add(Options(labels,targets.FindIndex(n=>n.Id==p.MenuTarget)+1,
                    "Target panel. Use a close button inside the menu or an external toggle.",
                    i=>Edit(()=>p.MenuTarget=i==0?"":targets[i-1].Id)));
            }
        }
    }
}

