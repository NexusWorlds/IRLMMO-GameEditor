using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private readonly Dictionary<CatalogueKind, RecordWorkspaceView> workspaces = [];
    private readonly Dictionary<CatalogueKind, string> lastRecords = [];
    private ContentRecord? recordEdit;
    private TabControl? recordTabs;
    private Action<ContentRecord>? afterCreation;
    private (string NpcId, string Tab)? returnToNpc;
    private Window? advancedWindow;
    private string? questFromDialogue;
    private int activeSection = -1;
    private bool syncingNavigation;

    private CatalogueKind ActiveKind => (CatalogueKind)activeSection;
    private RecordWorkspaceView? ActiveWorkspace => workspaces.GetValueOrDefault(ActiveKind);

    private void ResetRecordWorkspaces()
    {
        workspaces.Clear();
        questCatalogue=null;
        serverSettingsWorkspace = null;
        lastRecords.Clear();
        recordEdit = null;
        recordTabs = null;
        afterCreation = null;
        returnToNpc = null;
        activeSection = -1;
    }

    private IList Records(CatalogueKind kind) => kind switch
    {
        CatalogueKind.Npc => working.Npcs,
        CatalogueKind.Quest => QuestCatalogue(),
        CatalogueKind.StoryDialogue => working.StoryDialogues,
        CatalogueKind.Enemy => working.Enemies,
        CatalogueKind.PlayerClass => working.Classes,
        CatalogueKind.Recipe => working.Recipes,
        CatalogueKind.ServerSetting => working.ServerSettings,
        _ => working.Items
    };

    private ContentRecord? FindRecord(CatalogueKind kind, string id) =>
        Records(kind).Cast<ContentRecord>().FirstOrDefault(record => record.Id == id);

    private bool NavigateTo(int section, string? id = null, (string NpcId, string Tab)? back = null)
    {
        if (section == activeSection && id is null)
            return true;
        if (EditorHost.Content is SeasonWorkspace seasons && !seasons.CanLeave()) { SetNavigation(activeSection); return false; }
        if (EditorHost.Content is FurnitureWorkshop furniture && !furniture.CanLeave()) { SetNavigation(activeSection); return false; }
        if(activeSection is 14 or 6 && !CommitEdits())
        {
            SetNavigation(activeSection);
            return false;
        }
        if(section==QuestSection && activeSection!=QuestSection)InvalidateQuestCatalogue();
        var isCatalogue = Enum.IsDefined((CatalogueKind)section);
        var chosen = isCatalogue && id is not null ? FindRecord((CatalogueKind)section, id) : null;
        var focusChanged = section != activeSection || (chosen is not null && chosen.Id != recordEdit?.Id);
        if (focusChanged && !ResolveRecordEdit())
        {
            SetNavigation(activeSection);
            ActiveWorkspace?.SelectRecord(recordEdit?.Id);
            return false;
        }

        if (focusChanged)
        {
            recordEdit = null;
            afterCreation = null;
            returnToNpc = back;
            returnToStoryboard = false;
        }
        else if (back is not null)
            returnToNpc = back;

        activeSection = section;
        UpdatePageGuide(section);
        SetNavigation(section);
        UpdateBackButton();
        if (!isCatalogue)
        {
            RecordName.ClearValue(TextBlock.TextProperty);
            RecordName.Text = section switch
            {
                StoryboardSection => "Storyboard",
                UiEditorSection => "UI Editor",
                TutorialEditorSection => "Tutorial Editor",
                LibrarySection => "Asset Library",
                AuditSection => "Content Audit",
                14 => "Achievements", 15 => "Release Centre",
                16 => "Seasonal Events",
                17 => "Furniture & Decorations",
                _ => "Map Editor"
            };
            RecordId.Text = "";
            EditorHost.Content = section switch
            {
                StoryboardSection => BuildStoryboard(),
                UiEditorSection => OpenUiEditor(),
                TutorialEditorSection => OpenTutorialEditor(),
                LibrarySection => BuildLibrary(false),
                AuditSection => BuildLibrary(true),
                14 => AwardPage(), 15 => DeploymentPage(),
                16 => OpenSeasons(),
                17 => new FurnitureWorkshop(androidDirectory,storage.DraftsDirectory,working),
                _ => dungeonWorkspace ??= BuildDungeonWorkspace()
            };
            return true;
        }

        var kind = ActiveKind;
        if (!workspaces.TryGetValue(kind, out var workspace))
        {
            ContentAudit? portraits=null;
            workspace = new RecordWorkspaceView(kind, Records(kind), entry =>entry is Item item
                ?GetIconCatalogue()?.ForItem(item)?.Thumbnail:(portraits??=Audit()).Record(entry)?.Picture);
            workspace.Loaded+=(_,_)=>portraits=null;
            if(kind!=CatalogueKind.ServerSetting)workspace.EnableUsage(Audit,()=>{
                if(recordEdit!=null&&Audit().Record(recordEdit) is {} row)Inspect(row);
            });
            workspaces.Add(kind, workspace);
            workspace.RecordSelected += record => NavigateTo((int)kind, record.Id, returnToNpc);
            workspace.SaveRequested += () => SaveCurrentRecord();
            workspace.RevertRequested += RevertCurrentRecord;
            workspace.NewRequested += () => BeginNewRecord();
            workspace.AdvancedRequested += () => OpenAdvancedEditor();
        }
        if (recordEdit is null)
        {
            var target = chosen ?? LastRecord(kind);
            recordEdit = target is null ? null : MarketEditor.ForEditing(target,State);
            if (target is not null)
                lastRecords[kind] = target.Id;
        }
        workspace.Reload(recordEdit?.Id);
        workspace.SelectRecord(recordEdit?.Id, reveal: id is not null);
        EditorHost.Content = kind == CatalogueKind.ServerSetting ? SettingsWorkspace(workspace) : workspace;
        RenderRecordCard();
        return true;
    }

    private ContentRecord? LastRecord(CatalogueKind kind) =>
        (lastRecords.TryGetValue(kind, out var id) ? FindRecord(kind, id) : null) ??
        Records(kind).Cast<ContentRecord>().FirstOrDefault(record => record is not StoryDialogue { IsNpcChapter: true });

    // Keep record/category IDs independent of where their rows are displayed.
    private static int? SectionId(object? item) => item is ListBoxItem row && int.TryParse(row.Tag?.ToString(), out var id) ? id : null;

    private void SetNavigation(int section)
    {
        syncingNavigation = true;
        try { Navigation.SelectedItem = Navigation.Items.OfType<ListBoxItem>().FirstOrDefault(row => SectionId(row) == section); }
        finally { syncingNavigation = false; }
    }

    private void BeginNewRecord(ContentRecord? record = null, Action<ContentRecord>? onSave = null)
    {
        if (!ResolveRecordEdit())
            return;

        recordEdit = record ?? ActiveKind switch
        {
            CatalogueKind.Npc => new Npc { Id = NewId("npc"), Name = "New NPC" },
            CatalogueKind.Quest => new Quest { Id = NewId("quest"), Name = "New quest" },
            CatalogueKind.StoryDialogue => new StoryDialogue { Id = NewId("story_dialogue"), Name = "New story popup" },
            CatalogueKind.Enemy => new Enemy
              {
                  Id = NewId("enemy"), Name = "New enemy", IsWorldSpawnEligible=false, Stats = new EnemyStats
                  {
                      Scaling = working.EnemyBaseStatsByLevel is { Count: > 0 } ? new EnemyScaling { ArchetypeId = "brawler" } : null
                  }
              },
            CatalogueKind.Recipe => new Recipe { Id = NewId("recipe"), Name = "New recipe" },
            _ => new Item { Id = NewId("item"), Name = "New item" }
        };
        StartWorldRecord(recordEdit,baseline);
        afterCreation = onSave;
        ActiveWorkspace?.SelectRecord(null);
        RenderRecordCard();
    }

    private void BeginLinkedRecord(Npc source, CatalogueKind kind, string tab)
    {
        var sourceId = source.Id;
        if (!ResolveRecordEdit())
            return;
        if (FindRecord(CatalogueKind.Npc, sourceId) is not Npc)
        {
            Status.Text = "Save the NPC before creating linked content.";
            return;
        }

        if (!NavigateTo((int)kind, back: (sourceId, tab)))
            return;

        if (kind == CatalogueKind.Item)
        {
            BeginNewRecord(new Item { Id = NewId("item"), Name = "New shop item" }, LinkNewRecordToNpc(kind, sourceId));
        }
        else
        {
            BeginNewRecord(new Quest { Id = NewId("quest"), Name = "New NPC quest",
                OfferNpcId = sourceId, TurnInNpcId = sourceId }, LinkNewRecordToNpc(kind, sourceId));
        }
    }

    private Action<ContentRecord> LinkNewRecordToNpc(CatalogueKind kind, string sourceId) => record =>
    {
        if (FindRecord(CatalogueKind.Npc, sourceId) is not Npc npc)
            return;

        if (kind == CatalogueKind.Item)
        {
            var target=IRLMMO.Authoring.ShopRules.Seasonal(sourceId)?(Npc)MarketEditor.ForEditing(npc,State):npc;
            var offer = Add(target.Shop, new ShopOffer { Id = NewId("offer"), ItemId = record.Id, CurrencyType=IRLMMO.Authoring.ShopRules.Seasonal(sourceId)?"frostlight":"gold" });
            if(target!=npc)MarketEditor.Save(State,working,target,npc);
            selectedOffers[npc.Id] = offer.Id;
        }
        else if (kind == CatalogueKind.Quest)
        {
            Add(npc.Quests, new ContentLink { TargetId = record.Id });
        }
    };
    private ContentRecord? CommittedRecord() => recordEdit is null ? null : FindRecord(ActiveKind, recordEdit.Id);

    private bool HasPendingRecord()
    {
        if (recordEdit is null)
            return false;

        return CommittedRecord() is not { } stored || !MarketEditor.Matches(stored, recordEdit,State) ||
               (ActiveWorkspace?.IsVisible == true &&
                Descendants(ActiveWorkspace).OfType<FrameworkElement>().Any(Validation.GetHasError));
    }

    private bool ResolveRecordEdit()
    {
        if (!HasPendingRecord())
            return true;

        // Valid cards follow the user between sections. Keep incomplete cards recoverable.
        if(SaveCurrentRecord())return true;
        if(MessageBox.Show(this,"Discard this incomplete record and leave the page?","Unsaved fields",
            MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
        RevertCurrentRecord();
        return true;
    }

    private bool SaveCurrentRecord()
    {
        if (recordEdit is not { } edit)
            return true;
        if (!CommitEdits())
            return false;

        var issues = edit switch
        {
            Item item => ContentFiles.ValidateItem(item).ToArray(),
            Npc npc => ContentFiles.ValidatePlacement(npc).ToArray(),
            Enemy enemy => ContentFiles.ValidateEnemy(enemy, working).ToArray(),
            PlayerClass => ContentFiles.ValidateClassRecord(edit).ToArray(),
            Recipe recipe => ContentFiles.ValidateRecipe(recipe, working)
                .Concat(ContentFiles.ValidateRecipeLearningSource(recipe, CommittedRecord() as Recipe, working)).ToArray(),
            ServerSetting setting => ContentFiles.ValidateSetting(setting).ToArray(),
            _ => Array.Empty<string>()
        };
        if (edit is not Item && string.IsNullOrWhiteSpace(edit.Name))
            issues = [.. issues, "Enter a name."];
        if (issues.Length > 0)
        {
            ActiveWorkspace?.SetStatus("Correct this record's fields before saving.");
            ShowText("Fix these fields", string.Join(Environment.NewLine, issues));
            return false;
        }

        var committed = CommittedRecord();
        if (committed is not null && MarketEditor.Matches(committed, edit,State))
        {
            ActiveWorkspace?.SetStatus("Already saved in the workspace.");
            return true;
        }

        if(edit is Quest {Festival:not null} seasonal){
            try{
                SeasonalQuests.Save(State,working,[seasonal]);
                var cards=FestivalCards().ToArray();
                var list=QuestCatalogue();
                ActiveWorkspace!.Reload(edit.Id,()=>{
                    foreach(var card in cards){
                        int index=list.IndexOf(list.Single(q=>q.Id==card.Id));
                        list[index]=card;
                    }
                });
                recordEdit=ContentFiles.CopyRecord(list.Single(q=>q.Id==edit.Id));
                RenderRecordCard(recordTabs?.SelectedIndex??0);
                draftDirty=true;
                PersistDraftQuietly();
                Status.Text="Quest saved. Sync Frostlight settings to publish the text.";
                return true;
            }catch(System.IO.InvalidDataException ex){ShowText("Check the quest",ex.Message);return false;}
        }
        var copy = ContentFiles.CopyRecord(edit);
        if(copy is Npc vendor && committed is Npc stored && IRLMMO.Authoring.ShopRules.Seasonal(vendor.Id)){
            try { MarketEditor.Save(State,working,vendor,stored); }
            catch(System.IO.InvalidDataException ex){ShowText("Check the shop",ex.Message);return false;}
        }
        var records = Records(ActiveKind);
        var update = () =>
        {
            if(copy is Quest quest){
                if(committed is Quest original)working.Quests[working.Quests.IndexOf(original)]=quest;
                else working.Quests.Add(quest);
            }
            if (committed is null)
                records.Add(copy);
            else
                records[records.IndexOf(committed)] = copy;
        };
        if (ActiveWorkspace is { } workspace)
            workspace.Reload(copy.Id, update);
        else
            update();

        lastRecords[ActiveKind] = copy.Id;
        var onSave = afterCreation;
        afterCreation = null;
        onSave?.Invoke(copy);
        draftDirty = true;
        PersistDraftQuietly();

        ActiveWorkspace?.SetStatus("Saved to the workspace.");
        Status.Text = IRLMMO.Authoring.ShopRules.Seasonal(copy.Id)?"Shop saved. Sync Frostlight settings to publish.":$"Saved · {copy.Name}";
        return true;
    }

    private void RevertCurrentRecord()
    {
        if (recordEdit is null)
            return;

        var committed = CommittedRecord();
        var wasNew = committed is null;
        var tab = recordTabs?.SelectedIndex ?? 0;
        committed ??= LastRecord(ActiveKind);
        recordEdit = committed is null ? null : MarketEditor.ForEditing(committed,State);
        afterCreation = null;
        RenderRecordCard(wasNew ? 0 : tab);
        ActiveWorkspace?.SelectRecord(committed?.Id);
        var message = wasNew ? "New record discarded." : "Restored the last saved values.";
        ActiveWorkspace?.SetStatus(message);
        Status.Text = message;
    }

    private void RenderRecordCard(int tabIndex = 0)
    {
        if (ActiveWorkspace is not { } workspace)
            return;

        if (recordEdit is not { } edit)
        {
            RecordName.ClearValue(TextBlock.TextProperty);
            RecordName.Text = CatalogueMetadata.Title(ActiveKind);
            RecordId.Text = "";
            recordTabs = null;
            var message = ActiveKind is CatalogueKind.PlayerClass or CatalogueKind.Recipe or CatalogueKind.ServerSetting
                ? "Pull current content from the Staff Portal to load this catalogue."
                : "Choose a record from the catalogue or create a new one.";
            workspace.SetCard(Page(Hint(message)), false, "");
            return;
        }

        RecordName.SetBinding(TextBlock.TextProperty, new Binding(nameof(ContentRecord.CatalogueName)) { Source = edit });
        RecordId.Text = edit.Id;
        recordTabs = edit switch
        {
            Item item => ItemEditor(item),
            Npc npc => NpcEditor(npc),
            Quest quest => QuestEditor(quest),
            StoryDialogue story => StoryDialogueEditor(story),
            Enemy enemy => EnemyEditor(enemy),
            PlayerClass playerClass => PlayerClassEditor(playerClass),
            Recipe recipe => RecipeEditor(recipe),
            ServerSetting setting => ServerSettingEditor(setting),
            _ => throw new InvalidOperationException("Unsupported content record.")
        };
        MarkRecord(recordTabs, edit);
        recordTabs.SelectedIndex = Math.Clamp(tabIndex, 0, recordTabs.Items.Count - 1);
        recordTabs.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, _) => RefreshRecordStatus()));
        recordTabs.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent,
            new RoutedEventHandler((_, _) => RefreshRecordStatus()));
        workspace.SetCard(recordTabs, true, "");
        RefreshRecordStatus();
    }

    private void RefreshRecordStatus()
    {
        if (recordEdit is not null)
            ActiveWorkspace?.SetStatus(CommittedRecord() is null ? "New record · Save to add it to the catalogue."
                : HasPendingRecord() ? "Unsaved changes." : "Saved record.");
    }

    private void OpenAdvancedEditor(string? selectedNode = null)
    {
        if (recordEdit is not (DialogueScript or Quest or Enemy) || !CommitEdits())
            return;

        if (recordEdit is StoryDialogue { IsNpcChapter: false } story)
        {
            PreviewStoryPopup(story, selectedNode);
            return;
        }

        var edit = recordEdit;
        IReadOnlyList<StoryDialogue> chapterEdits = [];
        npcSeasonEdits=[];
        npcSeasonGreeting=null;
        var (graph, title) = edit switch
        {
            Quest {Festival:not null} q => ((FrameworkElement)Tabs(("Quest flow",QuestGraph(q)),("Dialogue",SeasonalWords(q))),"Advanced Quest Editor"),
            Quest quest => (QuestGraph(quest), "Advanced Quest Editor"),
            Enemy enemy => ((FrameworkElement)EnemyMechanicsEditor(enemy), "Mechanics Editor"),
            Npc npc => (NpcDialogueWorkspace(npc, selectedNode, out chapterEdits), "Dialogue Editor"),
            DialogueScript script => (DialogueGraph(script, selectedNode), "Dialogue Editor"),
            _ => throw new InvalidOperationException("Unsupported advanced editor.")
        };
        MarkRecord(graph, edit);
        var popup = new Window
        {
            Title = $"{title} · {edit.CatalogueName}", Owner = this, Content = graph,
            Width = 1110, Height = 740, MinWidth = 710, MinHeight = 490,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            FontFamily = FontFamily, Foreground = Foreground
        };
        popup.Resources.MergedDictionaries.Add(Resources);
        advancedWindow = popup;
        questFromDialogue = null;
        sourceAfterAdvancedEditor = null;
        if (chapterEdits.Count > 0 || npcSeasonEdits.Length>0 || npcSeasonGreeting!=null)
        {
            popup.Closing += (_, args) =>
            {
                args.Cancel = !CommitEdits() || !ConfirmNpcChapterEdits(popup, chapterEdits) || !SaveNpcQuestWords(popup);
                if (args.Cancel)
                {
                    questFromDialogue = null;
                    sourceAfterAdvancedEditor = null;
                }
            };
        }
        popup.ShowDialog();
        advancedWindow = null;
        RenderRecordCard(recordTabs?.SelectedIndex ?? 0);
        var openSource = sourceAfterAdvancedEditor;
        sourceAfterAdvancedEditor = null;
        openSource?.Invoke();
        if (questFromDialogue is { } questId)
        {
            if (edit is Npc source)
                JumpTo(QuestSection, questId, source.Id, "Profile");
            else
                JumpTo(QuestSection, questId);
        }
    }

    private Window EditorDialogOwner => advancedWindow ?? this;

    private void OpenQuestFromDialogue(DialogueScript script, string questId)
    {
        if (advancedWindow is not null)
        {
            questFromDialogue = questId;
            advancedWindow.Close();
            return;
        }
        JumpTo(QuestSection, questId, (script as Npc)?.Id, "Profile");
    }
}

