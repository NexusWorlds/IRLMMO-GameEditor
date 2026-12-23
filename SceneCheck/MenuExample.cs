using System.IO;
using System.Windows;
using IRLMMO.GameEditor;

partial class SceneCheck
{
    static void MenuExample(string original)
    {
        var doc=CombatLayout.Open(original);
        var button=new LayoutPart{Id="demo_button",Name="Open quick menu",Kind="Text",Text="Quick menu",Font=13,
            Ink="#FFF1BF",X=12,Y=91,W=108,H=36,Stroke="#E2B963",Line=1,Radius=9,Fill="#10262B",Condition="live",
            MenuAction="Toggle",MenuTarget="demo_menu"};
        var panel=new LayoutPart{Id="demo_menu",Name="Quick menu",Menu=true,Condition="live",Wp=100,W=-28,Hp=100,H=-40,
            MaxW=336,MaxH=348,Ax=50,Ay=50,Stroke="#D0AD61",Line=2,Radius=15,Fill="#10212A"};
        var content=new LayoutPart{Name="Menu contents",ScrollHeight=318,W=-28,Wp=100,Hp=100,H=-24,Ax=50,Ay=50};
        panel.Children.Add(content);
        var rows=content.Children;
        rows.Add(new(){Name="Class title",Kind="Text",Binding="class.name",Text="{value}",Font=21,Ink="#FFE099",W=-72,Wp=100,H=34,Align="Left"});
        rows.Add(new(){Name="Close",Kind="Text",Text="Close",Ink="#F9E0AF",Font=12,Ax=100,Y=1,W=59,H=31,Radius=7,
            MenuAction="Close",MenuTarget=panel.Id,Fill="#283D43",Line=1,Stroke="#667875"});
        rows.Add(new(){Name="Mechanic",Kind="Text",Text="{value}",Binding="class.engine",Wp=100,Y=37,H=21,Font=13,Ink="#A9D6CF",Align="Left"});
        void Bar(string key,string name,string color,double y)
        {
            var bar=CombatBindings.Create("Bar",true);
            CombatBindings.Bind(bar,CombatBindings.Choices("Meter").First(c=>c.Key==key));
            bar.Name=name;bar.W=0;bar.Ay=0;bar.Y=y;bar.H=24;bar.Ink=color;bar.Fill="#08151C";
            bar.Children[0].Text=name+"    "+bar.Children[0].Text;
            rows.Add(bar);
        }
        Bar("self.health","Health","#277F62",68);
        Bar("class.resource","Resource","#37619A",99);
        Bar("class.progress","Mechanic","#845C29",130);
        for(int i=0;i<2;i++){
            var effect=CombatBindings.Create(i==0?"Buff":"Debuff",true);
            effect.Ax=i*100;effect.Ay=0;effect.Y=168;effect.Wp=49;effect.W=0;
            rows.Add(effect);
        }
        for(int i=0;i<5;i++){
            int slot=new[]{0,1,2,6,7}[i];
            var action=CombatBindings.Create("Button",true);
            CombatBindings.Bind(action,CombatBindings.Choices("Panel").First(c=>c.Key=="action."+slot));
            action.Name=CombatBindings.Slots[slot];action.Wp=18.5;action.W=0;action.Ax=i*25;action.Ay=0;action.Y=222;
            rows.Add(action);
        }
        rows.Add(new(){Name="Low HP warning",Kind="Text",Text="LOW HEALTH",Condition="low",Y=295,H=21,Wp=100,Ink="#FF9B8E",Font=13});
        doc.Nodes.InsertRange(doc.Nodes.FindIndex(p=>p.Id=="post_dim"),[button,panel]);
        doc.Save("Quick-Menu.layout.json");
        var sample=CombatLayout.Open("Quick-Menu.layout.json");
        var c=new CombatCanvas{Roots=sample.Nodes,Art=sample.Decode(),Clean=true};
        foreach(var size in new[]{(412,892),(320,640),(640,320),(800,1280)})
        {
            c.Preview=new(Width:size.Item1,Height:size.Item2,ClassIndex:4,Low:true);
            c.OpenMenus.Clear();c.Compose();
            var toggle=c.VisibleParts.First(v=>v.Part.Id==button.Id);
            Check(c.ActionAt(new Point(toggle.Box.Left+5,toggle.Box.Top+5))=="menu:demo_button","Example toggle");
            c.ToggleMenu(toggle.Part);
            var close=c.VisibleParts.Single(v=>v.Part.MenuAction=="Close");
            Check(c.ActionAt(new Point(close.Box.Left+5,close.Box.Top+5))=="menu:"+close.Part.Id && c.Warning=="","Example close");
            if(size.Item1==412)Shot(c,412,892,"menu.png");
            c.ToggleMenu(close.Part);
            Check(c.VisibleParts.All(v=>v.Part.Id!=panel.Id),"Example closes");
        }
        Console.WriteLine("Quick menu example opened and closed at four sizes.");
    }
}
