using System.IO;
using IRLMMO.GameEditor;
internal partial class SceneCheck
{
    static void FestivalEdges()
    {
        string root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../"));
        var output=Path.Combine(root,"Docs","Frostlight","737");
        Directory.CreateDirectory(output);
        var draft=ContentFiles.OpenDraft(Path.Combine(root,"Docs","Frostlight","Frostlight-737.draft.json"));
        var project=draft.Dungeons!;
        var images=FestivalMapUpload.Images(AppContext.BaseDirectory);
        var sheet=new DungeonArtLibrary(AppContext.BaseDirectory).Sheets.Single(s=>s.Pack=="Frostlight"&&s.Width==64);
        images.RegisterLibrarySheet(sheet.Asset,DungeonArtLibrary.Locate(sheet,[Path.Combine(root,"art")])!);
        int links=0,enemies=0;
        foreach(var d in project.Dungeons){
            foreach(var o in d.Objects.Where(o=>o.Passage?.ToMap!=null)){
                var p=o.Cell;
                Check(p.X==0||p.Y==0||p.X==d.Width-1||p.Y==d.Height-1,o.Name+" is inland");
                Check(MapTravel.Safe(d,p),d.Id+" unsafe arrival "+p);
                links++;
            }
            foreach(var o in d.Objects.Where(o=>o.Kind==DungeonObjectKind.Enemy)){
                Check(o.Interactable,o.Name+" should be selectable");
                enemies++;
            }
            var errors=DungeonFiles.Check(d,project,draft.Working,images);
            Check(errors.Count==0,string.Join("\n",errors));
            DungeonFiles.Export(Path.Combine(output,d.Id+".zip"),d,project,draft.Baseline,draft.Working,images);
        }
        Check(links==4&&enemies==9,"Missing Frostlight routes or hostiles");
        var season=SeasonWorkspace.Festival();
        season.Enabled=true;
        var transport=new FestivalTransport(root,version:"737");
        FestivalMapUpload.Publish(new Uri("https://portal.invalid/"),new string('A',64),season,project,draft.Baseline,draft.Working,images,Console.WriteLine,transport).GetAwaiter().GetResult();
        Check(transport.Calls.Count==4,"Three maps and staff preview required");
        Console.WriteLine("PASS four edge links, nine selectable enemies, editor validation and mock staff upload");
    }
}