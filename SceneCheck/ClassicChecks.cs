using System.IO;
using System.Windows;
using System.Text.Json;
using IRLMMO.GameEditor;

partial class SceneCheck
{
    private static void ClassicChecks(string path)
    {
        var doc=CombatLayout.Open(path);
        var reference=JsonSerializer.Deserialize<LayoutPart[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Combat.actor-defaults.json")),CombatLayout.Json)!;
        foreach(var p in reference){
            var match=CombatLayout.Walk(doc.Nodes).Single(n=>n.Id==p.Id);
            Check(match.BaseFrame==p.BaseFrame && LayerStyle.From(match)==LayerStyle.From(p),"Shared actor frame or palette mismatch "+p.Id);
        }
        var c=new CombatCanvas{Roots=doc.Nodes,Art=doc.Decode(),Clean=true};
        CombatCanvas.Instance Part(string id)=>c.VisibleParts.First(v=>v.Part.Id==id);
        c.Preview=new(Party:1,Enemies:1,State:"Training",Width:402,Height:900,Safe:48);
        c.Compose();
        Shot(c,402,900,"training.png");
        var stage=Part("stage").Box;
        Check(Part("partyName").Box==new Rect(14,576,150,19),"Classic player name plate");
        Check(Part("partyCard").Box.Bottom==Part("partyHp").Box.Bottom,"No empty player card space");
        Check(Part("enemyCast").Box.Top==Part("enemyHp").Box.Bottom,"No empty cast spacing");
        Check(Part("enemyActor").Box==new Rect(240,604,126,126),"Native dummy viewport");
        Check(!c.VisibleParts.Any(v=>v.Part.Id is "partyShield" or "partyEnergy" or "enemyShield" or "partyCast"),"Conditional rows");
        for(int lane=0;lane<3;lane++){
            var first=c.NumberCenter(stage,true,false,lane,0,0);
            var last=c.NumberCenter(stage,true,false,lane,1,0);
            Check(first==new Point(stage.Right-167-lane*4,stage.Bottom-117-14*lane) && first.Y-last.Y==84+lane*5,"Classic number lane "+lane);
            Check(c.NumberCenter(stage,false,true,lane,0,0).X==stage.Left+213+lane*4,"Pet lane");
        }
        foreach(var (w,h) in new[]{(320,640),(402,900),(412,892),(800,1280),(892,412)})
        foreach(bool effects in new[]{true,false}){
            c.Preview=new(Party:1,Enemies:1,State:"Casting",Width:w,Height:h,Buffs:effects,Cosmetic:0,ClassIndex:4);
            c.Compose();
            foreach(var side in new[]{"party","enemy"}){
                var cast=Part(side+"Cast");var info=c.CastInfo(cast);
                Check(c.Art.ContainsKey(info.Icon) && info.Time.EndsWith("s") && info.Progress is >0 and <1,"Cast data");
                var prev=Part(side=="party"?"partyEnergy":effects?"enemyShield":"enemyHp");
                Check(cast.Box.Height==17 && cast.Box.Top==prev.Box.Bottom && cast.Box.Width>=80,"Cast icon and countdown fit");
            }
            if(w==402 && effects)Shot(c,w,h,"casts.png");
        }
        c.Preview=new(Party:1,Enemies:1);
        c.Fight=new(c,0);
        var f=c.Fight;f.Me.CastIcon=f.Moves[2].Art;f.Me.Cast=f.Moves[2].Label;
        f.Me.CastLength=f.Me.CastEnd=24; f.Foes[0].Cast="Scorch";f.Foes[0].CastLength=f.Foes[0].CastEnd=48;c.SyncFight();
        Check(c.CastInfo(Part("partyCast")).Icon==f.Moves[2].Art && c.CastInfo(Part("enemyCast")).Icon=="ability_mage_draw_cinder","Live simulation abilities");
        Check(c.Picture(Part("incoming"))==c.CastInfo(Part("enemyCast")).Icon,"Header and cast icon match");
        Console.WriteLine("Classic training geometry, cast icons, shared colours, active meter flow and all three feedback lanes passed.");
    }
}
