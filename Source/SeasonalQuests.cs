using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.Authoring;

namespace IRLMMO.GameEditor;

public sealed class SeasonalEdit
{
    public QuestLines Lines {get;set;}=new();
    public FestivalQuest? Route {get;set;}
    public int Tokens {get;set;}
}

internal static class SeasonalQuests
{
    internal static T Copy<T>(T source)=>JsonSerializer.Deserialize<T>(
        JsonSerializer.SerializeToUtf8Bytes(source,JsonSerializerOptions.Web),JsonSerializerOptions.Web)!;
    internal static SeasonDefinition? Current(WorkspaceState state)=>
        state.Edits.GetValueOrDefault("frostlight")??state.Seasons.GetValueOrDefault("frostlight")?.Event;

    internal static FestivalBook Read(SeasonDefinition doc,ContentSnapshot? snapshot){
        if(doc.QuestBook!=null)return doc.QuestBook;
        var book=FestivalBook.Legacy(doc.FestivalQuests);
        foreach(var q in snapshot?.Quests??[]){
            if(!book.Pages.TryGetValue(q.Id,out var lines))continue;
            if(q.Id==FestivalBook.Heart || q.Id==FestivalBook.Invitation){
                lines.Title=q.Name;
                if(!string.IsNullOrWhiteSpace(q.Description)&&q.Description!=book.Text(q.Id,lines.Journal))
                    lines.Journal=q.Description;
            }
        }
        return book;
    }

    // Migrate legacy settings, or reconcile an explicit add/remove in the activity list.
    // Never repair a missing dialogue during export of an already authored book.
    internal static void Prepare(SeasonDefinition doc, ContentSnapshot? snapshot=null,bool changed=false){
        var book=Read(doc,snapshot);
        if(changed)book.Reconcile(doc.FestivalQuests??book.Routes);
        book.Template=null;
        doc.FestivalQuests=book.Routes;
        doc.QuestBook=book;
        if(changed)doc.Links.RemoveAll(l=>l.Kind=="Quest"&&l.Id.StartsWith("festival.",StringComparison.Ordinal)&&!book.Pages.ContainsKey(l.Id));
        foreach(var key in book.Pages.Keys){
            var link=new SeasonLink("Quest",key);
            if(!doc.Links.Contains(link))doc.Links.Add(link);
        }
        book.Validate(doc.Links.Where(l=>l.Kind=="Quest").Select(l=>l.Id));
    }

    internal static IEnumerable<Quest> Records(ContentSnapshot world,SeasonDefinition? doc){
        if(doc==null)yield break;
        var book=Read(doc,world);
        foreach(var entry in book.Pages){
            var id=entry.Key;
            var route=book.Routes.FirstOrDefault(r=>FestivalBook.Key(r)==id);
            var original=world.Quests.FirstOrDefault(q=>q.Id==id);
            var quest=original==null?new Quest{Id=id,Type="quest"}:(Quest)ContentFiles.CopyRecord(original);
            var text=Copy(entry.Value);
            quest.Name=route?.Name??text.Title;
            quest.Description=text.Journal;
            quest.OfferNpcId=route!=null?FestivalBook.Merry:id==FestivalBook.Invitation?FestivalBook.Bramble:FestivalBook.Santa;
            quest.TurnInNpcId=route!=null?FestivalBook.Merry:FestivalBook.Santa;
            quest.Cadence=route?.Cadence??(id==FestivalBook.Heart?"Daily":"Once");
            quest.Festival=new(){Lines=text,Route=Copy(route),Tokens=route?.Tokens??book.InvitationTokens};
            if(route!=null){
                quest.Objectives.Clear();
                quest.Objectives.Add(new(){Kind="festival_activity",Target=route.Activity,Amount=route.Count});
            }
            if(id==FestivalBook.Invitation && quest.Objectives.Count==0)quest.Objectives.Add(new(){Kind="festival_visit"});
            yield return quest;
        }
    }

    internal static void CheckContacts(ContentSnapshot world,SeasonDefinition doc){
        var ids=world.Npcs.Where(n=>n.Enabled).Select(n=>n.Id).ToHashSet();
        var cards=Records(world,doc).ToArray();
        // Generated festival.* entries in a server snapshot can be retired in this draft.
        foreach(var q in world.Quests.Where(q=>
                q.Objectives.Any(o=>o.Kind.StartsWith("festival_",StringComparison.Ordinal))||
                q.OfferNpcId is FestivalBook.Merry or FestivalBook.Santa)){
            if(!cards.Any(card=>card.Id==q.Id) && !q.Id.StartsWith("festival.",StringComparison.Ordinal))
                throw new InvalidDataException($"Add {q.Name} to the seasonal Quest and NPC Dialogue Editors before publishing.");
        }
        foreach(var quest in cards)
            if(!ids.Contains(quest.OfferNpcId)||!ids.Contains(quest.TurnInNpcId))
                throw new InvalidDataException($"Check the NPCs for {quest.Name} in the NPC Editor.");
        foreach(var link in doc.Links.Where(l=>l.Kind=="Quest"))
            if(cards.Count(q=>q.Id==link.Id&&q.Festival!=null)!=1)
                throw new InvalidDataException("Open the quest and complete its dialogue before publishing "+link.Id);
    }

    internal static void Save(WorkspaceState state, ContentSnapshot world, IEnumerable<Quest> changes,string? greeting=null){
        var doc=Copy(Current(state)??throw new InvalidDataException("Sync the festival before editing quests."));
        if(doc.QuestBook==null)Prepare(doc,world);
        var book=doc.QuestBook!;
        if(greeting!=null)book.MarketGreeting=greeting;
        var edits=changes.ToArray();
        foreach(var q in edits){
            var edit=q.Festival!;
            if(!book.Pages.ContainsKey(q.Id))throw new InvalidDataException("This quest was removed. Reopen Quests.");
            var lines=Copy(edit.Lines);
            lines.Journal=q.Description;
            if(edit.Route is {} route){
                var row=book.Routes.Single(r=>FestivalBook.Key(r)==q.Id);
                row.Name=q.Name;
                row.Cadence=q.Cadence;
                row.Activity=route.Activity;
                row.Count=route.Count;
                // Equal prices within each cadence are an economy invariant.
                foreach(var same in book.Routes.Where(r=>r.Cadence==row.Cadence))same.Tokens=edit.Tokens;
            }else{
                lines.Title=q.Name;
                if(q.Id==FestivalBook.Invitation)book.InvitationTokens=edit.Tokens;
            }
            book.Pages[q.Id]=lines;
        }
        doc.FestivalQuests=book.Routes;
        book.Validate(doc.Links.Where(l=>l.Kind=="Quest").Select(l=>l.Id));
        state.Edits[doc.Id]=doc;
        // The idol exchange remains owned by the village map.
        if(edits.FirstOrDefault(q=>q.Id==FestivalBook.Heart) is {} heart &&
           world.Quests.FirstOrDefault(q=>q.Id==heart.Id) is {} target){
            target.Name=heart.Name;
            target.Description=book.Text(heart.Id,heart.Description,0,3);
        }
    }
}

public partial class MainWindow
{
    ObservableCollection<Quest>? questCatalogue;
    IEnumerable<Quest> FestivalCards()=>SeasonalQuests.Records(working,SeasonalQuests.Current(State));
    ObservableCollection<Quest> QuestCatalogue(){
        if(questCatalogue!=null)return questCatalogue;
        var seasonal=FestivalCards().ToDictionary(q=>q.Id);
        questCatalogue=new(working.Quests.Where(q=>!seasonal.ContainsKey(q.Id) && (seasonal.Count==0||!q.Id.StartsWith("festival.",StringComparison.Ordinal))).Concat(seasonal.Values));
        return questCatalogue;
    }
    void InvalidateQuestCatalogue(){
        questCatalogue=null;
        workspaces.Remove(CatalogueKind.Quest);
    }

    FrameworkElement SeasonalWords(Quest q){
        var panel=new StackPanel{DataContext=q};
        bool intro=q.Id==FestivalBook.Invitation, idol=q.Id==FestivalBook.Heart;
        panel.Children.Add(Hint(intro?"Bramble offers the quest. Santa receives it. Use {title}, {tokens} and {journal}.":
            idol?"Santa offers and receives the daily idol quest. Use {title}, {journal}, {current} and {count}.":
            "Merry offers and receives this quest. Use {title}, {objective}, {journal}, {activity}, {period}, {count}, {current} and {tokens}."));
        void Line(string name,string property,bool large=true)=>panel.Children.Add(Field(name,"Festival.Lines."+property,large));
        Line("Offer","Offer");
        Line("After acceptance","Accepted");
        Line("In progress","Progress");
        if(intro)Line("Bramble after the village visit","Reminder");
        Line(intro?"Santa before turn-in":"Ready to turn in","Ready");
        Line("After turn-in","Completed");
        Line("Already claimed","Replay");
        if(intro){
            Line("Accept reply","Accept",false);Line("Decline reply","Decline",false);
            Line("Continue reply","Leave",false);Line("Return to Santa reply","ReturnReply",false);
            Line("Farewell","Goodbye");
        }
        return Page(panel);
    }

    FrameworkElement SeasonalDetails(Quest q){
        var panel=new StackPanel{DataContext=q};
        panel.Children.Add(Hint("Frostlight Festival   /   "+NpcName(q,q.OfferNpcId)+" → "+NpcName(q,q.TurnInNpcId)+
            "\nSave the quest, then sync seasonal settings. The dialogue tab controls what the NPC says."));
        panel.Children.Add(Field("Quest name","Name"));
        panel.Children.Add(Field("Journal description","Description",true));
        if(q.Id!=FestivalBook.Heart){
            panel.Children.Add(Field("Objective text","Festival.Lines.Objective"));
            if(q.Festival!.Route!=null){
                panel.Children.Add(Labeled("Reset",ChoiceList(["Daily","Weekly"],"Cadence")));
                panel.Children.Add(Labeled("Activity",Picker(FestivalQuest.Actions.ToArray(),"Key","Value","Festival.Route.Activity")));
                panel.Children.Add(Field("Required count","Festival.Route.Count"));
                panel.Children.Add(Hint("Use {activity}, {count}, {objective}, {period} and {tokens} in the journal. Token changes apply to all choices in the selected reset group."));
            }else{
                panel.Children.Add(Field("First journal step","Festival.Lines.StepOne",true));
                panel.Children.Add(Field("Second journal step","Festival.Lines.StepTwo",true));
            }
            panel.Children.Add(Field("Frostlight tokens","Festival.Tokens"));
        }else panel.Children.Add(Hint("The daily exchange requires the three forest ingredients and awards one idol. Publish the Village for changes to its map quest name or journal."));
        return Page(panel);
    }

    Quest[] npcSeasonEdits=[];
    TextBox? npcSeasonGreeting;
    FrameworkElement NpcQuestWords(Npc npc){
        var panel=new StackPanel();
        if(npc.Id==FestivalBook.Merry){
            var greeting=SeasonalQuests.Read(SeasonalQuests.Current(State)!,working).MarketGreeting;
            npcSeasonGreeting=new TextBox{Text=greeting,MinHeight=52,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap};
            panel.Children.Add(Labeled("Market greeting",npcSeasonGreeting));
        }
        foreach(var quest in npcSeasonEdits){
            var body=new StackPanel();
            body.Children.Add(Button("Open quest",()=>OpenQuestFromDialogue(npc,quest.Id)));
            var fields=(ScrollViewer)SeasonalWords(quest);
            var lines=(FrameworkElement)fields.Content;
            fields.Content=null;
            body.Children.Add(lines);
            panel.Children.Add(new Expander{Header=quest.Name+"   /   "+quest.Cadence,Content=body,
                Margin=new Thickness(4,8,4,4),IsExpanded=npcSeasonEdits.Length==1});
        }
        return Page(panel);
    }
    bool SaveNpcQuestWords(Window popup){
        if(npcSeasonEdits.Length==0 && npcSeasonGreeting==null)return true;
        var original=FestivalCards().ToDictionary(q=>q.Id);
        var changed=npcSeasonEdits.Where(q=>!ContentFiles.RecordsMatch(original[q.Id],q)).ToArray();
        var greeting=npcSeasonGreeting?.Text;
        if(changed.Length==0 && (greeting==null||greeting==SeasonalQuests.Read(SeasonalQuests.Current(State)!,working).MarketGreeting))return true;
        var result=MessageBox.Show(popup,"Save quest dialogue changes to the workspace?","Quest dialogue",MessageBoxButton.YesNoCancel);
        if(result==MessageBoxResult.No)return true;
        if(result!=MessageBoxResult.Yes)return false;
        try{
            SeasonalQuests.Save(State,working,changed,greeting);
            InvalidateQuestCatalogue();
            draftDirty=true;
            PersistDraftQuietly();
            return true;
        }catch(InvalidDataException e){MessageBox.Show(popup,e.Message,"Check quest dialogue");return false;}
    }
}
