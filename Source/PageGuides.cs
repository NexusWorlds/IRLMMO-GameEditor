using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    public static readonly DependencyProperty DeliveryColorsProperty = DependencyProperty.RegisterAttached(
        "DeliveryColors", typeof(Brush[]), typeof(MainWindow), new PropertyMetadata(null));
    public static Brush[]? GetDeliveryColors(DependencyObject row) => (Brush[]?)row.GetValue(DeliveryColorsProperty);
    public static void SetDeliveryColors(DependencyObject row, Brush[] colors) => row.SetValue(DeliveryColorsProperty, colors);

    const string Server = "Server", Packs = "Packs", Manual = "Manual";
    sealed record PageGuide(string Start,string Verify,string Release,params string[] Routes);
    static readonly Dictionary<int,PageGuide> Guides=new()
    {
        [17]=new("Select a design and place a copy in the starter cottage. Drag pieces, test four directions and compare scale against the originals.",
            "Save the separate furniture draft to retain the catalogue and room samples. Overlays show blocked and overlapping footprints.",
            "Stage client art for permanent pack review and export definitions separately for the server. Neither action publishes.", Packs, Server),
        [16]=new("Choose a holiday template and set an optional Vancouver window.",
            "Review the outdoor art and link catalogue or server IDs. Save the seasonal draft separately.",
            "Export a seasonal ZIP for the server. Live activation requires seasonal support in the admin portal.", Server, Manual),
        [9]=new("Filter settings by name and read the unit and allowed range before changing the value.",
            "Save the record and use Review changes to compare the old and new values. Check how the change affects existing characters.",
            "Direct to server for supported XP, gold and level-band values. Use Release overview to identify settings that require integration.", Server, Manual),
        [12]=new("Start here to find missing references or unused artwork. Check that the editor is using the intended Android project and world snapshot.",
            "Open the linked record and check every use before removing anything. An unused asset may belong to an unpublished dungeon.",
            "Fix the source record or artwork, save it and refresh the audit. The audit itself never publishes content."),
        [11]=new("Choose an asset type and narrow the list by name or usage. Select a result to see its key and preview.",
            "Check scale, transparency and the records that refer to the key. A thumbnail alone does not register a new item or creature.",
            "Project artwork can travel in a client pack. New catalogue entries and their gameplay rules also need the server export shown in Release Centre.", Packs),
        [15]=new("Open Release overview for separate lists of direct server changes, client packs and manual work. Dungeons use their own Send to Test route.",
            "Check both app versions in Build setup. Keep every layout you want to retain in the project or include its saved export again. Each publication replaces the previous content selection.",
            "Generate release writes the Feed folder locally. Transfer & verify accepts a separate pack code. Verify downloads before publishing related world references.", Server, Packs, Manual),
        [7]=new("Select the class and inspect its abilities and talent tree before editing shared values.",
            "Check unlock levels, prerequisites, costs, cooldown units and tooltips. Review every class that uses a shared ability.",
            "Direct to server for supported class, ability and talent fields. Use client packs for artwork and layouts. New mechanics need code.", Server, Packs, Manual),
        [1]=new("Choose the item type, search by part of the name and select the item. Keep its ID stable when changing an existing item.",
            "Check equipment slot, class, level, icon, stack size and binding. Check vendors, recipes and quest rewards that reference this item.",
            "R4 creates materials, quest items and equipment. Choose an icon from inventory.irlpak, including unused art. Set stats, then link a shop, quest reward or enemy drop and select them together in Publish world.", Server, Packs, Manual),
        [8]=new("Choose the profession, then set the output item, quantity and required ingredients.",
            "Check that all items exist, the ingredients are obtainable and the recipe unlocks at the intended profession level.",
            "Direct to server for supported recipe values. Test ingredient costs, tools and a full bag. New recipes need integration.", Server, Manual),
        [5]=new("Choose the enemy, check its level range and select the intended difficulty. Inspect whether the underlying profile is shared.",
            "Preview several levels. Review ability timing, combat phases and loot separately. Check other enemies using the same profile.",
            "R4 creates enemies with existing archetypes, movement, stats and loot. Browse all enemies.irlpak art. Enable world spawning to add them to the pool. Custom raid logic uses Individual exports.", Server, Packs, Manual),
        [0]=new("Select an NPC and check its role. Use its dialogue, shop and quest links to open related records.",
            "Preview greeting text, choices, conditions and return paths. Confirm every referenced item and quest exists.",
            "R4 creates world NPCs with avatar.irlpak layers, shops and quest links. Use Shop to add a listing or clear Listed to retire one. Set quest contacts on the quest. Send dungeon-only actors with their map.", Server, Packs),
        [2]=new("Set a quest giver, objectives and a turn-in destination. Use the linked record pickers to select actual targets.",
            "Check prerequisites, repeat rules, rewards and all required objects. Play through acceptance, completion and turn-in.",
            "R4 creates quests and changes objectives, conditions and rewards on editor-created quests. Save any new NPC, item or enemy first and include all linked records in Publish world. Built-in quests retain their authored structure. Send dungeon missions with their map.", Server, Manual),
        [14]=new("Choose the category, scope and progress condition. Reuse the original ID when editing an existing achievement.",
            "Check prerequisite chains and reward items. Test that repeating the triggering action cannot award the same reward twice.",
            "Direct to server through Publish world. Select the complete achievement catalogue explicitly and verify unlocks and reward mail.", Server),
        [3]=new("Choose a story popup, review its trigger and edit the text and replies.",
            "Verify that conditions can be met, each reply has a destination and a player can leave the conversation.",
            "Direct to server for published lines and choice labels. New branches need integration. Visual layout changes go into client packs.", Server, Packs, Manual),
        [4]=new("Follow the links between NPCs, quests and story popups. Open the source record to change what happens in game.",
            "Follow each branch to a reachable ending and check missing references in Content Audit.",
            "Save a draft to preserve planning notes and graph positions. Only changes made to actual game records need to be exported."),
        [10]=new("Choose a screen and preview size. Select a control to edit it, then use Preview to try the player interaction.",
            "Check compact and wide layouts. Keep the existing control IDs and bindings. New actions need client support.",
            "Save the layout to a JSON file. Look for it under Prepare content in this session or use Add UI exports. Check which platforms are listed.", Packs),
        [6]=new("Open the existing dungeon to revise it. Use a separate ID for a new dungeon. Select a placement tool and edit its settings in the inspector.",
            "Validate the map and playtest entrances, exits, gates, objectives and rewards. Save a draft before replacing a shared test revision.",
            "Use Send to Test with your dungeon key. A changed upload ends current runs and returns the dungeon to Test. Verify the revision in game before publishing.", Server),
        [13]=new("Choose a course and frame, then adjust the text, timing and highlighted control.",
            "Play the complete sequence. Check the target at different sizes and explain when and why a player should use the action.",
            "Choose Export Android to save Tutorials.json. Check Prepare content for that export. Course drafts stay in the editor.", Packs)
    };
    void InstallPageGuides()
    {
        foreach(var row in Navigation.Items.OfType<ListBoxItem>()){
            if(SectionId(row) is {} section && Guides.TryGetValue(section,out var guide))
            {
                SetDeliveryColors(row, guide.Routes.Select(route => (Brush)FindResource("Route" + route)).ToArray());
                var destinations = guide.Routes.Length == 0 ? "Editor only" : string.Join("  /  ", guide.Routes);
                ExplainRelease(row, row.Content.ToString()!, destinations + "\n" + guide.Release + "\n\n" + guide.Start);
            }
        }
        ExplainRelease(GuideToggle,"Page guide","Show the steps, checks and delivery method for the current editor. Close the guide to recover workspace.");
    }
    void UpdatePageGuide(int section)
    {
        GuideToggle.IsChecked=false;
        if(!Guides.TryGetValue(section,out var guide))return;
        GuideText.Children.Clear();
        foreach(var (name,description) in new[]{("Start",guide.Start),("Check",guide.Verify),("Save and release",guide.Release)}){
            var line=new TextBlock{Foreground = WebsiteTheme.Solid(0xE4EDF7),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,3)};
            line.Inlines.Add(new System.Windows.Documents.Run(name+"    "){Foreground = WebsiteTheme.Solid(0x94E9D9),FontWeight=FontWeights.Bold});
            line.Inlines.Add(description);
            GuideText.Children.Add(line);
        }
    }
}
