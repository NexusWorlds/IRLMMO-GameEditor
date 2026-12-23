using IRLMMO.GameEditor;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

internal partial class SceneCheck
{
    static void CheckFieldDelivery(MainWindow window)
    {
        const DeliveryKind server = DeliveryKind.Server, manual = DeliveryKind.Manual;
        var npc = new Npc { Id="one", Name="Merrick", Shop=[new ShopOffer { Id="offer", Price=100 }] };
        var quest = new Quest { Id="fetch", Objectives=[new ContentRule { Kind="collect", Amount=3 }] };
        var enemy = new Enemy { Id="raid", EncounterKey="angel" };
        var playerClass = new PlayerClass { Id="mage", Abilities=[new ClassAbility { Id="fire" }] };
        var data = new ContentSnapshot { Npcs=[npc], Quests=[quest], Enemies=[enemy], Classes=[playerClass] };
        RecordDelivery Review(ContentRecord record) => new(data,record,_=>false);
        var copy = (Npc)ContentFiles.CopyRecord(npc);
        var routes = Review(copy);
        Check(routes.For(copy,"Name").Kind == server && routes.For(copy,"Type").Kind == manual &&
            routes.For(copy.Appearance,"HairStyle").Kind == server && routes.For(copy.Shop[0],"Price").Kind == server,
            "Independent field destinations on one NPC");
        copy.Type = "Merchant";
        Check(Review(copy).For(copy,"Name").Blocked && Review(copy).For(copy,"Name").Steps.Contains("type"),
            "One integration edit redirects the whole record");
        copy.Type = null;
        copy.Shop.Add(new ShopOffer { Id="other" });
        Check(Review(copy).For(copy,"Name").Blocked, "Structural shop edits require integration");
        Check(Review(quest).For(quest.Objectives[0],"Amount").Kind == server, "Single quest objective");
        var multi = (Quest)ContentFiles.CopyRecord(quest);
        multi.Objectives.Add(new ContentRule());
        Check(Review(multi).For(multi.Objectives[0],"Amount").Kind == manual, "Multiple quest objectives");
        Check(Review(enemy).For(enemy,"Name").Kind == manual && Review(new Npc {Id="local"}).For(npc,"Name").Kind == manual,
            "Dedicated raids and new world records");
        var ability = playerClass.Abilities[0];
        Check(Review(ability).For(ability,"IconKey").Kind == server &&
            Review(ability).For(ability,"IconKey").Steps.Contains("client pack", StringComparison.Ordinal), "Asset key versus file");
        var flags = BindingFlags.Instance|BindingFlags.NonPublic;
        var source = typeof(MainWindow).GetField("baseline",flags)!;
        var old = source.GetValue(window);
        var working = typeof(MainWindow).GetField("working",flags)!;
        var oldWorking = working.GetValue(window);
        if (Environment.GetEnvironmentVariable("IRLMMO_TEST_SNAPSHOT") is { Length: > 0 } path)
        {
            data = ContentFiles.OpenSnapshot(path);
            npc = data.Npcs.First(n=>n.Id=="merrick_copperkeg");
            npc.AdditionalFields!.Remove("server"); // Exercise the local draft metadata controls.
        }
        source.SetValue(window,data);
        working.SetValue(window,data);
        copy = (Npc)ContentFiles.CopyRecord(npc);
        var tabs=(TabControl)typeof(MainWindow).GetMethod("NpcEditor",flags)!.Invoke(window,[copy])!;
        typeof(MainWindow).GetMethod("MarkRecord",flags)!.Invoke(window,[tabs,copy]);
        var content = new AdornerDecorator { Child=tabs };
        var host = new Window { Width=550, Height=660, ShowActivated=false, ShowInTaskbar=false,
            WindowStyle=WindowStyle.None, Left=-30000, Top=-30000, Content=content };
        host.Resources.MergedDictionaries.Add(window.Resources);
        static void WaitForLayout()
        {
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(350) };
            timer.Tick+=(_,_)=>frame.Continue=false;
            timer.Start();Dispatcher.PushFrame(frame);timer.Stop();
        }
        static IEnumerable<DependencyObject> Visuals(DependencyObject parent)
        {
            yield return parent;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
                foreach(var child in Visuals(VisualTreeHelper.GetChild(parent,i)))yield return child;
        }
        IEnumerable<FieldMarkers.Stripe> Stripes() => Visuals(content).OfType<FieldMarkers.Stripe>();
        try
        {
            host.Show();
            WaitForLayout();
            Shot(content,550,660,"field-delivery.png");
            var name=Stripes().Single(s=>s.AdornedElement is TextBox box && box.Text==copy.Name);
            Check(name.Route?.Kind == server && Stripes().Count(s=>s.Route?.Kind==manual)==2,"Profile markers");
            var type=(ComboBox)Stripes().First(s=>s.Route?.Kind==manual).AdornedElement;
            var original=type.SelectedValue;
            type.SetCurrentValue(ComboBox.SelectedValueProperty, "Merchant");
            WaitForLayout();
            Check(name.Route?.Blocked==true, "Live field change redirects peers");
            type.SetCurrentValue(ComboBox.SelectedValueProperty, original ?? "");
            copy.Type = npc.Type;
            ((TextBox)name.AdornedElement).SetCurrentValue(TextBox.TextProperty,copy.Name+" test");
            WaitForLayout();
            Check(name.Route?.Kind==server && !name.Route.Blocked,"Live field route restored");
            tabs.SelectedIndex=1;
            WaitForLayout();
            Check(Stripes().Count(s=>s.Route?.Kind==server)>=10,"Appearance keys");
            tabs.SelectedIndex=0;
            WaitForLayout();
            Check(Stripes().Count(s=>s.Route?.Kind==manual)==2,"No duplicate markers after tab switch");
            var vendor = (Npc)ContentFiles.CopyRecord(data.Npcs.First(n=>n.Shop.Count>0));
            var shop=(TabControl)typeof(MainWindow).GetMethod("NpcEditor",flags)!.Invoke(window,[vendor])!;
            typeof(MainWindow).GetMethod("MarkRecord",flags)!.Invoke(window,[shop,vendor]);
            shop.SelectedIndex=3;
            content.Child=shop;
            WaitForLayout();
            Shot(content,550,660,"field-shop.png");
            Check(Stripes().Count(s=>s.AdornedElement is DataGridCell && s.Route?.Kind==server)>=5,"Shop grid cells");
            var unbound=new StackPanel();
            unbound.Children.Add(new TextBox{Text="Title"});
            unbound.Children.Add(new Slider());
            unbound.Children.Add(new ComboBox{ItemsSource=new[]{"Button"}});
            FieldMarkers.Mark(unbound,FieldDelivery.Layout);
            content.Child=unbound;
            WaitForLayout();
            Check(Stripes().Count(s=>s.Route?.Kind==DeliveryKind.Packs)==3,"Unbound pack controls");
            Check(Stripes().All(s=>s.AdornedElement is FrameworkElement control &&
                System.Windows.Automation.AutomationProperties.GetHelpText(control).Contains("Prepare content")),
                "Delivery instructions for accessible controls");
        }
        finally { host.Close(); source.SetValue(window,old); working.SetValue(window,oldWorking); }
        Console.WriteLine("PASS field delivery and live WPF markers");
    }
}
