using madake1.Common.Adventure;
using madake1.Common.WorldRules;
using madake1.Content.NPCs;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace madake1.Common.Quests;

internal static class QuestService
{
    internal static bool CanInteract(Player player, int npcIndex)
        => AdventureWorldSystem.IsAdventureWorld && player.active && !player.dead
        && npcIndex >= 0 && npcIndex < Main.maxNPCs && Main.npc[npcIndex].active
        && Main.npc[npcIndex].type == ModContent.NPCType<PrototypeTraveler>()
        && Vector2.DistanceSquared(player.Center, Main.npc[npcIndex].Center) <= 160 * 160;

    internal static string Execute(Player player, int npcIndex, QuestAction action)
    {
        if (Main.netMode == NetmodeID.MultiplayerClient || !CanInteract(player, npcIndex))
            return "TooFar";
        var state = player.GetModPlayer<AdventurePlayer>();
        if (Main.netMode == NetmodeID.Server && !state.QuestSessionInitialized)
            return "NotInitialized";
        var progress = state.TravelerProgress;
        int available = 0;
        // Only the main inventory/hotbar. Do not consume bank, void bag or mouse items.
        for (int slot = 0; slot < 58; slot++)
            if (player.inventory[slot].type == TravelerQuest.RequiredItem)
                available += player.inventory[slot].stack;
        if (!progress.TryAdvance(action, available, TravelerQuest.RequiredCount, out var next, out int consumed))
            return action == QuestAction.Deliver && progress.Stage == QuestStage.Active ? "MissingItems" : "NoChange";
        int remaining = consumed;
        for (int slot = 0; slot < 58 && remaining > 0; slot++)
        {
            Item item = player.inventory[slot];
            if (item.type != TravelerQuest.RequiredItem) continue;
            int take = System.Math.Min(item.stack, remaining);
            item.stack -= take;
            remaining -= take;
            if (item.stack == 0) item.TurnToAir();
            if (Main.netMode == NetmodeID.Server)
                NetMessage.SendData(MessageID.SyncEquipment, -1, -1, null, player.whoAmI, slot);
        }
        // Commit before granting the reward, so queued duplicate claims are harmless.
        state.TravelerProgress = next;
        if (action == QuestAction.Claim)
        {
            int index = player.QuickSpawnItem(player.GetSource_Misc("TravelerQuestReward"),
                TravelerQuest.RewardItem, TravelerQuest.RewardCount);
            if (index < 0 || index >= Main.maxItems)
            {
                state.TravelerProgress = progress;
                return "RewardUnavailable";
            }
            Main.item[index].playerIndexTheItemIsReservedFor = player.whoAmI;
            if (Main.netMode == NetmodeID.Server)
                NetMessage.SendData(MessageID.ItemOwner, -1, -1, null, index);
        }
        return action switch { QuestAction.Accept => "Accepted", QuestAction.Deliver => "Delivered", _ => "Rewarded" };
    }
}
