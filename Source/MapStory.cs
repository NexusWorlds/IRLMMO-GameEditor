using System.IO;

namespace IRLMMO.Authoring;

// This exact definition is shipped in the API patch. A title edit never changes discovery identity.
public sealed record MapStory(string Id, string Book, int Order, string Title, string Source, string Passage,
    string Cue, string Trigger, string Target = "", int X = 0, int Y = 0, int Width = 1, int Height = 1)
{
    public bool Matches(int x,int y,bool completed,Func<string,bool> activated,Func<string,bool> open,Func<string,bool> defeated)
        => Trigger switch {
            "arrival" => true,
            "area" => x>=X && y>=Y && x<X+Width && y<Y+Height,
            "activated" => activated(Target),
            "open" => open(Target),
            "defeated" => defeated(Target),
            "complete" => completed,
            _ => false
        };

    public static void Validate(MapStory[]? stories,int width,int height,bool shared,Func<string,int?> kind)
    {
        if(stories==null)return;
        if(stories.Length>64)throw new InvalidDataException("Use at most 64 story pages per map.");
        var ids=new HashSet<string>();
        static bool Text(string? value,int max,bool paragraphs=false)=>!string.IsNullOrWhiteSpace(value)
            && value.Length<=max && !value.Any(c=>char.IsControl(c)&&!(paragraphs&&c is '\r' or '\n'));
        foreach(var s in stories){
            if(s==null||!Text(s.Id,64)||!s.Id.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_')||!ids.Add(s.Id))
                throw new InvalidDataException("Each story needs its own permanent page ID.");
            if(!Text(s.Book,64)||!Text(s.Title,64)||!Text(s.Source,80)||!Text(s.Cue,90)||!Text(s.Passage,1200,true)||s.Order is <1 or >9999)
                throw new InvalidDataException("Complete the book, number (1–9999), title, source, discovery line and journal text.");
            bool valid=s.Trigger switch{
                "arrival"=>true,
                "area"=>s.Width>=1&&s.Width<=width&&s.Height>=1&&s.Height<=height&&
                    s.X>=0&&s.Y>=0&&s.X<=width-s.Width&&s.Y<=height-s.Height,
                "complete"=>!shared,
                "open"=>!string.IsNullOrEmpty(s.Target)&&kind(s.Target)==4,
                "activated"=>!string.IsNullOrEmpty(s.Target)&&kind(s.Target)==3,
                "defeated"=>!string.IsNullOrEmpty(s.Target)&&kind(s.Target)==0,
                _=>false
            };
            if(!valid)throw new InvalidDataException(s.Title+" needs a valid trigger, area or linked object on this map.");
        }
    }
}
