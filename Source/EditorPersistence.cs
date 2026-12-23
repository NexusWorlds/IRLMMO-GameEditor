using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private readonly EditorStorage storage = new(AppContext.BaseDirectory);
    private readonly DispatcherTimer draftTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool draftDirty;
    private string? persistedPending;
    private DateTimeOffset? lastSync;
    private string? cachedRevision;

    private void RestoreWorkspace()
    {
        ContentSnapshot? cached = null;
        string? recovery = null;
        try
        {
            if (File.Exists(storage.SnapshotPath))
            {
                cached = ContentFiles.OpenSnapshot(storage.SnapshotPath);
                lastSync = File.GetLastWriteTimeUtc(storage.SnapshotPath);
                cachedRevision = cached.Revision;
            }
        }
        catch (Exception error) when (IsFileError(error))
        {
            recovery = $"Could not read the cached snapshot. {error.Message}";
        }

        try
        {
            var path = storage.LastDraft() ?? storage.DefaultDraftPath;
            if (File.Exists(path))
                OpenDraft(path);
            else
                InstallSnapshot(cached ?? StarterSnapshot(), storage.DefaultDraftPath);
        }
        catch (Exception error) when (IsFileError(error))
        {
            recovery = $"Could not restore the last draft. {error.Message}";
            var path = File.Exists(storage.DefaultDraftPath) ? storage.NewDraftPath("Recovered") : storage.DefaultDraftPath;
            InstallSnapshot(cached ?? StarterSnapshot(), path);
        }
        if (recovery is not null)
            Status.Text = recovery;
        RefreshFooter();
        draftTimer.Tick += (_, _) => PersistDraftQuietly();
        draftTimer.Start();
    }

    private static ContentSnapshot StarterSnapshot() =>
        ContentFiles.OpenSnapshot(Path.Combine(AppContext.BaseDirectory, "starter-content.json"));

    private void OpenDraft(string path)
    {
        var draft = ContentFiles.OpenDraft(path);
        var pending = draft.PendingRecord is { } edit ? ContentFiles.ReadPendingRecord(edit, draft.Working) : null;
        InstallDocument(draft.Baseline, draft.Working, path, draft.GraphLayouts, draft.Storyboard, draft.Dungeons, draft.Achievements);
        if (pending is not null && draft.PendingRecord is { } record)
        {
            var section = record.Section;
            var tab = record.Tab;
            if (pending is ClassAbility ability && draft.Working.Classes.FirstOrDefault(entry => entry.Id == ability.ClassId) is { } owner)
            {
                var copy = (PlayerClass)ContentFiles.CopyRecord(owner);
                var saved = copy.Abilities.FirstOrDefault(entry => entry.Id == ability.Id);
                if (saved is null)
                    copy.Abilities.Add(ability);
                else
                    copy.Abilities[copy.Abilities.IndexOf(saved)] = ability;
                pending = copy;
                section = (int)CatalogueKind.PlayerClass;
                tab = 2;
            }
            NavigateTo(section, pending.Id);
            recordEdit = pending;
            returnToNpc = record.LinkedNpcId is { } npcId ? (npcId, record.LinkedNpcTab ?? "Profile") : null;
            afterCreation = record.LinkedNpcId is { } sourceId ? LinkNewRecordToNpc((CatalogueKind)record.Section, sourceId) : null;
            ActiveWorkspace?.SelectRecord(CommittedRecord()?.Id);
            UpdateBackButton();
            RenderRecordCard(tab);
        }
        storage.RememberDraft(path);
    }

    private void SaveDraftAsClick(object sender, RoutedEventArgs e)
    {
        var picker = new SaveFileDialog
        {
            Title = "Save a copy as a new draft",
            InitialDirectory = storage.DraftsDirectory,
            Filter = "Editor drafts (*.draft.json)|*.draft.json",
            FileName = "New draft.draft.json"
        };
        if (picker.ShowDialog(this) != true || !PersistBeforeSwitch())
            return;
        RunFileAction(() =>
        {
            WriteDraft(picker.FileName, CapturePending());
            draftPath = picker.FileName;
            RefreshFooter();
            Status.Text = $"Now editing {Path.GetFileName(draftPath)}";
        });
    }

    private PendingRecordDraft? CapturePending()
    {
        if (recordEdit is not { } edit)
            return null;
        if (CommittedRecord() is { } committed && ContentFiles.RecordsMatch(committed, edit))
            return null;

        var link = afterCreation is null ? null : returnToNpc;
        return new(activeSection, recordTabs?.SelectedIndex ?? 0, ContentFiles.SerializeRecord(edit),
            link?.NpcId, link?.Tab);
    }

    private bool PersistBeforeSwitch() => CommitEdits() && RunFileAction(PersistDraft);

    private void PersistDraftQuietly()
    {
        try
        {
            PersistDraft();
        }
        catch (Exception error) when (IsFileError(error))
        {
            DraftLabel.Text = $"Autosave failed · {error.Message}";
        }
    }

    private void PersistDraft()
    {
        if (draftPath is null)
            return;

        var pending = CapturePending();
        var signature = pending is null ? null : JsonSerializer.Serialize(pending);
        if (draftDirty || storyboardDirty || graphLayoutDirty || signature != persistedPending)
            WriteDraft(draftPath, pending, signature);
    }

    private void WriteDraft(string path, PendingRecordDraft? pending, string? signature = null)
    {
        Directory.CreateDirectory(storage.DraftsDirectory);
        ContentFiles.SaveDraft(path, baseline, working, graphLayouts, storyboard, pending, dungeonProject.Dungeons.Count + dungeonProject.Assets.Count + dungeonProject.Prefabs.Count == 0 ? null : dungeonProject, awards);
        storage.RememberDraft(path);
        draftDirty = graphLayoutDirty = storyboardDirty = false;
        persistedPending = signature ?? (pending is null ? null : JsonSerializer.Serialize(pending));
        RefreshFooter();
    }

    private void RefreshFooter()
    {
        var cacheTime = lastSync?.ToLocalTime();
        SyncLabel.Text = cacheTime is { } time ? $"Last sync {time:g}" : "Last sync · Never";
        SyncLabel.ToolTip = cachedRevision is null ? null : $"Cached server revision {cachedRevision}";
        DraftLabel.Text = draftPath is null ? "" : $"Draft · {Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(draftPath))}";
        DraftLabel.ToolTip = draftPath;
    }

    private void UseServerSnapshot(ContentSnapshot snapshot, IRLMMO.Publishing.WorldEdit[]? accepted=null)
    {
        if (snapshot.Revision == baseline.Revision && snapshot.Source == baseline.Source)
        {
            Status.Text = "Server cache refreshed. This draft already uses that revision.";
            return;
        }

        var previousPath = draftPath;
        var hasPendingRecord = CapturePending() is not null;
        var awardBaseline = HasAuthoredAwards(snapshot) ? baseline : snapshot;
        bool customAwards = JsonSerializer.Serialize(awards,AwardJson) != JsonSerializer.Serialize(SnapshotAwards(awardBaseline),AwardJson);
        var hasEdits = customAwards || hasPendingRecord || ContentFiles.Compare(baseline, working).Count > 0;
        var path = hasEdits ? storage.NewDraftPath("Server sync") : previousPath ?? storage.DefaultDraftPath;
        var board = storyboard;
        var layouts = graphLayouts;
        var reconciled = baseline.Source == snapshot.Source && snapshot.Source == "IRLMMO GameServer"
            ? ContentFiles.Reconcile(baseline, working, snapshot, accepted)
            : new ContentReconciliation(ContentFiles.Copy(snapshot), 0, []);
        var updated = reconciled.Working;
        foreach (var dungeon in dungeonProject.Dungeons)
        foreach (var (_, record) in DungeonFiles.Dependencies(dungeon, working))
        {
            if (record is Enemy enemy && updated.Enemies.All(item => item.Id != enemy.Id)) updated.Enemies.Add(enemy);
            if (record is Npc npc && updated.Npcs.All(item => item.Id != npc.Id)) updated.Npcs.Add(npc);
            if (record is Quest quest && updated.Quests.All(item => item.Id != quest.Id)) updated.Quests.Add(quest);
            if (record is Item itemRecord && updated.Items.All(item => item.Id != itemRecord.Id)) updated.Items.Add(itemRecord);
        }
        InstallDocument(snapshot, updated, path, layouts, board, dungeonProject, customAwards ? awards : SnapshotAwards(snapshot));
        PersistDraftQuietly();
        if (reconciled.Conflicts.Count > 0 || hasPendingRecord)
        {
            var message = $"The previous draft is saved as {Path.GetFileName(previousPath)}.";
            if (hasPendingRecord)
                message += Environment.NewLine + "The unsaved card edit is in that draft.";
            if (reconciled.Conflicts.Count > 0)
                message += Environment.NewLine + Environment.NewLine +
                    "The server and draft changed the same data for these records. The synced draft uses the server versions." +
                    Environment.NewLine + string.Join(Environment.NewLine, reconciled.Conflicts);
            ShowText("Review server sync", message);
        }
        Status.Text = hasEdits
            ? $"Server sync complete. {reconciled.ConfirmedRecords} changed record(s) already match the server. Previous draft kept."
            : $"Loaded {snapshot.Npcs.Count} NPCs · {snapshot.Items.Count} items · {snapshot.Quests.Count} quests · "
                + $"{snapshot.StoryDialogues.Count} scenes · {snapshot.Enemies.Count} enemies";
    }
}

internal sealed class EditorStorage(string root)
{
    internal string DraftsDirectory => Path.Combine(root, "drafts");
    internal string DefaultDraftPath => Path.Combine(DraftsDirectory, "Default.draft.json");
    internal string SnapshotPath => Path.Combine(root, "cache", "server-snapshot.json");
    internal string WindowPlacementPath => Path.Combine(root, "cache", "window-placement.json");
    private string LastDraftPath => Path.Combine(DraftsDirectory, "last-used.txt");

    internal string NewDraftPath(string title)
    {
        var time = DateTime.Now.ToString("yyyy-MM-dd HHmmss");
        var path = Path.Combine(DraftsDirectory, $"{title} {time}.draft.json");
        for (var suffix = 2; File.Exists(path); suffix++)
            path = Path.Combine(DraftsDirectory, $"{title} {time}-{suffix}.draft.json");
        return path;
    }

    internal string? LastDraft()
    {
        if (!File.Exists(LastDraftPath))
            return null;
        var path = File.ReadAllText(LastDraftPath).Trim();
        return Path.IsPathFullyQualified(path) && File.Exists(path) ? path : null;
    }

    internal void RememberDraft(string path)
    {
        Directory.CreateDirectory(DraftsDirectory);
        ContentFiles.WriteAtomic(LastDraftPath, temporary => File.WriteAllText(temporary, Path.GetFullPath(path)));
    }

    internal DateTimeOffset CacheSnapshot(byte[] payload)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SnapshotPath)!);
        ContentFiles.WriteAtomic(SnapshotPath, temporary => File.WriteAllBytes(temporary, payload));
        return File.GetLastWriteTimeUtc(SnapshotPath);
    }
}
