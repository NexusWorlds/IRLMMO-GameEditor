using System.Windows;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private const int UiEditorSection=10;
    private readonly CombatDesigner?[] uiWindows=new CombatDesigner?[11+SheetCatalog.Ids.Length];
    private static readonly string[] UiScreenNames=new[]{"Combat","Inventory","Character Sheet","Talents & Abilities","Quest Log","Crafting","NPC Dialogue & Vendors","Social, Friends & Party","Guild & Guild Bank","World Map HUD & Action Menu","Login, Account & Game Home","Choose & Customize Adventurer","Creature Gallery","Staff Console","Stats & Achievements","LFG & Wanted Board","Notifications & Banners","Game Windows","Dialogs · Accounts, Staff & Characters","Dialogs · Homes & Services","Dialogs · World & Items","Dialogs · Social & Trade","Dialogs · Combat & Groups","Housing Storage","Tavern Mercenaries","Auction House","Community Projects","Dungeon Stories & Rewards","Contextual Radial Menus"};
    private RadialMenuDesigner? radialDesigner;
    private int activeWindow;
    private FrameworkElement OpenUiEditor() => activeWindow==uiWindows.Length ? (radialDesigner??=new RadialMenuDesigner(this)).View : WindowDesigner(activeWindow).View;
    private CombatDesigner WindowDesigner(int index)=>uiWindows[index]??=new CombatDesigner(this,index);
    private void SwitchUi(int index)
    {
        // A shortcut into the same Progress document, undo history and export.
        bool dungeon=index==uiWindows.Length;
        if(dungeon)index=11+Array.IndexOf(SheetCatalog.Ids,"Progress");
        else if(index==uiWindows.Length+1)index=uiWindows.Length;
        if(dungeon)WindowDesigner(index).ShowDungeonLayouts();
        if(activeWindow==index)return;
        if(index<0 || index>uiWindows.Length)return;
        activeWindow=index;
        EditorHost.Content=OpenUiEditor();
    }
}
