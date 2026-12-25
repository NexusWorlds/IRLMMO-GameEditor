using System;

namespace IRLMMO.Core.Dungeons;

// One shared set of terms per victory. The optional override replaces only the base.
public sealed record EncounterPrize(int Tokens=0,string? ItemId=null,int ChancePercent=0,int? BaseXp=null)
{
    public bool Valid() => Tokens is >=0 and <=10000 && ChancePercent is >=0 and <=100 &&
        (ItemId==null ? ChancePercent==0 : ChancePercent>0 && !string.IsNullOrWhiteSpace(ItemId)) &&
        BaseXp is not (<0 or >1000000);
    public bool Drops(int roll) => ItemId!=null && roll>=0 && roll<ChancePercent;

    // Map Editor DungeonDifficulty ids. Medium (0) and Easy (1) are not ordered.
    public static decimal Factor(int tier) => tier switch {
        1=>.8m, 2=>1.2m, 3=>1.5m, 4=>1.75m, 5=>2m, _=>1m
    };
    // Apply the cap to personal credit only. Guild progression uses the uncapped adjusted base.
    public static long Personal(long withBonuses,int actualLevel,int maximumLevel) =>
        actualLevel>=maximumLevel?0L:withBonuses;
    public static long Scale(long amount,decimal factor) =>
        checked((long)Math.Round(amount*factor,MidpointRounding.AwayFromZero));
}
