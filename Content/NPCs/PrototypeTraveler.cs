using System.Collections.Generic;
using madake1.Common.Quests;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace madake1.Content.NPCs;

// Visual/chat adapter; quest definitions, state and server validation live in Common/Quests.
[AutoloadHead]
public sealed class PrototypeTraveler : ModNPC
{
    public override void SetStaticDefaults()
    {
        Main.npcFrameCount[Type] = 25;
        NPCID.Sets.ExtraFramesCount[Type] = 9;
        NPCID.Sets.AttackFrameCount[Type] = 4;
    }

    public override void SetDefaults()
    {
        NPC.townNPC = true;
        NPC.friendly = true;
        NPC.width = 18;
        NPC.height = 40;
        NPC.aiStyle = -1;
        NPC.damage = 0;
        NPC.lifeMax = 250;
        NPC.dontTakeDamage = true;
        AnimationType = NPCID.Guide;
    }

    // This character is placed at the adventure map spawn anchor, never by housing AI.
    public override bool CanTownNPCSpawn(int numTownNPCs) => false;

    public override List<string> SetNPCNameList() => new() { DisplayName.Value };

    public override string GetChat() => QuestDialogue.Chat(Main.LocalPlayer);

    public override void FindFrame(int frameHeight) => NPC.frame.Y = 0;

    public override void SetChatButtons(ref string button, ref string button2)
        => button = QuestDialogue.Button(Main.LocalPlayer);

    public override void OnChatButtonClicked(bool firstButton, ref string shopName)
    {
        if (firstButton && QuestDialogue.Button(Main.LocalPlayer).Length > 0)
            QuestPackets.Request(NPC.whoAmI, QuestDialogue.Action(Main.LocalPlayer));
    }
}
