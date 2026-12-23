using System.Windows.Controls;
namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private GuildPreview GuildSample=>canvas.Preview.Guild!;
        private bool switchingGuild;
        private WrapPanel GuildTools(){
            canvas.Activate=PreviewAction;
            scenes.ItemsSource=GuildPreview.Examples;scenes.SelectedIndex=0;
            scenes.SelectionChanged+=(_,_)=>{
                if(switchingGuild || scenes.SelectedIndex<0)return;
                GuildSample.Feedback="";
                if(scenes.SelectedIndex==6)GuildSample.Index=2;
                OpenGuild(scenes.SelectedIndex);
            };
            return Row(Label("View"),scenes,Btn("Reset sample","Restore sample members, balances and permissions.",()=>{
                canvas.Preview=canvas.Preview with{Guild=new GuildPreview()};OpenGuild(0);
            }),Options(["Text 100%","Text 115%","Text 130%"],0,"Font scale",i=>Sim(canvas.Preview with{FontScale=new[]{1,1.15,1.3}[i]})));
        }
        private void OpenGuild(int page)=>DisplayGuild(page,false);
        private void DisplayGuild(int page,bool navigate){
            canvas.CancelGesture();canvas.Others.Clear();canvas.Selected=null;
            GuildSample.Open(page,navigate);canvas.Preview=canvas.Preview with{State=GuildSample.Scene};
            switchingGuild=true;scenes.SelectedIndex=page;switchingGuild=false;
            canvas.ResetScroll();Refresh(true);Status("Offline preview · "+GuildPreview.Examples[page]);
        }
        private void GuildAction(string key){
            var g=GuildSample;
            if(g.Bank.Inspecting){
                if(key=="item.close"){g.Bank.Inspecting=false;canvas.ResetScroll();canvas.Compose();}
                return;
            }
            if(key=="bank.inspect"){
                g.Bank.Inspecting=true;canvas.ResetScroll();canvas.Compose();return;
            }
            if(key=="bank.drop"){
                if(g.Bank.Target is not {} dest)return;
                if(dest.Vault!=g.Bank.Source.Vault && g.Bank.Selected?.Item.Quantity>1){
                    DisplayGuild(17,true);return;
                }
                key="guild.moveItem";
            }
            if(key!="guild.moveItem" && (!g.Enabled(key) || !g.Show(key)))return;
            var i=RecipePreview.Index(key);
            var action=key.Split('.')[1];
            g.Feedback="";
            int next=g.Page;
            void Confirm(string label,string prompt){
                g.Return=g.Page;g.Label=label;g.Prompt=prompt;g.Pending=action;g.ActionIndex=i;next=11;
            }
            switch(action){
                case "exit":case "home":case "saveMotd":case "requestAccept":next=0;break;
                case "roster":next=1;break;
                case "perks":next=2;break;
                case "manage":next=g.Page==38?25:3;break;
                case "cancelTransfer":case "cancelDisband":case "declineOwner":next=3;break;
                case "create":next=5;break;
                case "member":g.Index=i;next=6;break;
                case "editMotd":next=7;break;
                case "slot":case "active":g.Slot=i;next=8;break;
                case "pending":next=9;break;
                case "nameMode":case "change":case "invite":next=10;break;
                case "audit":next=12;break;
                case "manageAccess":next=18;break;
                case "items":next=g.ItemsPage;break;
                case "gold":next=g.GoldPage;break;
                case "donors":next=15;break;
                case "log":case "latest":case "newer":next=16;break;
                case "older":next=32;break;
                case "bagGrid":case "vaultGrid":return;
                case "moveItem":
                    if(!g.Bank.Commit(g.BankRole))return;
                    next=g.ItemsPage;g.Feedback="Sample transfer completed";break;
                case "viewItems":case "depositItems":case "withdrawItems":
                    g.Rule=action=="viewItems"?0:action=="depositItems"?1:2;next=19;break;
                case "rank":
                    g.Access[g.Rule]=i;
                    if(g.Rule==0){g.Access[1]=Math.Max(i,g.Access[1]);g.Access[2]=Math.Max(i,g.Access[2]);}
                    next=18;break;
                case "saveRules":g.Feedback="Sample permissions saved";next=g.ItemsPage;break;
                case "requestDecline":g.Incoming=false;break;
                case "sentCancel":g.Sent=false;break;
                case "codeMode":next=27;break;
                case "match":next=28;break;
                case "send":g.Sent=true;next=9;break;
                case "option":Confirm("Apply perk","Change this perk? The Guild-wide cooldown lasts one hour.");break;
                case "donate":Confirm("Donate","Donate 250g to the Guild? Donations are final.");break;
                case "withdraw":Confirm("Withdraw","Withdraw 250g into your wallet?");break;
                case "expand":Confirm("Expand vault","Spend "+g.Cost+"g on four more bank slots?");break;
                case "createNow":case "role":case "remove":case "offer":case "acceptOwner":case "disband":case "leave":case "toggleGold":
                    Confirm(g.Value(key)!,g.Value(key)+"?");break;
                case "retry":next=14;g.Feedback="Sample transaction checked";break;
                case "confirm":
                    next=g.Pending switch{
                        "donate" or "withdraw" or "toggleGold" or "expand"=>g.GoldPage,"disband"=>25,
                        "role" or "remove"=>1,"leave"=>4,"option"=>23,"offer"=>37,_=>0};
                    switch(g.Pending){
                        case "donate":g.Wallet-=250;g.Gold+=250;break;
                        case "withdraw":g.Wallet+=250;g.Gold-=250;break;
                        case "expand":g.Gold-=g.Cost;g.Capacity+=4;break;
                        case "toggleGold":g.Officers=!g.Officers;break;
                        case "option":g.Active[g.Slot]=g.ActionIndex-1;break;
                    }
                    g.Feedback="Confirmed in preview";break;
                case "back":g.Bank.Target=null;next=g.View switch{5=>4,6=>1,7=>0,8=>2,9 or 10 or 12=>3,11=>g.Return,17=>g.ItemsPage,18=>13,19=>18,_=>0};break;
                default:Status("Offline preview · "+g.Value(key));return;
            }
            DisplayGuild(next,true);
        }
    }
}
