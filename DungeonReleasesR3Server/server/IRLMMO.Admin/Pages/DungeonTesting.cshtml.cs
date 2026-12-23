using IRLMMO.Admin.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace IRLMMO.Admin.Pages;

[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class DungeonTestingModel(AdminApiSession api):PageModel
{
    public DungeonOptions? Options {get;private set;}
    public string? Key {get;private set;}
    public string? Error {get;private set;}
    public async Task<IActionResult> OnGetAsync(CancellationToken ct){
        var result=await api.DungeonOptionsAsync(HttpContext,ct);
        if(result.StatusCode==401)return RedirectToPage("/Account/Login");
        if(!result.Success||result.Value==null)Error=result.ErrorMessage??"Dungeon testing access required.";
        else Options=result.Value;
        return Page();
    }
    public async Task<IActionResult> OnPostKeyAsync(CancellationToken ct){
        var result=await api.DungeonKeyAsync(HttpContext,ct);
        if(result.ErrorCode=="fresh_mfa_required")return Verify();
        if(result.Success)Key=result.Value?.Key;
        else Error=result.ErrorMessage??"Could not create an upload key.";
        return await OnGetAsync(ct);
    }
    IActionResult Verify(){
        TempData["DungeonNotice"]="After verifying MFA, select Create upload code again.";
        return RedirectToPage("/Account/StepUp",new {returnUrl=Url.Page("/DungeonTesting")});
    }
}
