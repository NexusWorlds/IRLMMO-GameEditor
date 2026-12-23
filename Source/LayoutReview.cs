using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal sealed record LayoutIssue(LayoutPart Layer,int Row,string Category,string Detail);

internal sealed class LayoutReview
{
    private readonly Dictionary<string,HashSet<string>> bindings=[];
    internal LayoutReview(CombatLayout baseline)
    {
        foreach(string kind in new[]{"Text","Panel","Image","Meter"})
            bindings[kind]=(SheetCatalog.Ids.Contains(baseline.Screen.Replace("Editor",""))?SheetCatalog.Choices(baseline.Screen.Replace("Editor",""),kind):baseline.Screen=="AccountEditor"?AccountPreview.Choices(kind):baseline.Screen=="WorldHudEditor"?WorldHudPreview.Choices(kind):baseline.Screen=="GuildEditor"?GuildPreview.Choices(kind):baseline.Screen=="SocialEditor"?SocialPreview.Choices(kind):baseline.Screen=="NpcsEditor"?NpcPreview.Choices(kind):baseline.Screen=="CraftingEditor"?RecipePreview.Choices(kind):baseline.Screen=="QuestsEditor"?QuestPreview.Choices(kind):baseline.Screen=="TalentsEditor"?SkillBuild.Choices(kind):baseline.Screen!="CombatEncounterActivity"?WindowViews.Choices(kind,baseline.Screen=="CharacterEditor"):CombatBindings.Choices(kind)).Select(c=>c.Key).ToHashSet();
        foreach(var p in CombatLayout.Walk(baseline.Nodes))bindings[p.Kind].Add(p.Binding);
        bindings["Text"].UnionWith(["bar.value","button.label","button.cooldown","button.recommended"]);
        bindings["Image"].Add("button.drawable");
    }
    internal static bool Interactive(LayoutPart p)=>p.MenuAction!="" || p.Binding is "loot.roll" or "loot.pass" or
        "report.open" or "report.close" or "victory.rewards" or "finishCombatPresentation" or "dungeon.return" ||
        CombatBindings.Slot(p.Binding) is int slot && slot>=0 && p.Binding=="action."+slot;

    internal List<LayoutIssue> Check(CombatCanvas canvas)
    {
        var issues=new List<LayoutIssue>();
        var unique=new HashSet<(string,string,string)>();
        void Warn(LayoutPart p,int row,string category,string detail){
            if(unique.Add((p.Id,category,detail)))issues.Add(new(p,row,category,detail));
        }
        var nodes=CombatLayout.Walk(canvas.Roots).ToArray();
        var menuIds=nodes.Where(p=>p.Menu).Select(p=>p.Id).ToHashSet();
        foreach(var p in nodes){
            if(p.MenuAction!="" && !menuIds.Contains(p.MenuTarget))
                Warn(p,0,"Missing binding","Choose an existing menu panel.");
            if(!bindings[p.Kind].Contains(p.Binding))
                Warn(p,0,"Unknown binding","Check game element "+p.Binding+".");
            if(p.Binding=="" && p.MenuAction=="" && (p.Kind=="Meter" || p.Children.Any(c=>c.Binding.StartsWith("button."))))
                Warn(p,0,"Missing binding","Choose a game element or menu action.");
            if(p.Binding=="" && p.Kind=="Text" && System.Text.RegularExpressions.Regex.IsMatch(p.Text,@"\{(value|hp|ability|name|cooldown|shield|percent|resource)\}"))
                Warn(p,0,"Missing binding","This placeholder needs a game element.");
        }
        for(int i=0;i<8;i++)
            if(!nodes.Any(n=>n.Binding=="action."+i && n.MenuAction=="") && nodes.FirstOrDefault(p=>p.Id=="actions") is {} panel)
                Warn(panel,0,"Missing binding",CombatBindings.Slots[i]+" has no action control.");
        var screen=new Rect(0,0,canvas.Width,canvas.Height);
        var targets=new List<CombatCanvas.Instance>();
        foreach(var v in canvas.VisibleParts){
            var p=v.Part;var b=v.Box;
            if(v.Clip==null && !screen.Contains(b))Warn(p,v.Index,"Outside screen","Move inside the device or adjust the anchors.");
            else if(v.Clip is Rect clip && (b.Left<clip.Left-.1 || b.Right>clip.Right+.1))
                Warn(p,v.Index,"Outside panel","Part of this layer is cut off horizontally.");
            if(p.Kind=="Image" && canvas.Picture(v) is string image && !canvas.Art.ContainsKey(image) &&
                !(CombatBindings.Slot(p.Binding)>=0 && image==""))
                Warn(p,v.Index,"Missing image","Choose an image or bind a graphic.");
            if(p.Kind=="Text" && p.Text!="" && canvas.TextClips(v))Warn(p,v.Index,"Clipped text","Increase the text frame or reduce the font size.");
            if(!Interactive(p))continue;
            if(b.Width<43.99 || b.Height<43.99)
                Warn(p,v.Index,"Small control",$"{b.Width:0.#} × {b.Height:0.#} dp. Aim for at least 44 dp per side.");
            foreach(var other in targets){
                if(!b.IntersectsWith(other.Box))continue;
                var overlap=Rect.Intersect(b,other.Box);
                if(overlap.Width<=1 || overlap.Height<=1 || Root(other)!=Root(v) && (canvas.Preview.Modal || canvas.Preview.State is "Victory" or "Defeat"))continue;
                if(InMenu(v)!=InMenu(other))continue;
                Warn(p,v.Index,"Overlapping controls","Shares a tap area with "+other.Part.Name+".");
            }
            targets.Add(v);
        }
        return issues;
    }
    private static LayoutPart Root(CombatCanvas.Instance v){while(v.Container!=null)v=v.Container;return v.Part;}
    private static LayoutPart? InMenu(CombatCanvas.Instance? v){for(;v!=null;v=v.Container)if(v.Part.Menu)return v.Part;return null;}
}

internal sealed partial class CombatCanvas
{
    private bool InventoryWrap(LayoutPart p)=>Bag!=null && (p.Binding.StartsWith("guild.active.") || p.Binding.StartsWith("guild.slot.") || p.Binding.StartsWith("guild.option.") || p.Id.EndsWith("Body") || p.Id is "instructions" or "revision" or "cellName" or "bagLabel" or "bagEmpty" or "description" or "effect" or "help" or "warning" or "iconKey" or "definition" or "move");
    private bool FitText(Instance v)=>Bag!=null || v.Clip!=null || CombatPets.IsPet(v.Part.Binding) ||
        v.Part.Binding.StartsWith("class.") || v.Part.Binding.StartsWith("effect.") || v.Part.Binding=="party.classMechanic" ||
        v.Part.Binding.StartsWith("report.") || v.Part.Binding.StartsWith("loot.") || v.Part.Binding.StartsWith("victory.");
    private double FontSizeFor(Instance v){
        var p=v.Part;double size=p.Font*Preview.FontScale;
        if(v.Side!="" && !p.Text.Contains('\n'))size=Math.Min(size,Math.Max(2,v.Box.Height*.81));
        return size;
    }
    internal bool TextClips(Instance v)
    {
        if(v.Part.Id=="target" && v.Part.Text=="⊕")return false; // Drawn as a vector reticle.
        var text=Caption(v);if(text=="")return false;
        var p=v.Part;var b=v.Box;
        double size=FontSizeFor(v);
        var measure=new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,p.Bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal),
            size,Brushes.Black,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if(InventoryWrap(p)){
            if(p.Id is "cellName" or "bagLabel")return false; // Deliberately ellipsized.
            measure.MaxTextWidth=b.Width;
            return measure.Height>b.Height+2;
        }
        if(FitText(v)){
            double factor=Math.Min(1,Math.Min(b.Width/Math.Max(1,measure.Width),b.Height/Math.Max(1,measure.Height)));
            measure.SetFontSize(Math.Max(1,size*factor*(CombatPets.IsPet(p.Binding)?.94:1)));
        }
        if(p.Text.Contains("{result}") || p.Text.Contains('\n'))measure.MaxTextWidth=b.Width;
        else if(text.Contains('\n'))return true;
        return measure.Width>b.Width+.75 || measure.Height>b.Height+.75;
    }
}
