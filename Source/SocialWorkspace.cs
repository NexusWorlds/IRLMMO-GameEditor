using System.Windows.Controls;
namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private SocialPreview People=>canvas.Preview.Social!;
        private bool switchingSocial;
        private WrapPanel SocialTools(){
            canvas.Activate=PreviewAction;
            scenes.ItemsSource=SocialPreview.Examples;scenes.SelectedIndex=0;
            scenes.SelectionChanged+=(_,_)=>{
                if(switchingSocial || scenes.SelectedIndex<0)return;
                People.Feedback="";OpenSocial(scenes.SelectedIndex);
            };
            return Row(Label("View"),scenes,Btn("Reset sample","Restore sample players and invitations.",()=>{
                canvas.Preview=canvas.Preview with{Social=new SocialPreview()};OpenSocial(0);
            }),Options(["Text 100%","Text 115%","Text 130%"],0,"Font scale",i=>Sim(canvas.Preview with{FontScale=new[]{1,1.15,1.3}[i]})));
        }
        private void OpenSocial(int page){
            canvas.CancelGesture();canvas.Others.Clear();canvas.Selected=null;
            People.Open(page);canvas.Preview=canvas.Preview with{State=People.Scene};
            switchingSocial=true;scenes.SelectedIndex=page;switchingSocial=false;
            canvas.ResetScroll();Refresh(true);Status("Offline preview · "+SocialPreview.Examples[page]);
        }
        private void SocialAction(string key){
            var p=People;
            var i=RecipePreview.Index(key);
            var action=key.Split('.')[1];
            p.Feedback="";
            int next=p.Page;
            switch(action){
                case "exit":next=12;break;
                case "shortcut" when i==0:case "friends":next=0;break;
                case "requests":next=1;break;
                case "tells":next=2;break;
                case "safety":next=3;break;
                case "shortcut" when i==2:case "roster":case "create":next=4;break;
                case "invites":next=5;break;
                case "voice":next=p.Joined?14:6;break;
                case "back":next=p.Page switch{9 or 16=>3,10 or 18 or 22=>4,23=>21,11=>p.Return,17=>12,_=>0};break;
                case "friend":p.Index=i;next=8;break;
                case "member" when i is 0 or 3:return;
                case "member":p.Index=i;next=p.Page==21?23:10;break;
                case "discordFriends":next=24;break;
                case "add":case "nameMode":case "change":next=7;break;
                case "codeMode":next=15;break;
                case "match":next=20;break;
                case "send":next=1;p.Feedback="Sample request sent";break;
                case "report":case "changeReason":next=9;break;
                case "reason":p.Reason=i;next=16;break;
                case "submit":next=3;p.Feedback="Sample report complete";break;
                case "requestAccept":case "requestDecline":p.Responded.Add(i);p.Feedback=action=="requestAccept"?"Friend request accepted":"Friend request declined";break;
                case "pendingCancel":p.PendingCancelled=true;break;
                case "sendInvite":case "inviteFriend":p.PendingCancelled=false;p.Feedback="Sample invitation sent";break;
                case "inviteAccept":case "inviteDecline":p.InviteDone=true;next=action=="inviteAccept"?4:5;break;
                case "returnMap":case "exitTether":next=4;break;
                case "nearby" when i==7:p.Return=17;p.Operation="Block";next=11;break;
                case "nearby" when i==8:next=9;break;
                case "nearby" when i==9:next=0;break;
                case "joinVoice":next=14;break;
                case "leaveVoice":p.VoiceLevel=100;p.Muted=p.Deaf=false;next=6;break;
                case "voicePeer":p.VoiceLevel=p.VoiceLevel switch {100=>50,50=>0,_=>100};break;
                case "muteVoice":p.Muted=!p.Muted;break;
                case "deafen":p.Deaf=!p.Deaf;break;
                case "teleport":p.Return=p.Page;p.Operation="Teleport to";next=11;break;
                case "mute":case "remove":case "block":case "unblock":case "kick":case "promote":case "disband":case "leave":
                    p.Return=p.Page;p.Operation=action=="unblock"?"Unblock":p.Value(key)!;if(p.Index==0 && p.Page is 10 or 22)p.Index=1;next=11;break;
                case "confirm":next=p.Operation=="Teleport to"?21:p.Return switch{4 or 21=>13,17=>17,3=>3,10 or 18 or 22=>4,23=>21,_=>0};p.Feedback="Confirmed in preview";break;
                default:Status("Offline preview · "+(p.Value(key) is {Length:>0} label?label:action));return;
            }
            OpenSocial(next);
        }
    }
}
