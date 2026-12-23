using System.IO;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.Activities;
namespace IRLMMO.GameEditor;

internal partial class SeasonWorkspace
{
    readonly HashSet<TextBox> invalidGuildInputs=[];
    readonly List<Func<bool>> guildInputs=new();
    void CheckGuildProject(){
        if(guildInputs.Any(read=>!read()))throw new InvalidDataException("Enter whole numbers for the guild project.");
        doc.GuildProject?.Validate();
    }
    void ShowGuildProject(){
        guildInputs.Clear();
        invalidGuildInputs.Clear();
        UpdateGuildStatus();
        var panel=GuildProjectHost.Children;
        panel.Clear();
        TextBlock Note(string title,int size=14){
            var text=new TextBlock{Text=title,FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,7,4,7)};
            panel.Add(text);return text;
        }
        void Command(string title,Action click){
            var b=new Button{Content=title,Padding=new Thickness(12,6,12,6),Margin=new Thickness(4),HorizontalAlignment=HorizontalAlignment.Left};
            b.Click+=(_,_)=>Try(click);panel.Add(b);
        }
        Note("The star is built in. Turn off Edit Mode and select it in the courtyard. Stage 1 appears automatically when Frostlight opens, before any deliveries. The snowfall checkbox only changes weather.");
        if(doc.GuildProject is not {} r){
            Note("Server 761 automatically supplies the Snowman for older seasons. Customize the defaults here only if needed.");
            Command("Customize Snowman defaults",()=>{doc.GuildProject=new(){Edition=(Start.SelectedDate?.Year??DateTime.UtcNow.Year).ToString()};dirty=true;ShowGuildProject();});return;
        }
        Note("Keep Project ID and Edition to continue this run. Change Edition for a fresh year. Staff and public progress are separate.");
        var form=new WrapPanel();panel.Add(form);
        void Field(string title,object value,Action<string> set,bool number=false){
            var column=new StackPanel{Width=number?168:224,Margin=new Thickness(4)};
            column.Children.Add(new TextBlock{Text=title});
            var box=new TextBox{Text=value.ToString(),Padding=new Thickness(5)};
            bool Apply(){if(number&&!int.TryParse(box.Text,out _))return false;set((box.Text??"").Trim());return true;}
            box.ToolTip=title switch {
                "Project ID"=>"Stable key, up to 36 lowercase letters, digits or underscores. Start with a letter.",
                "Edition"=>"Use a new year for a new run. Up to 16 letters, digits, hyphens or underscores.",
                "Recent activity days"=>"Count distinct recently active guild accounts over 1 to 90 days, capped at 120 accounts.",
                "Base snow"=>"Fixed amount required from every guild, from 1 to 500.",
                "Snow per account"=>"Add 1 to 100 snow for each active account.",
                "Effective level"=>"Normalize raid participants to level 1 to 50 during the fight.",
                "Base HP (%)"=>"100 to 20000 percent before adding the fighters.",
                "HP / fighter (%)"=>"Add 1 to 5000 percentage points per ready fighter, including the first.",
                "Power (%)"=>"Guardian power from 10 to 500 percent.",
                "Ready window (sec)"=>"A ready member must awaken the guardian within 10 to 180 seconds.",
                _=>number?"Reward amount from 0 to 5000. Zero disables this payout.":"Display text, 1 to 48 characters."
            };
            box.TextChanged+=(_,_)=>{
                dirty=true;
                if(Apply())invalidGuildInputs.Remove(box);else invalidGuildInputs.Add(box);
                UpdateGuildStatus();
            };guildInputs.Add(Apply);
            column.Children.Add(box);form.Children.Add(column);
        }
        void Number(string label,int v,Action<int> set)=>Field(label,v,x=>set(int.Parse(x)),true);
        Field("Project ID",r.Key,x=>r.Key=x);Field("Edition",r.Edition,x=>r.Edition=x);Field("Project title",r.Title,x=>r.Title=x);
        Field("Guardian name",r.Enemy,x=>r.Enemy=x);Field("Permanent trophy",r.Trophy,x=>r.Trophy=x);
        var allow=new CheckBox{Content="Open a temporary courtyard below the housing unlock level",IsChecked=r.TemporaryCourt,Margin=new Thickness(5)};
        allow.Click+=(_,_)=>{r.TemporaryCourt=allow.IsChecked==true;dirty=true;UpdateGuildStatus();};panel.Add(allow);
        Note("Below guild level 12, this opens the yard during the event. The bank and interior still require the normal unlock.");
        Note("Construction and visual progression",18);
        Note("The first delivery locks targets for this guild. Snow = base + active accounts x snow per account. Use Preview requirements after edits. See the guide for stages 1 to 7.");
        Note("Default recipes are shown below. Pack two snow every two minutes at the star. Deliver crafted parts in any order. They can be traded or auctioned. Tune recipe ingredients and XP in Recipes after server sync.");
        foreach(var x in GuildProjectRules.Recipes)Note($"{x.Name}   •   {x.StationName}   •   {x.A} {TreeRecipe.ItemName(x.First)} + {x.B} {TreeRecipe.ItemName(x.Second)}");
        form=new WrapPanel();panel.Add(form);
        Number("Recent activity days",r.ActiveDays,n=>r.ActiveDays=n);Number("Base snow",r.BaseSnow,n=>r.BaseSnow=n);Number("Snow per account",r.SnowPerAccount,n=>r.SnowPerAccount=n);
        for(int i=1;i<8;i++){int index=i;Field("Stage "+i,r.Stages[i],x=>r.Stages[index]=x);}
        Note("Stage and trophy artwork",18);
        Note("Use the built-in sequence or choose a front view from the furniture catalogue. The trophy keeps the art chosen at victory.");
        var assets=android==null?"":Path.Combine(android,"app/src/main/assets/furniture");
        var catalog=Path.Combine(assets,"catalog.json");
        form=new WrapPanel();panel.Add(form);
        if(File.Exists(catalog)){
            using var entries=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(catalog));
            var art=entries.RootElement.GetProperty("entries").EnumerateArray().ToDictionary(
                entry=>entry.GetProperty("id").GetString()!,entry=>entry.GetProperty("art")[0].GetString()!);
            void Choose(string title,string key,Action<string> apply,bool optional){
                var col=new StackPanel{Width=223,Margin=new Thickness(4)};
                var options=art.Keys.Order().ToList();
                if(!options.Contains(key)&&key!="")options.Add(key);
                if(optional)options.Insert(0,"");
                var combo=new ComboBox{ItemsSource=options.Select(id=>id==""?"Built-in Snowman":id.Split('.').Last().Replace('_',' ')).ToArray(),SelectedIndex=options.IndexOf(key)};
                var preview=new Image{Height=66,Margin=new Thickness(4)};
                void Render(){
                    preview.Source=null;
                    if(combo.SelectedIndex<0||!art.TryGetValue(options[combo.SelectedIndex],out var hash))return;
                    var file=Path.Combine(assets,"page"+Convert.ToInt32(hash[..1],16)+".json");
                    if(!File.Exists(file))return;
                    using var page=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(file));
                    using var bytes=new MemoryStream(page.RootElement.GetProperty(hash).GetBytesFromBase64());
                    var image=new System.Windows.Media.Imaging.BitmapImage();
                    image.BeginInit();image.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    image.StreamSource=bytes;image.DecodePixelHeight=96;image.EndInit();image.Freeze();preview.Source=image;
                }
                combo.SelectionChanged+=(_,_)=>{if(combo.SelectedIndex>=0){apply(options[combo.SelectedIndex]);dirty=true;UpdateGuildStatus();Try(Render);}};
                col.Children.Add(new TextBlock{Text=title});col.Children.Add(combo);col.Children.Add(preview);form.Children.Add(col);Render();
            }
            for(int i=1;i<8;i++){int n=i;Choose("Stage "+n,r.StageArt[n],x=>r.StageArt[n]=x,true);}
            Choose("Permanent trophy",r.TrophyArt,x=>r.TrophyArt=x,false);
        }else{
            for(int i=1;i<8;i++){int n=i;Field("Stage "+n+" art",r.StageArt[n],x=>r.StageArt[n]=x);}
            Field("Trophy art",r.TrophyArt,x=>r.TrophyArt=x);
        }
        var sample=Note("");
        void Simulate(){CheckGuildProject();sample.Text="Active accounts     Snow / Frame / Scarf / Hat / Heart\n"+string.Join("\n",new[]{1,2,5,10,25,50,100,120}.Select(n=>$"{n,4}                         {string.Join(" / ",r.Goals(n))}"));}
        Command("Preview requirements",Simulate);
        Note("Awakening  •  raid overrides only",18);
        if(android!=null&&File.Exists(Path.Combine(android,"app/src/main/assets/creatures/creature_visual_catalog.json"))){
            var choices=AuditVisual.ReadAll(Path.Combine(android,"app/src/main/assets")).Where(v=>v.Boss&&v.VariantOf==null).OrderBy(v=>v.DisplayName).ToList();
            var selector=new ComboBox{ItemsSource=choices,DisplayMemberPath="DisplayName",SelectedItem=choices.FirstOrDefault(v=>v.VisualAssetKey==r.Visual),Width=250,HorizontalAlignment=HorizontalAlignment.Left};
            var image=new Image{Height=130,HorizontalAlignment=HorizontalAlignment.Left,Source=(selector.SelectedItem as AuditVisual)?.Portrait()};
            selector.SelectionChanged+=(_,_)=>{if(selector.SelectedItem is AuditVisual v){r.Visual=v.VisualAssetKey;image.Source=v.Portrait();dirty=true;UpdateGuildStatus();}};
            panel.Add(selector);panel.Add(image);
        }else Field("Boss visual key",r.Visual,x=>r.Visual=x);
        form=new WrapPanel();panel.Add(form);
        Number("Effective level",r.Level,n=>r.Level=n);Number("Base HP (%)",r.Health,n=>r.Health=n);Number("HP / fighter (%)",r.PerFighter,n=>r.PerFighter=n);Number("Power (%)",r.Power,n=>r.Power=n);Number("Ready window (sec)",r.ReadySeconds,n=>r.ReadySeconds=n);
        Note("HP adds the per-fighter percentage for every ready member. Choose Ready, then Awaken before the timer expires. The fight never starts automatically.");
        Note("Rewards",18);
        Note("Builder and first win tokens pay once per account per edition. Later wins pay once per Vancouver day. Guild XP is per unit delivered and for the first guild win.");
        Number("Builder tokens",r.BuildTokens,n=>r.BuildTokens=n);Number("First win tokens",r.VictoryTokens,n=>r.VictoryTokens=n);Number("Later daily tokens",r.DailyTokens,n=>r.DailyTokens=n);Number("Guild XP / part",r.DeliveryXp,n=>r.DeliveryXp=n);Number("First win guild XP",r.VictoryXp,n=>r.VictoryXp=n);
        Note("The site follows the Frostlight calendar. Closing the event preserves earned trophies.");
        Simulate();
    }
}
