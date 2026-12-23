using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        // A legacy file belongs to both workspaces. Each import works on a separate copy.
        internal static CombatLayout Separate(CombatLayout source,CombatLayout sample,bool sheet)
        {
            if(sheet){
                var frame=source.Nodes.FirstOrDefault(p=>p.Id=="sheetFrame") ??
                    throw new InvalidDataException("This older inventory file has no character sheet. Choose Inventory to open it.");
                frame.When="Always";
                var template=sample.Nodes.Single(p=>p.Id=="sheetFrame");
                var defaults=CombatLayout.Walk([template]).ToDictionary(p=>p.Id);
                foreach(var p in CombatLayout.Walk([frame]).ToArray()){
                    if(!defaults.TryGetValue(p.Id,out var original))continue;
                    if(p.Id=="sheetViewport")p.When="Avatar & Gear";
                    if(original.Binding.StartsWith("sheet.")){
                        p.Binding=original.Binding;
                        if(p.Id is "sheetPage" or "sheetHint" || p.Id.StartsWith("eqValue"))p.Text=original.Text;
                    }
                    p.Children.AddRange(original.Children.Where(x=>x.Id.StartsWith("gearArt") && !p.Children.Any(c=>c.Id==x.Id)));
                }
                frame.Children.AddRange(template.Children.Where(p=>p.Id is "primaryPage" or "combatPage" or "progressPage"));
                sample.Nodes[sample.Nodes.IndexOf(template)]=frame;
                sample.Nodes.AddRange(source.Nodes.Where(p=>p.Id!="sheetFrame" && p.When=="Character")
                    .Select(p=>{p.When="Avatar & Gear";return p;}));
            } else {
                var additional=sample.Nodes.Where(p=>p.When is not ("Always" or "Item details")).ToList();
                sample.Nodes=source.Nodes.Where(p=>p.Id!="sheetFrame" && p.When!="Character").Concat(additional).ToList();
            }
            foreach(var pair in source.Images)
                if(pair.Key.StartsWith("graphic_") || sample.Images.ContainsKey(pair.Key) ||
                    CombatLayout.Walk(sample.Nodes).Any(p=>p.Art==pair.Key))sample.Images[pair.Key]=pair.Value;
            return sample;
        }

        // Android 618 accepts the original combined hierarchy. Keep the richer editor documents separate.
        internal static CombatLayout ClientCopy(CombatLayout bag,CombatLayout sheet)
        {
            string original=Path.Combine(AppContext.BaseDirectory,"Inventory.layout.json");
            var result=CombatLayout.Open(original);
            var defaults=CombatLayout.Walk(result.Nodes).ToDictionary(p=>p.Id);
            LayoutPart Copy(LayoutPart part)=>JsonSerializer.Deserialize<LayoutPart>(
                JsonSerializer.Serialize(part,CombatLayout.Json),CombatLayout.Json)!;
            var frame=Copy(sheet.Nodes.Single(p=>p.Id=="sheetFrame"));
            frame.When="Character";
            frame.Children.RemoveAll(p=>p.Id is "primaryPage" or "combatPage" or "progressPage");
            foreach(var p in CombatLayout.Walk([frame])){
                p.Children.RemoveAll(c=>c.Id.StartsWith("gearArt"));
                if(!defaults.TryGetValue(p.Id,out var old))continue;
                if(p.Id=="sheetViewport")p.When=old.When;
                if(p.Binding.StartsWith("sheet.") && p.Binding!=old.Binding){
                    p.Binding=old.Binding;
                    if(p.Id is "sheetPage" or "sheetHint" || p.Id.StartsWith("eqValue"))p.Text=old.Text;
                }
            }
            result.Nodes=bag.Nodes.Where(p=>p.When is "Always" or "Inventory" or "Item details").Select(Copy).ToList();
            result.Nodes.Add(frame);
            if(!result.Nodes.Any(p=>p.Id=="bagFrame"))throw new InvalidDataException("The Android export needs the 0.28 inventory frame.");
            foreach(var node in CombatLayout.Walk(result.Nodes)){
                if(node.Art=="" || result.Images.ContainsKey(node.Art))continue;
                if(bag.Images.TryGetValue(node.Art,out var bytes)||sheet.Images.TryGetValue(node.Art,out bytes))result.Images[node.Art]=bytes;
            }
            return result;
        }

        private void ExportPair(){
            CombatLayout Get(int index,string name)=>owner.uiWindows[index]?.layout ??
                CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,name+".editor.json"));
            var copy=ClientCopy(Get(1,"Inventory"),Get(2,"Character"));
            var dialog=new SaveFileDialog{Title="Android 618 · Existing supported layers only",Filter="Combined layout|*.json",
                FileName="IRLMMO-Inventory-618.layout.json",DefaultExt=".json"};
            if(dialog.ShowDialog(owner)!=true)return;
            var file=dialog.FileName;
            if(string.Equals(Path.GetDirectoryName(file),Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),StringComparison.OrdinalIgnoreCase)
               || File.Exists(file))throw new InvalidOperationException("Use a new filename outside the application folder for the combined copy.");
            copy.Save(file);
            Status("Exported Android 618 layers. Save both editor documents separately to keep the new pages and dialogs.");
        }
    }
}
