using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using IRLMMO.Authoring;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private List<Award> awards = [];
    private static readonly JsonSerializerOptions AwardJson = new(JsonSerializerDefaults.Web){ WriteIndented=true };
    internal static List<Award> DefaultAwards()
    {
        using var stream=typeof(MainWindow).Assembly.GetManifestResourceStream("IRLMMO.GameEditor.AchievementDefaults.json")!;
        return JsonSerializer.Deserialize<List<Award>>(stream,AwardJson)!;
    }
    // worldAwards is the optional authored catalogue. An empty override leaves the
    // database's original achievements in play. Keep its raw value for server preview.
    internal static bool HasAuthoredAwards(ContentSnapshot data) =>
        data.AdditionalFields?.TryGetValue("worldAwards",out var value)==true &&
        value.ValueKind==JsonValueKind.Array && value.GetArrayLength()>0;

    internal static List<Award> SnapshotAwards(ContentSnapshot data) =>
        HasAuthoredAwards(data) ? data.AdditionalFields!["worldAwards"].Deserialize<List<Award>>(AwardJson)!
            : DefaultAwards();

    internal static List<Award> ResolveAwards(ContentSnapshot data,List<Award>? saved) =>
        saved is {Count:>0} ? saved : SnapshotAwards(data);

    private string? AwardIssue()
    {
        try
        {
            if(awards.Count==0)return "Keep at least one achievement. Disable retired entries to preserve their history.";
            Award.Validate(awards);
            foreach(var row in awards)
            {
                if(row.ItemId.Length>0 && !working.Items.Any(i=>i.Id==row.ItemId && i.MaximumStack>=row.Quantity))
                    return row.Title+" needs an item and valid stack size from this snapshot.";
                if(!row.Icon.StartsWith("achievement.") && GetIconCatalogue()?.Find(row.Icon)==null)
                    return row.Title+" needs an icon in the connected Android catalogue.";
            }
            return null;
        }
        catch(InvalidDataException ex){return ex.Message;}
    }
    private void ExportAwards()
    {
        if(!CommitEdits())return;
        if(AwardIssue() is {} error){ShowText("Check achievements",error);return;}
        var picker=new SaveFileDialog{FileName="Achievements.json",Filter="Server achievement catalogue|*.json"};
        if(picker.ShowDialog(this)==true)RunFileAction(()=>{
            ContentFiles.WriteAtomic(picker.FileName,path=>File.WriteAllText(path,JsonSerializer.Serialize(awards,AwardJson)));
            Status.Text="Exported server catalogue. See Export & Deployment for installation.";
        });
    }

    private Grid SplitWorkspace(FrameworkElement left,FrameworkElement right)
    {
        var grid=new Grid{Background=Brush("#F2F5FA")};
        grid.ColumnDefinitions.Add(new(){Width=new GridLength(300)});
        grid.ColumnDefinitions.Add(new());
        grid.Children.Add(left);Grid.SetColumn(right,1);grid.Children.Add(right);
        return grid;
    }
    private FrameworkElement AwardPage()
    {
        var list=new ListBox{HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var search=new TextBox();
        var left=new DockPanel{Margin=new Thickness(10)};
        var top=new StackPanel();
        var form=new StackPanel();
        FieldMarkers.Mark(form, FieldDelivery.Awards(baseline));
        var detail=Page(form);
        var count=Hint("");
        var status=Hint("");
        status.Margin=new Thickness(0,0,0,6);
        top.Children.Add(Labeled("Find by name, category or key",search));
        top.Children.Add(Buttons(Button("+ New",()=>Add(false)),Button("Duplicate",()=>Add(true)),Button("Import",Import)));
        top.Children.Add(Buttons(Button("Validate",()=>status.Text=AwardIssue()??"Catalogue valid"),Button("Export JSON",ExportAwards)));
        top.Children.Add(Buttons(Button("Add missing Frostlight awards",()=>{
            var missing=FestivalRules.Awards().Where(a=>!awards.Any(x=>x.Key==a.Key)).ToList();
            awards.AddRange(missing);
            if(missing.Count>0)draftDirty=true;
            search.Text="Frostlight";Reload(missing.FirstOrDefault());
            status.Text=$"Added {missing.Count}. Existing records preserved.";
        })));
        count.ToolTip=HasAuthoredAwards(baseline)
            ? "The server supplied the achievement catalogue. Your draft edits stay local until published."
            : "The snapshot supplied no custom catalogue. The editor uses the original achievements and keeps your saved edits. Publishing achievements sends the entire list.";
        top.Children.Add(count);
        top.Children.Add(status);
        DockPanel.SetDock(top,Dock.Top);left.Children.Add(top);left.Children.Add(list);
        void Import()
        {
            var picker=new OpenFileDialog{Filter="Achievements.json|*.json"};
            if(picker.ShowDialog(this)!=true)return;
            RunFileAction(()=>{
                var incoming=JsonSerializer.Deserialize<List<Award>>(File.ReadAllText(picker.FileName),
                    new JsonSerializerOptions(AwardJson){RespectNullableAnnotations=true})??throw new InvalidDataException("No catalogue found.");
                if(incoming.Count==0||incoming.Any(a=>a==null||a.Requirements.Any(g=>g==null)||a.Prerequisites.Any(string.IsNullOrEmpty)))
                    throw new InvalidDataException("The catalogue contains missing achievements or requirements.");
                Award.Validate(incoming);
                if(MessageBox.Show(this,$"Replace this draft's {awards.Count} achievements with {incoming.Count} imported entries?",
                    "Import achievements",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                awards=incoming;draftDirty=true;search.Clear();Reload();status.Text="Imported "+incoming.Count+" entries.";
            });
        }
        void Add(bool copy)
        {
            var row=copy && list.SelectedItem is ListBoxItem{Tag:Award current}
                ? JsonSerializer.Deserialize<Award>(JsonSerializer.Serialize(current))! : new Award();
            row.Key="achievement.custom."+Guid.NewGuid().ToString("N")[..8];
            row.Order=awards.Count*10+10;
            if(copy)row.Title+=" copy";
            awards.Add(row);draftDirty=true;search.Clear();Reload(row);
        }
        void Reload(Award? chosen=null)
        {
            list.Items.Clear();
            foreach(var row in awards.Where(r=>($"{r.Title} {r.Category} {r.Key}").Contains(search.Text,StringComparison.OrdinalIgnoreCase)).OrderBy(r=>r.Order))
            {
                var entry=new ListBoxItem{Tag=row,Content=Caption(row),ToolTip=row.Key};
                list.Items.Add(entry);
                if(chosen==row)list.SelectedItem=entry;
            }
            count.Text=(list.Items.Count==0 ? "No matches" : list.Items.Count+" of "+awards.Count+" achievements")+
                (HasAuthoredAwards(baseline) ? "" : " · Built-in baseline");
            if(list.SelectedItem==null && list.Items.Count>0)list.SelectedIndex=0;
            if(list.SelectedItem!=null)list.ScrollIntoView(list.SelectedItem);
        }
        string Caption(Award r)=>(r.Enabled?"":"[off] ")+r.Title+"\n"+r.Category+" · "+r.Scope;
        void Refresh()
        {
            form.Children.Clear();
            form.DataContext=null;
            if(list.SelectedItem is not ListBoxItem{Tag:Award row})return;
            form.DataContext=row;
            void AddField(string label,string property)=>form.Children.Add(Field(label,property));
            void Choice(string label,string property,params string[] values)
            {
                var box=new ComboBox{ItemsSource=values};
                box.SetBinding(ComboBox.SelectedItemProperty,Edit(property));
                form.Children.Add(Labeled(label,box));
            }
            void Flag(string text,string property)
            {
                var box=new CheckBox{Content=text,Margin=new Thickness(0,6,0,6)};
                box.SetBinding(CheckBox.IsCheckedProperty,Edit(property));form.Children.Add(box);
            }
            form.Children.Add(Hint("Draft catalogue seeded from server definitions. Reuse stable keys to preserve progress. Disable retired records. A new key starts a new reward history."));
            AddField("Name","Title"); AddField("Permanent key","Key"); Choice("Category","Category",Award.Categories);
            form.Children.Add(Field("Description","Description",true));
            form.Children.Add(IconAssetField("Icon","Icon",()=>row.Title,()=>""));
            Choice("Track progress for","Scope","character","account");
            AddField("Chat title (optional)","Honor");
            form.Children.Add(Hint("Server 788 includes Frostlight defaults. Add them here to customize or disable them. Annual participation creates a permanent badge for each Tree edition. Spirit counts different Frostlight activity awards."));
            AddField("Display order","Order");Flag("Enabled","Enabled");Flag("Hide until earned","Hidden");
            Choice("Requirements","Match","AND","OR");
            form.Children.Add(Hint("AND averages capped progress. OR uses the best result. A single goal shows its raw counter. Prerequisites must all be earned first."));
            foreach(var goal in row.Requirements)
            {
                var line=new StackPanel{DataContext=goal};
                line.Children.Add(Labeled("Lifetime statistic",Picker(Award.Statistics,"Key","Value","Statistic")));
                line.Children.Add(Field("Target","Target"));
                line.Children.Add(Buttons(Button("Remove goal",()=>Change(()=>row.Requirements.Remove(goal)))));
                form.Children.Add(line);
            }
            form.Children.Add(Buttons(Button("+ Requirement",()=>Change(()=>row.Requirements.Add(new())))));
            foreach(var key in row.Prerequisites)
                form.Children.Add(Buttons(Button("Remove • "+(awards.Find(a=>a.Key==key)?.Title??key),()=>Change(()=>row.Prerequisites.Remove(key)))));
            var prereq=new ComboBox{ItemsSource=awards.Where(x=>x!=row && !row.Prerequisites.Contains(x.Key)).ToList(),DisplayMemberPath="Title"};
            form.Children.Add(Labeled("Prerequisite",prereq));
            form.Children.Add(Buttons(Button("+ Link prerequisite",()=>{if(prereq.SelectedItem is Award a)Change(()=>row.Prerequisites.Add(a.Key));})));
            form.Children.Add(Hint("Optional system mail on first completion. Account rewards go to the character that triggers the unlock. Existing completions are never paid again."));
            AddField("Gold","Gold");form.Children.Add(RecordLookup("One item stack (optional)","ItemId",working.Items,true));
            AddField("Quantity within stack limit","Quantity");
            form.Children.Add(Buttons(Button("Delete from draft",()=>{
                if(awards.Count<=1){status.Text="Disable the last achievement to keep its history.";return;}
                if(MessageBox.Show(this,"Remove "+row.Title+" from the draft? Disable published records instead.","Achievements",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                {awards.Remove(row);draftDirty=true;Reload();}
            })));
            void Change(Action edit){edit();draftDirty=true;Refresh();}
        }
        form.AddHandler(Binding.SourceUpdatedEvent,new EventHandler<DataTransferEventArgs>((_,_)=>{
            draftDirty=true;status.Text="";
            if(list.SelectedItem is ListBoxItem{Tag:Award r} entry)entry.Content=Caption(r);
        }));
        list.SelectionChanged+=(_,_)=>{Refresh();detail.ScrollToTop();};
        search.TextChanged+=(_,_)=>Reload();
        Reload();return SplitWorkspace(left,detail);
    }
}
