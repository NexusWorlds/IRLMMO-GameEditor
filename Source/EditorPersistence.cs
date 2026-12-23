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
                SyncSeasonalSnapshot(cached,true);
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
            var path=storage.WorkspacePath;
            if(File.Exists(path)){
                OpenDraft(path);
                draftDirty=false;
                persistedPending=CapturePending() is {} pending?JsonSerializer.Serialize(pending):null;
            }
            else{
                var legacy=storage.LastDraft()??storage.DefaultDraftPath;
                if(File.Exists(legacy)){
                    var prior=ContentFiles.OpenDraft(legacy);
                    var maps=prior.Dungeons??new();
                    maps.Workspace=new(){Seasons=new(seasonsById)};
                    foreach(var map in maps.Dungeons)
                        maps.Workspace.Maps.Add(map.Id,MapBaseline.Create(map,"Unverified",""));
                    var origin=cached??prior.Baseline;
                    // The old document remains untouched. Keep map-only definitions usable offline.
                    CarryDependencies(origin,prior.Working,maps);
                    InstallDocument(origin,ContentFiles.Copy(origin),path,prior.GraphLayouts,prior.Storyboard,maps);
                    Status.Text="Recovered maps. Connect to verify them against the server.";
                }else InstallSnapshot(cached??StarterSnapshot(),path);
                PersistDraft();
            }
        }
        catch(Exception error) when(IsFileError(error)){
            recovery="Workspace could not be opened. Use Workspace > Restore backup. "+error.Message;
            InstallDocument(cached??StarterSnapshot(),ContentFiles.Copy(cached??StarterSnapshot()),null);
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
        InstallDocument(draft.Baseline, draft.Working, storage.WorkspacePath, draft.GraphLayouts, draft.Storyboard, draft.Dungeons, draft.Achievements);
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
        if (draftPath ==null)throw new InvalidDataException("Restore a workspace backup before editing.");
        if(EditorHost.Content is SeasonWorkspace season)season.SaveToWorkspace();

        var pending = CapturePending();
        var signature = pending is null ? null : JsonSerializer.Serialize(pending);
        if (draftDirty || storyboardDirty || graphLayoutDirty || signature != persistedPending)
            WriteDraft(draftPath, pending, signature);
    }

    private void WriteDraft(string path, PendingRecordDraft? pending, string? signature = null)
    {
        Directory.CreateDirectory(storage.DraftsDirectory);
        ContentFiles.SaveDraft(path, baseline, working, graphLayouts, storyboard, pending, dungeonProject, awards);
        storage.RollingBackup(path);
        draftDirty = graphLayoutDirty = storyboardDirty = false;
        persistedPending = signature ?? (pending is null ? null : JsonSerializer.Serialize(pending));
        RefreshFooter();
    }

    private void RefreshFooter()
    {
        var time=State.CatalogueSync is {} stamp ? VancouverClock.Local(stamp) : (DateTimeOffset?)null;
        SyncLabel.Text=time==null?"Cached content   /   Full sync required":
            $"{(verifiedSession?"Last full sync":"Offline copy")}   {time:g} Vancouver   /   {State.Maps.Count} maps";
        var local=State.Maps.Values.Count(m=>m.Stage=="Local only");
        if(local>0)SyncLabel.Text+=$" ({local} local only)";
        SyncLabel.ToolTip=State.Portal;
        DraftLabel.Text=draftPath==null?"Recovery needed":$"{PendingCount()} pending changes   /   {(draftDirty?"Saving…":"Autosaved")}";
        DraftLabel.ToolTip=draftPath;
    }

    private static void CarryDependencies(ContentSnapshot updated,ContentSnapshot source,DungeonProject project)
    {
        foreach(var dungeon in project.Dungeons)
        foreach(var (_,record) in DungeonFiles.Dependencies(dungeon,source)){
            if(record is Enemy e && updated.Enemies.All(x=>x.Id!=e.Id))updated.Enemies.Add(e);
            if(record is Npc n && updated.Npcs.All(x=>x.Id!=n.Id))updated.Npcs.Add(n);
            if(record is Quest q && updated.Quests.All(x=>x.Id!=q.Id))updated.Quests.Add(q);
            if(record is Item i && updated.Items.All(x=>x.Id!=i.Id))updated.Items.Add(i);
            if(record is StoryDialogue s && updated.StoryDialogues.All(x=>x.Id!=s.Id))updated.StoryDialogues.Add(s);
        }
    }

    private void UseServerSnapshot(ContentSnapshot snapshot,IRLMMO.Publishing.WorldEdit[]? accepted=null,DungeonProject? project=null)
    {
        if(CapturePending()!=null)throw new InvalidDataException("Apply the open record before syncing.");
        if(project==null)CarryDependencies(snapshot,baseline,dungeonProject);
        else{
            var offline=new DungeonProject();
            offline.Dungeons.AddRange(project.Dungeons.Where(m=>project.Workspace!.Maps.GetValueOrDefault(m.Id)?.Stage=="Local only"));
            CarryDependencies(snapshot,baseline,offline);
        }
        var next=project??dungeonProject;
        var merged=baseline.Source==snapshot.Source && snapshot.Source=="IRLMMO GameServer"
            ?ContentFiles.Reconcile(baseline,working,snapshot,accepted)
            :new ContentReconciliation(ContentFiles.Copy(snapshot),0,[]);
        if(merged.Conflicts.Count!=0)
            throw new InvalidDataException("Server and local edits overlap. Workspace unchanged. Review or discard local changes before retrying.\n"+string.Join("\n",merged.Conflicts));
        bool changed=WorkspaceState.Hash(awards)!=WorkspaceState.Hash(SnapshotAwards(baseline));
        var catalogue=changed?awards:SnapshotAwards(snapshot);
        if(changed&&WorkspaceState.Hash(SnapshotAwards(baseline))!=WorkspaceState.Hash(SnapshotAwards(snapshot))&&
           WorkspaceState.Hash(awards)!=WorkspaceState.Hash(SnapshotAwards(snapshot)))
            throw new InvalidDataException("Achievements changed locally and on the server. Review them before syncing.");
        var section=activeSection;
        var path=storage.WorkspacePath;
        storage.Backup("Before sync");
        ContentFiles.SaveDraft(path,snapshot,merged.Working,graphLayouts,storyboard,null,next,catalogue);
        InstallDocument(snapshot,merged.Working,path,graphLayouts,storyboard,next,catalogue);
        draftDirty=false;
        if(section is DungeonSection or 16)NavigateTo(section);
        RefreshFooter();
        Status.Text=$"Loaded {snapshot.Npcs.Count} NPCs, {snapshot.Items.Count} items, {snapshot.Quests.Count} quests and {next.Dungeons.Count} maps.";
    }
}

internal sealed class EditorStorage(string root)
{
    internal string DraftsDirectory => Path.Combine(root, "drafts");
    internal string DefaultDraftPath => Path.Combine(DraftsDirectory, "Default.draft.json");
    internal string SnapshotPath => Path.Combine(root, "cache", "server-snapshot.json");
    internal string WindowPlacementPath => Path.Combine(root, "cache", "window-placement.json");
    private string LastDraftPath => Path.Combine(DraftsDirectory, "last-used.txt");

    internal string WorkspacePath=>Path.Combine(DraftsDirectory,"Workspace.draft.json");
    internal string RecoveryDirectory=>Directory.CreateDirectory(Path.Combine(DraftsDirectory,"Recovery")).FullName;
    internal void Backup(string title){
        if(File.Exists(WorkspacePath))File.Copy(WorkspacePath,BackupPath(title));
    }
    private DateTime nextBackup;
    internal void RollingBackup(string path){
        if(DateTime.UtcNow<nextBackup)return;
        ContentFiles.WriteAtomic(Path.Combine(RecoveryDirectory,"Autosave-"+DateTime.UtcNow.DayOfWeek+".draft.json"),tmp=>File.Copy(path,tmp));
        nextBackup=DateTime.UtcNow.AddMinutes(15);
    }
    internal string BackupPath(string title)
    {
        var time = DateTime.Now.ToString("yyyy-MM-dd HHmmss");
        var path = Path.Combine(RecoveryDirectory, $"{title} {time}.draft.json");
        for (var suffix = 2; File.Exists(path); suffix++)
            path = Path.Combine(RecoveryDirectory, $"{title} {time}-{suffix}.draft.json");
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
