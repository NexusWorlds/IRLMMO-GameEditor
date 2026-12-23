using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

// The strings are identifiers, never executable expressions. Slot indices in
// the file are zero based, while designers see the in-game slot numbers.
internal static class CombatBindings
{
    internal record Choice(string Key,string Label,string? Template=null);
    internal static readonly string[] Slots=["Ability slot 1 · Combat","Ability slot 2 · Combat","Ability slot 3 · Combat",
        "Ability slot 4 · Utility","Ability slot 5 · Utility","Ability slot 6 · Fallback","Consumables slot","Retreat"];
    internal static readonly string[] Icons=["ability_hunter_loose_arrow","ability_hunter_take_the_gap","ability_hunter_snareline",
        "ability_hunter_read_the_sign","ability_art_hunter_trick_shot","ability_warrior_measured_cut","ability_consumable","ability_retreat"];
    internal static readonly string[] Labels=["Arrow","Gap","Snare","Read","Trick","Strike","Bag","Retreat"];
    internal static int Slot(string key)
    {
        var parts=key.Split('.');
        return parts.Length>=2 && parts[0]=="action" && int.TryParse(parts[1],out int n) && n>=0 && n<Slots.Length?n:-1;
    }
    internal static IEnumerable<Choice> Choices(string kind)
    {
        yield return new("","None · static");
        foreach(var choice in CombatData.Choices(kind))yield return choice;
        if(kind is "Panel" or "Image" or "Text")
        {
            for(int i=0;i<Slots.Length;i++)
            {
                var id="action."+i;
                yield return new(id,Slots[i],kind=="Text"?"{ability}":null);
                if(kind=="Image")yield return new(id+".drawable",Slots[i]+" · icon only");
                if(kind=="Text"){
                    yield return new(id+".label",Slots[i]+" · label only","{ability}");
                    if(i<6)yield return new(id+".cooldown",Slots[i]+" · cooldown","{cooldown}");
                }
            }
        }
        var sources=new List<(string Key,string Label)>{("party","Party row"),("enemy","Enemy row"),
            ("self","My character"),("target","Current target")};
        foreach(var side in new[]{"party","enemy"})
            for(int i=0;i<5;i++)sources.Add(($"{side}.{i}",(side=="party"?"Player ":"Enemy ")+(i+1)));
        foreach(var (key,name) in sources)
        {
            if(key=="self" || key=="party" || key.StartsWith("party."))
                foreach(var choice in CombatPets.Choices(kind,key,name))yield return choice;
            if(kind=="Meter"){
                yield return new(key+".health",name+" · Health");
                yield return new(key+".shield",name+" · Shield");
                yield return new(key+".resource",name+" · Resource");
            }
            if(kind=="Text"){
                yield return new(key+".displayName",name+" · Name","{name}");
                yield return new(key+".healthText",name+" · Current / max HP","{hp} / {max}");
                yield return new(key+".healthPercent",name+" · Health %","{percent}%");
                yield return new(key+".resourceText",name+" · Resource","{resource} / 100");
                yield return new(key+".shieldText",name+" · Shield","{shield}");
            }
            if(kind=="Image")yield return new(key+(key.StartsWith("enemy") || key=="target"?".visual":".appearance"),name+" · Portrait");
        }
        if(kind=="Meter")yield return new("cast.progress","Incoming cast · Progress");
        if(kind=="Text"){
            yield return new("encounter.target","Current target · Heading","{target}");
            yield return new("cast.name","Incoming cast · Name","{cast}");
            yield return new("cast.remaining","Incoming cast · Remaining","{remaining}");
            yield return new("loot.timer","Loot · Countdown","{seconds}");
            yield return new("loot.score","Loot · Your roll","{score}");
            yield return new("server.rewards","Combat · Rewards","{result}");
        }
        if(kind=="Meter")yield break;
        yield return new("loot.roll","Loot · Roll");
        yield return new("loot.pass","Loot · Pass");
        yield return new("report.open","Staff · Fight Stats");
        yield return new("report.close","Staff · Back to victory");
        yield return new("victory.rewards","Boss · View rewards");
        yield return new("finishCombatPresentation","Combat · Return to world");
        yield return new("dungeon.return","Dungeon · Return to world");
    }

    internal static LayoutPart Create(string kind,bool child)
    {
        LayoutPart Part(string name,string type,string binding)=>new(){Name=name,Kind=type,Binding=binding,Ax=50,Ay=50};
        if(kind is "Buff" or "Debuff")
        {
            bool buff=kind=="Buff";
            string id=buff?"effect.self.buff":"effect.target.debuff";
            var chip=Part(buff?"Player buff":"Target debuff","Panel","");
            chip.Condition=buff?"buff":"debuff";
            chip.W=126;chip.H=42;chip.Fill="#E7162028";chip.Stroke=buff?"#79DEAA":"#FC9179";chip.Line=1;chip.Radius=7;
            chip.Children.Add(new(){Name="Effect icon",Kind="Image",Binding=id+".icon",X=5,Y=5,W=32,H=32});
            chip.Children.Add(new(){Name="Effect name",Kind="Text",Binding=id+".name",Text="{value}",W=-44,Wp=100,H=18,Ax=100,X=-4,Y=2,Font=11});
            chip.Children.Add(new(){Name="Duration",Kind="Text",Binding=id+".time",Text="{value}",W=47,H=19,X=41,Y=19,Font=12,Ink=chip.Stroke});
            chip.Children.Add(new(){Name="Stacks",Kind="Text",Binding=id+".stacks",Text="{value}",W=28,H=19,Ax=100,X=-6,Y=19,Font=11});
            chip.Children.Add(new(){Name="Duration bar",Kind="Meter",Binding=id+".time",Wp=100,W=-10,H=3,Ax=50,Ay=100,Y=-2,Ink=chip.Stroke});
            return chip;
        }
        if(kind=="Bar")
        {
            var bar=Part("Health bar","Meter","party.0.health");
            bar.W=child?-12:164;bar.Wp=child?100:0;bar.H=23;bar.Fill="#121618";bar.Ink="#48E081";bar.Radius=5;
            bar.Children.Add(new(){Name="Health value",Kind="Text",Binding="party.0.healthText",
                Text="{hp} / {max}",Wp=100,Hp=100,Ink="#FFFFFF",Font=12});
            return bar;
        }
        var button=Part("Ability button","Panel","action.0");
        button.W=60;button.H=68;button.Fill="#E5141B1F";button.Stroke="#96A9A6";button.Line=1;button.Radius=9;
        button.Children.Add(new(){Name="Slot icon",Kind="Image",Binding="action.0.drawable",Art=Icons[0],
            Wp=100,Hp=100,W=-8,H=-20,Ax=50,Y=3});
        button.Children.Add(new(){Name="Slot label",Kind="Text",Binding="action.0.label",Text="{ability}",
            Wp=100,H=17,Ay=100,Y=-2,Font=10});
        button.Children.Add(new(){Name="Cooldown",Kind="Text",Binding="action.0.cooldown",Text="{cooldown}",
            Wp=100,Hp=100,Fill="#B9070A0C",Radius=9,Font=14});
        return button;
    }

    internal static void Bind(LayoutPart part,Choice choice)
    {
        int oldSlot=Slot(part.Binding),slot=Slot(choice.Key);
        const string petPanel=".classPet.panel";
        if(part.Kind=="Panel" && part.Binding.EndsWith(petPanel) && choice.Key.EndsWith(petPanel)){
            var previous=part.Binding[..^5];
            var next=choice.Key[..^5];
            foreach(var node in CombatLayout.Walk(part.Children).Where(n=>n.Binding.StartsWith(previous)))
                node.Binding=next+node.Binding[previous.Length..];
        }
        if(part.Kind=="Panel" && (oldSlot>=0 || slot>=0 || part.Children.Any(c=>c.Binding.StartsWith("button."))))
        {
            foreach(var child in part.Children)
            {
                if(!child.Binding.StartsWith("button.") && !(oldSlot>=0 && (Slot(child.Binding)==oldSlot || child.Binding is "action.cooldown" or "action.recommended")))continue;
                var suffix=child.Binding.Split('.')[^1];
                if(suffix is not ("drawable" or "label" or "cooldown" or "recommended"))continue;
                child.Binding=slot<0?"button."+suffix:"action."+slot+"."+suffix;
                if(suffix=="label")child.Text=slot<0?(choice.Key==""?"Button":choice.Label.Split(" · ")[^1]):"{ability}";
                if(suffix=="drawable")child.Art=slot>=0?Icons[slot]:choice.Key switch{
                    "loot.pass"=>"ic_group_loot_pass","loot.roll"=>"ic_group_loot_dice",
                    "victory.rewards"=>"ic_boss_victory_trophy",_=>""};
                if(suffix is "cooldown" or "recommended"){
                    child.Text=slot<0?"":suffix=="cooldown"?"{cooldown}":"NOW";
                    child.Hidden=slot<0;
                }
            }
        }
        if(part.Kind=="Meter")
        {
            var source=choice.Key[..Math.Max(0,choice.Key.LastIndexOf('.'))];
            foreach(var child in part.Children.Where(c=>c.Kind=="Text" &&
                (c.Binding.EndsWith(".healthText") || c.Binding.EndsWith(".resourceText") || c.Binding.EndsWith(".shieldText") || c.Binding is "cast.remaining" or "bar.value" || c.Text=="{value}")))
            {
                if(choice.Template=="{value}"){child.Binding=choice.Key;child.Text="{value}";continue;}
                (child.Binding,child.Text)=choice.Key.Split('.')[^1] switch{
                    "health"=>(source+".healthText","{hp} / {max}"),"resource"=>(source+".resourceText","{resource} / 100"),
                    "shield"=>(source+".shieldText","{shield}"),"progress"=>("cast.remaining","{remaining}"),_=>("bar.value","")};
            }
        }
        part.Binding=choice.Key;
        if(choice.Template!=null && part.Kind=="Text")part.Text=choice.Template;
        if(choice.Key!="" && part.MenuAction!=""){part.MenuAction="";part.MenuTarget="";}
        if(part.Kind=="Image")
        {
            if(CombatPets.IsPet(choice.Key))part.Art=choice.Key.Contains(".cosmetic.")?"cosmetic_pug":"friendly_wolf_gray";
            if(slot>=0)part.Art=Icons[slot];
            if(choice.Key.EndsWith(".appearance"))part.Art="player0";
            if(choice.Key.EndsWith(".visual"))part.Art="skeleton_warlord";
        }
    }
}

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private void BindingPicker(LayoutPart p)
        {
            var choices=(sheetUi?SheetCatalog.Choices(ScreenName,p.Kind):accountUi?AccountPreview.Choices(p.Kind):worldHud?WorldHudPreview.Choices(p.Kind):guild?GuildPreview.Choices(p.Kind):social?SocialPreview.Choices(p.Kind):npcs?NpcPreview.Choices(p.Kind):crafting?RecipePreview.Choices(p.Kind):quests?QuestPreview.Choices(p.Kind):skills?SkillBuild.Choices(p.Kind):inventory?WindowViews.Choices(p.Kind,character):CombatBindings.Choices(p.Kind)).ToList();
            if(choices.All(c=>c.Key!=p.Binding))choices.Insert(1,new(p.Binding,"Existing · "+p.Binding,p.Text));
            fields.Children.Add(Label("Game element",true));
            var filter=new TextBox{ToolTip="Filter game elements by name. Clear to see all.",Margin=new(2),Padding=new(4,2,4,2)};
            var picker=new ComboBox{Margin=new(2),Padding=new(4,3,4,3),DisplayMemberPath="Label",ToolTip=sheetUi?"Link a live game control.":accountUi?"Choose an account field or action. Preview data is fictional.":worldHud?"Choose a map control, action button or dynamic menu row.":guild?"Choose a Guild field, bank grid or action.":social?"Choose a social field, party member or action.":npcs?"Bind dialogue, vendor and trade actions.":crafting?"Choose a recipe field or batch control.":quests?"Bind a quest title, tracking checkbox or detail field.":skills?"Sample data follows the selected class and tree.":inventory?"Slot values follow the repeated cell. Item values follow the open details.":"Player 1 is a fixed slot. Party row follows each repeated actor."};
            bool filling=false;
            void Populate(){
                filling=true;
                picker.ItemsSource=choices.Where(c=>c.Label.Contains(filter.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToList();
                picker.SelectedItem=choices.FirstOrDefault(c=>c.Key==p.Binding);
                filling=false;
            }
            Populate();
            picker.SelectionChanged+=(_,_)=>{
                if(!filling && picker.SelectedItem is CombatBindings.Choice choice && choice.Key!=p.Binding)
                    Edit(()=>{
                        if(inventory && p.Kind=="Image" && choice.Key!="" && canvas.Bag?.Art(choice.Key,canvas.Index) is {} icon && layout.Images.ContainsKey(icon))p.Art=icon;
                        CombatBindings.Bind(p,choice);
                    },true);
            };
            filter.TextChanged+=(_,_)=>Populate();
            filter.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Down){picker.Focus();picker.IsDropDownOpen=true;e.Handled=true;}};
            var search=new DockPanel();
            DockAt(search,Label("Find"),Dock.Left);
            search.Children.Add(filter);
            fields.Children.Add(search);
            picker.MaxDropDownHeight=360;
            fields.Children.Add(picker);
            if(p.Binding!="")fields.Children.Add(Label(p.Binding));
        }
    }
}
