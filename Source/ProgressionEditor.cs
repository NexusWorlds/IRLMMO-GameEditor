using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private FrameworkElement ClassStatsEditor(PlayerClass playerClass)
    {
        var fields = new StackPanel { DataContext = playerClass };
        fields.Children.Add(Field("Base stat modifiers (JSON)", nameof(PlayerClass.BaseStats), multiline: true));
        fields.Children.Add(Hint("The server derives primary stats from affinity and level. It reads only applicable modifiers from base stats."));
        if (playerClass.PrimaryAffinity.Count > 0)
        {
            fields.Children.Add(Label("Level 1 primary stat affinity"));
            fields.Children.Add(Hint("Affinity is added to the universal starting value. Keep the five affinity adjustments at a net total of zero."));
            foreach (var key in playerClass.PrimaryAffinity.Keys.Order())
            {
                var input = new TextBox();
                input.SetBinding(TextBox.TextProperty, DecimalBinding($"{nameof(PlayerClass.PrimaryAffinity)}[{key}]"));
                fields.Children.Add(Labeled(CatalogueMetadata.Humanize(key), input));
            }
            var keys = playerClass.PrimaryAffinity.Keys.Order().ToArray();
            fields.Children.Add(Labeled("First class growth stat", ChoiceList(keys, nameof(PlayerClass.PrimaryGrowthStatOne))));
            fields.Children.Add(Labeled("Second class growth stat", ChoiceList(keys, nameof(PlayerClass.PrimaryGrowthStatTwo))));
        }
        if (playerClass.CombatCoefficients != "{}")
            fields.Children.Add(JsonValues("Derived combat coefficients", nameof(PlayerClass.CombatCoefficients)));

        if (playerClass.LevelStats.Count > 0)
        {
            fields.Children.Add(Label("Stats calculated by the server"));
            fields.Children.Add(Hint("Uses the last synced values with no gear, passives, or temporary effects. Class and character development levels are equal in this preview."));
            var selector = new ComboBox { ItemsSource = playerClass.LevelStats, DisplayMemberPath = nameof(ClassLevelStats.Level) };
            fields.Children.Add(Labeled("Level", selector));
            var table = Table(null, TextColumn("Stat", nameof(StatResult.Name), 4, true),
                TextColumn("Value", nameof(StatResult.Value), 1, true), TextColumn("Group", nameof(StatResult.Group), 2, true));
            table.IsReadOnly = true;
            fields.Children.Add(table);
            selector.SelectionChanged += (_, _) =>
            {
                if (selector.SelectedItem is not ClassLevelStats level)
                    return;
                table.ItemsSource = ReadStats(level.Primary, "Primary").Concat(ReadStats(level.Derived, "Derived")).ToArray();
            };
            selector.SelectedIndex = 0;
        }
        return Page(fields);
    }

    private sealed record StatResult(string Name, decimal Value, string Group);

    private static IEnumerable<StatResult> ReadStats(Dictionary<string, decimal> values, string group) =>
        values.OrderBy(value => value.Key).Select(value => new StatResult(CatalogueMetadata.Humanize(value.Key), value.Value, group));

    private FrameworkElement TalentTreesEditor(PlayerClass playerClass)
    {
        var panel = new StackPanel();
        var picker = new ComboBox
        {
            ItemsSource = playerClass.TalentTrees.OrderBy(tree => tree.DisplayOrder).ThenBy(tree => tree.Name),
            DisplayMemberPath = nameof(TalentTree.Name)
        };
        panel.Children.Add(Labeled("Talent tree", picker));
        var details = new ContentControl();
        panel.Children.Add(details);
        picker.SelectionChanged += (_, _) =>
        {
            details.Content = picker.SelectedItem is TalentTree tree ? TalentTreeEditor(tree, playerClass) : null;
        };
        picker.SelectedIndex = 0;
        if (playerClass.TalentTrees.Count == 0)
            panel.Children.Add(Hint("This snapshot contains no talent trees for this class. Pull current content after updating the server."));
        return Page(panel);
    }

    private FrameworkElement TalentTreeEditor(TalentTree tree, PlayerClass playerClass)
    {
        var fields = new StackPanel { DataContext = tree };
        fields.Children.Add(ValueLookup("Tree type", nameof(TalentTree.TreeType), "talent.treeType", ["damage", "support_utility"]));
        fields.Children.Add(IconAssetField("Icon", nameof(TalentTree.IconKey), () => tree.Name, () => "Abilities"));
        AddEnemyFields(fields, ("Name", nameof(TalentTree.Name)), ("Display order", nameof(TalentTree.DisplayOrder)),
            ("Content version", nameof(TalentTree.ContentVersion)));
        fields.Children.Add(Field("Description", nameof(TalentTree.Description), multiline: true));
        fields.Children.Add(EnemyFlag("Enabled", nameof(TalentTree.IsEnabled)));

        var list = Table(tree.Nodes.OrderBy(node => node.RowIndex).ThenBy(node => node.ColumnIndex),
            IconColumn(nameof(TalentNode.IconKey)),
            TextColumn("Talent", nameof(TalentNode.Name), 4, true),
            TextColumn("Level", nameof(TalentNode.MinimumClassLevel), 1, true),
            TextColumn("Ranks", nameof(TalentNode.MaxRank), 1, true),
            TextColumn("Type", nameof(TalentNode.NodeType), 2, true));
        list.IsReadOnly = true;
        var nodes = new StackPanel();
        nodes.Children.Add(list);
        var nodeDetails = new ContentControl();
        nodes.Children.Add(nodeDetails);
        list.SelectionChanged += (_, _) =>
        {
            nodeDetails.Content = list.SelectedItem is TalentNode node ? TalentNodeEditor(node, playerClass) : null;
        };
        list.SelectedIndex = 0;
        var tabs = Tabs(("Talents", nodes), ("Tree details", fields));
        tabs.Margin = new Thickness(0, 12, 0, 0);
        return tabs;
    }

    private FrameworkElement TalentNodeEditor(TalentNode node, PlayerClass playerClass)
    {
        var fields = new StackPanel { DataContext = node };
        fields.Children.Add(Hint($"{node.Id} • Definition {node.DefinitionVersion}"));
        fields.Children.Add(ValueLookup("Type", nameof(TalentNode.NodeType), "talent.nodeType",
            playerClass.TalentTrees.SelectMany(tree => tree.Nodes).Select(row => row.NodeType).Concat(["passive", "ability", "class_mechanic"])));
        fields.Children.Add(IconAssetField("Icon", nameof(TalentNode.IconKey), () => node.Name, () => "Abilities"));
        AddEnemyFields(fields, ("Name", nameof(TalentNode.Name)), ("Column", nameof(TalentNode.ColumnIndex)),
            ("Row", nameof(TalentNode.RowIndex)), ("Display order", nameof(TalentNode.DisplayOrder)),
            ("Ranks", nameof(TalentNode.MaxRank)), ("Required class level", nameof(TalentNode.MinimumClassLevel)),
            ("Required ranks in this tree", nameof(TalentNode.MinimumTreeRanksSpent)),
            ("Exclusive group", nameof(TalentNode.MutualExclusionGroupKey)), ("Content version", nameof(TalentNode.ContentVersion)));
        fields.Children.Add(Field("Description", nameof(TalentNode.Description), multiline: true));
        fields.Children.Add(Field("Effect summary", nameof(TalentNode.ServerEffectSummary), multiline: true));
        fields.Children.Add(RecordLookup("Granted ability", nameof(TalentNode.GrantedAbilityId), playerClass.Abilities, true));
        fields.Children.Add(EnemyFlag("Enabled", nameof(TalentNode.IsEnabled)));

        var effects = new StackPanel { DataContext = node };
        effects.Children.Add(JsonValues("Passive stats per rank", nameof(TalentNode.PassiveStatsPerRank)));
        effects.Children.Add(JsonValues("Class engine rules", nameof(TalentNode.ClassEngineRules)));
        effects.Children.Add(JsonValues("Effect references", nameof(TalentNode.EffectReferences)));
        effects.Children.Add(JsonValues("Prerequisites", nameof(TalentNode.Prerequisites)));
        return Tabs(("Details", fields), ("Values & requirements", effects));
    }

    private FrameworkElement JsonValues(string label, string property)
    {
        var box = new TextBox
        {
            AcceptsReturn = true, AcceptsTab = true, MinHeight = 72, MaxHeight = 260,
            FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var binding = Edit(property);
        binding.Converter = new JsonEditorConverter();
        box.SetBinding(TextBox.TextProperty, binding);
        return Labeled(label, box);
    }

    private sealed class JsonEditorConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type type, object parameter, CultureInfo culture)
        {
            if (value is not string json)
                return "";
            try
            {
                using var parsed = JsonDocument.Parse(json);
                return JsonSerializer.Serialize(parsed.RootElement, new JsonSerializerOptions { WriteIndented = true });
            }
            catch (JsonException)
            {
                return json;
            }
        }

        public object ConvertBack(object value, Type type, object parameter, CultureInfo culture)
        {
            try
            {
                using var parsed = JsonDocument.Parse((string)value);
                return JsonSerializer.Serialize(parsed.RootElement);
            }
            catch (JsonException)
            {
                return value;
            }
        }
    }

    private TabControl RecipeEditor(Recipe recipe)
    {
        var fields = new StackPanel { DataContext = recipe };
        fields.Children.Add(Hint($"{recipe.Id} • Row version {recipe.RowVersion}"));
        AddEnemyFields(fields, ("Recipe name", nameof(Recipe.Name)));
        fields.Children.Add(Field("Description", nameof(Recipe.Description), multiline: true));
        fields.Children.Add(ProfessionLookup("Profession", nameof(Recipe.ProfessionId)));
        fields.Children.Add(ValueLookup("Tool category", nameof(Recipe.RequiredToolCategory), "recipe.tool",
            working.Recipes.Select(row => row.RequiredToolCategory)
                .Concat(["sickle", "pickaxe", "skinning_knife", "blacksmith_hammer", "tailoring_kit", "leatherworking_knife", "alchemy_kit"]), true));
        fields.Children.Add(ValueLookup("Station service", nameof(Recipe.ServiceDefinitionKey), "recipe.station",
            working.Recipes.Select(row => row.ServiceDefinitionKey)));
        AddEnemyFields(fields, ("Required profession level", nameof(Recipe.RequiredProfessionLevel)),
            ("Tool tier", nameof(Recipe.RequiredToolTier)), ("Minimum station tier", nameof(Recipe.MinimumStationTier)),
            ("Recipe tier", nameof(Recipe.RecipeTier)), ("Base profession XP", nameof(Recipe.BaseProfessionExperience)),
            ("Content version", nameof(Recipe.ContentVersion)));
        fields.Children.Add(RecipeLearningFields(recipe));
        fields.Children.Add(EnemyFlag("Starter recipe", nameof(Recipe.IsStarter)));
        fields.Children.Add(EnemyFlag("Enabled", nameof(Recipe.IsEnabled)));
        return Tabs(("Details", Page(fields)), ("Ingredients", RecipeLines(recipe.Ingredients, false)),
            ("Outputs", RecipeLines(recipe.Outputs, true)));
    }

    private FrameworkElement RecipeLearningFields(Recipe recipe)
    {
        var panel = new StackPanel { DataContext = recipe };
        var set = ChoicesFor("recipe.learning", ["starter_objective", "quest_reward", "profession_trainer",
            "world_drop", "profession_milestone", "server_discovery", "recipe_item"]);
        var picker = LookupPicker(set.Options, nameof(Recipe.LearningSourceType));
        panel.Children.Add(Labeled("Learning source type", picker));
        var destination = new ContentControl();
        panel.Children.Add(destination);
        ShowSource();
        picker.AddHandler(System.Windows.Data.Binding.SourceUpdatedEvent,
            new EventHandler<System.Windows.Data.DataTransferEventArgs>((_, _) => ShowSource()));
        return panel;

        void ShowSource()
        {
            const string property = nameof(Recipe.LearningSourceKey);
            destination.Content = recipe.LearningSourceType switch
            {
                "starter_objective" or "quest_reward" => RecordLookup("Unlock quest", property, working.Quests),
                "profession_trainer" => RecordLookup("Trainer NPC", property, ContentFiles.EligibleRecipeTrainers(recipe, working)),
                "recipe_item" => RecordLookup("Recipe item", property, working.Items),
                _ => ValueLookup("Learning source", property, "recipe.source." + recipe.LearningSourceType,
                    working.Recipes.Where(row => row.LearningSourceType == recipe.LearningSourceType)
                        .Select(row => row.LearningSourceKey), true)
            };
        }
    }

    private FrameworkElement RecipeLines(ObservableCollection<RecipeLine> lines, bool outputs)
    {
        var items = working.Items.OrderBy(item => item.Name).ToArray();
        var grid = Table(lines, TextColumn("Line", nameof(RecipeLine.LineNumber), 1),
            PickColumn("Item", nameof(RecipeLine.ItemDefinitionId), items, nameof(Item.Id), nameof(Item.Name), 5),
            TextColumn("Quantity", nameof(RecipeLine.QuantityPerCraft), 1));
        var panel = new StackPanel();
        panel.Children.Add(grid);
        panel.Children.Add(Buttons(Button("+ Add item", () =>
        {
            if (ChooseRecord("Choose an item", items) is not Item item)
                return;
            grid.SelectedItem = Add(lines, new RecipeLine
            {
                ItemDefinitionId = item.Id, LineNumber = lines.Select(line => line.LineNumber).DefaultIfEmpty(0).Max() + 1,
                InstanceStats = outputs ? "{}" : null
            });
        }), Button("Open item", () =>
        {
            grid.CommitEdit(DataGridEditingUnit.Row, true);
            if (grid.SelectedItem is RecipeLine line)
                OpenLinkedTab(CatalogueKind.Item, line.ItemDefinitionId, "Sources");
        }), Button("Remove item", () =>
        {
            if (grid.SelectedItem is RecipeLine line)
                lines.Remove(line);
        })));
        if (outputs)
        {
            var outputFields = new StackPanel();
            outputFields.Children.Add(ValueLookup("Binding rule override", nameof(RecipeLine.BindingRuleOverride), "recipe.binding",
                ["unbound", "bind_on_equip", "character_bound"], true));
            outputFields.Children.Add(JsonValues("Output instance stats", nameof(RecipeLine.InstanceStats)));
            panel.Children.Add(outputFields);
            grid.SelectionChanged += (_, _) =>
            {
                outputFields.DataContext = grid.SelectedItem;
                outputFields.Visibility = grid.SelectedItem is null ? Visibility.Collapsed : Visibility.Visible;
            };
            outputFields.Visibility = Visibility.Collapsed;
        }
        grid.SelectedIndex = 0;
        return Page(panel);
    }

    private TabControl ServerSettingEditor(ServerSetting setting)
    {
        var fields = new StackPanel { DataContext = setting };
        fields.Children.Add(Hint(setting.Description));
        fields.Children.Add(Field(string.IsNullOrWhiteSpace(setting.Unit) ? "Value" : $"Value ({setting.Unit})",
            nameof(ServerSetting.Value)));
        fields.Children.Add(Hint($"{setting.Repository} / {setting.File} • {setting.Symbol}"));
        fields.Children.Add(Hint("Check the field marker before saving. Green values use Publish world. Amber values need Individual exports and integration."));
        return Tabs(("Value", Page(fields)));
    }

    private void OpenLinkedTab(CatalogueKind kind, string id, string tab)
    {
        if (FindRecord(kind, id) is null)
        {
            Status.Text = $"The current snapshot is missing {id}.";
            return;
        }
        if (NavigateTo((int)kind, id) && recordTabs is { } tabs)
            tabs.SelectedItem = tabs.Items.OfType<TabItem>().FirstOrDefault(item => Equals(item.Header, tab)) ?? tabs.Items[0];
    }
}
