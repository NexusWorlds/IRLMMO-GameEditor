using System.Windows;
using IRLMMO.GameEditor;

partial class SceneCheck
{
    static void CheckPets(string path)
    {
        var baseline = new ContentSnapshot();
        var draft = new ContentSnapshot();
        PetCatalogue.IncludeDefaults(baseline, draft);
        PetCatalogue.IncludeDefaults(baseline, draft);
        Check(baseline.Items.Count == 90 && draft.Items.Count == 90, "45 distinct pet pairs");
        Check(CombatPets.Cosmetics.Length == 61, "60 pets plus None");
        foreach (var entry in draft.Items.Where(x => x.Category == "companions"))
        {
            var slug = entry.Id["companion_pet_".Length..];
            var cage = draft.Items.Single(x => x.Id == "world_boss_pet_cage_" + slug);
            Check(cage.Category == "pet_cage" && cage.IconKey == entry.IconKey
                && entry.IconKey == "companion.pet." + slug && entry.EquipmentSlot == "pet", "Pair " + slug);
        }
        draft.Items[0].Name = "Custom";
        PetCatalogue.IncludeDefaults(baseline, draft);
        Check(draft.Items[0].Name == "Custom" && baseline.Items[0].Name != "Custom", "Preserve pet edits");
        var doc=CombatLayout.Open(path);
        var c=new CombatCanvas{Roots=doc.Nodes,Art=doc.Decode(),Clean=true};
        CombatCanvas.Instance? Get(string id,int row=0)=>c.VisibleParts.FirstOrDefault(v=>v.Part.Id==id && v.Index==row);
        for(int i=0;i<CombatData.Classes.Length;i++)
        {
            c.Preview=new(ClassIndex:i,Party:5,Enemies:5);c.Compose();
            string? expected=CombatData.Classes[i].Id switch {
                "hunter"=>"Wolf","necromancer"=>"Skeleton","warlock"=>"Bound Demon",_=>null};
            Check(c.ConditionMet("hasClassPet")==(expected!=null) && (Get("partyClassPet")!=null)==(expected!=null),"Class pet presence");
            Check(Get("partyCosmetic")!=null && Get("partyCosmetic",1)==null && Get("partyClassPet",1)==null,"Cosmetic independence and ownership");
            for(int row=0;row<5;row++)
                Check(c.Mirror(Get("partyActor",row)!) && !c.Mirror(Get("enemyActor",row)!),"Opposing directions");
            if(expected==null)continue;
            var sprite=Get("partyPetSprite")!;
            Check(c.Caption(Get("partyPetName")!)==expected && c.Art.ContainsKey(c.Picture(sprite)) && c.Mirror(sprite),"Sprite and caption "+expected);
            Check(c.Ratio(Get("partyPetHealth")!)==(expected=="Wolf"?.84:expected=="Skeleton"?.76:.68),"Pet health");
            var pt=new Point(sprite.Box.Left+5,sprite.Box.Top+5);
            Check(c.At(pt)==sprite,"Pet selection");
        }
        for(int i=0;i<CombatPets.Cosmetics.Length;i++)
        {
            c.Preview=new(Cosmetic:i,ClassPets:false);c.Compose();
            Check(Get("partyClassPet")==null && c.ConditionMet("hasCosmetic")==(i>0),"Pet toggle");
            var v=Get("partyCosmetic");
            Check(i==0?v==null:v!=null && !c.Mirror(v) && c.Art.ContainsKey(c.Picture(v)),"Cosmetic "+i);
        }
        foreach(var (w,h,n) in new[]{(412,892,3),(320,640,5),(800,1280,4),(892,412,3)})
        {
            c.Preview=new(Width:w,Height:h,Party:n,Enemies:n,PartyPets:true,ClassIndex:0,FontScale:1.15);
            c.Compose();
            Check(c.Warning=="","Pet stage bounds");
            Check(c.VisibleParts.Count(v=>v.Part.Id=="partyClassPet")==Math.Min(n,4),"Teammate pets");
            for(int row=0;row<Math.Min(n,4);row++){
                var cosmetic=Get("partyCosmetic",row)!.Box;var combat=Get("partyClassPet",row)!.Box;
                Check(!cosmetic.IntersectsWith(combat) && !combat.IntersectsWith(Get("partyCard",row)!.Box),"Separate pet placements");
            }
            Shot(c,w,h,"pets"+w+".png");
        }
        var petGroup=Get("partyClassPet")!.Part;
        CombatBindings.Bind(petGroup,CombatBindings.Choices("Panel").Single(ch=>ch.Key=="party.1.classPet.panel"));
        c.Compose();
        Check(c.Caption(Get("partyPetName")!)=="Skeleton","Pet panel and its children change owner together");
        CombatBindings.Bind(petGroup,CombatBindings.Choices("Panel").Single(ch=>ch.Key=="party.classPet.panel"));
        var legacy=CombatLayout.Open(path);legacy.Version=3;
        var party=CombatLayout.Walk(legacy.Nodes).Single(p=>p.Id=="party");
        party.Children.RemoveAll(p=>CombatPets.IsPet(p.Binding));
        var actor=party.Children.Single(p=>p.Id=="partyActor");
        actor.X=12;actor.Wp=81;
        legacy.Upgrade(doc);legacy.Upgrade(doc);
        Check(actor.X==12 && actor.Wp==81 && party.Children.Count(p=>CombatPets.IsPet(p.Binding))==2,"Old custom layout upgraded once");
        actor.FlipX=true;
        var pet=party.Children.Single(p=>p.Id=="partyCosmetic");
        pet.X=8;pet.Wp=16;
        party.Children.RemoveAll(p=>p.Id=="partyClassPet");
        legacy.Save("pet-edits.json");
        var saved=CombatLayout.Open("pet-edits.json");saved.Upgrade(doc);
        c.Roots=saved.Nodes;c.Preview=new();c.Compose();
        Check(!c.Mirror(Get("partyActor")!) && Get("partyClassPet")==null && Get("partyCosmetic")!.Part is {X:8,Wp:16},"Pet edits and manual flip survive save");
        Console.WriteLine("Facing, companion choices, class pets, party ownership, migration and saved placement passed.");
    }
}
