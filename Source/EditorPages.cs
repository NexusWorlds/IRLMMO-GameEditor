using IRLMMO.Authoring;
using System.Collections;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private readonly Dictionary<string, string> selectedOffers = new(StringComparer.Ordinal);

    private TabControl NpcEditor(Npc npc)
    {
        var profile = new StackPanel { DataContext = npc };
        profile.Children.Add(Field("Name", nameof(npc.Name)));
        if(WorldReview.CanCreate(baseline) && baseline.Npcs.All(n=>n.Id!=npc.Id))
        {
            profile.Children.Add(Hint("Publish world places this NPC in generated world cells. Choose avatar layers, add gold offers under Shop and set quest contacts on the quest. Dungeon-only actors travel with their map."));
            profile.Children.Add(Field("Role",nameof(Npc.Role)));
        }
        else profile.Children.Add(ValueLookup("Role", nameof(npc.Role), "npc.role", working.Npcs.Select(row => row.Role), true));
        profile.Children.Add(DialogueField("Greeting", nameof(Npc.Greeting), multiline: true));
        if (npc.HasSetting("canTalk") && npc.Type == null)
        {
            profile.Children.Add(Hint("NPC type · " + (npc.CatalogueType.Length > 0 ? npc.CatalogueType : "General") +
                (string.IsNullOrWhiteSpace(npc.MentorKind) ? "" : "    ·    " + npc.MentorKind) +
                "\nThe editor identifies the type from the role, shop and quests. A class or profession unlock quest determines mentor status."));
        }
        else
        {
            profile.Children.Add(Labeled("NPC type", ChoiceList(["Merchant", "Mentor", "Quest giver", "Guard", "Villager", "Bartender"], nameof(Npc.Type))));
            profile.Children.Add(Labeled("Mentor type", ChoiceList(["Class mentor", "Profession mentor", "Other mentor"], nameof(Npc.MentorKind))));
        }
        profile.Children.Add(Field("Description", nameof(npc.Description), multiline: true));
        var enabled = new CheckBox { Content = "Enabled", Margin = new Thickness(0, 12, 0, 0) };
        enabled.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, nameof(npc.Enabled));
        profile.Children.Add(enabled);
        NpcSettings(profile,npc);

        return Tabs(("Profile", Page(profile)), ("Appearance", AppearanceEditor(npc)),
            ("Placement", PlacementEditor(npc)), ("Shop", ShopEditor(npc)), ("Quests", NpcQuestEditor(npc)), ("Local speech", LocalSpeechEditor(npc)), ("Services", ArenaServicePanel(npc)));
    }

    private FrameworkElement AppearanceEditor(Npc npc)
    {
        var usesSprite = npc.Appearance.AdditionalFields?.TryGetValue("renderer", out var renderer) == true && renderer.ToString() == "sprite";
        var fields = new StackPanel { DataContext = npc.Appearance, IsEnabled = !usesSprite };
        var custom = new Expander { Header = "Custom equipment", IsExpanded = true, Visibility = Visibility.Collapsed,
            Margin = new Thickness(0,0,0,8) };
        fields.Children.Add(custom);
        var selectors = new Dictionary<AppearanceField,ComboBox>();
        foreach (var field in Appearance.StyleFields)
        {
            var selector = new ComboBox
            {
                SelectedValuePath = nameof(StyleOption.Index), DisplayMemberPath = nameof(StyleOption.Name),
                MaxDropDownHeight = 380
            };
            selectors.Add(field, selector);
            fields.Children.Add(AppearancePicker(field.Label, selector));
        }

        foreach (var tint in Appearance.TintFields)
        {
            var selector = new ComboBox { ItemsSource = tint.Colors, IsEditable = true, IsTextSearchEnabled = false };
            selector.SetBinding(ComboBox.TextProperty, Edit(tint.Property));
            fields.Children.Add(AppearancePicker(tint.Label, selector));
        }

        var stage = new Grid { MinHeight = 260, ClipToBounds = true, Background = WebsiteTheme.Card };
        var image = new Image { Margin = new Thickness(16), Stretch = Stretch.Uniform, MaxHeight = 335 };
        var message = Hint("");
        message.HorizontalAlignment = HorizontalAlignment.Center;
        message.VerticalAlignment = VerticalAlignment.Center;
        message.TextAlignment = TextAlignment.Center;
        message.Margin = new Thickness(18);
        stage.Children.Add(image);
        stage.Children.Add(message);

        AvatarPreview? catalogue = null;
        var preview = new StackPanel { Margin = new Thickness(22, 0, 0, 0) };
        preview.Children.Add(Label("LayerLab outfit preview"));
        preview.Children.Add(stage);
        if(!usesSprite)AddNpcEffect(preview,npc,image);
        preview.Children.Add(Hint("Static setup pose from your Android project's local assets."));
        preview.Children.Add(Button("Locate Android project…", () =>
        {
            var picker = new OpenFolderDialog { Title = "Select the IRLMMO.Android project folder" };
            if (picker.ShowDialog(this) != true)
                return;
            if (!SetAndroidDirectory(picker.FolderName))
                MessageBox.Show(this, "No LayerLab atlas was found in that folder.", "LayerLab preview");
            AvatarPreview.Invalidate();
            RefreshOutfit();
        }));

        void RefreshOutfit()
        {
            AvatarPreview? current = null;
            if (!usesSprite && avatarDirectory != null)
            {
                try { current = AvatarPreview.Load(avatarDirectory); }
                catch (Exception error) when (error is IOException or InvalidOperationException or NotSupportedException or FormatException or ArgumentException or System.Text.Json.JsonException)
                {
                    // Keep the numbered choices usable. RefreshPreview reports the atlas error.
                }
            }
            if (selectors.Values.First().ItemsSource == null || current != catalogue)
            {
                catalogue = current;
                PopulateNpcEquipment(npc.Appearance, selectors, custom, catalogue);
            }
            RefreshPreview();
        }

        void RefreshPreview()
        {
            if (avatarDirectory is null)
            {
                image.Source = null;
                message.Text = "Locate your Android project to load LayerLab.";
                message.Visibility = Visibility.Visible;
                return;
            }

            if (usesSprite)
            {
                image.Source = null;
                message.Text = "This NPC uses a dedicated sprite. The LayerLab preview applies to LayerLab NPCs.";
                message.Visibility = Visibility.Visible;
                return;
            }

            try
            {
                image.Source = AvatarPreview.Load(avatarDirectory).Render(npc.Appearance);
                message.Visibility = Visibility.Collapsed;
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or NotSupportedException or FormatException or ArgumentException or System.Text.Json.JsonException)
            {
                image.Source = null;
                message.Text = error.Message;
                message.Visibility = Visibility.Visible;
            }
        }

        fields.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, _) => RefreshPreview()));
        preview.Loaded += (_, _) => RefreshOutfit();
        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        layout.Margin = new Thickness(18, 10, 18, 18);
        layout.Children.Add(new ScrollViewer { Content = fields, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        preview.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(preview, 1);
        layout.Children.Add(preview);
        return layout;
    }

    private FrameworkElement AppearancePicker(string label, ComboBox selector)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        System.Windows.Automation.AutomationProperties.SetName(selector, label);
        Grid.SetColumn(selector, 1);
        row.Children.Add(selector);
        AddArrow("‹", "Previous", -1, 0);
        AddArrow("›", "Next", 1, 2);
        return Labeled(label, row);

        void AddArrow(string glyph, string direction, int step, int column)
        {
            var name = $"{direction} {label.ToLowerInvariant()} option";
            var arrow = new System.Windows.Controls.Primitives.RepeatButton
            {
                Content = glyph,
                ToolTip = name,
                Width = 24,
                Padding = new Thickness(0),
                Margin = column == 0 ? new Thickness(0, 0, 3, 0) : new Thickness(3, 0, 0, 0),
                FontSize = 17,
                Delay = 350,
                Interval = 115
            };
            System.Windows.Automation.AutomationProperties.SetName(arrow, name);
            arrow.Click += (_, _) =>
            {
                var count = selector.Items.Count;
                if (count == 0)
                    return;

                var current = selector.SelectedIndex;
                var next = current < 0 ? (step > 0 ? 0 : count - 1) : (current + step + count) % count;
                selector.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedIndexProperty, next);
            };
            Grid.SetColumn(arrow, column);
            row.Children.Add(arrow);
        }
    }

    private static string DialogueSpeaker(DialogueScript script, DialogueNode line, string? speaker) =>
        !string.IsNullOrWhiteSpace(line.Speaker) ? line.Speaker : speaker ??
            (script is StoryDialogue { IsNpcChapter: false } ? "Narrator" : script.Name);

    private void PreviewDialogue(DialogueScript script, DialogueNode? selected, string? speaker,
        Func<DialogueChoice, bool>? onReply = null)
    {
        var entry = script.Dialogue.FirstOrDefault(node => node.Id == script.EntryDialogueId);
        var node = selected ?? entry;
        if (node is null)
        {
            Status.Text = "Add a dialogue node to preview the conversation.";
            return;
        }

        var panel = new StackPanel { Margin = new Thickness(20) };
        var window = new Window
        {
            Title = $"Conversation preview · {script.Name}", Owner = EditorDialogOwner, Width = 530, Height = 410,
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        Render(node);
        window.ShowDialog();

        void Render(DialogueNode current)
        {
            panel.Children.Clear();
            panel.Children.Add(Hint(DialogueVariablePreview.Example));
            panel.Children.Add(Label(DialogueVariablePreview.Render(DialogueSpeaker(script, current, speaker))));
            panel.Children.Add(new TextBlock { Text = DialogueVariablePreview.Render(current.Text), TextWrapping = TextWrapping.Wrap, FontSize = 17, Margin = new Thickness(0, 5, 0, 14) });
            foreach (var choice in current.Choices)
            {
                var caption = string.IsNullOrWhiteSpace(DialogueConditions.Describe(choice))
                    ? choice.Label : $"{choice.Label}  ·  {DialogueConditions.Describe(choice)}";
                panel.Children.Add(Button(DialogueVariablePreview.Render(caption), () =>
                {
                    if (onReply?.Invoke(choice) == true)
                    {
                        window.Close();
                        return;
                    }
                    var next = script.Dialogue.FirstOrDefault(candidate => candidate.Id == choice.NextNodeId);
                    if (next is not null)
                        Render(next);
                    else if (choice.Action == "close")
                        window.Close();
                    else
                        panel.Children.Add(Hint(choice.NextNodeId.Length > 0
                            ? $"Missing dialogue node · {choice.NextNodeId}"
                            : $"Action · {choice.Action} {choice.QuestId}".TrimEnd()));
                }));
            }
            if (current.Choices.Any(c => !string.IsNullOrWhiteSpace(DialogueConditions.Describe(c))))
                panel.Children.Add(Hint("Conditions are shown on replies for review."));
            panel.Children.Add(Button("Restart at entry", () => Render(entry ?? current)));
        }
    }

    private FrameworkElement ShopEditor(Npc npc)
    {
        var seasonal=ShopRules.Seasonal(npc.Id);
        var currencies=new Dictionary<string,string>{{ShopRules.Gold,"Gold"}};
        if(!ShopRules.GoldOnly(npc.Id))currencies.Add(ShopRules.Tokens,"Frostlight Tokens");
        var tender=PickColumn("Currency",nameof(ShopOffer.Tender),currencies.ToArray(),"Key","Value",3);
        tender.MinWidth=150;
        tender.IsReadOnly=ShopRules.GoldOnly(npc.Id);
        var offers = Table(npc.Shop,
            PickColumn("Item", nameof(ShopOffer.ItemId), working.Items, nameof(Item.Id), nameof(Item.Name), 4),
            tender, TextColumn("Price", nameof(ShopOffer.Price), 2),
            TextColumn("Quantity", nameof(ShopOffer.Quantity), 1),
            TextColumn("Max purchase", nameof(ShopOffer.MaximumPurchase), 2),
            new DataGridCheckBoxColumn { Header = "Listed", Binding = Edit(nameof(ShopOffer.Enabled)), Width = 63 });
        if (selectedOffers.TryGetValue(npc.Id, out var previousOffer))
            offers.SelectedItem = npc.Shop.FirstOrDefault(offer => offer.Id == previousOffer);
        offers.SelectionChanged += (_, _) =>
        {
            if (offers.SelectedItem is ShopOffer offer)
                selectedOffers[npc.Id] = offer.Id;
        };

        var panel = new StackPanel();
        if(seasonal)panel.Children.Add(Hint("Frostlight Market   /   Save this NPC and sync seasonal settings. Price is per pack. Max purchase limits packs per order. Uncheck Listed to hide an offer."));
        else if(ShopRules.GoldOnly(npc.Id))panel.Children.Add(Hint("This village service uses its dedicated Gold checkout."));
        else panel.Children.Add(Hint("Save this NPC and publish world changes. Frostlight Token offers are available during the public festival."));
        panel.Children.Add(offers);
        panel.Children.Add(Buttons(Button("+ Offer", () =>
        {
            if (ChooseRecord("Choose item to sell", working.Items) is not Item item)
                return;
            var existing = npc.Shop.FirstOrDefault(offer => offer.ItemId == item.Id);
            offers.SelectedItem = existing ?? Add(npc.Shop, new ShopOffer { Id = NewId("offer"), ItemId = item.Id, CurrencyType=seasonal?ShopRules.Tokens:ShopRules.Gold });
        }), Button("Open item", () =>
        {
            if (CommitEdits() && offers.SelectedItem is ShopOffer offer && working.Items.Any(i => i.Id == offer.ItemId))
                JumpTo(ItemSection, offer.ItemId, npc.Id, "Shop");
        }), Button("New item & offer", () =>
        {
            if(npc.Id==ShopRules.Pipkin){Status.Text="Use + Offer to choose an exclusive holiday pet parcel.";return;}
            if (CommitEdits())
                BeginLinkedRecord(npc, CatalogueKind.Item, "Shop");
        }), Button("Remove offer", () =>
        {
            if (offers.SelectedItem is ShopOffer offer)
            {
                if(!seasonal && WorldReview.CanCreate(baseline) && baseline.Npcs.Any(n=>n.Id==npc.Id && n.Shop.Any(o=>o.Id==offer.Id)))
                {
                    offer.Enabled=false;
                    offers.Items.Refresh();
                    Status.Text="The saved offer is unlisted. Publish world to hide it and keep purchase history.";
                }
                else npc.Shop.Remove(offer);
            }
        })));
        return Page(panel);
    }

    private FrameworkElement NpcQuestEditor(Npc npc)
    {
        var links = Table(npc.Quests, PickColumn("Quest", nameof(ContentLink.TargetId), working.Quests,
            nameof(Quest.Id), nameof(Quest.Name), 4));
        var panel = new StackPanel();
        if(WorldReview.CanCreate(baseline))panel.Children.Add(Hint("Use New linked quest to set both NPC contacts. For an existing quest, open it and change Offer NPC or Turn-in NPC. The live links come from those fields."));
        foreach(var card in FestivalCards().Where(q=>q.OfferNpcId==npc.Id||q.TurnInNpcId==npc.Id)){
            var caption=card.Name+"   /   "+(card.OfferNpcId==npc.Id?card.Cadence:"Turn-in");
            panel.Children.Add(Button(caption,()=>JumpTo(QuestSection,card.Id,npc.Id,"Quests")));
        }
        panel.Children.Add(links);
        panel.Children.Add(Buttons(Button("+ Link quest", () =>
        {
            if (ChooseRecord("Choose a quest", working.Quests) is Quest quest)
                links.SelectedItem = npc.Quests.FirstOrDefault(link => link.TargetId == quest.Id) ??
                    Add(npc.Quests, new ContentLink { TargetId = quest.Id });
        }), Button("Open quest", () =>
        {
            if (CommitEdits() && links.SelectedItem is ContentLink link && working.Quests.Any(q => q.Id == link.TargetId))
                JumpTo(QuestSection, link.TargetId, npc.Id, "Quests");
        }), Button("New linked quest", () =>
        {
            if (CommitEdits())
                BeginLinkedRecord(npc, CatalogueKind.Quest, "Quests");
        }), Button("Remove link", () =>
        {
            if (links.SelectedItem is ContentLink link)
                npc.Quests.Remove(link);
        })));
        return Page(panel);
    }

    private TabControl ItemEditor(Item item)
    {
        var panel = new StackPanel { DataContext = item };
        panel.Children.Add(Field("Name", nameof(item.Name)));
        panel.Children.Add(Field("Description", nameof(item.Description), multiline: true));
        var appearance=new StackPanel();
        panel.Children.Add(appearance);
        void RefreshWorn()
        {
            appearance.Children.Clear();
            AddWornAppearance(appearance,item,RefreshWorn);
            AddCoating(appearance,item,RefreshWorn);
        }
        panel.AddHandler(System.Windows.Data.Binding.SourceUpdatedEvent,new EventHandler<System.Windows.Data.DataTransferEventArgs>((_,args)=>{
            if(args.TargetObject is ComboBox combo &&
               System.Windows.Data.BindingOperations.GetBinding(combo,args.Property)?.Path.Path is nameof(Item.EquipmentSlot) or nameof(Item.ItemType))
                RefreshWorn();
        }));
        panel.Children.Add(ValueLookup("Category", nameof(Item.Category), "item.category", working.Items.Select(row => row.Category)));
        if(WorldReview.CanCreate(baseline) && item.HasSetting("itemType") && baseline.Items.All(i=>i.Id!=item.Id))NewItemSettings(panel,item);
        else if(item.HasSetting("itemType"))
        {
            string[] slots = item.ItemType switch
            {
                "armor" => ["head","face","back","chest","hands","waist","legs","feet","off_hand"],
                "accessory" => ["neck","ring_1","ring_2"],
                _ => []
            };
            if(slots.Length>0 && item.EquipmentSlot.Length>0)
                panel.Children.Add(Labeled("Equipment slot",ChoiceList(slots,nameof(Item.EquipmentSlot))));
            else panel.Children.Add(Hint(item.EquipmentSlot.Length==0 ? "This item is not equippable." :
                "Fixed equipment slot · "+CatalogueMetadata.Humanize(item.EquipmentSlot)));
        }
        else panel.Children.Add(ValueLookup("Equipment slot", nameof(Item.EquipmentSlot), "item.slot",
            ["head", "neck", "face", "back", "chest", "hands", "waist", "legs", "feet", "main_hand", "off_hand", "ring_1", "ring_2", "pet"], true));
        RefreshWorn();
        panel.Children.Add(Field("Required level", nameof(item.RequiredLevel)));
        panel.Children.Add(Field("Stack limit", nameof(item.MaximumStack)));
        panel.Children.Add(IconAssetField("Icon", nameof(Item.IconKey), () => item.Name,
            () => IconCatalogue.SuggestedCategory(item.Category, item.EquipmentSlot, item.Name)));

        ItemSettings(panel,item);
        var actions = Table(item.Actions,
            TextColumn("Action key", nameof(ItemAction.Key), 2),
            TextColumn("Button label", nameof(ItemAction.Label), 2),
            TextColumn("When available", nameof(ItemAction.When), 4));
        var buttons = new StackPanel();
        buttons.Children.Add(Hint("Use the game action key and enter the availability rule for the button."));
        buttons.Children.Add(actions);
        buttons.Children.Add(Buttons(Button("+ Action", () =>
            actions.SelectedItem = Add(item.Actions, new ItemAction { Key = "use", Label = "Use" })),
            Button("Remove action", () =>
            {
                if (actions.SelectedItem is ItemAction action)
                    item.Actions.Remove(action);
            })));

        return Tabs(("Details", Page(panel)), ("Stats", Rules(item.Stats, "strength", "For direct base stats leave Target empty. Use primary attributes, armor, resistance, defense, attack_power, magic_power or healing_power. For Everbound gear, add everbound_max_level (1–50), optionally everbound_min_level, then set normal stats at maximum strength. The game scales these stats by the active class level.")),
            ("Effects", Rules(item.Effects, "restoreHealth", "Effect key, optional target, and amount.")), ("Actions", Page(buttons)), ("Sources", ItemSourcesEditor(item)));

    }

    private FrameworkElement Rules(ObservableCollection<ContentRule> rules, string starterKind, string instructions)
    {
        var stat = starterKind == "strength";
        var set = stat ? ChoicesFor("stat.key",
            ["strength", "agility", "stamina", "intelligence", "spirit", "defense", "critical_chance",
                "dodge", "accuracy", "magic_power", "healing_power", "armor", "resistance", "attack_power", "everbound_max_level", "everbound_min_level"])
            : ChoicesFor("item.effect", working.Items.SelectMany(row => row.Effects).Select(row => row.Kind).Append(starterKind));
        var options = set.Options.Concat(Keys(rules.Select(row => row.Kind))).DistinctBy(row => row.Id).ToArray();
        var grid = Table(rules, PickColumn("Type", nameof(ContentRule.Kind), options, nameof(LookupOption.Id), nameof(LookupOption.Label), 2),
            TextColumn("Target", nameof(ContentRule.Target), 4, true), TextColumn("Amount", nameof(ContentRule.Amount), 1));
        var panel = new StackPanel();
        panel.Children.Add(Hint(instructions));
        panel.Children.Add(grid);
        panel.Children.Add(Buttons(Button("+ Rule", () => grid.SelectedItem = Add(rules, new ContentRule { Kind = starterKind })),
            Button("Choose item target", () =>
            {
                if (grid.SelectedItem is ContentRule rule && ChooseRecord("Choose an item", working.Items) is Item item)
                {
                    rule.Target = item.Id;
                    grid.Items.Refresh();
                }
            }),
            Button("Open target", () =>
            {
                if (CommitEdits() && grid.SelectedItem is ContentRule rule && working.Items.FirstOrDefault(row => row.Id == rule.Target) is { } item)
                    OpenSourceRecord(item);
            }), Button("Remove rule", () =>
            {
                if (grid.SelectedItem is ContentRule rule)
                    rules.Remove(rule);
            })));
        return Page(panel);
    }

    private ContentRecord? ChooseRecord(string title, IEnumerable records) => PickRecord(title,records.Cast<ContentRecord>());

    private void SharedLookup(ComboBox picker,string label,Func<string?,string?> pick)
    {
        bool busy=false;
        picker.DropDownOpened+=(_,_)=>{
            if(busy)return;
            busy=true;
            picker.IsDropDownOpen=false;
            picker.Dispatcher.InvokeAsync(()=>{
                try{
                    if(pick(picker.SelectedValue as string) is {} key){
                        picker.SetCurrentValue(ComboBox.SelectedValueProperty,key);
                        picker.GetBindingExpression(ComboBox.SelectedValueProperty)?.UpdateSource();
                    }
                }finally{busy=false;}
            });
        };
        if(picker.ContextMenu==null){
            var menu=new ContextMenu();
            var clear=new MenuItem{Header="Clear selection"};
            clear.Click+=(_,_)=>picker.SetCurrentValue(ComboBox.SelectedValueProperty,"");
            menu.Items.Add(clear);
            picker.ContextMenu=menu;
        }
        picker.ToolTip="Browse "+label+". Right-click to clear an optional selection.";
    }

    private bool SetAndroidDirectory(string folder)
    {
        var assets = Path.Combine(folder, "app", "src", "main", "assets", "avatar", "layerlab");
        if (!File.Exists(Path.Combine(assets, "fantasy_character.atlas")))
            return false;

        if(androidDirectory!=folder){
            sources=null;artScan=null;
            if(IsLoaded)Dispatcher.InvokeAsync(()=>_=RefreshArt(true));
        }
        if(androidDirectory!=folder)WatchPackInputs(folder);
        androidDirectory = folder;
        avatarDirectory = assets;
        return true;
    }

    private static TabControl Tabs(params (string Title, FrameworkElement Content)[] sections)
    {
        var tabs = new TabControl
        {
            BorderThickness = new Thickness(0), Padding = new Thickness(0),
            Background = WebsiteTheme.Panel
        };
        foreach (var section in sections)
            tabs.Items.Add(new TabItem { Header = section.Title, Content = section.Content, Padding = new Thickness(16, 8, 16, 8) });
        return tabs;
    }

    private static ScrollViewer Page(FrameworkElement content)
    {
        content.Margin = new Thickness(18, 10, 18, 18);
        return new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private TextBlock Label(string title) => new() { Text = title, Style = (Style)FindResource("Label") };
    private TextBlock Hint(string title) => new() { Text = title, TextWrapping = TextWrapping.Wrap, Style = (Style)FindResource("Hint") };

    private StackPanel Labeled(string label, FrameworkElement input)
    {
        AutomationProperties.SetName(input, label);
        var group = new StackPanel();
        group.Children.Add(Label(label));
        group.Children.Add(input);
        return group;
    }

    private StackPanel Field(string label, string property, bool multiline = false, bool decimals = false)
    {
        var input = new TextBox { MinHeight = multiline ? 70 : 27, AcceptsReturn = multiline, TextWrapping = TextWrapping.Wrap };
        input.SetBinding(TextBox.TextProperty, decimals ? DecimalBinding(property) : Edit(property));
        return Labeled(label, input);
    }

    private ComboBox Picker(IEnumerable items, string key, string display, string property)
    {
        var picker = new ComboBox { ItemsSource = items, SelectedValuePath = key, DisplayMemberPath = display };
        picker.SetBinding(ComboBox.SelectedValueProperty, Edit(property));
        var clear = new ContextMenu();
        var clearItem = new MenuItem { Header = "Clear selection" };
        clearItem.Click += (_, _) => { picker.SetCurrentValue(ComboBox.SelectedValueProperty, ""); };
        clear.Items.Add(clearItem);
        picker.ContextMenu = clear;
        if(items is IEnumerable<ContentRecord> records && items is not IEnumerable<EnemyPhase>)
            SharedLookup(picker,property,id=>PickRecord("Choose "+CatalogueMetadata.Humanize(property),records,id)?.Id);
        return picker;
    }

    private Button Button(string title, Action click)
    {
        var button = new Button { Content = title };
        button.Click += (_, _) => click();
        return button;
    }

    private static WrapPanel Buttons(params Button[] buttons)
    {
        var bar = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
        foreach (var button in buttons)
            bar.Children.Add(button);
        return bar;
    }

    private static DataGrid Table(IEnumerable? data, params DataGridColumn[] columns)
    {
        var grid = new DataGrid
        {
            ItemsSource = data, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false,
            SelectionMode = DataGridSelectionMode.Single, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            HorizontalGridLinesBrush = WebsiteTheme.Solid(0x384664), AlternatingRowBackground = WebsiteTheme.Card,
            BorderBrush = WebsiteTheme.Gold, Background = WebsiteTheme.Card,
            MinHeight = 64, MaxHeight = 240, RowHeight = 29, HeadersVisibility = DataGridHeadersVisibility.Column
        };
        foreach (var column in columns)
            grid.Columns.Add(column);
        var flexible = columns.Where(column => column.Width.IsStar)
            .Select(column => (Column: column, Weight: column.Width.Value)).ToArray();
        var weight = flexible.Sum(entry => entry.Weight);
        var fixedWidth = columns.Where(column => column.Width.IsAbsolute).Sum(column => column.Width.Value);
        grid.SizeChanged += (_, change) =>
        {
            if (!change.WidthChanged)
                return;
            var width = change.NewSize.Width - fixedWidth - SystemParameters.VerticalScrollBarWidth - 2;
            foreach (var entry in flexible)
                entry.Column.Width = new DataGridLength(Math.Max(38, width * entry.Weight / weight));
        };
        return grid;
    }

    private static DataGridTextColumn TextColumn(string header, string property, int weight, bool readOnly = false) =>
        new() { Header = header, Binding = Edit(property), IsReadOnly = readOnly, Width = new DataGridLength(weight, DataGridLengthUnitType.Star) };

    private DataGridComboBoxColumn PickColumn(string header, string property, IEnumerable items, string id, string label, int weight)
    {
        var edit=new Style(typeof(ComboBox));
        IEnumerable<ContentRecord>? candidates=items as IEnumerable<ContentRecord>;
        if(header=="Required quest")candidates=working.Quests;
        if(candidates!=null){
            edit.Setters.Add(new EventSetter(FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,_)=>{
                if(sender is ComboBox combo && combo.Tag==null){
                    combo.Tag=header;
                    SharedLookup(combo,header,current=>PickRecord("Choose "+header,candidates,current)?.Id);
                }
            })));
        }
        return new DataGridComboBoxColumn
        {
            EditingElementStyle=edit,Header = header, ItemsSource = items, SelectedValuePath = id, DisplayMemberPath = label,
            SelectedValueBinding = Edit(property), Width = new DataGridLength(weight, DataGridLengthUnitType.Star)
        };
    }

    private static Binding DecimalBinding(string property)
    {
        var binding = Edit(property);
        binding.Converter = DecimalEntry.Instance;
        return binding;
    }

    private static DataGridTextColumn DecimalColumn(string header, string property, int weight) =>
        new() { Header = header, Binding = DecimalBinding(property), Width = new DataGridLength(weight, DataGridLengthUnitType.Star) };

    private static Binding Edit(string property) => new(property)
    {
        Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged,
        ValidatesOnExceptions = true, NotifyOnSourceUpdated = true
    };

    private static SolidColorBrush Brush(string value) => new((Color)ColorConverter.ConvertFromString(value));
    private sealed record StyleOption(int Index, string Name);
}
