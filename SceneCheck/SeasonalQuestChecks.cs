using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.Authoring;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    static void CheckQuestEditors(string file,string output){
        Directory.CreateDirectory(output);
        var draft=ContentFiles.OpenDraft(file);
        var maps=draft.Dungeons!;
        var world=draft.Working;
        var state=maps.Workspace!;
        var doc=SeasonalQuests.Current(state)!;
        var originalHash=WorkspaceState.Hash(world);
        var cards=SeasonalQuests.Records(world,doc).ToArray();
        var routes=doc.FestivalQuests??FestivalQuest.Defaults();
        var expected=routes.Select(FestivalBook.Key).Append(FestivalBook.Heart).Append(FestivalBook.Invitation).ToHashSet();
        Check(cards.Length==expected.Count && expected.SetEquals(cards.Select(q=>q.Id)),"Seasonal quest coverage");
        SeasonalQuests.CheckContacts(world,doc);
        var editor=new MainWindow();
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var type=typeof(MainWindow);
        type.GetField("working",flags)!.SetValue(editor,world);
        type.GetField("baseline",flags)!.SetValue(editor,draft.Baseline);
        type.GetField("dungeonProject",flags)!.SetValue(editor,maps);
        static IEnumerable<FrameworkElement> Controls(DependencyObject node){
            if(node is FrameworkElement e)yield return e;
            foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
                foreach(var control in Controls(child))yield return control;
        }
        static TextBox Box(DependencyObject root,string path)=>Controls(root).OfType<TextBox>().Single(b=>
            b.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path==path);
        var catalogue=(IEnumerable<Quest>)type.GetMethod("QuestCatalogue",flags)!.Invoke(editor,null)!;
        Check(cards.All(c=>catalogue.Count(row=>row.Id==c.Id)==1),"Quest Editor duplicates");
        foreach(var card in cards){
            var tabs=(TabControl)type.GetMethod("QuestEditor",flags)!.Invoke(editor,[card])!;
            tabs.SelectedIndex=1;
            Shot(tabs,780,640,Path.Combine(output,card.Id+".png"));
            var offer=Box(tabs,"Festival.Lines.Offer");
            offer.Text="Welcome from "+card.Name+"! {journal}";
            offer.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
            Check(card.Festival!.Lines.Offer==offer.Text,"Quest field binding "+card.Id);
            var graph=(FrameworkElement)type.GetMethod("QuestGraph",flags)!.Invoke(editor,[card])!;
            Check(graph!=null,"Advanced Quest Editor");
        }
        SeasonalQuests.Save(state,world,cards);
        Console.WriteLine($"PASS Quest Editor and Advanced Quest Editor, {cards.Length} records");
        foreach(var id in new[]{FestivalBook.Merry,FestivalBook.Bramble,FestivalBook.Santa}){
            var npc=world.Npcs.Single(n=>n.Id==id);
            var page=(TabControl)type.GetMethod("NpcDialogueWorkspace",flags)!.Invoke(editor,[npc,null,null])!;
            var tab=page.Items.Cast<TabItem>().Single(t=>t.Header.ToString()=="Quest dialogue");
            page.SelectedItem=tab;
            var sections=Controls(tab).OfType<Expander>().ToArray();
            Check(sections.Length==(id==FestivalBook.Merry?routes.Length:id==FestivalBook.Santa?2:1),"NPC links "+npc.Name);
            sections[0].IsExpanded=true;
            Shot(page,890,730,Path.Combine(output,npc.Name+".png"));
            var records=(Quest[])type.GetField("npcSeasonEdits",flags)!.GetValue(editor)!;
            for(int i=0;i<sections.Length;i++){
                var box=Box(sections[i],"Festival.Lines.Completed");
                box.Text="Saved "+npc.Name+" "+i;
                box.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                Check(records[i].Festival!.Lines.Completed==box.Text,"NPC binding "+npc.Name);
            }
            SeasonalQuests.Save(state,world,records);
        }
        Console.WriteLine($"PASS NPC editor, Bramble 1, Santa 2, Merry {routes.Length}");
        Check(originalHash==WorkspaceState.Hash(world),"Seasonal changes leaked into world");
        var saved=Path.Combine(output,"Test.draft.json");
        ContentFiles.SaveDraft(saved,draft.Baseline,world,dungeons:maps);
        var reopened=ContentFiles.OpenDraft(saved);
        var reload=SeasonalQuests.Current(reopened.Dungeons!.Workspace!)!;
        var archive=Path.Combine(output,"QuestSettings.zip");
        reload.Export(archive);
        var buffer=File.ReadAllBytes(archive);
        var status=new SeasonStatus(reload.Id,true,Convert.ToHexStringLower(SHA256.HashData(buffer)),reload.Enabled,reload.StaffOnly,
            reload.Project?.Key,reload.Project?.Edition,reload.Title,0,0,0,0,DateTimeOffset.UtcNow);
        var decoded=SeasonSync.Decode(buffer,status);
        var book=decoded.QuestBook!;
        Check(book.Pages.Count==expected.Count&&book.Pages.Values.All(l=>l.Offer.StartsWith("Welcome from")&&l.Completed.StartsWith("Saved ")),"settings round trip");
        Check(WorkspaceState.Hash(reload.QuestBook)==WorkspaceState.Hash(book),"settings readback");
        Console.WriteLine("PASS draft, publication, readback, world isolation");
        var extra=new FestivalQuest{Id="new_route",Name="New quest",Activity="boss"};
        decoded.FestivalQuests=[..book.Routes,extra];
        SeasonalQuests.Prepare(decoded,world,true);
        Check(SeasonalQuests.Records(world,decoded).Single(c=>c.Id=="festival.new_route").OfferNpcId==FestivalBook.Merry,"New route");
        var key=FestivalBook.Key(extra);
        void Blocked(Action action){
            try{action();}catch(InvalidDataException){return;}
            throw new Exception("Invalid publication permitted");
        }
        var lines=book.Pages[key];
        book.Pages.Remove(key);Blocked(decoded.Validate);
        book.Pages.Add(key,lines);
        lines.Offer="";Blocked(decoded.Validate);
        lines.Offer="{invalid}";Blocked(decoded.Validate);
        lines.Offer="Offer";decoded.Validate();
        decoded.Links.Remove(new("Quest",key));Blocked(decoded.Validate);
        decoded.Links.Add(new("Quest",key));
        world.Npcs.Single(n=>n.Id==FestivalBook.Merry).Enabled=false;
        Blocked(()=>SeasonalQuests.CheckContacts(world,decoded));
        Console.WriteLine("PASS new route, missing dialogue, empty line, bad placeholder, missing link and missing NPC");
    }
}
