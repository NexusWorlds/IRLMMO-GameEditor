using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.Authoring;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    static void CheckShopEditors(string file,string output){
        Directory.CreateDirectory(output);
        var draft=ContentFiles.OpenDraft(file);
        var maps=draft.Dungeons!;
        var world=draft.Working;
        var state=maps.Workspace!;
        var original=WorkspaceState.Hash(world);
        var defaults=ShopRules.Defaults();
        Check(defaults.Length==26&&defaults.All(o=>o.CurrencyType==ShopRules.Tokens)&&defaults.Sum(o=>o.Price)==2880,"Original token economy");
        var editor=new MainWindow();
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var type=typeof(MainWindow);
        type.GetField("working",flags)!.SetValue(editor,world);
        type.GetField("baseline",flags)!.SetValue(editor,draft.Baseline);
        type.GetField("dungeonProject",flags)!.SetValue(editor,maps);
        static IEnumerable<FrameworkElement> Controls(DependencyObject node){
            if(node is FrameworkElement e)yield return e;
            foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
                foreach(var control in Controls(child))yield return control;
        }

        foreach(var (id,count) in new[]{(ShopRules.Merry,17),(ShopRules.Holly,7),(ShopRules.Pipkin,2)}){
            var stored=world.Npcs.Single(n=>n.Id==id);
            var card=(Npc)MarketEditor.ForEditing(stored,state);
            Check(card.Shop.Count==count&&MarketEditor.Matches(stored,card,state),"Stock for "+id);
            var shop=(FrameworkElement)type.GetMethod("ShopEditor",flags)!.Invoke(editor,[card])!;
            Shot(shop,865,655,Path.Combine(output,card.Name+".png"));
            var grid=Controls(shop).OfType<DataGrid>().Single();
            var tender=(DataGridComboBoxColumn)grid.Columns.Single(x=>x.Header.ToString()=="Currency");
            Check(!tender.IsReadOnly && tender.ItemsSource.Cast<object>().Count()==2,"Currency choices");
            if(id==ShopRules.Merry){
                var row=card.Shop.First();
                var box=(ComboBox)tender.GetCellContent(row);
                box.SelectedValue=ShopRules.Gold;
                box.GetBindingExpression(ComboBox.SelectedValueProperty)?.UpdateSource();
                Check(row.Tender==ShopRules.Gold,"Gold selection");
                row.Price=7;row.Quantity=2;row.MaximumPurchase=3;
                card.Shop[1].Enabled=false;
            }
            MarketEditor.Save(state,world,card,stored);
            Console.WriteLine("PASS "+card.Name+" "+count+" offers");
        }
        Check(original==WorkspaceState.Hash(world),"World unchanged");
        var saved=Path.Combine(output,"Test.draft.json");
        ContentFiles.SaveDraft(saved,draft.Baseline,world,dungeons:maps);
        var reopened=ContentFiles.OpenDraft(saved);
        var reload=SeasonalQuests.Current(reopened.Dungeons!.Workspace!)!;
        var archive=Path.Combine(output,"Settings.zip");
        reload.Export(archive);
        var buffer=File.ReadAllBytes(archive);
        var status=new SeasonStatus(reload.Id,true,Convert.ToHexStringLower(SHA256.HashData(buffer)),reload.Enabled,reload.StaffOnly,
            reload.Project?.Key,reload.Project?.Edition,reload.Title,0,0,0,0,DateTimeOffset.UtcNow);
        var decoded=SeasonSync.Decode(buffer,status);

        var rows=decoded.MarketOffers!;
        Check(rows.SequenceEqual(MarketEditor.Offers(state)),"Readback");
        var first=rows.First(r=>r.Vendor==ShopRules.Merry);
        Check(first is {CurrencyType:ShopRules.Gold,Price:7,Quantity:2,MaximumPurchase:3}&&!rows.Where(r=>r.Vendor==ShopRules.Merry).Skip(1).First().Enabled,"Mixed price and listing");
        void Reject(params MarketListing[] bad){
            try{ShopRules.Validate(bad);}catch(InvalidDataException){return;}
            throw new Exception("Invalid market accepted");
        }
        Reject(first,first);Reject(first with{CurrencyType="unknown"});Reject(first with{ItemId="festival_gift_crystal"});
        var npc=world.Npcs.First(n=>!ShopRules.GoldOnly(n.Id)&&n.Shop.Count>0&&!ShopRules.Seasonal(n.Id));
        Check(npc.Shop[0].Tender==ShopRules.Gold,"Gold default");
        var before=ContentFiles.Copy(world);
        npc.Shop[0].Tender=ShopRules.Tokens;
        var edits=WorldReview.Build(before,world,[],[]);
        Check(System.Text.Json.JsonSerializer.Serialize(edits).Contains("currencyType"),"World currency edit");
        Console.WriteLine("PASS draft, seasonal export, readback, ordinary shop edit and invalid settings");
    }
}
