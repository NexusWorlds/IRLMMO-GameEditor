using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IRLMMO;
using IRLMMO.GameEditor;

internal partial class SceneCheck {
    static void VerifyWebsiteTheme(string output){
        Directory.CreateDirectory(output);
        var window=new MainWindow();
        var root=(Grid)window.Content;
        var host=(ContentControl)window.FindName("EditorHost");
        Shot(root,1380,870,Path.Combine(output,"workspace.png"));
        var editor=new StackPanel{Margin=new Thickness(24)};
        host.Content=editor;
        var name=new TextBox{Text="Preview character",Margin=new Thickness(0,6,0,10)};
        var menu=new ComboBox{ItemsSource=new[]{"Party","Friends","Guild"},SelectedIndex=0};
        var search=new ComboBox{ItemsSource=new[]{"Settings","Social"},IsEditable=true,Text="Social",Margin=new Thickness(0,8,0,8)};
        editor.Children.Add(new TextBlock{Text="Name",Style=(Style)window.FindResource("Label")});
        editor.Children.Add(name);
        editor.Children.Add(menu);
        editor.Children.Add(search);
        var grid=new DataGrid{ItemsSource=new[]{new{Id=1,Name="Party"},new{Id=2,Name="Friends"}},IsReadOnly=true};
        editor.Children.Add(grid);
        Shot(root,1380,870,Path.Combine(output,"editor.png"));
        Check(root.Background is LinearGradientBrush && name.Background is LinearGradientBrush && menu.Background is LinearGradientBrush,"editor theme missing");
        Check(menu.SelectedIndex==0 && search.Template.FindName("PART_EditableTextBox",search) is TextBox,"editable dropdown lost");
        Check(WebsiteTheme.Rim(Color.FromRgb(80,113,139)).Color.ToString()=="#FFC9A360","gold edge");
        foreach(var id in SheetCatalog.Ids) {
            var file=Path.Combine(AppContext.BaseDirectory,id+".editor.json");
            var document=CombatLayout.Open(file);
            Check(document.Nodes.Count>0,"empty "+id);
        }
        foreach(var (doc,scene) in new[]{("Finder","Wanted Board"),("Progress","Character progress"),("Progress","Achievements"),("Housing","Fine placement"),("AuctionHouse","Auction browse")}){
            var layout=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,doc+".editor.json"));
            var preview=new CombatCanvas{Clean=true,Roots=layout.Nodes,Art=layout.Decode(),Preview=new(State:scene,Width:412,Height:892)};
            preview.Compose();
            Check(preview.VisibleParts.Any(v=>v.Part.When==scene),"blank "+scene);
            Shot(preview,412,892,Path.Combine(output,scene+".png"));
        }
        Console.WriteLine("Website theme, native fields and shared previews passed.");
    }
}
