namespace IRLMMO.Api.Endpoints;

internal static class ServerBuild
{
    // Update this single value when preparing the next GameServer patch.
    internal const int Number = 791;

    internal static void MapServerBuild(this IEndpointRouteBuilder endpoints)
    {
        static IResult ReadBuild(HttpContext context)
        {
            context.Response.Headers["Cache-Control"] = "no-store";
            return Results.Ok(new { build = Number, frostlightEconomy = 2, questDialogue = 2, questRevision = 3, shopCurrencies = 1, walkOnLinks = 1 });
        }
        endpoints.MapGet("/server-build", (HttpContext context) => ReadBuild(context)).AllowAnonymous();
        endpoints.MapGet("/admin/server-build", (HttpContext context) => ReadBuild(context)).RequireAuthorization(policy => policy.RequireAuthenticatedUser().RequireClaim("mfa", "true")
            .RequireAssertion(context => TestDungeonEndpoints.HasStaffRole(context.User)));
    }
}
