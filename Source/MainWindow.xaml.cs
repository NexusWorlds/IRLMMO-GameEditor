using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow : Window
{
    private ContentSnapshot baseline = new();
    private ContentSnapshot working = new();
    private string? draftPath;
    private string? avatarDirectory;
    private string? androidDirectory;
    private bool ready;
    private bool graphLayoutDirty;
    private Dictionary<string, Dictionary<string, GraphPosition>> graphLayouts = new(StringComparer.Ordinal);

    private const int NpcSection = 0;
    private const int ItemSection = 1;
    private const int QuestSection = 2;
    private const int StoryDialogueSection = 3;
    private const int StoryboardSection = 4;
    private const int EnemiesSection = 5;

    public MainWindow()
    {
        InitializeComponent();
        InstallPageGuides();
        InitializeWindowPlacement();
        Loaded += (_,_)=>StartAudit();
        ready = true;
        try
        {
            RestoreWorkspace();
        }
        catch (Exception error) when (IsFileError(error))
        {
            ReportError(error);
        }

        SetAndroidDirectory(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "IRLMMO.Android")));
        if (androidDirectory is null)
            SetAndroidDirectory(@"D:\_Projects\IRLMMO\IRLMMO.Android");
        if (avatarDirectory is null)
        {
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current is not null && avatarDirectory is null)
            {
                SetAndroidDirectory(Path.Combine(current.FullName, "IRLMMO.Android"));
                current = current.Parent;
            }
        }
    }

    private void InstallSnapshot(ContentSnapshot snapshot, string path)
    {
        InstallDocument(snapshot, ContentFiles.Copy(snapshot), path);
    }
    private void InstallDocument(ContentSnapshot original, ContentSnapshot draft, string? path,
        Dictionary<string, Dictionary<string, GraphPosition>>? layouts = null, Storyboard? board = null, DungeonProject? dungeons = null, List<IRLMMO.Authoring.Award>? catalogue = null)
    {
        selectedOffers.Clear();
        ResetRecordWorkspaces();
        graphLayouts = layouts ?? new(StringComparer.Ordinal);
        graphLayoutDirty = false;
        storyboard = board ?? new Storyboard();
        awards = ResolveAwards(original, catalogue);
        dungeonProject = dungeons ?? new DungeonProject();
        dungeonWorkspace = null;
        storyboardDirty = false;
        returnToStoryboard = false;
        PetCatalogue.IncludeDefaults(original, draft);
        baseline = original;
        working = draft;
        draftDirty = true;
        persistedPending = null;
        draftPath = path;
        SnapshotLabel.Text = working.Source + "  ·  " + working.Revision;
        NavigateTo(NpcSection);
        RefreshFooter();
        Status.Text = path is null ? "Snapshot opened. Edits stay in this workspace until you export." :
            $"Draft opened · {Path.GetFileName(path)}";
    }

    private void SectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ready && !syncingNavigation && SectionId(Navigation.SelectedItem) is int section)
            NavigateTo(section);
    }

    private void JumpTo(int section, string id, string? fromNpc = null, string? fromTab = null)
    {
        var back = fromNpc is null ? ((string NpcId, string Tab)?)null : (fromNpc, fromTab ?? "Profile");
        NavigateTo(section, id, back);
    }

    private void BackToNpcClick(object sender, RoutedEventArgs e)
    {
        if (returnToStoryboard)
        {
            NavigateTo(StoryboardSection);
            return;
        }
        if (returnToNpc is not { } target || !NavigateTo(NpcSection, target.NpcId))
            return;
        if (recordTabs is { } tabs)
            tabs.SelectedItem = tabs.Items.OfType<TabItem>().FirstOrDefault(t => Equals(t.Header, target.Tab)) ?? tabs.Items[0];
    }

    private void OpenSnapshotClick(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog
        {
            Title = "Open a content snapshot",
            Filter = "Content snapshots (*.json)|*.json"
        };
        if (picker.ShowDialog(this) != true)
            return;

        RunFileAction(() =>
        {
            var snapshot = ContentFiles.OpenSnapshot(picker.FileName);
            if (PersistBeforeSwitch())
            {
                InstallSnapshot(snapshot, storage.NewDraftPath("Snapshot"));
                PersistDraft();
            }
        });
    }

    private void OpenDraftClick(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog
        {
            Title = "Open a saved editor draft",
            InitialDirectory = storage.DraftsDirectory,
            Filter = "Editor drafts (*.draft.json)|*.draft.json|JSON files (*.json)|*.json"
        };
        if (picker.ShowDialog(this) != true)
            return;

        RunFileAction(() =>
        {
            if (PersistBeforeSwitch())
                OpenDraft(picker.FileName);
        });
    }

    private void SaveDraftClick(object sender, RoutedEventArgs e) => SaveDraft();

    private bool SaveDraft()
    {
        if (!CommitEdits() || (HasPendingRecord() && !SaveCurrentRecord()))
            return false;

        return RunFileAction(() =>
        {
            PersistDraft();
            Status.Text = $"Draft saved · {Path.GetFileName(draftPath)}";
        });
    }
    private void ReviewClick(object sender, RoutedEventArgs e)
    {
        if (!ResolveRecordEdit() || !CommitEdits())
            return;

        var (changes, dungeonOnly) = ContentFiles.WorldChanges(baseline, working, dungeonProject.Dungeons);
        var errors = ContentFiles.Validate(working);
        errors.AddRange(DungeonQuestRules.Errors(working,dungeonProject));
        var groups=WorldReview.Build(baseline,working,dungeonProject.Dungeons,awards);
        var ready=groups.Where(g=>g.Reason==null).Select(g=>g.Caption).ToHashSet();
        var direct=changes.Where(c=>ready.Contains(c.Category+" / "+c.Id)).Select(c=>$"{c.Operation}  {c.Category}  {c.Id}").ToList();
        var manual=changes.Where(c=>!ready.Contains(c.Category+" / "+c.Id)).Select(c=>$"{c.Operation}  {c.Category}  {c.Id}").ToList();
        direct.AddRange(groups.Where(g=>g.Reason==null&&g.Edits.Any(e=>e.Kind=="achievement")).Select(g=>g.Caption));
        static string Lines(List<string> items)=>items.Count==0?"None":string.Join(Environment.NewLine,items);
        var summary = $"Draft baseline  {baseline.Revision}\n\nDIRECT TO SERVER   /   Publish world\n"+Lines(direct)
            +"\n\nCLIENT PACKS   /   Prepare content\n"+(releaseCentre?.PackSummary()??"Run Prepare preview to compare artwork, audio and layouts with both builds.")
            +"\n\nMANUAL   /   Individual exports\n"+Lines(manual);
        if (dungeonOnly > 0)
            summary += Environment.NewLine + Environment.NewLine +
                $"{dungeonOnly} new dungeon-only record(s) travel with the dungeon ZIP.";
        if (errors.Count > 0)
            summary += Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, errors);

        var originalAwards=SnapshotAwards(baseline);
        var changedAwards=awards.Where(row=>JsonSerializer.Serialize(row)!=JsonSerializer.Serialize(originalAwards.Find(o=>o.Key==row.Key)))
            .Select(row=>row.Title).Concat(originalAwards.Where(o=>awards.All(r=>r.Key!=o.Key)).Select(o=>"Omitted "+o.Title)).ToList();
        if(changedAwards.Count>0)summary+="\n\nAchievements • compared to the snapshot or bundled defaults\n"+string.Join("\n",changedAwards);
        foreach(var map in dungeonProject.Dungeons)
            if(map.PartyPolicy is {} policy)summary+=$"\nDungeon ZIP • {map.Name} • {policy.Summary()}";
        ShowText("Review changes", summary);
    }

    private void ExportClick(object sender, RoutedEventArgs e) => NavigateTo(15);

    private void ExportWorld()
    {
        if (!ResolveRecordEdit() || !CommitEdits())
            return;

        var (changes, dungeonOnly) = ContentFiles.WorldChanges(baseline, working, dungeonProject.Dungeons);
        var errors = ContentFiles.Validate(working);
        errors.AddRange(DungeonQuestRules.Errors(working,dungeonProject));
        if (errors.Count > 0)
        {
            ShowText("Fix these links or fields before exporting", string.Join(Environment.NewLine, errors));
            return;
        }
        if (changes.Count == 0)
        {
            Status.Text = dungeonOnly > 0 ? "The remaining changes belong to dungeons. Export the dungeon ZIP to include them."
                : storyboard.Beats.Count > 0 ? "There are no game content changes to export. Your storyboard stays in the draft."
                : "There are no content changes to export.";
            return;
        }

        var picker = new SaveFileDialog
        {
            Title = "Export content changes for review",
            Filter = "Change packages (*.changes.json)|*.changes.json",
            FileName = "IRLMMO-Content.changes.json"
        };

        if (picker.ShowDialog(this) == true)
            RunFileAction(() =>
            {
                ContentFiles.Export(picker.FileName, baseline, working, changes);
                Status.Text = $"Exported {changes.Count} changed record(s) · {Path.GetFileName(picker.FileName)}";
            });
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!ready)
            return;
        e.Cancel = (EditorHost.Content is SeasonWorkspace seasons && !seasons.CanLeave()) ||
            (EditorHost.Content is FurnitureWorkshop furniture && !furniture.CanLeave()) || !PersistBeforeSwitch();
        if (!e.Cancel)
        {
            releaseCentre?.Close();
            SaveWindowPlacement();
            draftTimer.Stop();
        }
    }
    private bool CommitEdits()
    {
        var controls = advancedWindow is null ? Descendants(this) : Descendants(this).Concat(Descendants(advancedWindow));
        foreach (var grid in controls.OfType<DataGrid>().Where(grid => !grid.IsReadOnly))
        {
            if (!grid.CommitEdit(DataGridEditingUnit.Cell, true) || !grid.CommitEdit(DataGridEditingUnit.Row, true))
            {
                Status.Text = "Correct the highlighted value before continuing.";
                return false;
            }
        }

        if (controls.OfType<FrameworkElement>().Any(Validation.GetHasError))
        {
            Status.Text = "Correct the highlighted value before continuing.";
            return false;
        }
        return true;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    private bool RunFileAction(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception error) when (IsFileError(error))
        {
            ReportError(error);
            return false;
        }
    }

    private static bool IsFileError(Exception error) =>
        error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException;

    private void ReportError(Exception error)
    {
        Status.Text = error.Message;
        MessageBox.Show(this, error.Message, "IRLMMO Game Editor", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void ShowText(string title, string text)
    {
        var box = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(16)
        };
        new Window
        {
            Title = title, Width = 620, Height = 420, Owner = EditorDialogOwner, Content = box,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        }.ShowDialog();
    }

    private static string NewId(string prefix) => prefix + "_" + Guid.NewGuid().ToString("N")[..12];

    private static T Add<T>(ICollection<T> items, T item)
    {
        items.Add(item);
        return item;
    }
}
