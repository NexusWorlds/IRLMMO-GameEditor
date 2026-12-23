using System.Windows;
namespace IRLMMO.GameEditor;

internal sealed partial class WorldHudPreview
{
    internal static readonly string[] Views=["World map","Outdoor joystick","Near home","Village","Party tether","Home yard","Inside house","Visiting","Guild hall","Tavern","Dungeon instance","Gathering","Revival","Guild hall · manager","Near home · joystick","Near home · village toggle"];
    internal static readonly string[] Menus=["Action bar","Character menu","Social menu","Location / instance menu","System menu"];
    internal static readonly string[] Keys=["character","inventory","objective","social","staff","location","system"];
    internal int Scene,Menu;
    internal string SampleName="Rowan";
    internal int PetChoice=1;
    internal bool PetDown;
    internal string ClassName=>PetChoice switch{1=>"Hunter",2=>"Necromancer",3=>"Warlock",_=>"Warrior"};
    internal CombatPets.Pet? Pet=>Scene==12?null:CombatPets.ClassPet(ClassName.ToLowerInvariant());
    internal double PetFraction=>PetDown?0:(Pet?.Percent??0)/100.0;
    internal bool Staff,Home;
    internal bool Editing;
    internal bool Indoor=>Scene is >=5 and <=10 or 13;
    internal bool Joystick=>Scene is 1 or 3 or 4 or 14 || Indoor;
    internal bool NearHome=>Scene is 2 or 14 or 15;
    internal string Place=>Scene switch{5 or 6=>"Housing",7=>"Inside",8 or 13=>"Hall",9=>"Tavern",10=>"Dungeon",_=>"Location"};
    private string PlaceArt=>Scene switch{5 or 6 or 7=>"home",8 or 13=>"hall",9=>"tavern",_=>"location"};
    internal string Anchor=>Home?"Anchor · Home → Last GPS":"Anchor · Last GPS → Home";
    internal (string,string)[] Items=>Menu switch{
        1=>[("character","Character Sheet"),("inventory","Abilities"),("objective","Talents"),("character","Change Class"),
            ("character","Customize Character"),("objective","Stats and Achievements")],
        2=>Social(),
        3=>Location(),
        4=>SystemItems(),
        _=>[]
    };
    private (string,string)[] Social(){
        var items=new List<(string,string)>{("friends","Friends"),("friends","Guild")};
        if(Scene is not (8 or 13))items.Add(("hall","Enter Guild Hall"));
        if(Scene!=9)items.Add(("tavern","Teleport to Tavern"));
        items.Add(("party","Party"));
        return items.ToArray();
    }
    private (string,string)[] SystemItems(){
        var items=new List<(string,string)>{("home","Home")};
        if(!Indoor){
            if(Scene is not (3 or 4))items.Add(("location",Joystick?"Movement · Switch to GPS":"Movement · Use joystick"));
            items.Add(("location","Map a Dungeon Zone"));
        }
        items.Add(("home","Settings"));
        return items.ToArray();
    }
    private (string,string)[] Location(){
        var items=new List<(string,string)>();
        if(Indoor){
            if(Scene==10)return [("location","Leave Dungeon")];
            var canEdit=Scene is 5 or 6 or 13;
            var editing=canEdit && Editing;
            if(!editing){
                items.Add(("location",Scene switch{5=>"Enter House",6=>"Go to Yard",7=>"Leave Visit",8 or 13=>"Leave Guild Hall",_=>"Leave Tavern"}));
                items.Add(("friends","Occupants 2/5"));
            }
            if(Scene is 8 or 13)items.Add(("party","Join Hall Voice"));
            if(Scene==9)items.Add(("party","Join Tavern Voice"));
            if(canEdit)items.Add(("home",editing?"Finish Editing":"Edit Mode"));
            else if(Scene!=9)items.Add(("home","View Furnishings"));
            if(Scene is 5 or 6){
                items.Add(("home","Housing Management"));
                items.Add(("inventory","Housing Move Storage (3)"));
                if(!editing)items.Add(("home","Home Access"));
            }
            return items.ToArray();
        }
        items.Add(("recenter","Center"));
        if(Scene is 3 or 4)items.Add(("location","Return to Outdoor Map"));
        else{
            items.Add(("location",Anchor));
            if(!Joystick){
                items.Add(("location","Restart continuous real GPS"));
                items.Add(("location","Show GPS diagnostics"));
            }
            items.Add(("location","Show nearby-player diagnostics"));
            if(!Joystick){
                items.Add(("location","Use fixed test location"));
                items.Add(("location","Clear fixed test location and use GPS"));
            }
        }
        return items.ToArray();
    }
    internal bool Show(string binding){
        if(!binding.StartsWith("hud."))return true;
        var key=binding[4..];
        if(FullChat)return key==(Indoor?"insideChat":"chat");
        if(key=="party")return Members>0;
        if(key=="pet" || key.StartsWith("pet."))return Pet!=null;
        if(key=="tracker")return !Indoor && Scene!=12;
        if(key=="questList")return !Folded;
        if(key.StartsWith("quest."))return RecipePreview.Index(key)<Math.Max(1,QuestCount);
        if(key.StartsWith("row."))return RecipePreview.Index(key)<Items.Length;
        return key switch{
            "radar" or "radarLock" or "gold" or "mail" or "zoom" or "mapFocus"=>!Indoor,
            "chat"=>!Indoor && Scene is not (11 or 12),
            "insideChat"=>Indoor,
            "actions"=>false, // Retired floating controls in older saved layouts.
            "joystick"=>Joystick,
            "mode"=>Scene is 0 or 15,
            "enterHome"=>NearHome,
            "resource"=>Scene==11,
            "recovery"=>Scene==12,
            "staff"=>Staff,
            "menu"=>Menu!=0,
            _=>true
        };
    }
    internal string? Value(string key){
        if(key=="hud.player.name")return SampleName;
        if(key=="hud.player.class")return ClassName+" · Lv 50  [GRN]";
        if(key=="hud.pet.name")return Pet?.Name;
        if(key=="hud.pet.healthText" && Pet is {} pet)return PetDown?"Downed":$"{Math.Round(pet.Max*PetFraction)} / {pet.Max}";
        if(key=="hud.player.healthText")return "4,817 / 6,100";
        if(key=="hud.tracking")return $"Tracked {QuestCount}/5   "+(Folded?"▼":"▲");
        var index=RecipePreview.Index(key);
        if(index>=0 && index<Quests.Length){
            if(key.StartsWith("hud.questName."))return QuestCount==0?"No tracked quests":$"{index+1}. {Quests[index].Name}";
            if(key.StartsWith("hud.questDetail."))return string.Join("\n",Detail(index));
        }
        var parts=key.Split('.');
        if(parts.Length<3)return null;
        if(parts[1] is "title" or "art"){
            var row=Items.ElementAtOrDefault(RecipePreview.Index(key));
            return parts[1]=="title"?row.Item2:row.Item1;
        }
        if(parts[2]=="icon")return parts[1]=="location"?PlaceArt:null;
        return parts[1] switch{"character"=>"Character","inventory"=>"Bag","objective"=>"Tasks","social"=>"Social",
            "staff"=>"Staff","location"=>Place,"system"=>"System",_=>null};
    }
    internal static Rect MapFocus(Rect guide,Rect screen,string band,List<LayoutPart> roots){
        // Match WorldHudLayout. Use the saved chat frame, never the player's temporary chat position.
        var frame=roots.FirstOrDefault(p=>p.Binding=="hud.chat" && !p.Hidden)?.Frame(band);
        if(band=="Landscape" || frame==null || frame.Hide)return guide;
        var chat=frame.Bounds(screen);
        if(guide.Right<=chat.Left || guide.Left>=chat.Right)return guide;
        var limit=Math.Max(screen.Y+screen.Height/2-guide.Height+8,chat.Y-guide.Height-10);
        guide.Y=Math.Min(guide.Y,limit);
        return guide;
    }
    // Shift the parent so drag and resize save offsets relative to the resting position.
    internal double DockOffset(string key,Rect screen,string band,List<LayoutPart> roots){
        string? below=key switch{
            "hud.enterHome" when Joystick=>"hud.joystick",
            "hud.mode" when NearHome=>"hud.enterHome",
            _=>null
        };
        if(below==null)return 0;
        var frame=roots.FirstOrDefault(p=>p.Binding==below && !p.Hidden)?.Frame(band);
        return frame==null || frame.Hide?0:-(frame.Bounds(screen).Height+8);
    }
    internal Rect FitRoster(Rect roster,Rect screen,string band,List<LayoutPart> roots){
        if(Pet==null)return roster;
        var frame=roots.FirstOrDefault(p=>p.Binding=="hud.pet" && !p.Hidden)?.Frame(band);
        if(frame==null || frame.Hide)return roster;
        var pet=frame.Bounds(screen);
        var overlap=Rect.Intersect(pet,roster);
        if(overlap.IsEmpty || overlap.Width<=.01 || overlap.Height<=.01)return roster;
        var bottom=(roots.FirstOrDefault(p=>p.Binding=="hud.bar")?.Frame(band).Bounds(screen).Top??screen.Bottom)-4;
        if(band=="Compact" && roots.FirstOrDefault(p=>p.Binding=="hud.mapFocus" && !p.Hidden) is {} guide)
            bottom=Math.Min(bottom,MapFocus(guide.Frame(band).Bounds(screen),screen,band,roots).Y-4);
        var top=pet.Bottom+4;
        var scale=Math.Clamp((bottom-top)/roster.Height,0,1);
        return new Rect(roster.X,top,roster.Width*scale,roster.Height*scale);
    }
    internal Rect Fit(LayoutPart p,Rect b,Rect parent,string band,CombatCanvas.Instance? container,List<CombatCanvas.Instance> visible){
        if(container?.Part.Binding=="hud.bar"){
            var buttons=container.Part.Children.Where(c=>Keys.Contains(c.Binding.Replace("hud.","")) && Show(c.Binding)).OrderBy(c=>c.Frame(band).Bounds(parent).X).ToList();
            if(!buttons.Contains(p))return b;
            double Width(LayoutPart c)=>Math.Clamp(c.Frame("Phone").Bounds(new Rect(0,0,412,78)).Width,40,120);
            var scale=Math.Max(1,parent.Width-12)/buttons.Sum(Width);
            var inset=Math.Clamp(p.Frame(band).X,0,6);
            return new Rect(parent.Left+6+scale*buttons.TakeWhile(c=>c!=p).Sum(Width)+inset,parent.Top+5,
                Math.Max(1,Width(p)*scale-2*inset),Math.Max(1,parent.Height-10));
        }
        if(p.Binding=="hud.menu"){
            var key=Menu switch{1=>"character",2=>"social",3=>"location",_=>"system"};
            var anchor=visible.FirstOrDefault(v=>v.Part.Binding=="hud."+key)?.Box;
            if(anchor is {} a){
                b.X=Math.Clamp(a.X+(a.Width-b.Width)/2,4,Math.Max(4,parent.Width-b.Width-4));
                var bottom=a.Top-5;
                b.Height=Math.Clamp(p.Children.Where(c=>Show(c.Binding)).Sum(c=>c.Frame(band).Bounds(b).Bottom-b.Y),1,Math.Max(1,bottom-4));
                b.Y=bottom-b.Height;
            }
        }
        return b;
    }
    private static readonly Lazy<List<LayoutPart>> defaults=new(()=>CombatLayout.Walk(CombatLayout.Open(System.IO.Path.Combine(AppContext.BaseDirectory,"WorldHud.editor.json")).Nodes).ToList());
    internal static IEnumerable<CombatBindings.Choice> Choices(string kind){
        yield return new("","None · static");
        foreach(var p in defaults.Value.Where(p=>p.Kind==kind && p.Binding!=""))
            yield return new(p.Binding,"HUD · "+p.Name,p.Text);
    }
}
