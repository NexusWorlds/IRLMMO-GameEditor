using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private void RenderInspector()
        {
            RefreshToolAvailability();
            canvas.Selection = selected;
            canvas.SelectedObject = selectedObject??(inspectorTab==9?map?.Escort:null);
            var leader=map!=null&&canvas.SelectedObject is {} shown?PatrolPlan.Leader(map,shown):null;
            canvas.PatrolPreview=map!=null && leader?.Patrol is {} plan ? plan.Path(map,leader,out _) : [];
            if (canvas.InteractivePreview?.Prop != selectedObject)
                canvas.InteractivePreview = null;
            canvas.InvalidateVisual();
            if (map is null)
            {
                inspector.Content = Page(owner.Hint("Use + New Map for a blank map or Tools → Workshops for a playable example."));
                return;
            }
            var current=map;
            var tabs=Tabs();
            var builders=new List<Func<FrameworkElement>>();
            void Add(string title,Func<FrameworkElement> build){
                tabs.Items.Add(new TabItem{Header=title,Padding=new Thickness(16,8,16,8)});
                builders.Add(build);
            }
            void LoadTab(){
                if(tabs.SelectedItem is not TabItem {Content:null} tab || current!=map)return;
                var content=builders[tabs.SelectedIndex]();
                FieldMarkers.Mark(content,FieldDelivery.Dungeon);
                tab.Content=content;
            }
            Add("Map Info",()=>Page(DungeonSettings(current)));
            Add("Selection",()=>Page(SelectionSettings(current)));
            Add("Rules",()=>RuleTabs(current));
            Add("Encounters",()=>Page(EncounterSettings(current)));
            Add("Rooms",()=>Page(RoomSettings(current)));
            Add("Party",()=>Page(PartySettings(current)));
            Add("Explore",()=>Page(ExploreSettings(current)));
            Add("Objectives",()=>Page(ObjectiveSettings(current)));
            if(current.Arena==null)Add(current.Kind==MapKind.Event?"Event":"Project",()=>Page(ProjectPanel(current)));
            else Add("Arena",()=>Page(ArenaSettings(current)!));
            if((selectedObject??current.Escort) is {Kind:DungeonObjectKind.Npc or DungeonObjectKind.Enemy} npc)
                Add("Waypoints",()=>Page(WaypointEditor(current,npc)));
            for(int i=0;i<tabs.Items.Count;i++)if(!current.HasTab(i)&&!(showProjectTools&&i==8))((TabItem)tabs.Items[i]).Visibility=Visibility.Collapsed;
            if(inspectorTab>=tabs.Items.Count||(!current.HasTab(inspectorTab)&&!(showProjectTools&&inspectorTab==8)))inspectorTab=0;
            tabs.SelectedIndex=inspectorTab;
            LoadTab();
            tabs.SelectionChanged += (_, args) =>
            {
                if (args.Source == tabs && tabs.SelectedIndex >= 0)
                {
                    inspectorTab = tabs.SelectedIndex;
                    if(selectedObject==null&&current.Escort is {} guide){
                        canvas.SelectedObject=inspectorTab==9?guide:null;
                        canvas.PatrolPreview=inspectorTab==9&&guide.Patrol is {} path?path.Path(current,guide,out var routeError):[];
                        canvas.InvalidateVisual();
                    }
                    LoadTab();
                    if(tool==Tool.ProjectSite && inspectorTab!=8)Mode(Tool.Select);
                    if((tool==Tool.Waypoint||tool==Tool.WaypointTile) && (tabs.SelectedItem as TabItem)?.Header?.ToString()!="Waypoints")Mode(Tool.Select);
                    RefreshToolAvailability();
                    UpdateEncounterHighlights();
                    ShowRoomOutline();
                }
            };
            inspector.Content = tabs;
            RefreshToolAvailability();
            UpdateEncounterHighlights();
            ShowRoomOutline();
        }

        private StackPanel Editable(object context)
        {
            var panel = new StackPanel { DataContext = context };
            panel.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, args) =>
                Changed(args.TargetObject is TextBox { IsKeyboardFocusWithin: true })));
            panel.AddHandler(Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, args) =>
            {
                if (args.OldFocus is TextBox)
                    CommitHistory();
            }), handledEventsToo: true);
            return panel;
        }

        private void Fields(StackPanel panel, params (string Label, string Property, bool Decimal)[] fields)
        {
            foreach (var (label, property, decimals) in fields)
                panel.Children.Add(owner.Field(label, property, decimals: decimals));
        }

        private StackPanel PartySettings(DungeonDefinition dungeon)
        {
            var panel = Editable(dungeon.PartyPolicy ?? new IRLMMO.Authoring.PartyPolicy());
            void Apply(IRLMMO.Authoring.PartyPolicy? policy)
            {
                dungeon.PartyPolicy = policy;
                if(policy!=null)dungeon.RecommendedPartySize=policy.Maximum;
                Changed();
                RenderInspector();
            }
            panel.Children.Add(owner.Hint("Choose a starting preset, then edit any value. Spare seats accept any role. AI includes mercenaries. Players always take priority."));
            panel.Children.Add(Buttons(owner.Button("Hard",()=>Apply(IRLMMO.Authoring.PartyPolicy.Hard())),
                owner.Button("Casual",()=>Apply(IRLMMO.Authoring.PartyPolicy.Casual())),
                owner.Button("Flexible party",()=>Apply(new())),owner.Button("Legacy",()=>Apply(null))));
            if(dungeon.PartyPolicy is not {} rules)
                panel.Children.Add(owner.Hint("Legacy matchmaking • five seats. Select a preset to customize."));
            else
            {
                Fields(panel,("Type on Wanted Board","Type",false),("Minimum to start","Minimum",false),
                    ("Maximum seats","Maximum",false),("Tanks","Tanks",false),("Healers","Healers",false),
                    ("Support","Support",false),("DPS","Damage",false),("Healer or support","HealerOrSupport",false),
                    ("Maximum AI seats (0 disables)","MaxAssistants",false));
                Check(panel,"Keep recruiting during the run","AllowLateJoin");
                var summary=owner.Hint(rules.Error()??rules.Summary());
                panel.Children.Add(summary);
                panel.AddHandler(Binding.SourceUpdatedEvent,new EventHandler<DataTransferEventArgs>((_,_)=>summary.Text=rules.Error()??rules.Summary()));
            }
            var policies=Project.Dungeons.Where(m=>m!=dungeon&&m.PartyPolicy!=null).ToArray();
            if(policies.Length>0){
                var list=new ComboBox{ItemsSource=policies,DisplayMemberPath="Name",SelectedIndex=0};
                panel.Children.Add(owner.Labeled("Party preset from another map",list));
                panel.Children.Add(owner.Button("Copy party settings",()=>{
                    if(list.SelectedItem is not DungeonDefinition source)return;
                    dungeon.PartyPolicy=System.Text.Json.JsonSerializer.Deserialize<IRLMMO.Authoring.PartyPolicy>(System.Text.Json.JsonSerializer.Serialize(source.PartyPolicy));
                    dungeon.RecommendedPartySize=dungeon.PartyPolicy!.Maximum;
                    Changed();inspectorTab=5;RenderInspector();
                }));
            }
            return panel;
        }

        private StackPanel DungeonSettings(DungeonDefinition dungeon)
        {
            var panel = Editable(dungeon);
            MapTypeSettings(panel,dungeon);
            var release=owner.State.Maps.GetValueOrDefault(dungeon.Id);
            panel.Children.Add(owner.Hint(release==null?"New map   /   Local only":
                release.Stage+(release.Revision.Length>=8?"   /   "+release.Revision[..8]:"   /   No verified server release")));
            var name = owner.Field("Map name", nameof(dungeon.Name));
            name.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, _) =>
            {
                refreshing = true;
                maps.Items.Refresh();
                maps.SelectedItem = dungeon;
                refreshing = false;
            }));
            panel.Children.Add(name);
            panel.Children.Add(owner.Field("Description", nameof(dungeon.Description), multiline: true));
            if(dungeon.Kind==MapKind.Dungeon)panel.Children.Add(owner.RecordLookup("Unlock quest", nameof(DungeonDefinition.UnlockQuestId), owner.working.Quests, true));
            Fields(panel, ("Map width in tiles", nameof(dungeon.Width), false), ("Map height in tiles", nameof(dungeon.Height), false),
                ("Metres per tile", nameof(dungeon.MetersPerTile), true));
            if(dungeon.Kind!=MapKind.Dungeon)return panel;
            Fields(panel, ("Recommended minimum level", nameof(dungeon.MinimumRecommendedLevel), false),
                ("Recommended maximum level", nameof(dungeon.MaximumRecommendedLevel), false),
                ("Recommended party size", nameof(dungeon.RecommendedPartySize), false),
                ("Combat sync level (0 off, 1–50)", nameof(dungeon.CombatLevel), false),
                ("Target play time in minutes", nameof(dungeon.TargetMinutes), false),
                ("Frostlight tokens per clear", nameof(dungeon.FrostlightTokens), false),
                ("Fixed gold reward", nameof(dungeon.RewardGold), false),
                ("Fixed XP reward", nameof(dungeon.RewardExperience), false));
            panel.Children.Add(owner.RecordLookup("First clear per character",nameof(dungeon.FirstClearItem),owner.working.Items,true));
            panel.Children.Add(owner.Hint("Combat sync adjusts stats for this dungeon. Players keep learned skills. First-clear items require a public run. Tokens pay once each run on active Frostlight maps."));
            panel.Children.Add(owner.Hint($"Entrance {dungeon.Entrance?.ToString() ?? "unset"}   ·   Exit {dungeon.Exit?.ToString() ?? "unset"}"));
            var rewardList = new ListBox { MaxHeight = 120 };
            foreach (var reward in dungeon.Rewards)
            {
                var item = owner.working.Items.FirstOrDefault(i => i.Id == reward.ItemId);
                rewardList.Items.Add(new ListBoxItem { Content = $"{item?.Name ?? reward.ItemId} × {reward.Quantity}", Tag = reward });
            }
            panel.Children.Add(owner.Labeled("Fixed item rewards", rewardList));
            panel.Children.Add(Buttons(owner.Button("+ Reward", () =>
            {
                if (PickContent("Reward item", owner.working.Items) is not Item item)
                    return;
                var count = new TextBox { Text = "1" };
                var box = new StackPanel();
                box.Children.Add(owner.Labeled("Quantity", count));
                var quantity = 1;
                if (!Prompt("Add reward", box, () => int.TryParse(count.Text, out quantity) && quantity > 0, "Add"))
                    return;
                dungeon.Rewards.Add(new() { ItemId = item.Id, Quantity = quantity });
                Changed();
                RenderInspector();
            }), owner.Button("Remove reward", () =>
            {
                if (rewardList.SelectedItem is not ListBoxItem { Tag: DungeonReward reward })
                    return;
                dungeon.Rewards.Remove(reward);
                Changed();
                RenderInspector();
            })));
            return panel;
        }

        private StackPanel SelectionSettings(DungeonDefinition dungeon)
        {
            var panel = new StackPanel();
            var placed = new ComboBox { ItemsSource = dungeon.Objects.ToArray(), SelectedItem = selectedObject };
            placed.SelectionChanged += (_, _) =>
            {
                if (placed.SelectedItem is not DungeonObject obj)
                    return;
                selectedObject = obj;
                selected = obj.Cell;
                pickedEnemies.Clear();
                inspectorTab = 1;
                RenderInspector();
            };
            panel.Children.Add(owner.Labeled("Placed objects", placed));
            if (selected is not { } cell)
            {
                panel.Children.Add(owner.Hint("Click a tile or choose a placed object."));
                return panel;
            }
            panel.Children.Add(owner.Hint($"Cell {cell}"));
            if (selectedObject is not { } selectedProp)
            {
                if (dungeon.GetTile(cell, Layer) is not { } tile)
                    panel.Children.Add(owner.Hint($"There is no {LayerName(Layer).ToLowerInvariant()} tile at this cell."));
                else if (Layer == DungeonLayer.Shadows)
                    panel.Children.Add(owner.Hint("Shadows only affect appearance."));
                else
                    panel.Children.Add(TileCollision(tile, false));
                return panel;
            }

            var properties = Editable(selectedProp);
            if (selectedProp.FinderService is { } service)
                properties.Children.Add(owner.Hint($"Dungeon Finder: {service.Title}  /  Level {service.MinimumLevel}+. Edit in the linked NPC's Services tab."));
            if(selectedProp.Kind is DungeonObjectKind.Npc or DungeonObjectKind.Enemy)
                properties.Children.Add(owner.Button("Waypoints...",()=>{if(inspector.Content is TabControl tabs)tabs.SelectedIndex=tabs.Items.Count-1;}));
            Fields(properties, ("Placement name", nameof(selectedProp.Name), false));
            if(dungeon.Arena==null)Fields(properties, ("Sprite scale", nameof(selectedProp.Scale), true));
            if (selectedProp.Kind == DungeonObjectKind.Prop && (selectedProp.IsAnimated || selectedProp.VerticalOffsetTiles != 0m))
                properties.Children.Add(PlacementOffset(selectedProp));
            if (selectedProp.ContentId is { } linked)
            {
                properties.Children.Add(owner.Hint($"Linked content · {linked}"));
                if (RecordFor(selectedProp) is not null)
                    properties.Children.Add(owner.Button("Open linked record", () => owner.JumpTo(selectedProp.Kind switch
                    {
                        DungeonObjectKind.Enemy => EnemiesSection, DungeonObjectKind.Npc => NpcSection, _ => QuestSection
                    }, linked)));
            }
            if(selectedProp.ArenaRole==null)Check(properties, selectedProp.Kind == DungeonObjectKind.Gate ? "Blocks passage when closed" : "Object blocks movement", nameof(selectedProp.BlocksMovement));
            if(dungeon.Arena==null&&!selectedProp.IsReward) Check(properties, "Can interact", nameof(selectedProp.Interactable));
            if (dungeon.Arena==null && selectedProp.HasInteractiveStates && !selectedProp.IsReward)
                Check(properties, "Starts open", nameof(selectedProp.StartsOpen));
            if (Layer != DungeonLayer.Shadows && dungeon.GetTile(cell, Layer) is { } underlying)
                properties.Children.Add(TileCollision(underlying, true));
            if (selectedProp.Kind==DungeonObjectKind.Rescue) RescueSettings(properties,selectedProp);
            RewardSettings(properties,dungeon,selectedProp);
            PassageSettings(properties,dungeon,selectedProp);
            if (selectedProp.Kind == DungeonObjectKind.Enemy)
            {
                AddEnemyCombatSettings(properties, dungeon, selectedProp);
                properties.Children.Add(EnumControl<DungeonDisposition>("Starting disposition", nameof(selectedProp.StartsAs)));
                Fields(properties, ("Aggro range in metres", nameof(selectedProp.AggroMeters), true));
                Check(properties, "Aggro requires line of sight", nameof(selectedProp.RequiresLineOfSight));
                var speaker = owner.working.Npcs.FirstOrDefault(npc => npc.Id == selectedProp.DialogueNpcId);
                properties.Children.Add(owner.Hint(speaker is null ? "Dialogue for friendly or neutral interactions is optional." : $"Dialogue · {speaker.Name}"));
                properties.Children.Add(Buttons(owner.Button("Link NPC dialogue", () =>
                {
                    if (PickContent("Choose an NPC dialogue", owner.working.Npcs) is not Npc npc)
                        return;
                    selectedProp.DialogueNpcId = npc.Id;
                    selectedProp.Interactable = true;
                    Changed();
                    RenderInspector();
                }), owner.Button("Clear dialogue", () =>
                {
                    selectedProp.DialogueNpcId = null;
                    Changed();
                    RenderInspector();
                })));
                properties.Children.Add(owner.Hint("These settings belong to this placement."));
                properties.Children.Add(Buttons(owner.Button("Save as dungeon preset", () => SaveEnemyPreset(dungeon, selectedProp))));
            }
            if (selectedProp.ArenaRole==null && selectedProp.Kind != DungeonObjectKind.Rescue)
            {
                properties.Children.Add(Buttons(owner.Button("Use selected artwork", () =>
                {
                    if (Art is not { } sheet)
                        return;
                    RememberArtwork(sheet);
                    selectedProp.AssetId = sheet.Id;
                    selectedProp.SpriteIndex = frame;
                    selectedProp.SpriteTiles = null;
                    selectedProp.Animation = SelectedAnimation(frame);
                    Changed();
                    RenderInspector();
                }), owner.Button("Clear artwork", () =>
                {
                    selectedProp.AssetId = null;
                    selectedProp.SpriteTiles = null;
                    selectedProp.Animation = null;
                    Changed();
                    RenderInspector();
                })));
                if (selectedProp.AssetId is { } asset)
                    properties.Children.Add(owner.Hint($"{Project.Assets.FirstOrDefault(a => a.Id == asset)?.Name ?? "Missing artwork"} · frame {selectedProp.SpriteIndex}"));
                if (dungeon.Arena==null && selectedProp.HasInteractiveStates)
                    AddInteractionSettings(properties, selectedProp);
            }
            if(selectedProp.Passage?.ToMap!=null)
                properties.Children.Add(owner.Button("Edit or remove link...",EditTravel));
            else properties.Children.Add(Buttons(owner.Button("Remove placement", () =>
            {
                var affected = dungeon.Rules.Count(rule => rule.SourceId == selectedProp.Id || rule.TargetId == selectedProp.Id ||
                    rule.RequiredSwitchId == selectedProp.Id);
                if (affected > 0 && MessageBox.Show(owner, $"Remove this placement and {affected} linked rule(s)?", "Remove placement",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;
                dungeon.Rules.RemoveAll(rule => rule.SourceId == selectedProp.Id || rule.TargetId == selectedProp.Id ||
                    rule.RequiredSwitchId == selectedProp.Id);
                dungeon.Objects.Remove(selectedProp);
                pickedEnemies.Remove(selectedProp.Id);
                placedPortraits.Remove(selectedProp);
                selectedObject = null;
                Changed();
                RenderInspector();
            })));
            panel.Children.Add(properties);
            return panel;
        }

        private FrameworkElement TileCollision(DungeonTile tile, bool underObject)
        {
            var label = $"{LayerName(tile.Layer)} tile";
            var picker = new ComboBox
            {
                ItemsSource = new[] { tile.BlocksByDefault ? "Layer default (blocked)" : "Layer default (walkable)", "Walkable", "Blocked" },
                SelectedIndex = tile.CollisionOverride switch { null => 0, false => 1, true => 2 },
                ToolTip = "Changes only the tile on the active layer."
            };
            string Summary() => $"{label} · {(tile.BlocksMovement ? "Blocked" : "Walkable")}";
            var section = new Expander { Header = Summary(), Margin = new Thickness(0, 8, 0, 4) };
            picker.SelectionChanged += (_, _) =>
            {
                if (picker.SelectedIndex < 0) return;
                tile.CollisionOverride = picker.SelectedIndex switch { 1 => false, 2 => true, _ => null };
                section.Header = Summary();
                Changed();
            };
            if (!underObject) return owner.Labeled(label + " collision", picker);
            System.Windows.Automation.AutomationProperties.SetName(picker, label + " collision");
            section.Content = picker;
            return section;
        }

        private string? lockTarget;
        private TabControl RuleTabs(DungeonDefinition dungeon)
        {
            if (inspectorTab != 2) lockTarget = null;
            var locks = new StackPanel();
            var objects = dungeon.Objects.Where(o => o.Passage != null).ToArray();
            var current = objects.FirstOrDefault(o => o.Id == lockTarget)
                ?? objects.FirstOrDefault(o => o == selectedObject) ?? objects.FirstOrDefault();
            if (current == null)
                locks.Children.Add(owner.Hint("Add exploration settings to an object to give it a switch lock."));
            else
            {
                locks.Children.Add(owner.Hint("To open a gate with a lever, use Actions. Set a lock here only if the object must wait for a switch before any use."));
                var picker = Options("Object to lock", objects.Select(o => new Choice(o.Id, $"{o.Name} · {o.Cell}")).ToList(), current.Id);
                locks.Children.Add(owner.Labeled("Object to lock", picker));
                var slot = new ContentControl();
                locks.Children.Add(slot);
                void ShowLock(DungeonObject obj)
                {
                    var path = obj.Passage!;
                    var choices = dungeon.Objects.Where(o => o.Kind == DungeonObjectKind.Switch && o != obj)
                        .Select(o => new Choice(o.Id, $"{o.Name} · {o.Cell}")).ToList();
                    choices.Insert(0, new Choice("", "None"));
                    if (!choices.Any(c => Equals(c.Value, path.Switch)))
                        choices.Add(new Choice(path.Switch, "Missing switch"));
                    var required = Options("Unlock with", choices, path.Switch);
                    required.SelectionChanged += (_, _) =>
                    {
                        if (required.SelectedValue is not string id || id == path.Switch) return;
                        path.Switch = id;
                        lockTarget = obj.Id;
                        Changed();
                        RenderInspector();
                    };
                    slot.Content = owner.Labeled("Unlock with", required);
                }
                picker.SelectionChanged += (_, _) =>
                {
                    if (picker.SelectedValue is string id && objects.FirstOrDefault(o => o.Id == id) is { } obj)
                    {
                        lockTarget = obj.Id;
                        ShowLock(obj);
                    }
                };
                ShowLock(current);
            }
            var tabs = Tabs(("Actions", Page(RuleSettings(dungeon))), ("Switch locks", Page(locks)));
            tabs.SelectedIndex = inspectorTab == 2 && lockTarget != null ? 1 : 0;
            tabs.SelectionChanged += (_, args) =>
            {
                if (args.Source == tabs && tabs.SelectedIndex == 0) lockTarget = null;
            };
            return tabs;
        }

        private StackPanel RuleSettings(DungeonDefinition dungeon)
        {
            var panel = new StackPanel();
            if (!dungeon.Rules.Contains(activeRule!))
                activeRule = dungeon.Rules.FirstOrDefault();
            var selector = new ComboBox { ItemsSource = dungeon.Rules.Select((rule, i) =>
                new RuleChoice(rule, $"Rule {i + 1} · {TriggerLabel(rule.Trigger)} → {ActionLabel(rule.Action)}")).ToArray(),
                DisplayMemberPath = nameof(RuleChoice.Label), SelectedValuePath = nameof(RuleChoice.Rule), SelectedValue = activeRule };
            selector.SelectionChanged += (_, _) =>
            {
                if (selector.SelectedValue is DungeonRule current && current != activeRule)
                {
                    activeRule = current;
                    RenderInspector();
                }
            };
            panel.Children.Add(owner.Labeled("Dungeon rules", selector));
            panel.Children.Add(Buttons(owner.Button("+ Rule", () =>
            {
                activeRule = new() { Id = Id() };
                dungeon.Rules.Add(activeRule);
                Changed();
                RenderInspector();
            }), owner.Button("Remove rule", () =>
            {
                if (activeRule is null)
                    return;
                dungeon.Rules.Remove(activeRule);
                activeRule = null;
                Changed();
                RenderInspector();
            })));
            if (activeRule is not { } entry)
            {
                panel.Children.Add(owner.Hint("Add a rule to connect an interaction, a walk-on trigger, or a fight to a dungeon action."));
                return panel;
            }

            var props = Editable(entry);
            var triggers = Enum.GetValues<DungeonTrigger>();
            var trigger = Options("When", triggers.Select(value => new Choice(value, TriggerLabel(value))), entry.Trigger);
            var action = Options("Then", Enum.GetValues<DungeonAction>().Select(value => new Choice(value, ActionLabel(value))), entry.Action);
            trigger.SelectionChanged += (_, _) =>
            {
                if (trigger.SelectedValue is DungeonTrigger value && value != entry.Trigger)
                {
                    entry.Trigger = value;
                    entry.SourceId = "";
                    entry.DialogueScriptId = null;
                    entry.DialogueChoiceId = null;
                    Changed();
                    RenderInspector();
                }
            };
            action.SelectionChanged += (_, _) =>
            {
                if (action.SelectedValue is DungeonAction value && value != entry.Action)
                {
                    entry.Action = value;
                    entry.TargetId = "";
                    Changed();
                    RenderInspector();
                }
            };
            props.Children.Add(owner.Labeled("When", trigger));
            if (entry.Trigger == DungeonTrigger.GroupDefeated)
                Fields(props, ("Enemy group name", nameof(entry.Group), false));
            else if (entry.Trigger == DungeonTrigger.EncounterDefeated)
                props.Children.Add(EncounterControl("Defeated encounter", dungeon, entry.SourceId, id => entry.SourceId = id));
            else if (entry.Trigger == DungeonTrigger.DialogueChoice)
                AddDialogueRuleControls(props, dungeon, entry);
            else if (entry.Trigger == DungeonTrigger.WalkOn)
            {
                props.Children.Add(ObjectControl("Walk-on object", dungeon.Objects, entry.SourceId, id => entry.SourceId = id));
                props.Children.Add(owner.Hint("The rule fires each time a player steps onto the object's footprint. Keep its tiles walkable."));
            }
            else
            {
                var sources = dungeon.Objects.Where(obj => entry.Trigger == DungeonTrigger.EnemyDefeated
                    ? obj.Kind == DungeonObjectKind.Enemy
                    : obj.Interactable || obj.Kind is DungeonObjectKind.Npc or DungeonObjectKind.Quest or DungeonObjectKind.Switch);
                props.Children.Add(ObjectControl("Trigger object", sources, entry.SourceId, id => entry.SourceId = id));
            }
            props.Children.Add(ObjectControl("Prerequisite for this rule", dungeon.Objects.Where(obj => obj.Kind == DungeonObjectKind.Switch),
                entry.RequiredSwitchId ?? "", id => entry.RequiredSwitchId = id.Length == 0 ? null : id));
            props.Children.Add(owner.Labeled("Then", action));
            var targets = entry.Action switch
            {
                DungeonAction.SetDisposition => dungeon.Objects.Where(obj => obj.Kind == DungeonObjectKind.Enemy),
                DungeonAction.Move => dungeon.Objects.AsEnumerable(),
                _ => dungeon.Objects.Where(obj => obj.HasInteractiveStates)
            };
            if (entry.Action == DungeonAction.StartEncounter)
                props.Children.Add(EncounterControl("Encounter to start", dungeon, entry.TargetId, id => entry.TargetId = id));
            else
                props.Children.Add(ObjectControl("Target object", targets, entry.TargetId, id => entry.TargetId = id));
            if (entry.Action == DungeonAction.Move)
                props.Children.Add(owner.Hint($"Destination · {entry.Destination}. Use Tools → Rule destination to change it."));
            if (entry.Action == DungeonAction.SetDisposition)
                props.Children.Add(EnumControl<DungeonDisposition>("New disposition", nameof(entry.Disposition)));
            panel.Children.Add(props);
            return panel;
        }

        private FrameworkElement ObjectControl(string label, IEnumerable<DungeonObject> objects, string id, Action<string> select)
        {
            var choices = new List<Choice> { new("", "None") };
            choices.AddRange(objects.Select(obj => new Choice(obj.Id, $"{obj.Name} · {obj.Cell}")));
            var picker = Options(label, choices, id);
            picker.SelectionChanged += (_, _) =>
            {
                if (picker.SelectedValue is string value)
                {
                    select(value);
                    Changed();
                }
            };
            return owner.Labeled(label, picker);
        }

        private static ComboBox Options(string label, IEnumerable<Choice> options, object selected) => new()
        {
            ItemsSource = options.ToArray(), SelectedValue = selected, SelectedValuePath = nameof(Choice.Value),
            DisplayMemberPath = nameof(Choice.Label), ToolTip = label
        };

        private void Check(StackPanel panel, string label, string field)
        {
            var check = new CheckBox { Content = label, Margin = new Thickness(0, 6, 0, 2) };
            check.SetBinding(ToggleButton.IsCheckedProperty, Edit(field));
            panel.Children.Add(check);
        }

        private FrameworkElement EnumControl<T>(string label, string field) where T : struct, Enum
        {
            var box = new ComboBox { ItemsSource = Enum.GetValues<T>() };
            box.SetBinding(Selector.SelectedItemProperty, Edit(field));
            return owner.Labeled(label, box);
        }

        private static string TriggerLabel(DungeonTrigger value) => value switch
        {
            DungeonTrigger.Interact => "Player interacts", DungeonTrigger.EnemyDefeated => "Enemy defeated",
            DungeonTrigger.EncounterDefeated => "Encounter defeated", DungeonTrigger.DialogueChoice => "Player chooses a dialogue reply",
            DungeonTrigger.WalkOn => "Player walks onto object",
            _ => "Enemy group defeated"
        };

        private static string ActionLabel(DungeonAction value) => value switch
        {
            DungeonAction.Open => "Open or activate", DungeonAction.Close => "Close or deactivate", DungeonAction.Toggle => "Toggle state",
            DungeonAction.Move => "Move object", DungeonAction.StartEncounter => "Start encounter", _ => "Change enemy disposition"
        };
        private sealed record Choice(object Value, string Label);
        private sealed record RuleChoice(DungeonRule Rule, string Label);
    }
}
