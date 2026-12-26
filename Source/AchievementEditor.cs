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
        Award.WithExpansion(HasAuthoredAwards(data) ? data.AdditionalFields!["worldAwards"].Deserialize<List<Award>>(AwardJson)!
            : DefaultAwards());

    internal static List<Award> ResolveAwards(ContentSnapshot data,List<Award>? saved) =>
        saved is {Count:>0} ? Award.WithExpansion(saved) : SnapshotAwards(data);

    internal static string AwardSummary(Award a,ContentSnapshot data)
    {
        var goals=new List<string>();
        if(a.Requirements.Count>0)goals.Add(string.Join(a.Match=="OR"?" or ":" and ",
            a.Requirements.Select(g=>$"{g.Target:N0} {Award.Statistics.GetValueOrDefault(g.Statistic,g.Statistic)}")));
        if(a.Links.Count>0)goals.Add($"{a.Needed} of {a.Links.Count} achievements");
        var gifts=new List<string>();
        if(!string.IsNullOrWhiteSpace(a.Honor))gifts.Add("Title · "+a.Honor);
        if(a.Gold>0)gifts.Add($"{a.Gold:N0} gold");
        if(a.ItemId!="")gifts.Add($"{a.Quantity} × "+(data.Items.FirstOrDefault(i=>i.Id==a.ItemId)?.Name??"Missing item"));
        return (goals.Count==0?"Add a requirement":string.Join(" + ",goals))+"\n"+
            (gifts.Count==0?"Recognition only":string.Join("  ·  ",gifts))+
            (a.HasMail?(a.MailOnFirstSync==false?"  ·  Mail after first sync":"  ·  Includes first-sync mail"):"");
    }

    private void ReviewAwardChanges(){
        if(AwardIssue() is {} error){ShowText("Check achievements",error);return;}
        var previous=SnapshotAwards(baseline);
        var changed=awards.Where(a=>JsonSerializer.Serialize(a)!=JsonSerializer.Serialize(previous.Find(p=>p.Key==a.Key))).ToList();
        var summary=changed.Select(a=>$"{a.Title}  ·  {a.Scope}"+(a.Enabled?"":"  ·  Disabled")+"\n"+AwardSummary(a,working)+(a.HasMail?"\n"+a.SubjectText+"\n"+a.BodyText:""));
        ShowText("Review achievements",$"{changed.Count} changed definitions. {changed.Count(a=>a.Enabled&&a.HasMail&&a.MailOnFirstSync!=false)} include mail on first sync.\n"+
            "Player records are not in this snapshot. Recipient counts are unavailable. Existing completions do not pay again.\n\n"+string.Join("\n\n",summary));
    }

    private string? AwardIssue()
    {
        try
        {
            if(awards.Count==0)return "Keep at least one achievement. Disable retired entries to preserve their history.";
            Award.Validate(awards);
            foreach(var previous in SnapshotAwards(baseline))
                if(!awards.Any(a=>a.Key==previous.Key && a.Scope==previous.Scope))
                    return "Keep the key and scope of "+previous.Title+". Disable it to retire it.";
            foreach(var row in awards)
            {
                if(row.ItemId.Length>0 && !working.Items.Any(i=>i.Id==row.ItemId && i.MaximumStack>=row.Quantity && (!i.HasSetting("isEnabled")||i.IsEnabled) && (row.Quantity==1||!i.HasSetting("isUnique")||!i.AdditionalFields!["server"].GetProperty("isUnique").GetBoolean())))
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
        var grid=new Grid{Background = WebsiteTheme.Panel};
        grid.ColumnDefinitions.Add(new(){Width=new GridLength(300)});
        grid.ColumnDefinitions.Add(new());
        grid.Children.Add(left);Grid.SetColumn(right,1);grid.Children.Add(right);
        return grid;
    }
    private FrameworkElement AwardPage()
    {
        int tab=0;
        Action? preview=null;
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
        top.Children.Add(Buttons(Button("Review changes",ReviewAwardChanges)));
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
                incoming=Award.WithExpansion(incoming);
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
            row.MailOnFirstSync=false;
            if(copy){row.Title+=" copy";row.Honor=null;}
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
            preview=null;
            form.Children.Clear();
            form.DataContext=null;
            if(list.SelectedItem is not ListBoxItem{Tag:Award row})return;
            form.DataContext=row;
            var tabs=new TabControl{Margin=new Thickness(0,8,0,0)};
            StackPanel PageTab(string header){
                var panel=new StackPanel{Margin=new Thickness(12)};
                tabs.Items.Add(new TabItem{Header=header,Content=panel,Padding=new Thickness(16,7,16,7)});
                return panel;
            }
            var details=PageTab("Details");
            var requirements=PageTab("Requirements");
            var rewards=PageTab("Rewards");
            tabs.SelectedIndex=tab;
            tabs.SelectionChanged+=(_,e)=>{if(e.OriginalSource==tabs)tab=tabs.SelectedIndex;};
            form.Children.Add(new TextBlock{Text=row.Title,FontSize=22,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
            var summary=Hint("");
            form.Children.Add(summary);
            form.Children.Add(tabs);
            var letter=new StackPanel();
            var sample=Hint("");
            preview=()=>{
                summary.Text=AwardSummary(row,working);
                letter.Visibility=row.HasMail?Visibility.Visible:Visibility.Collapsed;
                sample.Text="From Achievements   ·   "+row.SubjectText+"\n"+row.BodyText;
            };
            preview();
            void Choice(StackPanel parent,string label,string property,params string[] values)
            {
                var box=new ComboBox{ItemsSource=values};
                box.SetBinding(ComboBox.SelectedItemProperty,Edit(property));
                parent.Children.Add(Labeled(label,box));
            }
            void Flag(StackPanel parent,string text,string property)
            {
                var box=new CheckBox{Content=text,Margin=new Thickness(0,6,0,6)};
                box.SetBinding(CheckBox.IsCheckedProperty,Edit(property));parent.Children.Add(box);
            }
            details.Children.Add(Field("Name","Title"));
            Choice(details,"Category","Category",Award.Categories);
            details.Children.Add(Field("Description","Description",true));
            details.Children.Add(IconAssetField("Icon","Icon",()=>row.Title,()=>""));
            var saved=SnapshotAwards(baseline).Any(a=>a.Key==row.Key);
            if(saved)details.Children.Add(Hint($"Permanent {row.Scope} key · {row.Key}"));
            else{
                details.Children.Add(Field("Permanent key","Key"));
                Choice(details,"Track progress for","Scope","character","account");
            }
            details.Children.Add(Field("Display order","Order"));
            Flag(details,"Enabled","Enabled");
            Flag(details,"Hide until earned","Hidden");
            var consumers=awards.Where(a=>a.Links.Contains(row.Key)||a.Prerequisites.Contains(row.Key)).Select(a=>a.Title).ToList();
            if(consumers.Count>0)details.Children.Add(Hint("Used by · "+string.Join(", ",consumers)));
            if(saved)details.Children.Add(Hint("Disable retired records to keep progress and reward history."));
            else details.Children.Add(Buttons(Button("Delete from draft",()=>{
                if(awards.Count<=1||consumers.Count!=0){status.Text="Remove incoming links first and keep at least one achievement.";return;}
                if(MessageBox.Show(this,"Remove "+row.Title+" from the draft?","Achievements",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                {awards.Remove(row);draftDirty=true;Reload();}
            })));

            requirements.Children.Add(Hint("Use a statistic, completed achievements, or both. Both groups must finish when present."));
            if(row.Requirements.Count>1)Choice(requirements,"Match statistics","Match","AND","OR");
            foreach(var goal in row.Requirements)
            {
                var line=new StackPanel{DataContext=goal};
                line.Children.Add(Labeled("Lifetime statistic",Picker(Award.Statistics,"Key","Value","Statistic")));
                line.Children.Add(Field("Target","Target"));
                line.Children.Add(Buttons(Button("Remove statistic",()=>Change(()=>row.Requirements.Remove(goal)))));
                requirements.Children.Add(line);
            }
            requirements.Children.Add(Buttons(Button("+ Statistic",()=>Change(()=>row.Requirements.Add(new())))));
            StackPanel Links(bool gate){
                var area=new StackPanel();
                var keys=gate?row.Prerequisites:row.Links.ToList();
                if(!gate){
                    var mode=new ComboBox{ItemsSource=new[]{"All selected","Any one","At least…"},
                        SelectedIndex=row.MinimumLinked==0?0:row.MinimumLinked==1?1:2};
                    area.Children.Add(Labeled("Completed achievements",mode));
                    mode.SelectionChanged+=(_,_)=>Change(()=>row.MinimumLinked=mode.SelectedIndex);
                    if(row.MinimumLinked>1)area.Children.Add(Field("Number required","MinimumLinked"));
                }
                foreach(var key in keys){
                    var name=awards.Find(a=>a.Key==key)?.Title??key;
                    area.Children.Add(Buttons(Button("Remove  ·  "+name,()=>Change(()=>{
                        if(gate)row.Prerequisites.Remove(key);
                        else{
                            row.Linked!.Remove(key);
                            if(row.Linked.Count==0){row.Linked=null;row.MinimumLinked=0;}
                        }
                    }))));
                }
                bool Reaches(Award item,HashSet<string> seen){
                    if(item.Key==row.Key)return true;
                    if(!seen.Add(item.Key))return false;
                    return item.Links.Concat(item.Prerequisites).Any(k=>awards.Find(a=>a.Key==k) is {} next && Reaches(next,seen));
                }
                var pick=new ComboBox{IsEditable=true,IsTextSearchEnabled=true,DisplayMemberPath="Title",MaxDropDownHeight=240};
                void Available(){
                    pick.ItemsSource=awards.Where(x=>x!=row && x.Scope==row.Scope && x.Enabled &&
                        (!x.Hidden||row.Hidden) && (!x.Seasonal||row.Seasonal) &&
                        !x.Requirements.Any(g=>g.Statistic==FestivalRules.Stat("annual")) &&
                        !row.Prerequisites.Contains(x.Key)&&!row.Links.Contains(x.Key)&&!Reaches(x,new()))
                        .OrderBy(a=>a.Title).ToList();
                }
                Available();
                pick.GotKeyboardFocus+=(_,_)=>{if(pick.SelectedItem==null)Available();};
                area.Children.Add(Labeled(gate?"Required before progress counts":"Find by name",pick));
                area.Children.Add(Buttons(Button(gate?"+ Prerequisite":"+ Achievement",()=>{
                    if(pick.SelectedItem is not Award chosen){status.Text="Select an achievement from the list.";return;}
                    Change(()=>{if(gate)row.Prerequisites.Add(chosen.Key);else (row.Linked??=[]).Add(chosen.Key);});
                })));
                return area;
            }
            requirements.Children.Add(Links(false));
            requirements.Children.Add(new Expander{Header="Prerequisites  ·  "+row.Prerequisites.Count,
                IsExpanded=row.Prerequisites.Count!=0,Content=Links(true),Margin=new Thickness(0,10,0,4)});
            requirements.Children.Add(Hint("Prerequisites unlock eligibility. Earlier lifetime progress still counts."));
            rewards.Children.Add(Hint("Leave rewards empty for recognition only. Titles unlock on the Character Sheet. Gold and items arrive together in Mail."));
            rewards.Children.Add(Field("Character title (optional)","Honor"));
            rewards.Children.Add(Field("Gold","Gold"));
            rewards.Children.Add(RecordLookup("One item stack (optional)","ItemId",working.Items,true));
            rewards.Children.Add(Field("Quantity","Quantity"));
            var history=new CheckBox{Content="Also mail rewards when past progress qualifies on first sync",
                Margin=new Thickness(0,10,0,8),IsChecked=row.MailOnFirstSync??row.HasMail};
            history.Click+=(_,_)=>{row.MailOnFirstSync=history.IsChecked==true;draftDirty=true;preview?.Invoke();};
            letter.Children.Add(Field("Mail subject  ·  80 characters","MailSubject"));
            letter.Children.Add(Field("Message  ·  1,000 characters","MailBody",true));
            letter.Children.Add(Hint("Leave either field blank to use its default. Changes apply to future mail only."));
            letter.Children.Add(sample);
            letter.Children.Add(history);
            rewards.Children.Add(letter);
            letter.Children.Add(Hint("First sync is the first evaluation of this achievement for its owner. Earlier completions never pay again after edits. An account reward goes to the character that finishes it."));
            rewards.Children.Add(Buttons(Button("Review reward changes",ReviewAwardChanges)));
            void Change(Action edit){edit();draftDirty=true;Refresh();}
        }
        form.AddHandler(Binding.SourceUpdatedEvent,new EventHandler<DataTransferEventArgs>((_,_)=>{
            draftDirty=true;status.Text="";
            if(form.DataContext is Award current && current.HasMail && current.MailOnFirstSync==null &&
                !SnapshotAwards(baseline).Any(x=>x.Key==current.Key && x.HasMail)) current.MailOnFirstSync=false;
            preview?.Invoke();
            if(list.SelectedItem is ListBoxItem{Tag:Award r} entry)entry.Content=Caption(r);
        }));
        list.SelectionChanged+=(_,_)=>{Refresh();detail.ScrollToTop();};
        search.TextChanged+=(_,_)=>Reload();
        Reload();return SplitWorkspace(left,detail);
    }
}
