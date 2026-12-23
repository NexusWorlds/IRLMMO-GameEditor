using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.GameEditor;
using IRLMMO.Publishing;

internal partial class SceneCheck
{
    private sealed class WorldTransport : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message,CancellationToken ct)
        {
            Check(message.RequestUri!.AbsolutePath=="/staff/editor/world","Portal path");
            Check(message.Headers.GetValues("X-World-Key").Single().Length==64,"Separate publishing credential");
            string body=await message.Content!.ReadAsStringAsync(ct);
            Check(!body.Contains(new string('A',64)) && body.Contains("preview"),"Credential stays out of payload");
            return new HttpResponseMessage(HttpStatusCode.Conflict)
            {
                Content=new StringContent("{\"message\":\"Refresh this snapshot\"}")
            };
        }
    }

    static void CheckWorldPublish(MainWindow window,Grid page,Action<string> click,Func<string,Button> get)
    {
        var sample=new ContentSnapshot
        {
            SchemaVersion=1,Source="IRLMMO GameServer",Revision="live-sample-w0",
            AdditionalFields=new()
            {
                ["worldRelease"]=JsonSerializer.SerializeToElement(0),
                ["worldAwards"]=JsonSerializer.SerializeToElement(MainWindow.DefaultAwards(),WorldReview.Json)
            },
            Npcs=[new Npc{Id="phil",Name="Phil",Shop=[new ShopOffer{Id="oil",ItemId="flask",Price=10}]}],
            Items=[new Item{Id="flask",Name="Oil flask",Stats=[new ContentRule{Kind="armor",Amount=1}]}],
            Enemies=[new Enemy{Id="bob",Name="Bob"}],
            ServerSettings=[new ServerSetting{Id="first_level_band_meters",Name="Band",Value=400}]
        };
        var draft=ContentFiles.Copy(sample);
        draft.Npcs[0].Greeting="Good morning!";
        draft.Npcs[0].Shop[0].Price=12;
        draft.Items[0].Stats[0].Amount=2;
        draft.Enemies[0].Name="Bob the Bold";
        draft.ServerSettings[0].Value=500;
        var groups=WorldReview.Build(sample,draft,[],MainWindow.DefaultAwards());
        var edits=WorldReview.Combine(groups);
        Check(edits.Length==5 && edits.Any(e=>e.Field=="shop/oil/price") &&
            edits.Any(e=>e.Field=="stats/armor/amount"),"Stable keys for nested lines");
        Check(WorldReview.Combine(groups.Concat(groups)).Length==5,"Coalesce identical fields");
        draft.Npcs[0].Shop.Clear();
        Check(WorldReview.Build(sample,draft,[],MainWindow.DefaultAwards()).Any(g=>g.Caption.Contains("phil")&&g.Reason!=null),
            "A structural change cannot publish part of a record");
        draft.Npcs[0].Shop.Add(new ShopOffer{Id="oil",ItemId="flask",Price=12});
        try
        {
            Task.Run(()=>WorldReview.Send(new Uri("https://localhost/staff/"),new string('A',64),
                new WorldRequest("preview",sample.Revision,edits,"Test"),new WorldTransport())).GetAwaiter().GetResult();
            throw new Exception("Expected conflict");
        }
        catch(InvalidDataException error){Check(error.Message=="Refresh this snapshot","Show server conflicts");}

        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var baseline=typeof(MainWindow).GetField("baseline",flags)!;
        var working=typeof(MainWindow).GetField("working",flags)!;
        var previous=baseline.GetValue(window);
        var old=working.GetValue(window);
        try
        {
            baseline.SetValue(window,sample);
            working.SetValue(window,draft);
            draft.Items.Add(new Item{Id="new_bottle",Name="New bottle"});
            click("Release overview");
            Shot(page,1060,920,"release-mixed.png");
            draft.Items.RemoveAt(draft.Items.Count-1);
            click("Publish world");
            foreach(string name in new[]{"Preview on server","History","Review rollback","Refresh snapshot","Select eligible"})
                Check(get(name).ToolTip!=null,"Publishing help "+name);
            click("Select eligible");
            Shot(page,1060,920,"publish-world.png");
            click("Clear selection");
            click("Prepare content");
        }
        finally { baseline.SetValue(window,previous);working.SetValue(window,old); }
        Console.WriteLine("PASS world publishing selection, stable IDs, rejected structure, conflict, routing and help");
    }
}
