using System.Net.Http.Headers;
using IRLMMO.Admin.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
namespace IRLMMO.Admin.Pages;

// Only the short-lived editor credential is forwarded. Browser identity and cookies never grant upload rights.
[AllowAnonymous,IgnoreAntiforgeryToken(Order=1001),RequestSizeLimit(40*1024*1024)]
public sealed class DungeonUploadModel(IOptions<AdminApiOptions> options):PageModel
{
    public IActionResult OnGet()=>NotFound();
    public async Task<IActionResult> OnPostAsync(CancellationToken ct){
        var key=Request.Headers["X-Dungeon-Key"].ToString();
        if(key.Length!=64||!key.All(Uri.IsHexDigit))return Unauthorized();
        if(Request.ContentType!="application/zip"||Request.ContentLength is not (>0 and <=40*1024*1024))return BadRequest();
        using var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(90)};
        using var request=new HttpRequestMessage(HttpMethod.Post,new Uri(new Uri(options.Value.BaseUrl),"/api/editor/dungeons"));
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
        request.Content=new StreamContent(Request.Body);
        request.Content.Headers.ContentType=new MediaTypeHeaderValue("application/zip");
        request.Content.Headers.ContentLength=Request.ContentLength;
        using var result=await client.SendAsync(request,ct);
        return new ContentResult { StatusCode=(int)result.StatusCode, ContentType="application/json",
            Content=await result.Content.ReadAsStringAsync(ct) };
    }
}
