using IRLMMO.GameEditor;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal partial class SceneCheck
{
    // Run against a local saved enemy variation with material colours and an effect.
    // Only the in-memory draft changes. Do not save or rewrite the project catalogue.
    static void EnemyVariationCheck(string android,string key)
    {
        var graph=new ContentAudit(new ContentSnapshot(),new DungeonProject(),null,null,android,null,[],new HashSet<string>());
        var row=graph.Visual(key)??throw new Exception("Variation is missing from the avatar picker: "+key);
        var visual=(AuditVisual)row.Value;
        Check(visual.ActorKind=="wild_creature" && visual.VariantOf!=null && row.Picture!=null,"custom enemy thumbnail");
        var original=(AuditVisual)graph.Visual(visual.VariantOf!)!.Value;
        static byte[] Pixels(BitmapSource source){
            var image=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
            var bytes=new byte[image.PixelWidth*image.PixelHeight*4];
            image.CopyPixels(bytes,image.PixelWidth*4,0);return bytes;
        }
        var normal=Pixels(original.Preview()!);
        var dyed=Pixels(visual.Preview()!);
        Check(!normal.SequenceEqual(dyed),"variation palette differs from the template");
        static IEnumerable<T> Find<T>(DependencyObject node){
            if(node is T match)yield return match;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                foreach(var child in Find<T>(VisualTreeHelper.GetChild(node,i)))yield return child;
        }
        static void Pump(){
            var loop=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(180)};
            timer.Tick+=(_,_)=>loop.Continue=false;
            timer.Start();Dispatcher.PushFrame(loop);timer.Stop();
        }
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var editor=new MainWindow();
        ((DispatcherTimer)typeof(MainWindow).GetField("draftTimer",flags)!.GetValue(editor)!).Stop();
        typeof(MainWindow).GetField("androidDirectory",flags)!.SetValue(editor,android);
        var host=new Window{Left=-30000,Top=-30000,Width=780,Height=680,ShowInTaskbar=false,
            WindowStyle=WindowStyle.None,ShowActivated=false,Background=Brushes.White};
        host.Resources.MergedDictionaries.Add(editor.Resources);
        var enemy=new Enemy{Id="variation_check",Name="New enemy"};
        FrameworkElement Page()=> (FrameworkElement)typeof(MainWindow).GetMethod("EnemyAppearanceEditor",flags)!.Invoke(editor,[enemy])!;
        ComboBox Choices()=>Find<ComboBox>(host).Single(b=>b.SelectedValuePath=="Key");
        WorkshopActor Actor()=>Find<WorkshopActor>(host).Single();
        void Verify(WorkshopActor actor){
            Check(actor.Ink!=null && actor.Frames!=null && actor.Time>0,"animated effect for "+key);
            Check(actor.Scale==visual.SizePercent*.01 && Pixels(actor.Frames!.At(0)).SequenceEqual(dyed),"preview renders the saved palette exactly once");
        }
        try{
            host.Content=Page();host.Show();Pump();
            Choices().SelectedValue=key;Pump();
            Check(enemy.VisualAssetKey==key,"key assigned from Saved variations: "+enemy.VisualAssetKey);
            Verify(Actor());
            var pose=Find<ComboBox>(host).Single(b=>b.Items.Contains("attack"));
            pose.SelectedItem="attack";Pump();
            Check(Actor().Ink!=null && Actor().Time>0 && enemy.VisualAssetKey==key,"attack keeps active effects");
            enemy=JsonSerializer.Deserialize<Enemy>(JsonSerializer.Serialize(enemy,WorldReview.Json),WorldReview.Json)!;
            host.Content=Page();Pump();
            Check((string?)Choices().SelectedValue==key && enemy.VisualAssetKey==key,"reopened draft preserves variation");
            Verify(Actor());
            Shot((FrameworkElement)host.Content,780,680,"enemy-appearance.png");
            var expander=Find<Expander>(host).Single();
            expander.IsExpanded=true;Pump();
            var selector=Find<ComboBox>(host).Single(b=>b.IsEditable);
            selector.SelectedItem=visual.VariantOf;Pump();
            Check(enemy.VisualAssetKey==visual.VariantOf,"base key after switch "+enemy.VisualAssetKey+" selector "+selector.Text);
            Check(Choices().SelectedIndex<0,"custom entry still selected "+Choices().SelectedValue);
            Check(Actor().Ink==null,"effect still active on base");
            Check(Pixels(Actor().Frames!.At(0)).SequenceEqual(normal),"base art restores without stale variation");
            selector.SetCurrentValue(ComboBox.TextProperty,key);
            selector.GetBindingExpression(ComboBox.TextProperty)!.UpdateSource();Pump();
            Verify(Actor());
            var browser=new LibraryView("Choose avatar",graph.Rows.Values.Where(r=>r.Value is AuditVisual{ActorKind:"wild_creature"}),
                _=>{},null,true,"All",row.Category,row);
            host.Width=1090;host.Height=710;host.Content=browser;Pump();
            browser.Query.Text=key.Split('.').Last();Pump();
            Check(browser.Current==row,"search by variation ID");
            Verify(browser.AnimatedPreview);
            Shot(browser,1090,710,"enemy-picker.png");
            Console.WriteLine("PASS saved variation, animation, pose switch, draft round trip, base reset, key selection and browser: "+key);
        }finally{host.Close();}
    }
}
