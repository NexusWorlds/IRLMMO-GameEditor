using System.Windows;
using System.Windows.Controls;
namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private RecipePreview Book=>canvas.Preview.Book!;
        private bool syncingBook;
        private TextBox recipeSearch=null!;
        private WrapPanel RecipeTools(){
            canvas.Activate=PreviewAction;
            scenes.ItemsSource=RecipePreview.Views;scenes.SelectedIndex=0;
            scenes.SelectionChanged+=(_,_)=>{if(!syncingBook && scenes.SelectedIndex>=0)OpenBook(scenes.SelectedIndex);};
            recipeSearch=new TextBox{Width=190,Margin=new(4),Padding=new(4),ToolTip="Search recipes and ingredients in the offline example"};
            recipeSearch.TextChanged+=(_,_)=>{
                if(syncingBook || !ready)return;
                Book.Search=recipeSearch.Text;OpenBook(0);
            };
            return Row(Label("View"),scenes,Label("Search"),recipeSearch,Btn("Reset sample","Restore the anvil example.",()=>{
                canvas.Preview=canvas.Preview with{Book=new RecipePreview()};OpenBook(0);
            }),Options(["Text 100%","Text 115%","Text 130%"],0,"Font scale",i=>Sim(canvas.Preview with{FontScale=new[]{1,1.15,1.3}[i]})));
        }
        private void OpenBook(int page,bool keep=false){
            canvas.CancelGesture();canvas.Others.Clear();canvas.Selected=null;
            canvas.Preview=canvas.Preview with{State=RecipePreview.Views[page]};
            syncingBook=true;scenes.SelectedIndex=page;recipeSearch.Text=Book.Search;syncingBook=false;
            if(!keep)canvas.ResetScroll();
            Refresh(true);Status("Offline crafting preview · "+Book.Rows.Length+" matching recipes");
        }
        private void RecipeAction(string key){
            var b=Book;
            void Pick(string[] names,int active,Action<int> update){
                var menu=new ContextMenu{PlacementTarget=canvas,Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint};
                for(int i=0;i<names.Length;i++){
                    int ix=i;
                    var item=new MenuItem{Header=names[i],IsChecked=ix==active};
                    item.Click+=(_,_)=>{update(ix);OpenBook(0);};
                    menu.Items.Add(item);
                }
                menu.IsOpen=true;
            }
            if(key.StartsWith("craft.row.")){
                if(b.Rows.ElementAtOrDefault(RecipePreview.Index(key)) is not {} row)return;
                b.Selected=row;b.Choose(1);OpenBook(1,true);return;
            }
            if(key.StartsWith("craft.tab.")){b.Tab=RecipePreview.Index(key);OpenBook(0);return;}
            switch(key){
                case "craft.type":Pick(b.Types,b.Type,i=>b.Type=i);return;
                case "craft.tier":Pick(b.Tiers,b.Tier,i=>b.Tier=i);return;
                case "craft.class":Pick(b.Classes,b.Class,i=>b.Class=i);return;
                case "craft.source":Pick(b.Sources,b.Source,i=>b.Source=i);return;
                case "craft.find":recipeSearch.Focus();recipeSearch.SelectAll();return;
                case "craft.reset":b.Type=b.Tier=b.Tab=b.Class=0;b.Search="";OpenBook(0);return;
                case "craft.minus":b.Choose(b.Quantity-1);break;
                case "craft.plus":b.Choose(b.Quantity+1);break;
                case "craft.five":b.Choose(b.Quantity+5);break;
                case "craft.max":b.Choose(b.Limit);break;
                case "craft.exit":Status("Close the recipe book in game.");return;
                case "craft.back":OpenBook(0,true);return;
                case "craft.start":
                    Status(b.Limit>0?$"Offline preview · {b.Selected.Name} × {b.Quantity} · The station mini-game starts on Android.":"Missing materials");return;
            }
            Refresh(false);
        }
    }
}
