using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

internal static class DungeonUpload
{
    internal static async Task<string> Send(Uri portal,string key,string id,byte[] payload,HttpMessageHandler? handler=null,Action<string,string>? confirmed=null)
    {
        if(!ServerSnapshotClient.IsConnectionKey(key))throw new InvalidOperationException("Paste the dungeon upload code.");
        if(payload.Length>40*1024*1024)throw new InvalidDataException("The dungeon exceeds 40 MiB.");
        using var client=new HttpClient(handler??new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false},handler==null)
            {Timeout=TimeSpan.FromSeconds(100),MaxResponseContentBufferSize=65536};
        using var request=new HttpRequestMessage(HttpMethod.Post,new Uri(portal,"DungeonUpload"));
        request.Headers.Add("X-Dungeon-Key",key);
        request.Content=new ByteArrayContent(payload);
        request.Content.Headers.ContentType=new MediaTypeHeaderValue("application/zip");
        // Receipt callbacks save the WPF workspace and may read the current editor controls.
        // Resume on the caller's UI context before invoking them.
        using var result=await client.SendAsync(request).ConfigureAwait(confirmed!=null);
        if((int)result.StatusCode is 401 or 403)
            throw new UnauthorizedAccessException("Get a new dungeon upload code and check Manage dungeon releases.");
        if(!result.IsSuccessStatusCode){
            string error="Upload failed (HTTP "+(int)result.StatusCode+"). Check the staff portal and API installation.";
            try{
                using var failure=JsonDocument.Parse(await result.Content.ReadAsStringAsync().ConfigureAwait(false));
                if(failure.RootElement.TryGetProperty("message",out var message))error=message.GetString()??error;
            }catch(JsonException){}
            throw new InvalidOperationException(error);
        }
        using var response=JsonDocument.Parse(await result.Content.ReadAsStringAsync().ConfigureAwait(confirmed!=null));
        var receipt=response.RootElement;
        var hash=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(payload));
        if(receipt.GetProperty("revision").GetString()!=hash||receipt.GetProperty("id").GetString()!=id)
            throw new InvalidDataException("The server receipt does not match this dungeon. Check before testing.");
        confirmed?.Invoke(receipt.GetProperty("stage").GetString()!,hash);
        return $"{receipt.GetProperty("name").GetString()}  ·  {receipt.GetProperty("stage").GetString()}  ·  {hash[..8]}";
    }
}

public partial class MainWindow
{
    private string dungeonPortal="", dungeonKey="";
    private sealed partial class DungeonWorkspace
    {
        private bool sendingDungeon;
        private async void SendToTest()
        {
            if(map?.Arena!=null){status.Text="Attach this map in Seasonal Events and publish the festival.";return;}
            if(sendingDungeon||!owner.CommitEdits()||map==null)return;
            var issues=DungeonFiles.Check(map,Project,owner.working,images);
            if(issues.Count!=0){ShowValidationIssues("Fix these dungeon fields",map,issues);return;}
            var fields=new StackPanel();
            void Note(string message)=>fields.Children.Add(new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,6)});
            Note($"Send {map.Name} to Test? A changed map replaces the current revision, ends its runs and removes it from public play until you publish again.");
            Note("Staff portal");
            var address=new TextBox{Text=owner.editorPortalAddress};
            fields.Children.Add(ExplainRelease(address,"Staff portal address","Use the same trusted staff portal where you created the code. Changing the address clears the saved code."));
            fields.Children.Add(owner.Button("Get dungeon upload code",()=>{
                try{
                    var site=ServerSnapshotClient.PortalAddress(address.Text);
                    Process.Start(new ProcessStartInfo(new Uri(site,"DungeonTesting").AbsoluteUri){UseShellExecute=true});
                }catch(Exception e){MessageBox.Show(e.Message);}
            }));
            Note("Paste your one-hour code from the Dungeon testing menu in the staff portal. It stays in memory for this portal only. Use HTTPS.");
            var secret=new PasswordBox{MaxLength=68,Padding=new Thickness(5)};
            fields.Children.Add(ExplainRelease(secret,"Dungeon upload code","Paste the 64 characters from Dungeon testing. Creating a new code replaces the old one. A server restart also expires it."));
            if(owner.dungeonPortal==address.Text)secret.Password=owner.dungeonKey;
            address.TextChanged+=(_,_)=>secret.Clear();
            if(!Prompt("Send to Test",fields,()=>ServerSnapshotClient.IsConnectionKey(secret.Password.Trim()),"Send to Test",true))return;
            var file=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".dungeon.zip");
            sendingDungeon=true;
            try{
                var portal=ServerSnapshotClient.PortalAddress(address.Text);
                var key=secret.Password.Trim();
                var id=map.Id;
                DungeonFiles.Export(file,map,Project,owner.baseline,owner.working,images);
                var bytes=File.ReadAllBytes(file);
                status.Text="Sending "+map.Name+" to the server…";
                var project=Project;
                var receipt=await DungeonUpload.Send(portal,key,id,bytes,confirmed:(stage,revision)=>{
                    if(project==owner.dungeonProject)owner.AcceptMapUpload(id,bytes,stage,revision);
                });
                owner.dungeonKey=key;
                owner.dungeonPortal=owner.editorPortalAddress=portal.AbsoluteUri;
                status.Text=receipt+"  ·  Server verified. Re-enter to play.";
            }catch(Exception e){
                if(e is UnauthorizedAccessException)owner.dungeonKey="";
                status.Text="Dungeon upload was not confirmed.";
                MessageBox.Show(owner,e.Message,"Send to Test",MessageBoxButton.OK,MessageBoxImage.Warning);
            }finally{
                sendingDungeon=false;
                try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
}
