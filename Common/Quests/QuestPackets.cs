using System.IO;
using madake1.Common.Adventure;
using madake1.Common.Networking;
using madake1.Common.WorldRules;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace madake1.Common.Quests;

internal static class QuestPackets
{
    private static ModPacket Packet(MyMessageType type)
    {
        var packet = ModContent.GetInstance<MDK>().GetPacket();
        packet.Write((byte)type);
        packet.Write(AdventureWorldSystem.ProgressScope);
        return packet;
    }

    internal static void SendHello(Player player)
    {
        var packet = Packet(MyMessageType.QuestHello);
        var progress = player.GetModPlayer<AdventurePlayer>().TravelerProgress;
        packet.Write((byte)progress.Stage);
        packet.Write((byte)progress.Delivered);
        packet.Send();
    }

    internal static void Request(int npcIndex, QuestAction action)
    {
        if (Main.netMode == NetmodeID.SinglePlayer)
        {
            Main.npcChatText = QuestDialogue.Text(QuestService.Execute(Main.LocalPlayer, npcIndex, action))
                + "\n" + QuestDialogue.Chat(Main.LocalPlayer);
            return;
        }
        var packet = Packet(MyMessageType.QuestAction);
        packet.Write((short)npcIndex);
        packet.Write((byte)action);
        packet.Send();
    }

    private static void SendState(Player player, int npcIndex, string result)
    {
        var packet = Packet(MyMessageType.QuestState);
        var progress = player.GetModPlayer<AdventurePlayer>().TravelerProgress;
        packet.Write((byte)progress.Stage);
        packet.Write((byte)progress.Delivered);
        packet.Write((short)npcIndex);
        packet.Write(result);
        packet.Send(player.whoAmI);
    }

    internal static void Handle(MyMessageType type, BinaryReader reader, int whoAmI)
    {
        string scope = reader.ReadString();
        if (scope != AdventureWorldSystem.ProgressScope || string.IsNullOrEmpty(scope)) return;
        if (Main.netMode == NetmodeID.Server)
        {
            if (whoAmI < 0 || whoAmI >= Main.maxPlayers || !Main.player[whoAmI].active) return;
            var player = Main.player[whoAmI];
            var state = player.GetModPlayer<AdventurePlayer>();
            if (type == MyMessageType.QuestHello)
            {
                int stage = reader.ReadByte();
                int count = reader.ReadByte();
                // Local character save is trusted ONCE on entry, never as an in-session update.
                if (state.QuestSessionInitialized || stage > 3 || count > TravelerQuest.RequiredCount) return;
                state.TravelerProgress = QuestProgress.Restore(stage, count, TravelerQuest.RequiredCount);
                state.QuestSessionInitialized = true;
                SendState(player, -1, "");
            }
            else if (type == MyMessageType.QuestAction)
            {
                int npcIndex = reader.ReadInt16();
                var action = (QuestAction)reader.ReadByte();
                if (action > QuestAction.Claim) return;
                string result = QuestService.Execute(player, npcIndex, action);
                SendState(player, npcIndex, result);
            }
        }
        else if (Main.netMode == NetmodeID.MultiplayerClient && type == MyMessageType.QuestState)
        {
            int stage = reader.ReadByte();
            int count = reader.ReadByte();
            int npcIndex = reader.ReadInt16();
            string result = reader.ReadString();
            if (stage > 3 || count > TravelerQuest.RequiredCount) return;
            Main.LocalPlayer.GetModPlayer<AdventurePlayer>().TravelerProgress =
                QuestProgress.Restore(stage, count, TravelerQuest.RequiredCount);
            // Never replace another NPC's dialogue after the player has closed this chat.
            if (result.Length > 0 && Main.LocalPlayer.talkNPC == npcIndex && QuestService.CanInteract(Main.LocalPlayer, npcIndex))
                Main.npcChatText = QuestDialogue.Text(result) + "\n" + QuestDialogue.Chat(Main.LocalPlayer);
        }
    }
}
