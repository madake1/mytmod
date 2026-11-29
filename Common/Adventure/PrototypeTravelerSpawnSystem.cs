using madake1.Common.WorldRules;
using madake1.Content.NPCs;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace madake1.Common.Adventure;

// One real, stationary character, anchored to the map rather than any player.
public sealed class PrototypeTravelerSpawnSystem : ModSystem
{
    public override void PostUpdateWorld()
    {
        if (Main.netMode == NetmodeID.MultiplayerClient
            || !AdventureWorldSystem.IsAdventureWorld || Main.GameUpdateCount % 60 != 0)
            return;
        if (!TryGetAnchor(out var position)) return;
        int npcType = ModContent.NPCType<PrototypeTraveler>();
        NPC traveler = null;
        foreach (var npc in Main.npc)
        {
            if (!npc.active || npc.type != npcType) continue;
            if (traveler == null) traveler = npc;
            else
            {
                npc.active = false;
                if (Main.netMode == NetmodeID.Server)
                    NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, npc.whoAmI);
            }
        }
        if (traveler == null)
        {
            int index = NPC.NewNPC(new EntitySource_Misc("TravelerAnchor"),
                (int)position.X + 9, (int)position.Y + 40, npcType);
            if (index >= Main.maxNPCs) return;
            traveler = Main.npc[index];
        }
        if (Vector2.DistanceSquared(traveler.position, position) > 16 * 16)
        {
            traveler.position = position;
            traveler.velocity = Vector2.Zero;
            traveler.netUpdate = true;
        }
    }

    private static bool TryGetAnchor(out Vector2 position)
    {
        // Prefer six tiles east of spawn; look for a clear standing space nearby.
        for (int offset = 6; offset <= 12; offset++)
        for (int y = Main.spawnTileY - 10; y <= Main.spawnTileY + 30; y++)
        {
            int x = Main.spawnTileX + offset;
            if (!WorldGen.InWorld(x, y, 10) || !WorldGen.SolidTile(x, y)) continue;
            var candidate = new Vector2(x * 16, y * 16 - 40);
            if (Collision.SolidCollision(candidate, 18, 40)) continue;
            position = candidate;
            return true;
        }
        position = default;
        return false;
    }
}
