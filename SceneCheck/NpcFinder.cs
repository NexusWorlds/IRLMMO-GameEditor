using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    static void VerifyNpcFinder(string file)
    {
        var doc=ContentFiles.OpenDraft(file);
        var maps=doc.Dungeons!;
        var npc=doc.Working.Npcs.Single(n=>n.Id=="adventure.frostlight_bellrunner.santa");
        var editor=new MainWindow();
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        typeof(MainWindow).GetField("dungeonProject",flags)!.SetValue(editor,maps);
        var page=(FrameworkElement)typeof(MainWindow).GetMethod("ArenaServicePanel",flags)!.Invoke(editor,[npc])!;
        static IEnumerable<FrameworkElement> Controls(DependencyObject node){
            if(node is FrameworkElement element)yield return element;
            foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
                foreach(var control in Controls(child))yield return control;
        }
        var controls=Controls(page).ToArray();
        var state=maps.Workspace!;
        var hosts=WorkspaceState.Hosts(maps,npc.Id).ToArray();
        var saved=state.FinderFor(maps,npc.Id)!;
        Check(hosts.Length>0 && saved is { DungeonId:"frozen_toy_factory",MinimumLevel:1 },"Santa migration");
        var choices=controls.OfType<ComboBox>().Single(c=>c.Name=="NpcDungeon");
        Check(choices.SelectedItem?.ToString()==maps.Dungeons.Single(m=>m.Id==saved.DungeonId).Name &&
            controls.OfType<ComboBox>().Any(c=>c.Name=="NpcQueue"),"Both queues in NPC Services");
        var intro=controls.OfType<TextBox>().Single(c=>c.Name=="DungeonServiceIntroduction");
        Check(intro.IsEnabled && intro.Text==saved.Introduction,"Old intro missing");
        choices.SelectedIndex=0;
        Check(!intro.IsEnabled && hosts.All(h=>h.FinderService==saved),"Selection mutated draft");
        var arena=state.Queues;
        state.SetFinder(maps,npc.Id,null);
        Check(hosts.All(h=>h.FinderService==null) && state.FinderFor(maps,npc.Id)==null,"Removal");
        state.SetFinder(maps,npc.Id,saved with {MinimumLevel=12});
        Check(hosts.All(h=>h.FinderService?.MinimumLevel==12) && state.Queues==arena,"Existing placement update");
        state.SetFinder(maps,"unplaced",saved);
        var restored=JsonSerializer.Deserialize<WorkspaceState>(JsonSerializer.Serialize(state))!;
        Check(restored.FinderFor(maps,"unplaced")==saved,"Future placement default persistence");
        Console.WriteLine("PASS NPC Services tab, arena control, Santa, removal, existing and future placement settings");
    }
}
