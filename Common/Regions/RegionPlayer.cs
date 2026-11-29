using System.Collections.Generic;
using madake1.Common.Data;
using Terraria.ModLoader;
namespace madake1.Common.Regions;
public sealed class RegionPlayer : ModPlayer
{
    private readonly HashSet<string> inside=new();
    private bool initialized;
    public override void OnEnterWorld()=>Reset();
    public override void PlayerDisconnect()=>Reset();
    internal void Reset(){inside.Clear();initialized=false;}
    internal List<string> Poll()
    {
        var entered=new List<string>();
        foreach(var region in AdventureCatalog.Regions.Values)
        {
            bool now=region.InWorld&&region.Contains(Player.Center),before=inside.Contains(region.Id);
            if(now)inside.Add(region.Id);else inside.Remove(region.Id);
            if(initialized&&now&&!before)entered.Add(region.Id);
        }
        initialized=true;
        return entered;
    }
}
