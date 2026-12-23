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
    public async Task<IActionResult> OnPostGrantAsync(Guid roleId,bool test,bool manage,CancellationToken ct){
        if(!ModelState.IsValid||roleId==Guid.Empty)return BadRequest();
        var result=await api.DungeonPermissionAsync(HttpContext,roleId,test,manage,ct);
        if(result.ErrorCode=="fresh_mfa_required")return Verify();
        if(!result.Success){Error=result.ErrorMessage??"Could not update permissions.";return await OnGetAsync(ct);}
        TempData["DungeonNotice"]="Dungeon permissions saved.";
        return RedirectToPage();
    }
    IActionResult Verify(){
        TempData["DungeonNotice"]="MFA renewed. Repeat the action to confirm.";
        return RedirectToPage("/Account/StepUp",new {returnUrl=Url.Page("/DungeonTesting")});
    }
}
