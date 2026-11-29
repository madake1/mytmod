using madake1.Common.Data;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
namespace madake1.Common.Quests;
public sealed class QuestKillEvents : GlobalNPC
{
    public override void OnKill(NPC npc)
    {
        if(Main.netMode==NetmodeID.MultiplayerClient||npc.friendly||npc.lifeMax<=5)return;
        // Personal participation: playerInteraction is set by authoritative damage hooks.
        foreach(var player in Main.player)
            if(player.active&&!player.dead&&npc.playerInteraction[player.whoAmI])
                foreach(var key in AdventureCatalog.Monsters)
                    if(key.Value==npc.type)QuestRuntime.Dispatch(player,"kill",key.Key);
    }
}
