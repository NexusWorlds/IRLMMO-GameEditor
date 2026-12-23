using IRLMMO.GameEditor;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class SceneCheck
{
    static void AuditChecks(){
        Check(ArtScan.Classify("Resource Commodity And Tool Icons/512/Axe.png")=="Tools","Commodity tool grouping");
        Check(ArtScan.Classify("weapons_and_armors/black/axes/axe_b_01.png")=="Weapons","Weapon grouping");
        var mob=new Enemy{Id="new_mob",Name="Test mob",IsWorldSpawnEligible=false,VisualAssetKey="enemy.boss.angel"};
        var giver=new Npc{Id="host",Name="Host",Enabled=true};
        var quest=new Quest{Id="story",Name="Open door",OfferNpcId="host"};
        var prize=new Item{Id="prize",Name="Prize"};
        var lonely=new Item{Id="unlinked",Name="Unlinked"};
        var world=new ContentSnapshot{Enemies={mob},Npcs={giver},Quests={quest},Items={prize,lonely}};
        var dungeon=new DungeonDefinition{Id="cellar",UnlockQuestId=quest.Id};
        dungeon.Objects.Add(new DungeonObject{Kind=DungeonObjectKind.Enemy,ContentId=mob.Id});
        var maps=new DungeonProject{Dungeons={dungeon}};
        mob.Loot.Add(new EnemyLoot{ItemId=prize.Id});
        ContentAudit Graph(params UsageSource[] roots)=>new(world,maps,null,null,null,null,roots,new HashSet<string>{"Item:unlinked"});
        var graph=Graph();
        Check(graph.Record(giver)!.Matches("Unplaced"),"Unplaced NPC");
        Check(graph.Record(lonely)!.Matches("Reserved")&&!graph.Record(lonely)!.Matches("Unused"),"Reservations");
        Check(graph.Record(mob)!.Matches("Unreachable")&&graph.Record(prize)!.Matches("Unused"),"Unreachable dungeon chain");
        giver.Placements=[new NpcPlacement{Area="Town"}];
        graph=Graph();
        Check(graph.Record(mob)!.Reached&&graph.Record(prize)!.Reached,"Placed NPC unlocks quest and dungeon loot");
        Check(graph.Record(mob)!.UsedBy.Any(x=>x.Source?.Value==dungeon),"Where used");
        maps.Dungeons.Clear();
        Check(Graph().Record(mob)!.Matches("Unplaced"),"Unplaced enemy");
        Check(Graph(new UsageSource("Enemy",mob.Id,"World event")).Record(mob)!.Reached,"Server event");
        mob.IsWorldSpawnEligible=true;
        Check(Graph().Record(mob)!.Reached,"World pool");
        mob.IsEnabled=false;
        Check(Graph().Record(prize)!.Matches("Unused"),"Disabled spawn");
        mob.Loot.Add(new EnemyLoot{ItemId="missing"});
        Check(Graph().Record(mob)!.Matches("Broken"),"Missing drop");
        var a=new Quest{Id="a",OfferNpcId="host",Conditions={new ContentRule{Kind="completedQuest",Target="b"}}};
        var b=new Quest{Id="b",Conditions={new ContentRule{Kind="completedQuest",Target="a"}}};
        world.Quests.Add(a);world.Quests.Add(b);
        Check(!Graph().Record(a)!.Reached&&!Graph().Record(b)!.Reached,"Prerequisite cycle");
        var view=new LibraryView("Content Audit",graph.Rows.Values,_=>{});
        view.Query.Text="Test mob";
        Check(view.Current?.Id==mob.Id,"Contains search");
        view.Usage.SelectedItem="Unused";
        Check(view.Current==null,"Usage filter");
        var temp=Path.Combine(Path.GetTempPath(),"IRLMMO-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try{
            var art=Path.Combine(temp,"art");Directory.CreateDirectory(art);
            var client=Path.Combine(temp,"app","src","main","res","drawable-nodpi");
            Directory.CreateDirectory(client);
            void Save(string file,int red,int size=12){
                var bytes=Enumerable.Range(0,size*size).SelectMany(_=>new byte[]{15,119,(byte)red,255}).ToArray();
                ArtScan.Save(BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,bytes,size*4),file,size);
            }
            Save(Path.Combine(client,"old.png"),17);Save(Path.Combine(art,"renamed.png"),17);
            Save(Path.Combine(art,"other.png"),212);Save(Path.Combine(art,"copy.png"),212);
            Save(Path.Combine(art,"resized.png"),17,24);
            var result=ArtScan.Run(art,temp,true);
            Check(result.Art.Count==1&&result.Existing==2&&result.Repeated==1,"Exact, resized and recoloured icons");
            var asset=result.Art.Single();
            var output=Path.Combine(temp,"app","src","main","res-catalogue","drawable-nodpi");
            Directory.CreateDirectory(output);
            ArtScan.Save(ArtScan.Load(asset),Path.Combine(output,asset.Id+".png"),256);
            Check(new IconCatalogue(temp).Find(asset.Id)!=null&&ArtScan.Run(art,temp,true).Art.Count==0,"Import once");
        }finally{Directory.Delete(temp,true);}
        Console.WriteLine("Content audit reachability, references, filters and icon deduplication passed.");
    }
}
