using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Reflection;
using IRLMMO.GameEditor;
partial class SceneCheck
{
    static void SkillChecks(){
        var path=Path.Combine(AppContext.BaseDirectory,"Talents.editor.json");
        var doc=CombatLayout.Open(path);
        var view=new CombatCanvas{Clean=true,Roots=doc.Nodes,Art=doc.Decode()};
        int checks=0;
        foreach(int index in Enumerable.Range(0,SkillBuild.Profiles.Length)){
            var build=new SkillBuild(index);
            Check(build.Slots.Take(3).All(a=>a?.Category=="combat"),"Three combat slots");
            foreach(var t in build.Class.Trees)foreach(var n in t.Nodes)Check(view.Art.ContainsKey(n.Icon),n.Name);
            foreach(var a in build.Class.Abilities)Check(view.Art.ContainsKey(a.Icon),a.Name);
            foreach(var name in WindowViews.Skills){
                if(name=="Companion commands" && !build.HasPet || name=="Bard phrasebook" && !build.Bard)continue;
                build.SelectPage(name);
                foreach(var (w,h) in new[]{(320,640),(412,892),(640,320),(800,1280)}){
                    view.Preview=new(State:name,Width:w,Height:h,Skills:build);
                    view.ResetScroll();view.Compose();
                    var parts=view.VisibleParts;
                    Check(view.Warning=="",name+" "+view.Warning);
                    Check(parts.Any(v=>v.Part.When==name),name+" not present");
                    if(name=="Abilities"){
                        var bar=parts.Single(v=>v.Part.Id=="equipPanel");
                        var viewport=parts.Single(v=>v.Part.Id=="abilityViewport");
                        var slots=parts.Where(v=>v.Part.Id.StartsWith("equipSlot")).ToList();
                        Check(slots.Count==8 && slots.All(slot=>bar.Box.Contains(slot.Box)),"Eight action slots");
                        Check(viewport.Box.Bottom<=bar.Box.Top && viewport.Box.Height>70,"Room to scroll at "+w);
                        view.Scroll(viewport,10000);
                        Check(parts.Single(p=>p.Part.Id=="equipPanel").Box==bar.Box,"Pinned bar");
                        view.ResetScroll();view.Compose();
                    }
                    foreach(var pic in parts.Where(v=>v.Part.Kind=="Image"))Check(view.Art.ContainsKey(view.Picture(pic)),pic.Part.Id+" "+view.Picture(pic));
                    if(view.Preview.Dialog){
                        var close=parts.Last(v=>v.Part.Binding=="skill.back");
                        Check(view.ActionAt(close.Box.TopLeft+new Vector(6,6))=="skill.back",name+" close");
                        Check(view.At(new Point(13,40))==null,name+" click through");
                    }
                    if((index==0 && (w==412 || w==320 && name is "Talents" or "Abilities" or "Loadout")) || index==1 && w==412 && name=="Bard phrasebook")
                        Shot(view,w,h,"skill-"+Array.IndexOf(WindowViews.Skills,name)+"-"+w+".png");
                    var area=parts.LastOrDefault(v=>v.Extent>v.Box.Height);
                    if(area!=null){
                        view.Scroll(area,20000);
                        var tail=parts.LastOrDefault(v=>v.Container?.Part==area.Part);
                        if(tail!=null)Check(tail.Box.Bottom<=area.Box.Bottom+1,name+" last row");
                    }
                    checks++;
                }
            }
        }
        doc.Save("skill-test.json");
        Check(CombatLayout.Open("skill-test.json").Screen=="TalentsEditor","Save and load");
        Console.WriteLine($"{checks} class, view and viewport combinations passed.");
        SkillActions();
    }
    static void SkillActions(){
        var owner=new MainWindow();
        ((ListBox)owner.FindName("Navigation")).SelectedIndex=10;
        var host=(ContentControl)owner.FindName("EditorHost");
        DockPanel Page()=>(DockPanel)host.Content;
        CombatCanvas Workspace(int screen){
            ((ComboBox)((DockPanel)((Grid)Page().Children[3]).Children[0]).Children[0]).SelectedIndex=screen;
            return (CombatCanvas)((Border)((ScrollViewer)((Grid)Page().Children[3]).Children[1]).Content).Child;
        }
        var canvas=Workspace(3);
        var b=canvas.Preview.Skills!;
        var type=canvas.Pick!.Target!.GetType();
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        object? Call(CombatCanvas view,string method,params object[] args)=>type.GetMethod(method,flags)!.Invoke(view.Pick!.Target,args);
        for(int page=0;page<SheetCatalog.Ids.Length;page++){
            var sheet=Workspace(11+page);
            var pageSample=new CombatCanvas{Clean=true,Roots=sheet.Roots,Art=sheet.Art};
            foreach(var scene in SheetCatalog.Views[page]){
                foreach(var (w,h) in new[]{(320,640),(412,892),(640,320),(800,1280)}){
                    pageSample.Preview=sheet.Preview with{State=scene,Width=w,Height=h};
                    pageSample.ResetScroll();pageSample.Compose();
                    Check(pageSample.VisibleParts.Count(v=>v.Part.When==scene)==1,"Missing sheet "+scene);
                    int index=Array.IndexOf(SheetCatalog.Views[page],scene);
                    if(SheetCatalog.Ids[page]=="Housing" && index<4){
                        foreach(var grid in pageSample.VisibleParts.Where(v=>v.Part.Binding is "ui.vault" or "ui.bag" or "ui.chests")){
                            var cells=pageSample.VisibleParts.Where(v=>v.Container==grid).ToList();
                            Check(cells.Count==(grid.Part.Binding=="ui.chests"?4:24),"Housing preview capacity");
                            foreach(var cell in cells){
                                Check(Math.Abs(cell.Box.Width-cell.Box.Height)<.01,"Non-square housing slot "+scene+" "+w);
                                Check(cell.Box.Bottom<=grid.Box.Y+Math.Max(grid.Box.Height,grid.Extent)+.01,"Unreachable housing slot");
                            }
                            if(grid.Part.Binding!="ui.chests"){
                                Check(Math.Abs(cells[4].Box.Top-cells[0].Box.Bottom-6)<.01,"Housing row gap");
                                Check(Math.Abs(cells[0].Box.Width-grid.Box.Width/4+6)<.01,"Housing column width");
                            }
                        }
                    }
                    if(page==12 && (w==320 || w==640)) Shot(pageSample,w,h,"housing-"+index+"-"+w+".png");
                    if((w==412 && (page<=6 || page==12 || index==0)) || (page==3 && w==320 && index==0)) Shot(pageSample,w,h,"sheet-"+page+"-"+index+(w==320?"-compact":"")+".png");
                }
            }
        }
        var accounts=Workspace(10);
        var accountCanvas=new CombatCanvas{Clean=true,Roots=accounts.Roots,Art=accounts.Art};
        foreach(var scene in AccountPreview.Views){
            foreach(var (w,h) in new[]{(320,640),(412,892),(640,320),(800,1280)}){
                accountCanvas.Preview=accounts.Preview with{State=scene,Width=w,Height=h};
                accountCanvas.ResetScroll();accountCanvas.Compose();
                var panel=accountCanvas.VisibleParts.Single(v=>v.Part.When==scene);
                foreach(var field in accountCanvas.VisibleParts.Where(v=>v.Container==panel)){
                    Check(panel.Box.Contains(field.Box),"Account panel "+scene+" "+field.Part.Name);
                }
                if(scene=="Game content update"){
                    foreach(var id in new[]{"account99","account100","account101","account102"})
                        Check(accountCanvas.VisibleParts.Any(v=>v.Part.Id==id),"Missing content action "+id);
                }
                if(w==412 || w==320 && (scene=="Create account" || scene=="Game content update"))
                    Shot(accountCanvas,w,h,"account-"+Array.IndexOf(AccountPreview.Views,scene)+"-"+w+".png");
            }
        }
        Call(accounts,"AccountAction","account.do.signIn");
        Check(accounts.Preview.State=="Sign-in MFA","Login MFA preview");
        Call(accounts,"AccountAction","account.do.confirm");
        Check(accounts.Preview.State=="Game home","Game Home preview");
        Console.WriteLine("Account pages, MFA, home and responsive bounds passed.");
        var hudView=Workspace(9);
        var world=hudView.Preview.World!;
        var hudDisplay=new CombatCanvas{Clean=true,Roots=hudView.Roots,Art=hudView.Art};
        for(int scene=0;scene<WorldHudPreview.Views.Length;scene++){
            world.Scene=scene;
            foreach(int menu in new[]{0,1,2,3,4}){
                world.Menu=menu;
                foreach(var (w,h) in new[]{(320,640),(412,892),(640,320),(800,1280)}){
                    world.Staff=w==320;
                    hudDisplay.Preview=hudView.Preview with{State=WorldHudPreview.Views[scene],Width=w,Height=h};
                    hudDisplay.ResetScroll();hudDisplay.Compose();
                    Check(!hudDisplay.VisibleParts.Any(v=>v.Part.Binding=="hud.actions"),"Unexpected floating instance controls");
                    var faceBox=HudBox("player.portrait");
                    foreach(string childKey in new[]{"name","class","health","healthText","resource"}){
                        var child=HudBox("player."+childKey);
                        Check(HudBox("player").Contains(child) && child.Left>=faceBox.Right+4,"Player card portrait gap "+childKey);
                    }
                    Check(HudBox("player.health")==HudBox("player.healthText"),"Current HP centered on health meter");
                    Check(HudBox("player.health").Left==HudBox("player.resource").Left && HudBox("player.health").Right==HudBox("player.resource").Right,"Meter alignment");
                    Check(world.Value("hud.player.name")=="Rowan" && world.Value("hud.player.class")!.Contains("Lv 50"),"Level below character name");
                    if(world.NearHome && menu==0){
                        var entrance=HudBox("enterHome");
                        var stick=hudDisplay.Roots.Single(p=>p.Binding=="hud.joystick").Frame(LayoutFrame.Band(hudDisplay.Preview)).Bounds(new Rect(0,0,w,h));
                        Check(entrance.Left==stick.Left && entrance.Bottom==(world.Joystick?stick.Top-8:stick.Bottom),"Home follows joystick "+w);
                        foreach(string key in new[]{"player","pet","chat","bar","gold"})Check(!entrance.IntersectsWith(HudBox(key)),"Home covers "+key+" at "+w);
                        if(scene==15)Check(HudBox("mode").Bottom==entrance.Top-8,"Village toggle clears Home");
                        Check(Hit(entrance.Left+20,entrance.Bottom-15)=="hud.enterHome","Home entry tap "+w);
                        if(w==412)Shot(hudDisplay,w,h,"hud-home-"+scene+".png");
                    }
                    if(world.Indoor){
                        var labels=world.Items.Select(i=>i.Item2).ToArray();
                        Check(!labels.Any(s=>s=="Center" || s.Contains("Bank")),"Map or bank action in instance menu");
                        Check(labels.Any(s=>s.StartsWith("Occupants"))==(scene!=10 && menu==3),"Occupants belongs only in the instance menu");
                        if(menu==3)Check(labels.Length>0,"Missing instance actions");
                    }else if(menu==3)Check(world.Items[0].Item2=="Center","Map centering");
                    Check(hudDisplay.Warning=="","HUD "+scene+" "+menu+" "+hudDisplay.Warning);
                    var bar=hudDisplay.VisibleParts.Single(v=>v.Part.Binding=="hud.bar");
                    var keys=hudDisplay.VisibleParts.Where(v=>v.Container==bar).ToList();
                    Check(keys.Count==(world.Staff?7:6),"Staff visibility");
                    Check(keys.All(v=>bar.Box.Contains(v.Box)),"Bar bounds");
                    if(menu!=0){
                        var rows=hudDisplay.VisibleParts.Where(v=>v.Part.Binding.StartsWith("hud.row.")).ToList();
                        Check(rows.Count==world.Items.Length,"Dynamic actions");
                        var menuList=hudDisplay.VisibleParts.Single(v=>v.Part.Binding=="hud.menu");
                        hudDisplay.Scroll(menuList,2000);
                        var last=hudDisplay.VisibleParts.Last(v=>v.Part.Binding.StartsWith("hud.row."));
                        Check(last.Box.Bottom<=menuList.Box.Bottom+.1,"Menu scroll");
                        hudDisplay.ResetScroll();hudDisplay.Compose();
                    }
                    if(w==412 && (menu==0 || menu==3 || scene<=1 && menu==4))Shot(hudDisplay,w,h,"hud-"+scene+"-"+menu+".png");
                }
            }
        }
        world.Scene=0;world.Menu=0;world.Staff=false;world.Members=4;
        Rect HudBox(string name)=>hudDisplay.VisibleParts.Single(p=>p.Part.Binding=="hud."+name).Box;
        string? Hit(double x,double y)=>hudDisplay.ActionAt(new Point(x,y));
        foreach(var (w,h) in new[]{(320,640),(384,720),(400,826),(412,892),(480,940),(599,1070),(640,320),(800,1280)}){
            hudDisplay.Preview=hudView.Preview with{State=WorldHudPreview.Views[0],Width=w,Height=h};
            hudDisplay.ResetScroll();hudDisplay.Compose();
            world.PetChoice=0;hudDisplay.Compose();
            Check(!hudDisplay.VisibleParts.Any(p=>p.Part.Binding.StartsWith("hud.pet")),"Pet hidden without companion");
            var noPet=HudBox("party");
            for(int choice=1;choice<=3;choice++){
                world.PetChoice=choice;hudDisplay.Compose();
                var card=HudBox("pet");var face=HudBox("pet.portrait");
                Check(card.Top>HudBox("player").Bottom && HudBox("party").Top>=card.Bottom+4,"Pet and party spacing");
                Check(HudBox("party").Bottom<HudBox("bar").Top && !card.IntersectsWith(HudBox("zoom")),"Party clears action bar");
                Check(face.Width>=44 && HudBox("pet.health").Left>=face.Right+4 && HudBox("pet.healthText")==HudBox("pet.health"),"Pet portrait clearance");
                Check(Hit(face.X+22,face.Y+22)=="hud.pet","Class pet card selectable");
                Check(hudDisplay.Art.ContainsKey(world.Pet!.Art) && world.PetFraction>0,"Live class pet sample");
                if(w==412)Shot(hudDisplay,w,h,"hud-pet-"+choice+".png");
            }
            world.PetDown=true;hudDisplay.Compose();
            Check(world.PetFraction==0 && world.Value("hud.pet.healthText")=="Downed","Downed companion");
            if(w==412)Shot(hudDisplay,w,h,"hud-pet-downed.png");
            world.PetDown=false;world.PetChoice=0;hudDisplay.Compose();
            Check(noPet==HudBox("party"),"Roster returns after pet removal");
            world.PetChoice=1;hudDisplay.Compose();
            var mail=HudBox("mail");var padlock=HudBox("radarLock");var zoom=HudBox("zoom");
            Check(mail.Top+mail.Height/2==padlock.Top+padlock.Height/2,"Mail and lock alignment at "+w);
            Check(HudBox("radar").Left-zoom.Right is >=0 and <=4,"Zoom gap at "+w);
            Check(zoom.Left>HudBox("party").Right && !zoom.IntersectsWith(mail),"Zoom clears roster and mail at "+w);
            Check(Hit(zoom.Left+22,zoom.Top+23)=="hud.zoom" && Hit(zoom.Left+22,zoom.Bottom-23)=="hud.zoom","Zoom hit area at "+w);
            var guide=HudBox("mapFocus");
            Check(guide.X+guide.Width/2==w/2.0,"Camera horizontal center at "+w);
            if(w<h){
                Check(!guide.IntersectsWith(HudBox("chat")) && guide.Bottom-8>h*.5,"Player above chat at "+w);
                Check(Hit(w/2.0,guide.Bottom-36)=="hud.mapFocus","Select map player at "+w);
            }
            if(w==412){
                Check(Math.Abs(guide.Top+54-h*.59)<1,"Player center on marked point");
                Shot(hudDisplay,w,h,"hud-focus.png");
                world.SampleName="Alexandria Moonwhisper";
                hudDisplay.Compose();
                Shot(hudDisplay,w,h,"hud-long-name.png");
                world.SampleName="Rowan";
                hudDisplay.Compose();
                var part=hudDisplay.VisibleParts.Single(v=>v.Part.Binding=="hud.mapFocus").Part;
                var frame=part.Frame(LayoutFrame.Band(hudDisplay.Preview));
                var old=frame.Y;
                frame.Y-=20;hudDisplay.Compose();
                Check(HudBox("mapFocus").Top==guide.Top-20,"Move map focus");
                frame.Y=old;hudDisplay.Compose();
            }
            if(w==480)Shot(hudDisplay,w,h,"hud-zoom.png");
        }
        foreach(var (w,h) in new[]{(320,640),(412,892),(640,320),(800,1280)}){
            hudDisplay.Preview=hudView.Preview with{State=WorldHudPreview.Views[0],Width=w,Height=h};
            foreach(int count in Enumerable.Range(0,6)){
                world.QuestCount=count;
                hudDisplay.ResetScroll();hudDisplay.Compose();
                var rows=hudDisplay.VisibleParts.Where(p=>p.Part.Binding.StartsWith("hud.quest.")).ToArray();
                Check(rows.Length==Math.Max(1,count),"Tracked rows");
                Check(rows.Zip(rows.Skip(1)).All(pair=>pair.First.Box.Bottom<=pair.Second.Box.Top),"Tracked item row spacing");
                Check(!HudBox("tracker").IntersectsWith(HudBox("mapFocus")),"Tracker covers map avatar");
                Check(!HudBox("tracker").IntersectsWith(HudBox("party")),"Roster and tracker overlap");
                Check(hudDisplay.Warning=="","HUD bounds "+hudDisplay.Warning);
                if(count==5){
                    if(w==412)Shot(hudDisplay,w,h,"hud-chat-party.png");
                    var trackerList=hudDisplay.VisibleParts.Single(p=>p.Part.Binding=="hud.questList");
                    hudDisplay.Scroll(trackerList,2000);
                    Check(HudBox("quest.4").Bottom<=trackerList.Box.Bottom+.1,"Fifth tracked quest scrolls into view");
                }
            }
            hudDisplay.ResetScroll();world.QuestCount=2;hudDisplay.Compose();
            var compass=HudBox("radar");
            var questsBox=HudBox("tracker");
            Check(compass.Width==questsBox.Width && compass.Left==questsBox.Left && compass.Bottom==questsBox.Top,"Tracker under minimap");
            var compassButton=HudBox("radarLock");
            Check(Hit(compassButton.X+22,compassButton.Y+22)=="hud.radarLock","Lock hit area");
            Call(hudView,"WorldAction","hud.radarLock");
            Check(world.NorthLocked && world.Heading==0,"Lock north");
            if(w==412)Shot(hudDisplay,w,h,"hud-north.png");
            Call(hudView,"WorldAction","hud.radarLock");
            Check(!world.NorthLocked && world.Heading!=0,"Compass follows heading");
            if(w==320)Shot(hudDisplay,w,h,"hud-chat-compact.png");
            if(w==412)Shot(hudDisplay,w,h,"hud-chat-floating.png");
            var row2=hudDisplay.VisibleParts.Single(p=>p.Part.Binding=="hud.quest.1");
            var field=hudDisplay.VisibleParts.Single(p=>p.Part.Binding=="hud.questDetail.0");
            foreach(var layer in new[]{row2,field}){
                var band=LayoutFrame.Band(hudDisplay.Preview);
                var saved=world.SavedBounds(layer,layer.Box,band);
                Check(saved==layer.Part.Frame(band).Bounds(layer.Parent),"Quest item expansion must not change saved geometry");
            }
            var positionBeforeChat=HudBox("mapFocus");
            var chat=HudBox("chat");
            Check(Hit(chat.Left+28,chat.Top+28)=="hud.dock","Down at left");
            Check(Hit(chat.Right-28,chat.Top+28)=="hud.expand","Up at right");
            Check(Hit(chat.Right-60,chat.Bottom-22)==null,"Send separate from grip");
            var grip=new Point(chat.Right-18,chat.Bottom-18);
            Check(hudDisplay.ActionAt(grip)=="hud.resize","Grip");
            var rail=new Point(chat.X+64,chat.Y+26);
            Check(hudDisplay.ActionAt(rail)=="hud.move" && hudDisplay.StartChatDrag("hud.move",rail),"Move");
            hudDisplay.MoveChat(new Point(-100,-100));
            hudDisplay.CancelGesture();
            Check(HudBox("chat").TopLeft==new Point(0,0),"Movement clamp");
            hudDisplay.StartChatDrag("hud.resize",HudBox("chat").BottomRight);
            hudDisplay.MoveChat(new Point(900,900));hudDisplay.CancelGesture();
            var moved=HudBox("chat");
            Check(moved.Width==Math.Min(w,420) && moved.Height==Math.Min(h,420),"Resize clamp");
            Call(hudView,"WorldAction","hud.dock");hudDisplay.Compose();
            Check(HudBox("chat").Bottom==HudBox("gold").Top-8 && HudBox("chat").Right==HudBox("gold").Right ||
                HudBox("chat").Left==0 && HudBox("chat").Bottom==HudBox("gold").Top-8,"Docking");
            Call(hudView,"WorldAction","hud.restore");hudDisplay.Compose();
            Check(HudBox("chat")==moved,"Restore after dock");
            Check(HudBox("mapFocus")==positionBeforeChat,"Chat gestures do not change the camera");
            world.Windows.Clear();
            Call(hudView,"WorldAction","hud.expand");hudDisplay.Compose();
            Check(Hit(HudBox("chat").Right-37,47)=="hud.restore","Reader down");
            if(w==412)Shot(hudDisplay,w,h,"hud-chat-full.png");
            Check(Hit(HudBox("chat").Right-114,47)=="hud.filter","Full chat filter");
            Call(hudView,"WorldAction","hud.filter");hudDisplay.Compose();
            Check(world.FilterOpen,"Open filters");
            foreach(var (action,box) in WorldHudPreview.FilterBoxes(HudBox("chat"))){
                Check(Hit(box.X+box.Width/2,box.Y+box.Height/2)==action,"Filter hit "+action);
            }
            Call(hudView,"WorldAction","hud.only.2");
            Call(hudView,"WorldAction","hud.channel.0");
            Call(hudView,"WorldAction","hud.times");
            if(w==412)Shot(hudDisplay,w,h,"hud-filters.png");
            Call(hudView,"WorldAction","hud.applyFilter");hudDisplay.Compose();
            Check(world.Messages().Length==3 && world.Messages().All(m=>m.tag.StartsWith("[")),"Filter applies and hides times");
            Call(hudView,"WorldAction","hud.filter");
            Call(hudView,"WorldAction","hud.showAll");
            Call(hudView,"WorldAction","hud.cancelFilter");
            Check(world.Messages().Length==3,"Filter cancellation");
            Call(hudView,"WorldAction","hud.filter");
            Call(hudView,"WorldAction","hud.showAll");
            Call(hudView,"WorldAction","hud.times");
            Call(hudView,"WorldAction","hud.applyFilter");
            Check(world.Messages().Length==9 && world.Times,"Show all and timestamps");
            Call(hudView,"WorldAction","hud.restore");
            Call(hudView,"WorldAction","hud.dock");hudDisplay.Compose();
            Check(Hit(HudBox("chat").X+30,HudBox("chat").Y+18)=="hud.restore","Tap latest message");
            if(w==412)Shot(hudDisplay,w,h,"hud-chat-minimized.png");
            Call(hudView,"WorldAction","hud.restore");
            Call(hudView,"WorldAction","hud.tracking");hudDisplay.Compose();
            Check(HudBox("tracker").Height==38 && !hudDisplay.VisibleParts.Any(p=>p.Part.Binding=="hud.questList"),"Fold tracker");
            Call(hudView,"WorldAction","hud.tracking");
        }
        world.Scene=8;world.ChatMode=1;hudDisplay.Compose();
        Check(HudBox("insideChat").Bottom==HudBox("bar").Top-8,"Indoor dock");
        world.ChatMode=0;world.Members=0;
        Console.WriteLine("Chat gestures, party faces, tracking and docking passed.");
        world.Scene=6;world.Menu=3;Call(hudView,"WorldAction","hud.row.2");
        Check(world.Editing,"Enter edit mode");
        world.Menu=3;Check(world.Items[0].Item2=="Finish Editing","Editing menu");
        Call(hudView,"WorldAction","hud.row.0");Check(!world.Editing,"Finish edit mode");
        world.Scene=0;world.Menu=4;Call(hudView,"WorldAction","hud.row.1");
        Check(world.Joystick,"Joystick switch");
        world.Menu=3;Call(hudView,"WorldAction","hud.row.1");Check(world.Home,"Anchor switch");
        Console.WriteLine("World HUD, staff access, location actions, submenu scrolling and movement previews passed.");
        var guildView=Workspace(8);
        var clan=guildView.Preview.Guild!;
        var guildDisplay=new CombatCanvas{Clean=true,Roots=guildView.Roots,Art=guildView.Art};
        for(int i=0;i<GuildPreview.Examples.Length;i++){
            Call(guildView,"OpenGuild",i);
            foreach(var (w,h) in new[]{(320,640),(412,892),(640,320),(800,1280)}){
                guildDisplay.Preview=guildView.Preview with{Width=w,Height=h};
                guildDisplay.ResetScroll();guildDisplay.Compose();
                Check(guildDisplay.Warning=="","Guild "+i+" "+guildDisplay.Warning);
                Check(guildDisplay.VisibleParts.Any(p=>p.Part.When==clan.Scene),"Missing "+clan.Scene);
                if(w==412 || i==13 && w==640)Shot(guildDisplay,w,h,"guild-"+i+(w==640?"-wide":"")+".png");
            }
        }
        void GuildTap(string name)=>Call(guildView,"GuildAction","guild."+name);
        Call(guildView,"OpenGuild",13);GuildTap("manageAccess");
        Check(clan.Page==18,"Access through vault");GuildTap("saveRules");
        Check(clan.Page==13,"Return to vault after permission changes");
        Call(guildView,"OpenGuild",29);Check(!clan.Show("guild.manageAccess"),"Access is management only");
        Call(guildView,"OpenGuild",36);GuildTap("slot.1");
        Check(clan.Slot==1 && !clan.Show("guild.option.1"),"Prevent duplicate perks");
        GuildTap("option.2");GuildTap("confirm");
        Check(clan.Active[1]==1 && clan.Show("guild.slot.1") && !clan.Enabled("guild.slot.1"),"Second perk cooldown");
        Call(guildView,"OpenGuild",29);
        guildDisplay.Preview=guildView.Preview with{Width=412,Height=892};
        guildDisplay.Activate=key=>Call(guildView,"GuildAction",key);
        guildDisplay.Compose();
        Point BankPoint(string name,int index){
            var box=guildDisplay.VisibleParts.Single(v=>v.Part.Binding=="guild."+name).Box;
            return new Point(box.X+box.Width/4*(index%4+.5),box.Y+box.Width/4*(index/4+.5));
        }
        void BankGesture(Point from,Point to){
            var binding=guildDisplay.ActionAt(from);
            Check(binding is "guild.vaultGrid" or "guild.bagGrid","Grid hit "+binding);
            guildDisplay.BeginBankGesture(binding!,from);
            guildDisplay.MoveBankGesture(to);
            Check(guildDisplay.EndBankGesture(to),"Handled bank gesture");
            guildDisplay.Compose();
        }
        var copper=BankPoint("bagGrid",0);
        var mana=BankPoint("vaultGrid",1);
        var emptyVault=BankPoint("vaultGrid",6);
        BankGesture(mana,mana);
        Check(clan.Bank.Inspecting && clan.Bank.Selected?.Icon=="mana" && clan.Page==29,"Inspect deposit-only vault");
        Check(guildDisplay.VisibleParts.All(v=>v.Part.Binding is not ("item.use" or "item.discard")),"Read only");
        var closeDetails=guildDisplay.VisibleParts.Single(v=>v.Part.Binding=="item.close");
        Check(guildDisplay.ActionAt(closeDetails.Box.TopLeft+new Vector(8,8))=="item.close","Close item");
        Shot(guildDisplay,412,892,"guild-inspect.png");
        Call(guildView,"GuildAction","item.close");guildDisplay.Compose();
        BankGesture(mana,copper);
        Check(!clan.Bank.Inspecting && clan.Page==29 && clan.Bank.Target==null,"Withdrawal blocked");
        BankGesture(copper,copper);
        Check(clan.Bank.Inspecting && clan.Bank.Selected?.Icon=="copper" && clan.Page==29,"Inspect bag");
        Call(guildView,"GuildAction","item.close");guildDisplay.Compose();
        BankGesture(copper,new Point(1,1));
        Check(!clan.Bank.Inspecting && clan.Page==29,"Outside drop cancels");
        BankGesture(copper,emptyVault);
        Check(clan.Page==17 && clan.Bank.At(new(false,0))!=null,"Stack requires quantity");
        GuildTap("back");guildDisplay.Compose();
        Check(clan.Bank.At(new(false,0))!=null && clan.Bank.At(new(true,6))==null,"Cancel stack transfer");
        BankGesture(copper,emptyVault);GuildTap("moveItem");
        Check(clan.Bank.At(new(false,0))==null && clan.Bank.At(new(true,6))?.Icon=="copper","Stack moved");
        GuildTap("donors");GuildTap("gold");
        Check(!clan.Show("guild.withdraw") && !clan.Show("guild.log") && clan.Show("guild.items"),"Member bank");
        Call(guildView,"OpenGuild",13);
        guildDisplay.Preview=guildView.Preview with{Width=412,Height=892};
        guildDisplay.Compose();
        BankGesture(BankPoint("vaultGrid",0),copper);
        Check(clan.Bank.At(new(false,0))?.Icon=="sword" && clan.Page==13,"Single item withdrawal");
        BankGesture(mana,BankPoint("bagGrid",7));
        Check(clan.Page==17 && clan.Value("guild.quantity")=="8","Vault stack withdrawal");
        GuildTap("moveItem");
        Check(clan.Bank.At(new(false,7))?.Icon=="mana","Confirmed withdrawal");
        Call(guildView,"OpenGuild",34);GuildTap("donors");GuildTap("gold");
        Check(!clan.Show("guild.items") && !clan.Show("guild.log"),"Restricted bank");
        Call(guildView,"OpenGuild",0);GuildTap("roster");GuildTap("member.4");
        Check(clan.Page==6 && !clan.Show("guild.tell"),"No offline Tell");
        Call(guildView,"OpenGuild",14);GuildTap("donate");GuildTap("back");
        Check(clan.Gold==24680 && clan.Wallet==3480,"Cancel donation");
        GuildTap("donate");GuildTap("confirm");Check(clan.Gold==24930 && clan.Wallet==3230,"Sample donation");
        GuildTap("expand");GuildTap("confirm");Check(clan.Gold==22930 && clan.Capacity==28,"Sample expansion");
        Call(guildView,"OpenGuild",18);GuildTap("viewItems");GuildTap("rank.2");Check(clan.Access.All(n=>n==2),"View before transfer");
        Console.WriteLine("Guild and bank pages, permissions, roster and balances passed.");
        var socialView=Workspace(7);
        var samplePeople=socialView.Preview.Social!;
        var socialDisplay=new CombatCanvas{Clean=true,Roots=socialView.Roots,Art=socialView.Art};
        for(int i=0;i<SocialPreview.Examples.Length;i++){
            Call(socialView,"OpenSocial",i);
            foreach(var (w,h) in new[]{(320,640),(412,892),(640,320),(800,1280)}){
                socialDisplay.Preview=socialView.Preview with{Width=w,Height=h};
                socialDisplay.ResetScroll();socialDisplay.Compose();
                Check(socialDisplay.Warning=="","Social "+i+" "+socialDisplay.Warning);
                Check(socialDisplay.VisibleParts.Any(p=>p.Part.When==samplePeople.Scene),"Missing "+samplePeople.Scene);
                if(samplePeople.Scene=="Social menu"){
                    Check(socialDisplay.VisibleParts.All(p=>p.Part.Id is not ("socialShade" or "menuTitle" or "menuClose" or "socialWindow")),"Unframed HUD popup");
                    var rows=socialDisplay.VisibleParts.Where(p=>p.Part.Binding.StartsWith("social.shortcut.")).ToArray();
                    Check(rows.Length==6 && rows.All(r=>r.Box.Height==50),"Six Social menu actions");
                    Check(rows[1].Box.Top-rows[0].Box.Bottom==4,"HUD row spacing");
                }
                if(w==412)Shot(socialDisplay,w,h,"social-"+i+".png");
            }
        }
        void SocialTap(string name)=>Call(socialView,"SocialAction","social."+name);
        SocialTap("requests");SocialTap("requestAccept.0");
        Check(!samplePeople.Show("social.request.0") && samplePeople.Show("social.request.1"),"Keep independent requests");
        SocialTap("friends");SocialTap("friend.2");SocialTap("remove");Check(samplePeople.Page==11,"Remove confirmation");
        SocialTap("back");Check(samplePeople.Page==8 && samplePeople.Index==2,"Cancel removal");
        SocialTap("roster");SocialTap("member.3");Check(samplePeople.Page==4,"Assistant permissions");
        Call(socialView,"OpenSocial",22);Check(!samplePeople.Show("social.tellMember") && samplePeople.Show("social.kick"),"Offline leader actions");
        SocialTap("voice");SocialTap("joinVoice");SocialTap("muteVoice");Check(samplePeople.Muted && samplePeople.Joined,"Voice simulation");
        Console.WriteLine("Social views, confirmations, permissions and voice passed.");
        var npc=Workspace(6);
        var talk=npc.Preview.Npc!;
        var display=new CombatCanvas{Clean=true,Roots=npc.Roots,Art=npc.Art};
        void NpcShot(string name,int w=412,int h=892){
            display.Preview=npc.Preview with{Width=w,Height=h};display.ResetScroll();display.Compose();
            Check(display.Warning=="","NPC "+name+" "+display.Warning);
            Shot(display,w,h,"npc-"+name+".png");
        }
        for(int i=0;i<NpcPreview.Examples.Length;i++){
            Call(npc,"OpenNpc",i,0);
            NpcShot(i.ToString());
            foreach(var (w,h) in new[]{(320,640),(640,320),(800,1280)}){
                display.Preview=npc.Preview with{Width=w,Height=h};display.Compose();
                Check(display.Warning=="","NPC "+i+" "+display.Warning);
            }
        }
        Call(npc,"OpenNpc",0,0);Call(npc,"NpcAction","npc.shop");
        Check(talk.Scene=="Vendor","Vendor open");
        Call(npc,"NpcAction","npc.row.0");Call(npc,"NpcAction","npc.five");
        Check(talk.Quantity==6 && talk.Total==18,"Shop quantity");
        NpcShot("purchase");NpcShot("wide",640,320);
        Call(npc,"NpcAction","npc.confirm");Check(talk.Gold==306,"Sample purchase");
        Call(npc,"NpcAction","npc.sell");Call(npc,"NpcAction","npc.row.0");Call(npc,"NpcAction","npc.max");
        Check(talk.Quantity==12 && talk.Total==48,"Sample sale");
        Call(npc,"NpcAction","npc.back");Check(talk.Page==5 && talk.Gold==306,"Cancel sale");
        Call(npc,"OpenNpc",11,0);Call(npc,"NpcAction","npc.row.0");Check(talk.Page==11,"Guest restrictions");
        Call(npc,"OpenNpc",3,0);Call(npc,"NpcAction","npc.choice.1");
        Check(talk.Page==16 && talk.Limit==1,"Bramble seed");
        Call(npc,"NpcAction","npc.back");Check(talk.Page==3,"Return to Bramble");
        Call(npc,"OpenNpc",17,0);Call(npc,"NpcAction","npc.confirm");
        Check(talk.Gold==306 && talk.Page==17,"Insufficient Gold");
        Call(npc,"OpenNpc",12,0);Call(npc,"NpcAction","npc.sell");Call(npc,"NpcAction","npc.buy");
        Check(talk.Shop==12,"Same shop after returning from sell");
        Console.WriteLine("NPC views, quantities, guest access and confirmations passed.");
        var book=Workspace(5);
        var recipes=book.Preview.Book!;
        var sample=new CombatCanvas{Clean=true,Roots=book.Roots,Art=book.Art};
        void BookShot(string name,int w=412,int h=892){
            sample.Preview=book.Preview with{Width=w,Height=h};sample.ResetScroll();sample.Compose();
            Check(sample.Warning=="",sample.Warning);
            Shot(sample,w,h,"craft-"+name+".png");
        }
        BookShot("recipes");BookShot("compact",320,640);BookShot("landscape",640,320);BookShot("tablet",800,1280);
        recipes.Class=Array.IndexOf(recipes.Classes,"Warrior");
        Call(book,"RecipeAction","craft.tab.1");
        Check(recipes.Rows.Length==2 && recipes.Rows.All(r=>r.Class=="Warrior"),"Class filter");
        BookShot("warrior");
        recipes.Search="sword hilt";
        Check(recipes.Rows.Length==1,"Ingredient search");
        Call(book,"RecipeAction","craft.row.0");Call(book,"RecipeAction","craft.plus");Call(book,"RecipeAction","craft.plus");
        Check(recipes.Quantity==3 && recipes.Value("craft.materialCost.0")!.Contains("Need 6"),"Batch totals");
        BookShot("batch");BookShot("batch-small",320,640);BookShot("batch-wide",640,320);
        Call(book,"RecipeAction","craft.max");Check(recipes.Quantity==5,"Maximum quantity");
        Call(book,"RecipeAction","craft.back");Call(book,"RecipeAction","craft.reset");
        Call(book,"RecipeAction","craft.tab.2");Call(book,"RecipeAction","craft.row.0");
        Check(recipes.Limit==0,"Blocked craft");BookShot("missing");
        Console.WriteLine("Crafting filters, quantities and requirements passed.");
        var log=Workspace(4);
        var j=log.Preview.Journal!;
        foreach(var (w,h) in new[]{(320,640),(640,320),(800,1280),(412,892)}){
            log.Preview=log.Preview with{Width=w,Height=h};
            log.Compose();
            Check(log.VisibleParts.Count(p=>p.Part.Binding.StartsWith("quest.track."))==12,"Track controls");
            Check(log.Warning=="","Quest layout "+log.Warning);
        }
        var preview=new CombatCanvas{Clean=true,Roots=log.Roots,Art=log.Art};
        void QuestShot(string name){
            preview.Preview=log.Preview;preview.Compose();Shot(preview,412,892,"quest-"+name+".png");
        }
        QuestShot("active");
        Call(log,"QuestAction","quest.track.1");
        Check(j.Tracked.Contains(j.Active[1]) && log.Preview.State=="Active quests","Track independently");
        Call(log,"QuestAction","quest.open.0");
        Check(j.Selected==j.Active[0] && log.Preview.Dialog,"Details");
        QuestShot("details");
        Call(log,"QuestAction","quest.back");
        Call(log,"QuestAction","quest.tab.1");
        Check(!log.VisibleParts.Any(p=>p.Part.Binding.StartsWith("quest.track.")),"Completed is read only");
        QuestShot("completed");
        Call(log,"QuestAction","quest.tab.0");
        Call(log,"QuestAction","quest.open.2");
        Call(log,"QuestAction","quest.action");
        Check(j.Page==1 && j.Completed.Count==3,"Claim");
        Workspace(3);
        Console.WriteLine("Quest views, tracking and claiming passed.");
        var picker=(ComboBox)type.GetField("scenes",flags)!.GetValue(canvas.Pick.Target)!;
        foreach(var name in WindowViews.Skills){
            picker.SelectedItem=name;
            Check(canvas.Preview.State==name,"Direct view "+name);
            var control=canvas.VisibleParts.Last(v=>v.Part.Kind=="Text" && !v.Part.Locked);
            canvas.Pick!(control.Part);
            Check(canvas.Selected==control.Part,"Inspector "+name);
        }
        var classBox=(ComboBox)type.GetField("skillClass",flags)!.GetValue(canvas.Pick.Target)!;
        classBox.SelectedIndex=0;
        picker.SelectedIndex=0;
        b=canvas.Preview.Skills!;
        Shot(Page(),1400,880,"skills-editor.png");
        canvas.Clean=true;canvas.Compose();
        void Click(string id,string expected){
            var v=canvas.VisibleParts.Single(p=>p.Part.Id==id);
            var target=canvas.ActionAt(new Point(v.Box.X+v.Box.Width/2,v.Box.Y+v.Box.Height/2));
            Check(target!=null,"Missed "+id);
            canvas.Activate!(target!);
            Check(canvas.Preview.State==expected,"Click "+id+" got "+canvas.Preview.State);
        }
        Click("branchPic1","Talents");Check(b.Tree==1,"Switch tree");
        Click("branchPic0","Talents");
        int before=b.Points;
        Click("node1Icon","Talent details");Click("rankButton2","Talent details");
        Check(b.Points==before-1 && b.Rank(b.Selected)==4,"Spend");
        Click("rankButton1","Talent details");Check(b.Points==before,"Refund");
        Click("rankButton1","Rank unavailable");Check(b.Points==before,"Protect dependency");
        Click("rankBlockedButton0","Talent details");Click("rankButton0","Talents");
        Click("resetTalents","Reset talents");Click("resetButton1","Talents");Check(b.Points==SkillBuild.Budget,"Reset");
        Click("skillTabArt1","Abilities");Click("filter2","Abilities");Click("ability0Icon","Ability details");
        Click("abilityInfoButton1","Ability unavailable");Click("blockedButton0","Ability details");
        Click("abilityInfoButton0","Abilities");Click("filter0","Abilities");
        Check(!picker.Items.Cast<string>().Contains("Choose slot"),"No assignment picker");
        Point CenterOf(string id){
            var box=canvas.VisibleParts.Single(p=>p.Part.Id==id).Box;
            return new Point(box.X+box.Width/2,box.Y+box.Height/2);
        }
        void Drag(string item,int slot,int[] eligible,string? shot=null){
            var card=canvas.VisibleParts.Single(v=>v.Part.Id==item);
            canvas.Pick!(card.Part);canvas.Reveal();
            var pt=CenterOf(item);var key=canvas.ActionAt(pt)!;
            Check(key?.StartsWith("skill.ability.")==true,"Draggable "+item);
            canvas.BeginSkillDrag(key!,pt);
            Check(!canvas.MoveSkillDrag(pt),"Tap remains a tap");
            var target=slot<0?new Point(4,4):CenterOf("equipSlot"+slot);
            Check(canvas.MoveSkillDrag(target),"Move");
            Check(Enumerable.Range(0,8).Where(canvas.Eligible).SequenceEqual(eligible),"Eligible slots "+item);
            if(shot!=null){
                var copy=new CombatCanvas{Clean=true,Preview=canvas.Preview,Roots=canvas.Roots,Art=canvas.Art};
                copy.Compose();
                copy.BeginSkillDrag(key!,pt);copy.MoveSkillDrag(target);
                Shot(copy,412,892,shot);
                copy.ClearSkillDrag();
            }
            Check(canvas.EndSkillDrag(target) && canvas.Preview.State=="Abilities","Drop stays on Abilities");
        }
        var first=b.Slots[0];
        Drag("ability0Icon",1,[0,1,2],"drag-combat.png");
        Check(b.Slots[1]==first && b.Slots.Take(3).Distinct().Count()==3,"Combat swap");
        var unchanged=b.Slots.ToArray();
        Drag("ability0Icon",4,[0,1,2]);Drag("ability0Icon",-1,[0,1,2]);
        Drag("ability5Icon",1,[]);Drag("ability8Icon",4,[]);Drag("ability9Icon",3,[4],"drag-utility.png");
        Check(b.Slots.SequenceEqual(unchanged),"No wrong category, locked, reserved or outside drop");
        Click("equipIcon4","Ability details");Click("abilityInfoButton1","Loadout");
        Check(b.Slots[4]==null,"Remove optional slot");
        Click("skillTabArt1","Abilities");Drag("ability9Icon",4,[4]);
        Check(b.Slots[4]==unchanged[4],"Fill empty utility slot");
        Drag("ability3Icon",2,[0,1,2]);
        Check(b.Slots[2]==b.List[3],"Replace required slot");
        Click("skillTabArt2","Loadout");
        Click("loadSlot3Icon","Ability details");Click("abilityInfoButton1","Companion commands");
        picker.SelectedIndex=1;canvas.Clean=false;
        canvas.Pick!(canvas.Roots.SelectMany(p=>CombatLayout.Walk(p.Children)).Single(n=>n.Id=="ability1"));
        Call(canvas,"SaveComponent","shared-skill.json");
        var folder=Path.GetFullPath("sample-components");
        Directory.CreateDirectory(folder);
        File.Copy("shared-skill.json",Path.Combine(folder,"Ability card.json"),true);
        type.GetField("componentFolder",flags)!.SetValue(canvas.Pick.Target,folder);
        var dialog=(Window)Call(canvas,"ComponentGallery")!;
        var body=(StackPanel)dialog.Content;
        var list=(ListBox)((WrapPanel)body.Children[1]).Children[0];
        Check(list.Items.Count==6,"Five starters and a saved component");
        list.SelectedIndex=5;
        dialog.Content=null;
        Shot(new Border{Background=System.Windows.Media.Brushes.White,Child=body},704,520,"components.png");
        dialog.Close();
        var builtins=Directory.GetFiles(AppContext.BaseDirectory,"Shared-*.component.json");
        Check(builtins.Length==5,"Component library");
        foreach(var path in builtins.Append("shared-skill.json")){
            var example=(CombatCanvas)type.GetMethod("ComponentExample",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,[path])!;
            Check(example.VisibleParts.Count>=3 && example.Warning=="","Preview component "+path);
        }
        foreach(var index in new[]{1,2,0,3}){
            var destination=Workspace(index);
            var old=destination.Roots.Count;
            foreach(var path in builtins.Append("shared-skill.json")){
                Call(destination,"InsertComponent",path,false);
                Check(destination.Roots.Count==old+1,"Insert component");
                var part=destination.Selected!;
                if(path=="shared-skill.json" && index!=3){
                    Check(part.Binding=="" && part.Children.Any(p=>p.Text==b.List[1].Name),"Cross-screen sample");
                    var model=(CombatLayout)type.GetField("layout",flags)!.GetValue(destination.Pick!.Target)!;
                    var icon=part.Children.Single(p=>p.Kind=="Image");
                    Check(model.Images[icon.Art]==CombatLayout.Open("shared-skill.json").Images[b.List[1].Icon],"Preserve image bytes even for duplicate asset names");
                }
                if(index==3)Check(part.When=="Abilities","Local to current tab");
                Call(destination,"HandleKey",System.Windows.Input.Key.Z,System.Windows.Input.ModifierKeys.Control,false,destination);
                Check(destination.Roots.Count==old,"Undo component");
            }
        }
        owner.Close();
        Console.WriteLine("Skills inspector, clickable talent prerequisites, filters, loadout swaps, components on four screens and undo passed.");
    }
}
