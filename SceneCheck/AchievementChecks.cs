using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.GameEditor;
using IRLMMO.Authoring;

internal partial class SceneCheck
{
    private static void CheckAchievementCatalogue(string path,string output)
    {
        Directory.CreateDirectory(output);
        var draft=ContentFiles.OpenDraft(path);
        var rows=MainWindow.ResolveAwards(draft.Baseline,draft.Achievements);
        var options=new JsonSerializerOptions(JsonSerializerDefaults.Web){WriteIndented=true};
        List<Award> Copy()=>JsonSerializer.Deserialize<List<Award>>(JsonSerializer.Serialize(rows,options),options)!;
        Check(Award.Validate(rows).Count==60 && Award.WithExpansion(rows).Count==60,"60 unique definitions");
        Check(MainWindow.SnapshotAwards(draft.Baseline).Count==60,"new baseline includes defaults without staging a release");
        Check(rows.Count(a=>a.HasMail)==3&&rows.Where(a=>a.HasMail).All(a=>a.MailOnFirstSync==false),"safe mail defaults");
        Check(rows.Count(a=>!string.IsNullOrEmpty(a.Honor))==19,"title awards");
        // The bundled catalogue starts with five staged goals. The working draft
        // and the published catalogue can enable them independently.
        Check(Award.WithExpansion(MainWindow.DefaultAwards()).Count(a=>!a.Enabled)==5,"five staged defaults");
        var enabled=rows.Where(a=>a.Enabled).Select(a=>a.Key).Order().ToArray();
        Check(rows.Single(a=>a.Title=="Local Legend").Links.Count==2,"quest and journal link");
        Check(rows.Single(a=>a.Title=="Good Neighbour").Scope=="account","account visits");
        var parent=rows.Single(a=>a.Title=="Seasoned Adventurer");
        var ordered=Award.Validate(rows.AsEnumerable().Reverse().ToList());
        Check(parent.Links.All(k=>ordered.FindIndex(a=>a.Key==k)<ordered.IndexOf(parent)),"topological order");
        Check(parent.Progress(_=>0,parent.Links.Take(2).Contains)==2 && parent.Progress(_=>0,_=>true)==3,"quota");
        void Bad(Action<Award,List<Award>> edit){
            var sample=Copy();var a=sample.Single(x=>x.Key==parent.Key);edit(a,sample);
            try{Award.Validate(sample);throw new Exception("Invalid definition accepted");}catch(InvalidDataException){}
        }
        Bad((a,_)=>{a.Scope="account";a.Linked=null;a.MinimumLinked=0;a.Requirements=[new(){Statistic="stat.dungeon.clears.v1"}];});
        Bad((a,_)=>a.MinimumLinked=5);
        Bad((a,_)=>a.Linked!.Add(a.Links[0]));
        Bad((a,_)=>a.Linked!.Add(a.Key));
        Bad((a,_)=>a.Linked!.Add("achievement.unknown"));
        Bad((a,b)=>b.Single(g=>g.Key==a.Links[0]).Prerequisites.Add(a.Key));
        Bad((a,b)=>b.Single(g=>g.Key==a.Links[0]).Enabled=false);
        Bad((a,b)=>a.Linked!.Add(b.First(g=>g.Scope=="account").Key));
        Bad((a,b)=>a.Linked!.Add(b.First(g=>g.Hidden).Key));
        Bad((a,b)=>a.Linked!.Add(b.First(g=>g.Seasonal).Key));
        Bad((a,b)=>a.Honor="Merchant");
        Bad((a,_)=>a.MailSubject=new string('s',81));
        Bad((a,_)=>a.MailSubject="two\nlines");
        Bad((a,_)=>a.MailBody=new string('m',1001));
        Check(parent.SubjectText==parent.Title&&parent.BodyText.StartsWith("You earned"),"default achievement mail");
        var window=new MainWindow();
        var type=typeof(MainWindow);
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        type.GetField("baseline",flags)!.SetValue(window,draft.Baseline);
        type.GetField("working",flags)!.SetValue(window,draft.Working);
        type.GetField("awards",flags)!.SetValue(window,rows);
        var content=(Grid)type.GetMethod("AwardPage",flags)!.Invoke(window,null)!;
        ((ContentControl)window.FindName("EditorHost")).Content=content;
        static IEnumerable<FrameworkElement> Walk(DependencyObject e){
            if(e is FrameworkElement element)yield return element;
            foreach(var item in LogicalTreeHelper.GetChildren(e).OfType<DependencyObject>())
                foreach(var child in Walk(item))yield return child;
        }
        void ShotTab(string name){
            content.UpdateLayout();Shot(content,1100,775,Path.Combine(output,name+".png"));
        }
        ShotTab("initial");
        var list=Walk(content).OfType<ListBox>().First();
        list.SelectedItem=list.Items.OfType<ListBoxItem>().Single(i=>i.Tag==parent);
        var tabs=Walk(content).OfType<TabControl>().First();
        tabs.SelectedIndex=1;
        ShotTab("links");
        TextBox Box(string key)=>Walk(tabs).OfType<TextBox>().Single(t=>t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path==key);
        void Set(string key,string value){
            var box=Box(key);box.SetCurrentValue(TextBox.TextProperty,value);box.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        }
        Set("MinimumLinked","2");
        tabs.SelectedIndex=2;
        Set("Gold","42");
        Set("MailSubject","A well-earned rest");
        Set("MailBody","Enjoy the spoils, adventurer!\r\nThe Guild");
        ShotTab("rewards");
        Check(Walk(tabs).OfType<TextBlock>().Any(t=>t.Text.Contains("A well-earned rest")&&t.Text.Contains("The Guild")),"mail preview");
        Check(parent.Gold==42 && parent.MinimumLinked==2 && parent.MailOnFirstSync==false,"editor bindings");
        string? Issue()=>type.GetMethod("AwardIssue",flags)!.Invoke(window,null) as string;
        var issue=Issue();Check(issue==null,issue??"catalogue validation");
        var scratch=Path.Combine(output,"scratch.draft.json");
        ContentFiles.SaveDraft(scratch,draft.Baseline,draft.Working,achievements:rows);
        var saved=ContentFiles.OpenDraft(scratch).Achievements!;
        var file=Path.Combine(output,"Achievements.json");
        File.WriteAllText(file,JsonSerializer.Serialize(saved,options));
        var imported=Award.Validate(JsonSerializer.Deserialize<List<Award>>(File.ReadAllText(file),options)!);
        Check(enabled.SequenceEqual(imported.Where(a=>a.Enabled).Select(a=>a.Key).Order()),"preserve enabled achievements");
        var restored=imported.Single(a=>a.Key==parent.Key);
        Check(restored.SubjectText=="A well-earned rest"&&restored.BodyText=="Enjoy the spoils, adventurer!\r\nThe Guild","mail text exported");
        Check(restored.Gold==42 && restored.MinimumLinked==2&&restored.Links.SequenceEqual(parent.Links),"draft and export");
        var forge=rows.Single(a=>a.Title=="From Field to Forge");
        forge.Quantity=100;Check(Issue()!=null,"reject invalid stack");forge.Quantity=5;
        Console.WriteLine("PASS 60 definitions, editor bindings, scratch save/reopen/export, validation, prerequisites, thresholds, title and mail policy");
    }
}
