using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal sealed class GuildBankPreview
{
    internal record struct Cell(bool Vault,int Index);
    internal record Stack(string Icon,InventorySample.Item Item);
    private readonly Dictionary<Cell,Stack> cells=new(){
        [new(true,0)]=new("sword",new("iron_sword","Iron Sword",1,"Equipment","A sturdy iron blade.")),
        [new(true,1)]=new("mana",new("minor_mana_potion","Mana Potion",8,"Consumable","Restores mana to the active class.")),
        [new(true,2)]=new("plate",new("iron_plate","Iron Plate",1)),
        [new(true,3)]=new("hilt",new("sword_hilt","Sword Hilt",1)),
        [new(true,4)]=new("boots",new("boots","Boots",1,"Equipment","Leather boots for travelling.")),
        [new(true,5)]=new("shield",new("shield","Shield",1,"Equipment","A reinforced wooden shield.")),
        [new(false,0)]=new("copper",new("copper_ingot","Copper Ingot",12)),
        [new(false,1)]=new("bottle",new("empty_potion_bottle","Bottle",1)),
        [new(false,2)]=new("bar",new("iron_bar","Iron Bar",1)),
        [new(false,3)]=new("axe",new("iron_axe","Iron Axe",1,"Equipment","An axe forged from iron.")),
        [new(false,4)]=new("binding",new("binding","Binding",1))
    };
    internal Cell ExampleStack=>cells.First(c=>c.Value.Item.Quantity>1).Key;
    internal int Used(bool vault)=>cells.Keys.Count(c=>c.Vault==vault);
    internal Stack? At(Cell cell)=>cells.GetValueOrDefault(cell);
    internal Cell Source;
    internal Cell? Target;
    internal bool Inspecting;
    internal Stack? Selected=>At(Source);
    internal string Position=>(Source.Vault?"Guild Bank":"Backpack")+" · Slot "+(Source.Index+1);
    internal bool Allowed(Cell from,Cell to,int role)=>role!=2 && (!from.Vault || role==0) &&
        At(from)!=null && (from.Vault!=to.Vault || At(to)==null);
    internal bool Prepare(Cell from,Cell to,int role){
        Target=null;
        if(!Allowed(from,to,role))return false;
        if(At(to)!=null){
            int free=Enumerable.Range(0,12).FirstOrDefault(i=>At(new(to.Vault,i))==null,-1);
            if(free<0)return false;
            to=new(to.Vault,free);
        }
        Source=from;Target=to;
        return true;
    }
    internal bool Commit(int role){
        if(Target is not {} to || !Allowed(Source,to,role) || At(to)!=null || !cells.Remove(Source,out var stack))return false;
        cells[to]=stack;Target=null;return true;
    }
    internal static readonly Lazy<List<LayoutPart>> Details=new(()=>{
        var doc=CombatLayout.Open(System.IO.Path.Combine(AppContext.BaseDirectory,"Inventory.layout.json"));
        var parts=doc.Nodes.Where(p=>p.Id is "itemShade" or "detailFrame").ToList();
        foreach(var p in parts)p.When="Always";
        return parts;
    });
}

internal sealed partial class CombatCanvas
{
    private GuildBankPreview.Cell? bankOrigin;
    private Point bankDown,bankPoint;
    private bool bankDragging;
    internal GuildBankPreview.Cell? BankCellAt(Point pt){
        var grid=VisibleParts.LastOrDefault(v=>v.Part.Binding is "guild.vaultGrid" or "guild.bagGrid" && Contains(v,pt));
        if(grid==null || grid.Box.Width<=0)return null;
        var size=grid.Box.Width/4;
        int x=(int)((pt.X-grid.Box.X)/size),y=(int)((pt.Y-grid.Box.Y)/size);
        if(x>=4 || y>=3)return null;
        return new(grid.Part.Binding=="guild.vaultGrid",4*y+x);
    }
    internal void BeginBankGesture(string key,Point pt){
        if(!Clean || Preview.Guild is not {View:13} g || g.Bank.Inspecting || key is not ("guild.vaultGrid" or "guild.bagGrid"))return;
        if(BankCellAt(pt) is {} cell && g.Bank.At(cell)!=null){
            bankDown=pt;bankOrigin=cell;
        }
    }
    private void ClearBankGesture(){
        if(bankOrigin==null)return;
        bankOrigin=null;bankDragging=false;Cursor=Cursors.Arrow;InvalidateVisual();
    }
    internal bool MoveBankGesture(Point pt){
        if(bankOrigin is not {} from || Preview.Guild is not {} g)return false;
        if(!bankDragging && (pt-bankDown).Length*Scale<5)return false;
        if(!bankDragging){bankDragging=true;Press(null);}
        bankPoint=pt;
        Cursor=BankCellAt(pt) is {} to && g.Bank.Allowed(from,to,g.BankRole)?Cursors.Hand:Cursors.No;
        InvalidateVisual();return true;
    }
    internal bool EndBankGesture(Point pt){
        if(bankOrigin is not {} from || Preview.Guild is not {} g)return false;
        var dest=BankCellAt(pt);
        bool drag=bankDragging || (pt-bankDown).Length*Scale>=5;
        ClearBankGesture();
        if(IsMouseCaptured)ReleaseMouseCapture();
        Press(null);
        if(dest is not {} to)return true;
        if(drag){
            if(g.Bank.Prepare(from,to,g.BankRole))Activate?.Invoke("bank.drop");
        }else if(from==to){
            g.Bank.Source=from;Activate?.Invoke("bank.inspect");
        }
        return true;
    }
    private void PaintBankGesture(DrawingContext dc){
        if(!bankDragging || bankOrigin is not {} from || Preview.Guild is not {} g)return;
        var valid=BankCellAt(bankPoint) is {} to && g.Bank.Allowed(from,to,g.BankRole);
        var ghost=new Rect(bankPoint.X-24,bankPoint.Y-54,48,48);
        dc.DrawRoundedRectangle(Brush("#EA191814"),null,ghost,6,6);
        if(g.Bank.At(from) is {} item && Art.TryGetValue(item.Icon,out var bitmap))dc.DrawImage(bitmap,ghost);
        dc.DrawRoundedRectangle(null,new Pen(Brush(valid?"#69E5A2":"#FFB68B"),2),ghost,6,6);
    }
}
