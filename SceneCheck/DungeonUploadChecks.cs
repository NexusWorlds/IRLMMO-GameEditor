using System.Net;
using System.Net.Http;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    sealed class DungeonTransport(HttpStatusCode code,string id) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            if(request.Method!=HttpMethod.Post || request.RequestUri!.AbsoluteUri!="https://portal.invalid/DungeonUpload" ||
               request.Headers.GetValues("X-Dungeon-Key").Single()!=new string('A',64) ||
               request.Content!.Headers.ContentType!.MediaType!="application/zip")throw new Exception("Upload contract mismatch.");
            var hash=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(await request.Content.ReadAsByteArrayAsync(ct)));
            return new HttpResponseMessage(code) { Content=new StringContent(System.Text.Json.JsonSerializer.Serialize(
                new {id,name="Vault",stage="Test",revision=hash}))};
        }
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
