namespace IRLMMO.Api.Endpoints;

internal static class DungeonClearPolicy
{
    // Without a required objective, do not turn entering an empty map into a clear.
    internal static bool Ready(bool exited,bool met,bool required)=>met&&(required||exited);

    // Staff admission and roster membership have already been checked on the server.
    // Test maps can be played before the public seasonal catalogue accepts their revision.
    internal static bool SeasonalClearAllowed(string stage, bool active, bool linked) =>
        stage is "Test" or "Pre-Release" || (stage == "Published" && active && linked);

    // Gold accompanies the per-run token receipt. Preserve other maps' economies.
    internal static int Gold(int tokens,string? configured)=>tokens<=0?0:
        int.TryParse(configured,out int amount)&&amount is >=0 and <=1000000?amount:100;
}
