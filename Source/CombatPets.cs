namespace IRLMMO.GameEditor;

// Offline samples follow TrainingClassProgress and the cosmetic companion catalogue.
// The owner is resolved from a repeated actor or an explicit player slot.
internal static class CombatPets
{
    internal static readonly string[] Cosmetics=["None","Pug","Bat","Blackhole","Bomb","Chick","Flower","Ghost",
        "Goldfish","Heart","Melody","Pig","Pumpkin","Puppis","Sword","Titan", .. PetCatalogue.Names];
    internal record Pet(string Name,string Art,int Percent=0,int Max=0);
    internal static Pet? ClassPet(string id)=>id switch{
        "hunter"=>new("Wolf","friendly_wolf_gray",84,600),
        "necromancer"=>new("Skeleton","friendly_skeleton_soldier",76,500),
        "warlock"=>new("Bound Demon","friendly_alien_wizard",68,750),
        _=>null
    };
    internal static bool IsPet(string key)=>key.Contains(".classPet.") || key.Contains(".cosmetic.");
    internal static IEnumerable<CombatBindings.Choice> Choices(string kind,string key,string label)
    {
        var prefix=key+".classPet.";
        if(kind=="Panel")yield return new(prefix+"panel",label+" · Class pet panel");
        if(kind=="Image"){
            yield return new(key+".cosmetic.sprite",label+" · Non-combat pet");
            yield return new(prefix+"sprite",label+" · Class pet");
        }
        if(kind=="Text"){
            yield return new(key+".cosmetic.name",label+" · Non-combat pet name","{name}");
            yield return new(prefix+"name",label+" · Class pet name","{name}");
            yield return new(prefix+"healthText",label+" · Class pet HP","{hp} / {max}");
            yield return new(prefix+"healthPercent",label+" · Class pet HP %","{percent}%");
            yield return new(prefix+"shieldText",label+" · Class pet shield","{shield}");
        }
        if(kind=="Meter"){
            yield return new(prefix+"health",label+" · Class pet health");
            yield return new(prefix+"shield",label+" · Class pet shield");
        }
    }
}

internal sealed partial class CombatCanvas
{
    internal CombatPets.Pet? PetFor(string key,int row)
    {
        if(!CombatPets.IsPet(key))return null;
        var parts=key.Split('.');
        int owner=parts[0]=="self"?0:parts.Length==4 && int.TryParse(parts[1],out int n)?n:row;
        if(owner<0 || owner>=Preview.Party || owner>0 && !Preview.PartyPets)return null;
        if(key.Contains(".cosmetic.")){
            int id=owner switch{0=>Preview.Cosmetic,1=>5,2=>2,3=>11,_=>15};
            if(id==0)return null;
            var name=CombatPets.Cosmetics[id];
            return new(name,"cosmetic_"+name.ToLowerInvariant().Replace(' ', '_'));
        }
        if(!Preview.ClassPets || Fight is {} f && (f.Pets[owner] is not {Alive:true} || !f.Team[owner].Alive))return null;
        if(TutorialCourse is {} tutorial && owner==0)return CombatPets.ClassPet(tutorial.Id) is {} training?training with{Percent=100,Max=100}:null;
        return CombatPets.ClassPet(owner switch{0=>Class.Id,1=>"necromancer",2=>"warlock",3=>"hunter",_=>""});
    }

    internal bool Mirror(Instance v)
    {
        string key=Picture(v);
        // These source frames face left. Enemy art and cosmetic sprites already face the intended way.
        bool right=key is "player0" or "player1" or "player2" or "player3" or "player4" ||
            key.StartsWith("friendly_",StringComparison.Ordinal);
        return right ^ v.Part.FlipX;
    }
}
