namespace IRLMMO.Api.Endpoints;

internal static class DungeonClearPolicy
{
    // Without a required objective, do not turn entering an empty map into a clear.
    internal static bool Ready(bool exited,bool met,bool required)=>met&&(required||exited);

    // Gold accompanies the per-run token receipt. Preserve other maps' economies.
    internal static int Gold(int tokens,string? configured)=>tokens<=0?0:
        int.TryParse(configured,out int amount)&&amount is >=0 and <=1000000?amount:100;
}
