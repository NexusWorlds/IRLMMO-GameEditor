using System.Net;
using System.Net.Http;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    sealed class DungeonTransport(HttpStatusCode code,string id,bool delayed=false) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            if(delayed)await Task.Delay(15,ct).ConfigureAwait(false);
            if(request.Method!=HttpMethod.Post || request.RequestUri!.AbsoluteUri!="https://portal.invalid/DungeonUpload" ||
               request.Headers.GetValues("X-Dungeon-Key").Single()!=new string('A',64) ||
               request.Content!.Headers.ContentType!.MediaType!="application/zip")throw new Exception("Upload contract mismatch.");
            var hash=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(await request.Content.ReadAsByteArrayAsync(ct)));
            return new HttpResponseMessage(code) { Content=new StringContent(System.Text.Json.JsonSerializer.Serialize(
                new {id,name="Vault",stage="Test",revision=hash}))};
        }
    }
    static void VerifyMapReceipt(string id,byte[] payload)
    {
        var dispatcher=System.Windows.Threading.Dispatcher.CurrentDispatcher;
        var frame=new System.Windows.Threading.DispatcherFrame();
        bool received=false;
        Exception? failure=null;
        dispatcher.BeginInvoke(new Action(async ()=>{
            try {
                using var mock=new DungeonTransport(HttpStatusCode.OK,id,true);
                await DungeonUpload.Send(new Uri("https://portal.invalid/"),new string('A',64),id,payload,mock,
                    (stage,hash)=>received=dispatcher.CheckAccess()&&stage=="Test"&&hash.Length==64);
            }catch(Exception ex){failure=ex;}
            finally{frame.Continue=false;}
        }));
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        if(failure!=null)throw failure;
        Check(received,"Expected upload receipt on the editor thread");
    }
    static void VerifyDungeonUpload()
    {
        string Upload(HttpStatusCode status,string id="vault")=>DungeonUpload.Send(new Uri("https://portal.invalid/"),new string('A',64),
            "vault",[1,2,3],new DungeonTransport(status,id)).GetAwaiter().GetResult();
        if(!Upload(HttpStatusCode.OK).Contains("Vault  ·  Test"))throw new Exception("Missing revision.");
        try{Upload(HttpStatusCode.Forbidden);throw new Exception("Expected expired key.");}catch(UnauthorizedAccessException){}
        try{Upload(HttpStatusCode.OK,"other");throw new Exception("Expected incorrect receipt.");}catch(System.IO.InvalidDataException){}
    }
}
