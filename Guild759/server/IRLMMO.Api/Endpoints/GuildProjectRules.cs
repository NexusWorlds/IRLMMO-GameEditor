using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace IRLMMO.Activities;

public sealed class GuildProjectRules
{
    public string Key {get;set;}="guild_snowman";
    public string Title {get;set;}="Great Guild Snowman";
    public string Edition {get;set;}="2026";
    public string Enemy {get;set;}="Frostlight Yeti";
    public string Visual {get;set;}="enemy.boss.yeti";
    public string Trophy {get;set;}="Frostlight Snowman";
    public string[] Stages {get;set;}=["Gather snow","Snow mound","Packed base","Reinforced body","Scarf and face","Top hat","Heart glowing","Guardian awakened"];
    public string[] StageArt {get;set;}=["","","","","","","",""];
    public string TrophyArt {get;set;}="item.home.furniture.frostlight_snowman";
    public int ActiveDays {get;set;}=14;
    public int BaseSnow {get;set;}=8;
    public int SnowPerAccount {get;set;}=8;
    public int Level {get;set;}=50;
    public int Health {get;set;}=550;
    public int PerFighter {get;set;}=425;
    public int Power {get;set;}=105;
    public int ReadySeconds {get;set;}=30;
    public int BuildTokens {get;set;}=10;
    public int VictoryTokens {get;set;}=25;
    public int DailyTokens {get;set;}=5;
    public int DeliveryXp {get;set;}=10;
    public int VictoryXp {get;set;}=500;
    public bool TemporaryCourt {get;set;}=true;
    public int[] Goals(int accounts){
        int n=Math.Clamp(accounts,1,120);
        int parts=2+2*n;
        return [BaseSnow+n*SnowPerAccount,..Enumerable.Range(0,4).Select(i=>(parts+3-i)/4)];
    }
    public int Stage(int[] have,int[] need){
        if(have[0]==0)return 0;
        if(have[0]*2<need[0])return 1;
        if(have[0]<need[0])return 2;
        for(int i=1;i<5;i++)if(have[i]<need[i])return 1+i;
        return 6;
    }
    public static readonly TreeRecipe[] Recipes=[
        new("frame","Reinforced Frame","blacksmithing","blacksmith_anvil","Anvil","blacksmith_hammer","copper_ingot",2,"iron_ore",2,0,0),
        new("scarf","Festive Scarf","tailoring","tailoring_workbench","Tailoring","tailoring_kit","linen_thread",2,"wild_fiber",4,0,0),
        new("hat","Enchanted Top Hat","leatherworking","leatherworking_tanning","Tanning","leatherworking_knife","rough_leather",2,"linen_cloth",1,0,0),
        new("heart","Heart","alchemy","alchemy","Alchemy","alchemy_kit","herbal_extract",2,"creature_essence",1,0,0)];
    public static readonly string[] Materials=["frostlight_packed_snow",..Recipes.Select(v=>v.Product)];
    public void Validate(){
        if(!Regex.IsMatch(Key,@"\A[a-z][a-z0-9_]{0,35}\z")||!Regex.IsMatch(Edition,@"\A[a-zA-Z0-9_-]{1,16}\z")||
            !Regex.IsMatch(Visual,@"\Aenemy\.boss\.[a-z0-9_]{1,38}\z")||Stages is not {Length:8}||
            StageArt is not {Length:8}||StageArt.Append(TrophyArt).Any(x=>x==null||x!=""&&!Regex.IsMatch(x,@"\Aitem\.home\.furniture\.[a-z0-9_]{1,90}\z"))||
            string.IsNullOrEmpty(TrophyArt)||
            Stages.Concat([Title,Trophy,Enemy]).Any(x=>string.IsNullOrWhiteSpace(x)||x.Length>48)||
            ActiveDays is <1 or >90||BaseSnow is <1 or >500||SnowPerAccount is <1 or >100||
            Level is <1 or >50||Health is <100 or >20000||PerFighter is <1 or >5000||Power is <10 or >500||
            ReadySeconds is <10 or >180||new[]{BuildTokens,VictoryTokens,DailyTokens,DeliveryXp,VictoryXp}.Any(x=>x is <0 or >5000))
            throw new InvalidDataException("Check guild project names, stage labels, population, combat and reward settings.");
    }
}
