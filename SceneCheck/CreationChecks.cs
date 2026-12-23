using System.IO;
using System.Text.Json;
using IRLMMO.GameEditor;
using IRLMMO.Publishing;

internal partial class SceneCheck
{
    static void CheckCreation(ContentSnapshot source,string android)
    {
        var icons=new IconCatalogue(android);
        var baseline=ContentFiles.Copy(source);
        var metadata=baseline.AdditionalFields!;
        metadata.Remove("worldAwards");
        metadata["worldCreation"]=JsonSerializer.SerializeToElement(true);
        var draft=ContentFiles.Copy(baseline);
        var npc=new Npc{Id="npc_sample",Name="World trader",Greeting="Hello"};
        var item=new Item{Id="item_sample",Name="World loot"};
        var enemy=new Enemy{Id="enemy_sample",Name="Quest enemy",Stats=new EnemyStats{Scaling=new EnemyScaling{ArchetypeId="brawler"}}};
        var quest=new Quest{Id="quest_sample",Name="World hunt",Description="Hunt two enemies.",
            OfferNpcId=npc.Id,TurnInNpcId=npc.Id,Cadence="Weekly",Experience=20};
        foreach(var record in new ContentRecord[]{npc,item,enemy,quest})
            MainWindow.StartWorldRecord(record,baseline);
        var art=Path.Combine(android,"app","src","main");
        var used=draft.Items.Select(i=>icons.Find(i.IconKey)?.Key).ToHashSet();
        item.IconKey=new[]{"res-catalogue","res"}.SelectMany(dir=>Directory.GetFiles(Path.Combine(art,dir,"drawable-nodpi")))
            .Select(f=>Path.GetFileNameWithoutExtension(f)).First(k=>(k.StartsWith("icon_") || k.StartsWith("pack_")) && !used.Contains(k));
        using var catalogue=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(art,"assets","creatures","creature_visual_catalog.json")));
        enemy.VisualAssetKey=catalogue.RootElement.GetProperty("entries").EnumerateArray()
            .First(entry=>entry.GetProperty("actorKind").GetString()=="wild_creature" &&
                !entry.GetProperty("visualAssetKey").GetString()!.Contains("orb") && draft.Enemies.All(e=>e.VisualAssetKey!=entry.GetProperty("visualAssetKey").GetString())).GetProperty("visualAssetKey").GetString()!;
        npc.Shop.Add(new ShopOffer{Id="offer_sample",ItemId=item.Id,Price=40});
        npc.Quests.Add(new ContentLink{TargetId=quest.Id});
        enemy.Loot.Add(new EnemyLoot{ItemId=item.Id,RequiredQuestId=quest.Id});
        quest.Objectives.Add(new ContentRule{Kind="defeatEnemy",Target=enemy.Id,Amount=2});
        quest.Rewards.Add(new ContentRule{Kind="item",Target=item.Id,Amount=3});
        draft.Items.Add(item);draft.Quests.Add(quest);draft.Npcs.Add(npc);draft.Enemies.Add(enemy);
        CheckEquipment(baseline,android,icons,item.IconKey);
        var groups=WorldReview.Build(baseline,draft,[],MainWindow.DefaultAwards());
        foreach(var group in groups)Console.WriteLine(group.Caption+" "+group.Reason);
        var changes=WorldReview.Combine(groups);
        Check(changes.Length==4 && changes.All(c=>c.Field=="create"),"Four new records must publish together");
        var packs=WorldReview.CheckPackInputs(changes,android,icons);
        Check(packs.SetEquals(new[]{"avatar.irlpak","enemies.irlpak","inventory.irlpak"}),"Dependencies for four records");
        WorldReview.CheckLinkedCreates(changes,changes);
        try{WorldReview.CheckLinkedCreates(changes.Where(c=>c.Kind!="item"),changes);throw new Exception("Missing item accepted");}
        catch(InvalidDataException ex) when(ex.Message.Contains(item.Id)){}
        foreach(var (kind,field) in new[]{("item","iconKey"),("enemy","visualAssetKey"),("npc","appearance/hairStyle")})
        {
            var change=changes.First(c=>c.Kind==kind);
            var value=kind=="npc"?change.After.GetProperty("appearance").GetProperty("hairStyle"):change.After.GetProperty(field);
            WorldReview.CheckPackInputs([change with{Field=field,After=value}],android,icons);
            try{
                WorldReview.CheckPackInputs([change with{Field=field,After=kind=="npc"?JsonSerializer.SerializeToElement(99999):JsonSerializer.SerializeToElement("not_an_asset")}],android,icons);
                throw new Exception("Missing artwork accepted "+field);
            }catch(InvalidDataException){}
        }
        if(Environment.GetEnvironmentVariable("IRLMMO_PACK_CHECK") is {} folder)
        {
            WorldReview.CheckPackInputs(changes,android,icons,Path.Combine(folder,"IRLMMO.Android"));
            var p=ReleaseProjects.Open(android);
            var plan=JsonSerializer.Deserialize<ReleasePreview>(File.ReadAllBytes(Path.Combine(folder,"preview.json")))!;
            var local=PackSet.Read("Windows",PackSet.Preview(p))!;
            var rows=plan.Files.Select(r=>r.Platform=="Windows"?r with{Baseline=local[r.Name]}:r).ToArray();
            var both=plan with{Files=rows};
            Check(both.CanSign && !both.Ready && WorldReview.ArtStatus(packs,both,p).Contains("Both bundled"),"Local pack equivalence");
            rows[0]=rows[1];
            Check(!both.CanSign,"Reject duplicate packs");
            Console.WriteLine("PASS source comparison for all three art packs and 26 bundled/local hashes");
        }
        Console.WriteLine("PASS rejected missing links, icons, animations and avatar styles");
        File.WriteAllText("new-world.json",JsonSerializer.Serialize(changes,WorldReview.Json));
        Console.WriteLine("PASS linked creations with unused art "+item.IconKey+" "+enemy.VisualAssetKey);
        var projected=ContentFiles.Copy(draft);
        projected.Npcs.Last().AdditionalFields!["projected"]=JsonSerializer.SerializeToElement(1);
        draft.Items.First().Name="Local draft";
        var merged=ContentFiles.Reconcile(baseline,draft,projected,changes);
        Check(merged.Conflicts.Count==0 && merged.Working.Items.First().Name=="Local draft","Keep unrelated drafts");
        var v2=ContentFiles.Copy(projected);
        projected.AdditionalFields!["authoredQuestIds"]=JsonSerializer.SerializeToElement(new[]{quest.Id});
        v2.Quests.Last().Objectives[0].Kind="collectItem";
        v2.Quests.Last().Objectives[0].Target=item.Id;
        v2.Items.Last().Stats.Add(new ContentRule{Kind="strength",Amount=3});
        v2.Npcs.Last().Shop.Add(new ShopOffer{Id="offer_extra",ItemId="abyssal_brand",Price=50});
        var second=WorldReview.Combine(WorldReview.Build(projected,v2,[],MainWindow.DefaultAwards()));
        Check(second.Length==3 && second.Any(e=>e.Field=="definition") && second.Any(e=>e.Field=="statSet") &&
            second.Any(e=>e.Field=="addOffer/offer_extra"),"Structural changes");
        File.WriteAllText("new-structure.json",JsonSerializer.Serialize(second,WorldReview.Json));
        Console.WriteLine("PASS structural changes and reconciliation");
        metadata.Remove("worldCreation");
        Check(WorldReview.Build(baseline,draft,[],MainWindow.DefaultAwards()).All(g=>g.Edits.All(e=>e.Field!="create")),"R3 gating");
    }
}
