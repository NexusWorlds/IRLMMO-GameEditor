using IRLMMO.GameEditor;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

internal partial class SceneCheck
{
    static void NpcOutfitCheck(string android)
    {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var source=new ContentSnapshot{SchemaVersion=1,Source="IRLMMO GameServer",Revision="test",AdditionalFields=new(){
            ["worldFieldVersion"]=JsonSerializer.SerializeToElement(3),["worldCreation"]=JsonSerializer.SerializeToElement(true)}};
        var original=new Npc{Id="fixture.outfit",Name="Winter outfitter"};
        MainWindow.StartWorldRecord(original,source);
        source.Npcs.Add(original);
        var working=ContentFiles.Copy(source);
        var npc=working.Npcs.Single();
        var atlas=AvatarLayer.Load(android);
        var pieces=AvatarLayer.Catalogue(atlas).Where(l=>l.CustomEquipment).ToArray();
        var chosen=pieces.Where(l=>!l.EarlierVersion).GroupBy(l=>l.Category).Select(g=>g.OrderBy(l=>l.Style).Last()).ToArray();
        Check(chosen.Length>0,"provide a project with imported equipment");
        var editor=new MainWindow();
        ((DispatcherTimer)typeof(MainWindow).GetField("draftTimer",flags)!.GetValue(editor)!).Stop();
        var dir=typeof(MainWindow).GetField("avatarDirectory",flags)!;
        dir.SetValue(editor,Path.Combine(android,"app","src","main","assets","avatar","layerlab"));
        var host=new Window{Left=-30000,Top=-30000,Width=985,Height=730,ShowInTaskbar=false,
            WindowStyle=WindowStyle.None,ShowActivated=false,Background=Brushes.White};
        host.Resources.MergedDictionaries.Add(editor.Resources);
        static IEnumerable<T> Find<T>(DependencyObject root){
            if(root is T match)yield return match;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                foreach(var hit in Find<T>(VisualTreeHelper.GetChild(root,i)))yield return hit;
        }
        static void Pump()=>Dispatcher.CurrentDispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
        void Open(){
            host.Content=typeof(MainWindow).GetMethod("AppearanceEditor",flags)!.Invoke(editor,[npc]);
            ((Grid)host.Content!).Background=new SolidColorBrush(Color.FromRgb(242,245,250));
            if(!host.IsVisible)host.Show();
            Pump();
        }
        ComboBox Picker(string label)=>Find<ComboBox>(host).Single(b=>AutomationProperties.GetName(b)==label);
        var temp=Directory.CreateTempSubdirectory("npc-outfit-");
        try{
            Open();
            var image=Find<Image>(host).Single(i=>i.MaxHeight==335);
            var tiles=Find<Button>(host).Where(b=>AutomationProperties.GetName(b).StartsWith("Equip ")).ToArray();
            Check(tiles.Length==pieces.Count(l=>!l.EarlierVersion),"custom quick picks exclude earlier versions");
            Check(tiles.All(t=>Find<Image>(t).Single().Source!=null),"custom thumbnails loaded");
            foreach(var older in pieces.Where(l=>l.EarlierVersion)){
                Picker(older.Label).SetCurrentValue(ComboBox.SelectedValueProperty,older.Style);
                Pump();
                Check(Appearance.StyleFields.Single(f=>f.Property==older.Property).Read(npc.Appearance)==older.Style,
                    "earlier version available by ID");
            }
            foreach(var piece in chosen){
                var old=image.Source;
                tiles.Single(b=>AutomationProperties.GetName(b)==$"Equip {piece.Name} · {piece.Label} {piece.Style}")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump();
                Check(Picker(piece.Label).SelectedValue is int n && n==piece.Style,"selected "+piece.DisplayName);
                Check(Appearance.StyleFields.Single(f=>f.Property==piece.Property).Read(npc.Appearance)==piece.Style,"bound "+piece.DisplayName);
                Check(image.Source!=null && image.Source!=old,"outfit redraw "+piece.DisplayName);
                Console.WriteLine(piece.Key+" = "+piece.Style+"   "+piece.Name);
            }
            foreach(var field in Appearance.StyleFields){
                var box=Picker(field.Label);
                Check(box.Items.Count==field.Count+(field.Optional?1:0)+pieces.Count(l=>l.Category==field.Category),"slot filtering "+field.Label);
                Check(!field.Supports(999) && !field.Supports(2000) && field.Supports(1000)==AvatarLayer.IsEquipment(field.Category),"bounds "+field.Label);
            }
            var file=Path.Combine(temp.FullName,"test.draft.json");
            ContentFiles.SaveDraft(file,source,working);
            working=ContentFiles.OpenDraft(file).Working;
            npc=working.Npcs.Single();
            Open();
            foreach(var piece in chosen)Check((int)Picker(piece.Label).SelectedValue==piece.Style,"reopen "+piece.DisplayName);
            Shot((FrameworkElement)host.Content,985,730,"npc-outfit.png");
            var changes=WorldReview.Build(source,working,[],[]);
            Check(changes.Single().Reason?.Contains("worldCustomEquipmentV1")==true,"custom publish gate");
            source.AdditionalFields!["worldCustomEquipmentV1"]=JsonSerializer.SerializeToElement(true);
            var edits=WorldReview.Combine(WorldReview.Build(source,working,[],[])).ToArray();
            Check(edits.Length==chosen.Length && chosen.All(l=>edits.Any(e=>e.Field=="appearance/"+l.Key && e.After.GetInt32()==l.Style)),"existing NPC style edits");
            Check(WorldReview.CheckPackInputs(edits,android,null).SetEquals(["avatar.irlpak"]),"existing NPC pack");
            var blank=ContentFiles.Copy(source);blank.Npcs.Clear();
            var create=WorldReview.Combine(WorldReview.Build(blank,working,[],[])).Single();
            Check(create.Field=="create" && WorldReview.CheckPackInputs([create],android,null).SetEquals(["avatar.irlpak"]),"created NPC pack");
            foreach(var piece in chosen){
                var field=Appearance.StyleFields.Single(f=>f.Property==piece.Property);
                var baseValue=field.Optional?-1:0;
                Picker(piece.Label).SetCurrentValue(ComboBox.SelectedValueProperty,baseValue);
                Pump();
                Check(field.Read(npc.Appearance)==baseValue,"restore base or none");
                Picker(piece.Label).SetCurrentValue(ComboBox.SelectedValueProperty,piece.Style);
                Pump();
                Check(field.Read(npc.Appearance)==piece.Style,"reselect by dropdown");
            }
            var missing=edits[0] with{After=JsonSerializer.SerializeToElement(1999)};
            if(!pieces.Any(l=>l.Style==1999 && missing.Field=="appearance/"+l.Key)){
                try{WorldReview.CheckPackInputs([missing],android,null);throw new Exception("Missing style accepted");}
                catch(InvalidDataException ex) when(ex.Message.Contains("Missing LayerLab style")){}
            }
            dir.SetValue(editor,null);
            Open();
            foreach(var piece in chosen)Check((int)Picker(piece.Label).SelectedValue==piece.Style,"unavailable style preserved");
            npc.Appearance.HairStyle=1000;
            ContentFiles.SaveDraft(file,source,working);
            try{ContentFiles.OpenDraft(file);throw new Exception("Custom hair accepted");}
            catch(InvalidDataException ex) when(ex.Message.Contains("unsupported Hair")){}
            Console.WriteLine("PASS NPC custom equipment, preview, draft, world create/update and missing artwork");
        }finally{host.Close();temp.Delete(true);}
    }
}
