using System.Collections.Generic;
using madake1.Common.Dialogue;
using Terraria;
using madake1.Common.Shops;
using Terraria.ID;
using Terraria.ModLoader;

namespace madake1.Common.NpcBehavior;

// Visual/chat adapter; quest definitions, state and server validation live in Common/Quests.
public abstract class ConfiguredCharacterNpc : ModNPC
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

    // Empty adapter shop; optional JSON actions supply the contents when opened.
    public override void AddShops() => new NPCShop(Type,ShopService.AdapterName).Register();
    public override void ModifyActiveShop(string shopName,Item[] items) => ShopService.Fill(NPC,items);

    public override string GetChat() => DialogueService.Chat(NPC.whoAmI);

    public override void FindFrame(int frameHeight) => NPC.frame.Y = 0;

    public override void SetChatButtons(ref string button, ref string button2)
        => DialogueService.Buttons(ref button,ref button2);

    public override void OnChatButtonClicked(bool firstButton, ref string shopName)
    {
        DialogueService.Click(NPC.whoAmI,firstButton);
    }
}
