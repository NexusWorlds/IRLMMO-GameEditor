using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal sealed partial class SkillBuild
{
    internal static IEnumerable<CombatBindings.Choice> Choices(string kind){
        yield return new("","None · static");
        if(kind=="Meter")yield return new("skill.spent","Talent points spent");
        if(kind=="Text"){
            foreach(var key in new[]{"class","points","summary","selected.name","selected.rank","selected.description","selected.effect","selected.needs",
                "chosen.name","chosen.cd","chosen.timing","chosen.description","chosen.target","chosen.unlock","chosen.slot","chosen.info"})
                yield return new("skill."+key,key.Replace("selected.","Talent · ").Replace("chosen.","Ability · "),"{value}");
        }
        if(kind=="Image"){
            yield return new("skill.selected.icon","Selected talent");
            yield return new("skill.chosen.icon","Selected ability");
        }
        if(kind is "Panel" or "Text"){
            for(int i=0;i<3;i++)yield return new("skill.tab."+i,"Open "+WindowViews.Skills[i],WindowViews.Skills[i]);
            foreach(var (verb,name) in new[]{("reset","Reset talents"),("back","Close"),("allocate","Rank up"),("refund","Refund"),("detailsAction","Ability action")})
                yield return new("skill."+verb,"Action · "+name,name);
            foreach(var (verb,name) in new[]{("exit","Close window"),("confirmReset","Confirm reset"),("pets","Companion commands"),("phrases","Bard phrasebook"),("remove","Remove utility"),("filter.0","All"),("filter.1","Learned"),("filter.2","Locked")})
                yield return new("skill."+verb,"Action · "+name,name);
        }
        if(kind=="Text")yield return new("skill.dropHint","Drag feedback","{value}");
        for(int i=0;i<8;i++){
            var label="Bar · "+(i==7?"Retreat":Labels[i]);
            if(kind=="Panel")yield return new("skill.bar."+i,label);
            if(kind=="Text")yield return new("skill.bar."+i+".label",label+" label","{value}");
            if(kind=="Image")yield return new("skill.bar."+i+".icon",label+" icon");
        }
        foreach(var (prefix,count) in new[]{("tree",2),("slot",7),("node",12),("ability",18)}){
            for(int i=0;i<count;i++){
                string label=prefix switch{"slot"=>Labels[i],"tree"=>"Tree "+(i+1),"node"=>"Talent "+(i+1),_=>"Ability "+(i+1)};
                string key="skill."+prefix+"."+i;
                if(kind=="Panel")yield return new(key,"Open "+label);
                if(kind=="Image")yield return new(key+".icon",label+" icon");
                if(kind=="Text"){
                    yield return new(key+".name",label+" name","{value}");
                    foreach(var field in prefix switch{"slot"=>new[]{"hint"},"node"=>new[]{"rank","state"},"tree"=>new[]{"spent"},_=>new[]{"slot","cd","info"}})
                        yield return new(key+"."+field,label+" · "+field,"{value}");
                }
            }
        }
    }
}

internal sealed partial class CombatCanvas
{
    private void DrawLinks(DrawingContext dc,Instance network,SkillBuild skills){
        var tiles=VisibleParts.Where(v=>v.Container==network && v.Part.Binding.StartsWith("skill.node.")).ToList();
        Instance? Tile(SkillBuild.Node n)=>tiles.FirstOrDefault(v=>v.Part.Binding=="skill.node."+n.Index);
        foreach(var n in skills.Current.Nodes){
            if(Tile(n) is not {} to)continue;
            foreach(var req in n.Needs){
                var prev=skills.Current.Nodes.FirstOrDefault(o=>o.Id==req.NodeId);
                if(prev==null || Tile(prev) is not {} from)continue;
                var tint=skills.Rank(prev)>=req.RequiredRank?"#C39B51":"#574B39";
                var pen=new Pen(Brush(tint),2);
                var a=from.Box;var b=to.Box;
                Point start=new(a.X+a.Width/2,a.Bottom),end=new(b.X+b.Width/2,b.Top);
                var x=network.Box.X+network.Box.Width/2;
                if(b.Top-a.Bottom<32 && b.Top>a.Bottom){
                    double y=(a.Bottom+b.Top)/2;
                    dc.DrawLine(pen,start,new(start.X,y));dc.DrawLine(pen,new(start.X,y),new(end.X,y));dc.DrawLine(pen,new(end.X,y),end);
                }else{
                    double y1=a.Bottom+7,y2=b.Top-7;
                    dc.DrawLine(pen,start,new(start.X,y1));dc.DrawLine(pen,new(start.X,y1),new(x,y1));
                    dc.DrawLine(pen,new(x,y1),new(x,y2));dc.DrawLine(pen,new(x,y2),new(end.X,y2));dc.DrawLine(pen,new(end.X,y2),end);
                }
                dc.DrawEllipse(Brush(tint),null,new(end.X,end.Y-4),3,3);
            }
        }
    }
}

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private SkillBuild Build=>canvas.Preview.Skills!;
        private ComboBox skillClass=null!,skillTree=null!,skillPick=null!;
        private bool syncingSkills;
        private WrapPanel SkillTools(){
            canvas.Activate=PreviewAction;
            scenes.ItemsSource=WindowViews.Skills;scenes.Width=193;scenes.MaxDropDownHeight=540;
            scenes.ToolTip="Choose a page or popup to edit.";scenes.SelectedIndex=0;
            skillClass=Options(SkillBuild.Profiles.Select(c=>c.Name).ToArray(),0,"Switch offline class. Resets the sample ranks and slots.",i=>{
                if(syncingSkills)return;
                var page=Build.Page;
                canvas.Preview=canvas.Preview with{Skills=new SkillBuild(i)};
                OpenSkills(WindowViews.Skills[page],false);
            });
            skillTree=Options([],0,"Preview a different tree.",i=>{
                if(syncingSkills)return;
                Build.Tree=i;Build.Selected=Build.Current.Nodes.First();OpenSkills("Talents",false);
            });
            skillPick=Options([],0,"Inspect a talent or ability directly.",i=>{
                if(syncingSkills)return;
                if(Build.Page==0){Build.Selected=Build.Current.Nodes.OrderBy(n=>n.Index).ElementAt(i);OpenSkills("Talent details");}
                else{Build.Chosen=Build.Class.Abilities[i];OpenSkills("Ability details");}
            });
            skillPick.MaxWidth=178;skillTree.MaxWidth=152;
            scenes.SelectionChanged+=(_,_)=>{
                if(syncingSkills || scenes.SelectedItem is not string name)return;
                OpenSkills(name,false);
            };
            UpdateSkillTools();
            var reset=Btn("Reset sample","Restore the original preview ranks and loadout.",()=>{
                canvas.Preview=canvas.Preview with{Skills=new SkillBuild(skillClass.SelectedIndex)};
                OpenSkills("Talents",false);
            });
            return Row(Label("View"),scenes,skillClass,skillTree,skillPick,reset,
                Options(["Text 100%","Text 115%","Text 130%"],0,"Font scale",i=>Sim(canvas.Preview with{FontScale=new[]{1,1.15,1.3}[i]})));
        }
        private void UpdateSkillTools(){
            syncingSkills=true;
            try{
                scenes.SelectedItem=canvas.Preview.State;
                skillClass.SelectedIndex=Array.IndexOf(SkillBuild.Profiles,Build.Class);
                skillTree.ItemsSource=Build.Class.Trees.Select(t=>t.Name).ToArray();
                skillTree.SelectedIndex=Build.Tree;
                var nodes=Build.Current.Nodes.OrderBy(n=>n.Index).ToArray();
                skillTree.Visibility=Build.Page==0?Visibility.Visible:Visibility.Collapsed;
                skillPick.ItemsSource=Build.Page==0?nodes.Select(n=>n.Name).ToArray():Build.Class.Abilities.Select(a=>a.Name).ToArray();
                skillPick.SelectedIndex=Build.Page==0?Array.IndexOf(nodes,Build.Selected):Array.IndexOf(Build.Class.Abilities,Build.Chosen);
            }finally{syncingSkills=false;}
        }
        private void OpenSkills(string name,bool remember=true,bool returning=false){
            if((name=="Bard phrasebook" && !Build.Bard) || (name=="Companion commands" && !Build.HasPet))
                canvas.Preview=canvas.Preview with{Skills=new SkillBuild(name=="Bard phrasebook"?1:0)};
            if(!remember && !returning)previousWindows.Clear();
            if(remember && name!=canvas.Preview.State)previousWindows.Push(canvas.Preview.State);
            if(name=="Abilities")Build.DropHint="Drag a learned ability onto the bar";
            Build.SelectPage(name);
            canvas.CancelGesture();canvas.Others.Clear();canvas.Selected=null;
            canvas.Preview=canvas.Preview with{State=name};
            if(!returning && !remember)canvas.ResetScroll();
            UpdateSkillTools();Refresh(true);
            if(remember && canvas.VisibleParts.LastOrDefault(v=>v.Part.ScrollHeight>0 && v.Container?.Part.When==name) is {} area)
                canvas.Scroll(area,-10000);
            Status("Offline preview · "+Build.Class.Name+" · "+Build.Points+" points available. Select View to edit a page or popup.");
        }
        private void SkillAction(string key){
            var s=Build;
            void Back()=>OpenSkills(previousWindows.TryPop(out var last)?last:WindowViews.Skills[s.Page],false,true);
            void Pick(SkillBuild.Ability a){s.Chosen=a;OpenSkills("Ability details");}
            if(key=="skill.detailsAction"){
                if(!s.Learned(s.Chosen))OpenSkills("Ability unavailable");
                else if(s.Chosen.Reserved)OpenSkills("Companion commands");
                else if(s.Equipped(s.Chosen) is 3 or 4)SkillAction("skill.remove");
                else OpenSkills("Abilities",false);
                return;
            }
            switch(key){
                case "skill.back":Back();return;
                case "skill.exit":Status("Preview only. The X closes the skills window in game.");return;
                case "skill.home":OpenSkills(WindowViews.Skills[s.Page],false);return;
                case "skill.reset":OpenSkills("Reset talents");return;
                case "skill.confirmReset":s.Reset();OpenSkills("Talents",false);return;
                case "skill.allocate":case "skill.refund":
                    if(!s.Change(key=="skill.allocate"?1:-1))OpenSkills("Rank unavailable");
                    else Refresh(false);return;
                case "skill.remove":
                    if(s.Equipped(s.Chosen) is int j && j is 3 or 4 && !s.Chosen.Reserved)s.Slots[j]=null;
                    OpenSkills("Loadout",false);return;
                case "skill.pets":OpenSkills("Companion commands");return;
                case "skill.phrases":OpenSkills("Bard phrasebook");return;
            }
            var parts=key.Split('.');
            if(parts.Length!=3 || !int.TryParse(parts[2],out int i) || i<0)return;
            switch(parts[1]){
                case "tab" when i<3:OpenSkills(WindowViews.Skills[i],false);break;
                case "tree" when i<s.Class.Trees.Length:s.Tree=i;s.Selected=s.Current.Nodes.First();OpenSkills("Talents",false);break;
                case "node" when s.Current.Nodes.FirstOrDefault(n=>n.Index==i) is {} n:s.Selected=n;OpenSkills("Talent details");break;
                case "filter" when i<3:s.Filter=i;canvas.ResetScroll();Refresh(true);break;
                case "ability" when i<s.List.Length:Pick(s.List[i]);break;
                case "command" when i<s.Commands.Length:Pick(s.Commands[i]);break;
                case "bar" when i==7:Status("Retreat is fixed.");break;
                case "bar" when i<7:SkillAction("skill.slot."+i);break;
                case "slot" when i>=5:OpenSkills("Fixed slot");break;
                case "slot" when s.Slots[i]!=null:Pick(s.Slots[i]!);break;
                case "slot":s.Filter=1;OpenSkills("Abilities",false);break;
            }
        }
    }
}

