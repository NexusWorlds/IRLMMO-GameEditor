namespace IRLMMO.GameEditor;

internal sealed class SocialPreview
{
    internal static readonly string[] Views=["Friends","Friend requests","Private messages","Safety","Party roster","Invitations","Party voice","Find player","Player actions","Report problem","Party member","Confirm action","Social menu","Discord friends"];
    internal static readonly string[] Examples=[..Views.Take(13),"No party","Voice connected","Search by code","Report details","Nearby player","Assistant","No friends","Search result","Party tether","Offline member","Member without leadership","Discord friends"];
    static readonly string[] Names=["Alden","Briar","Elowen","Fenn","Kael","Mira","Thorn","Sylvie"];
    static readonly string[] Classes=["Warrior","Hunter","Priest","Bard","Mage","Paladin","Warlock","Chloromancer"];
    static readonly string[] Reasons=["Harassment","Hate or abuse","Sexual content","Threat or violence","Spam or scam","Impersonation","Inappropriate name","Cheating or exploit","Unsafe location","Other"];
    internal int Page,Index,Reason,Return=8;
    internal string Operation="Remove",Feedback="";
    internal int VoiceLevel=100;
    internal bool Muted,Deaf,Joined,PendingCancelled,InviteDone;
    internal readonly HashSet<int> Responded=[];
    internal string Scene=>Views[Page switch{24=>13,13 or 21=>4,22 or 23=>10,14=>6,15 or 20=>7,16=>9,17=>8,18=>10,19=>0,_=>Page}];
    readonly Dictionary<string,string> values=[];
    readonly Dictionary<string,double> bars=[];
    string selected="";
    internal SocialPreview(){Open(0);}
    internal void Open(int page){
        Page=page;values.Clear();bars.Clear();selected="";
        var f=values;
        void put(string k,string s="")=>f[k]=s;
        void pair(string key,int i,string name,string note,bool cancel=false){
            put(key+"."+i);put(key+"Name."+i,name);put(key+"Note."+i,note);
            if(cancel)put(key+"Cancel."+i);
            else{put(key+"Accept."+i);put(key+"Decline."+i);}
        }
        void row(string key,int i,string name,string note,int art,bool link=true){
            put(key+"."+i);put(key+"Name."+i,name);put(key+"Info."+i,note);
            put(key+"Art."+i,art<0?"friends":Classes[art].ToLowerInvariant());
            if(link)put(key+"Arrow."+i);
        }
        put("exit");
        if(page==12){
            var labels=new[]{"Friends","Guild","Party","Guild Hall","The Tavern","Frostlight Festival"};
            var arts=new[]{"friends","friends","party","hall","tavern","festival"};
            for(int i=0;i<labels.Length;i++){put("shortcut."+i);put("shortcutTitle."+i,labels[i]);put("shortcutArt."+i,arts[i]);}
            return;
        }
        put("shade");put("window");put("status",Feedback);put("title",Scene);put("subtitle","Rowan   #K7D4P2WT");
        if(page<4 || page==19){
            put("title","Friends & Safety");put("socialTabs");
            put("friends","Friends");put("requests",Responded.Count==2?"Requests":"Requests  "+(2-Responded.Count));put("tells","Tells  3");put("safety","Safety");
            selected=new[]{"friends","requests","tells","safety"}[page==19?0:page];
        }else if(page is 4 or 5 or 6 or 13 or 14 or 21){
            put("title","Party");put("subtitle",page==13?"No active party":page==21?"5/5 members":"5/5 members   ·   You lead this party");put("partyTabs");
            put("roster","Roster");put("invites",InviteDone?"Invites":"Invites  1");put("voice","Voice");
            selected=page switch{5=>"invites",6 or 14=>"voice",_=>"roster"};
        }else put("back",page switch{10 or 18 or 22 or 23=>"Back to roster",11=>"Cancel",9 or 16=>"Back to safety",17=>"Close",_=>"Back to friends"});
        switch(page){
            case 24:
                put("subtitle","Linked account · 2 friends");
                put("discordNote","Invite friends or respond to a party request.");
                put("discordOption.0","Share linked activity");
                put("discordOption.1","Host a party on Discord");
                put("discordOption.2","Mira   ·   Playing IRLMMO");
                put("discordOption.3","Briar   ·   Online");
                break;
            case 0:case 19:
                put("add","+  Add a friend");put("discordFriends","Discord friends & invites");put("friendsCount",page==19?"FRIENDS   ·   0":"FRIENDS   ·   6");
                if(page==19)put("empty","Find your first friend by name or social code.");
                else for(int i=0;i<6;i++)row("friend",i,Names[i],Classes[i]+"    ·    Level "+(50-i),i);
                break;
            case 1:
                put("incoming","INCOMING");put("outgoing","SENT");put("sent.0","Thorn   #4F8B22JL");
                if(!Responded.Contains(0))pair("request",0,"Sylvie","Expires Dec 18, 6:00 PM");
                if(!Responded.Contains(1))pair("request",1,"Aurora","Expires Dec 19, 3:40 PM");
                if(Responded.Count==2)put("empty","No new requests.");break;
            case 2:
                row("tell",0,"Briar   ·   2 unread","Meet at the tavern?",-1);
                row("tell",1,"Elowen   ·   1 unread","I can heal if you need one.",-1);
                row("tell",2,"Alden","You: See you at the guild hall.",-1);break;
            case 3:
                put("report","Report a problem");put("discord","Discord account");put("privacy","Anyone can send you a friend request. Change this in Settings under Privacy and Content.");
                put("muted","MUTED   ·   1");put("unmute.0","Unmute   Fenwick");put("blocked","BLOCKED   ·   1");put("unblock.0","Unblock   Dusk");break;
            case 4:case 21:
                for(int i=0;i<5;i++){
                    row("member",i,i==0?"Rowan   ·   You":Names[i],Classes[i]+"   ·   Level 50"+(i==0 && page==4 || i==1 && page==21?"   ·   Leader":i==3?"   ·   AI Bard":"   ·   Online"),i,i!=0 && i!=3);
                    foreach(var key in new[]{"health","power"}){
                        put(key+"Track."+i);put(key+"."+i);
                        bars[key+"."+i]=(key=="health"?new[]{.96,.84,.67,1,.76}:new[]{.72,.47,.91,.54,.8})[i];
                    }
                }
                if(page==21){put("tether","Tethered to Briar   ·   50 m");put("returnMap","Return to outdoor map");put("leave","Leave party");}
                else put("disband","Disband party");break;
            case 5:
                put("inviteTitle","INVITE BY SOCIAL CODE");put("inviteCode","Enter an 8-character code");put("sendInvite","Send invitation");
                if(!InviteDone){put("incoming","RECEIVED");pair("invite",0,"Alden","Invite to join a party");}
                if(!PendingCancelled){put("outgoing","SENT");pair("pending",0,"Mira","Invitation pending",true);}break;
            case 6:case 14:
                Joined=page==14;
                put("voiceState",Joined?"Connected to party voice":"Join voice to speak with your party.");
                if(Joined){put("muteVoice",Muted?"Unmute":"Mute");put("deafen",Deaf?"Undeafen":"Deafen");if(!Muted&&!Deaf)put("talk","Hold to talk");put("leaveVoice","Leave voice");
                    put("voiceLevels","Tap a name for 50%, mute or full volume. Only you hear the change.");
                    put("voicePeer.0","Mira   ·   "+(VoiceLevel==0?"Muted":VoiceLevel+"%"));}
                else put("joinVoice","Join voice");break;
            case 7:case 15:case 20:
                put("nameMode");put("codeMode");selected=page==15?"codeMode":"nameMode";
                put("query",page==15?"7F6A3RD2":"Syl");put("searchHelp",page==15?"Send by social code.":page==20?"Sylvie   ·   Chloromancer":"Choose a player to invite.");
                if(page==7){put("match.0","Sylvie   ·   Chloromancer");put("match.1","Sylvan   ·   Hunter");}
                else{put("send","Send friend request");if(page==15)put("tellCode","Send Tell");else put("change","Change player");}break;
            case 8:
                put("title",Names[Index]);put("subtitle","#7F6A3RD2");put("details",Classes[Index]+"   ·   Level "+(50-Index));put("privateTell","Send Tell");put("inviteFriend","Invite to party");put("visit","Visit Home");
                put("mute","Mute");put("remove","Remove friend");put("block","Block");break;
            case 9:case 16:
                if(page==9){put("help","Choose a reason for your report.");for(int i=0;i<Reasons.Length;i++)put("reason."+i,Reasons[i]);}
                else{put("help",Reasons[Reason]);put("detailsInput","Optional details");put("submit","Submit report");put("changeReason","Change reason");}break;
            case 10:case 18:case 22:case 23:
                var n=page==18?3:Math.Clamp(Index,1,4);put("title",Names[n]);put("subtitle",Classes[n]+"   ·   Level 50");put("details","Online   ·   Alive   ·   Outdoors");
                if(page==18)put("details","AI Bard   ·   Level 50   ·   No player actions");
                if(page==22)put("details","Offline   ·   "+Classes[n]+"   ·   Level 50");
                if(page is 10 or 23){put("tellMember","Send Tell");put("teleport","Teleport to player");}
                if(page is 10 or 22){put("promote","Make leader");put("kick","Remove from party");}break;
            case 11:put("title",Operation);put("subtitle","Please confirm");put("warning",Operation+" "+(Return is 4 or 21?"this party":Return==3?"Dusk":Return==17?"Sylvie":Names[Index])+"?");put("confirm",Operation);break;
            case 13:put("create","Create party");put("empty","You can also join a party from Invites.");break;
            case 17:put("title","Sylvie");put("subtitle","Nearby player");
                string[] actions=["Visit Home","Invite to Party","Invite to Guild","Tell","Trade","Send Friend Request","Mute","Block","Report","Open Social Center","Open Guild"];
                for(int i=0;i<actions.Length;i++)put("nearby."+i,actions[i]);break;
        }
    }
    internal bool Show(string key)=>!key.StartsWith("social.") || Value(key)!=null;
    internal string? Value(string key)=>values.GetValueOrDefault(key[7..]);
    internal double? Fraction(string key)=>key.StartsWith("social.") && bars.TryGetValue(key[7..],out var n)?n:null;
    internal LayerStyle Style(LayoutPart p,LayerStyle s)=>p.Binding=="social."+selected?s with{Fill="#564023",Stroke="#EBB953",Line=2}:s;
    internal static bool Action(string key)=>key.StartsWith("social.") && key.Split('.')[1] is
        "exit" or "back" or "shortcut" or "friends" or "requests" or "tells" or "safety" or "roster" or "invites" or "voice" or
        "discordFriends" or "discordOption" or "friend" or "member" or "tell" or "add" or "match" or "nameMode" or "codeMode" or "change" or "send" or "tellCode" or
        "privateTell" or "inviteFriend" or "visit" or "mute" or "remove" or "block" or "report" or "discord" or "unmute" or "unblock" or
        "reason" or "submit" or "changeReason" or "create" or "sendInvite" or "joinVoice" or "leaveVoice" or "muteVoice" or "deafen" or
        "talk" or "voicePeer" or "tellMember" or "teleport" or "promote" or "returnMap" or "exitTether" or "kick" or "confirm" or "disband" or "leave" or "nearby" or
        "requestAccept" or "requestDecline" or "inviteAccept" or "inviteDecline" or "pendingCancel";
    private static readonly Lazy<List<LayoutPart>> defaults=new(()=>CombatLayout.Walk(CombatLayout.Open(System.IO.Path.Combine(AppContext.BaseDirectory,"Social.editor.json")).Nodes).ToList());
    internal static IEnumerable<CombatBindings.Choice> Choices(string kind){
        yield return new("","None · static");
        foreach(var p in defaults.Value.Where(p=>p.Kind==kind && p.Binding!="").DistinctBy(p=>p.Binding)){
            var key=p.Binding.Split('.');
            var label=System.Text.RegularExpressions.Regex.Replace(key[1],"[A-Z]"," $0");
            yield return new(p.Binding,"Social · "+label+(key.Length==3?" "+(int.Parse(key[2])+1):""),p.Text);
        }
    }
}
