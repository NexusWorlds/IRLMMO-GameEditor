using System.Net.Http.Headers;
using IRLMMO.Admin.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
namespace IRLMMO.Admin.Pages;

[AllowAnonymous]
public sealed class SeasonDownloadModel(IOptions<AdminApiOptions> options):PageModel
{
    public async Task<IActionResult> OnGetAsync(string? id,string? revision,CancellationToken ct)
    {
        Response.Headers.CacheControl="no-store";
        string key=Request.Headers["X-Dungeon-Key"].ToString();
        if(key.Length!=64 || !key.All(Uri.IsHexDigit))return Unauthorized();
        if(id==null||!System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[a-z][a-z0-9_]{0,47}\z"))return BadRequest();
        string path="/api/editor/seasons/"+Uri.EscapeDataString(id);
        if(revision!=null){
            if(revision.Length!=64||!revision.All(Uri.IsHexDigit))return BadRequest();
            path+="?revision="+revision;
        }
        using var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){
            Timeout=TimeSpan.FromSeconds(90),MaxResponseContentBufferSize=40*1024*1024};
        using var request=new HttpRequestMessage(HttpMethod.Get,new Uri(new Uri(options.Value.BaseUrl),path));
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
        using var response=await client.SendAsync(request,ct);
        if(!response.IsSuccessStatusCode)return StatusCode((int)response.StatusCode);
        string expected=revision==null?"application/json":"application/zip";
        if(response.Content.Headers.ContentType?.MediaType!=expected)return StatusCode(502);
        return File(await response.Content.ReadAsByteArrayAsync(ct),expected);
    }
}