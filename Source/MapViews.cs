using System.IO;
using System.Text.Json;

namespace IRLMMO.GameEditor;

internal sealed record MapPosition(double Size,double X,double Y);
internal sealed class MapViews
{
    public string? Last {get;set;}
    public Dictionary<string,MapPosition> Positions {get;set;}=[];
    static string FileName=>Path.Combine(AppContext.BaseDirectory,"cache","map-views.json");
    internal static MapViews Load(){
        try{return File.Exists(FileName)?JsonSerializer.Deserialize<MapViews>(File.ReadAllBytes(FileName))??new():new();}
        catch(Exception ex)when(ex is IOException or JsonException or UnauthorizedAccessException){return new();}
    }
    internal void Remember(string id,MapPosition position){
        Last=id;
        Positions[id]=position;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
            ContentFiles.WriteAtomic(FileName,tmp=>File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(this)));
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }
}
