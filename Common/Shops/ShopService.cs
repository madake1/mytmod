using System;
using System.Linq;
using madake1.Common.Data;
using madake1.Common.NpcBehavior;
using madake1.Common.Quests;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace madake1.Common.Shops;
// Vanilla purchase hooks are LOCAL ONLY in stable. Never enable this adapter in multiplayer.
internal static class ShopService
{
    internal const string AdapterName="Configured";
    private static string selected="";
    private static int selectedNpc=-1;
    internal static void Reset(){selected="";selectedNpc=-1;}
    internal static bool CanOpen(Player player,int npc,string id)
    {
        if(Main.netMode!=NetmodeID.SinglePlayer||!player.GetModPlayer<QuestPlayer>().Initialized
            ||!CharacterSystem.CanInteract(player,npc,out var c)||!AdventureCatalog.Shops.TryGetValue(id,out var shop))return false;
        // Ownership is derived from dialogue's whitelisted references, not a shop -> NPC dependency.
        var dialogue=AdventureCatalog.Dialogues[c.Dialogue];
        return dialogue.Nodes.Values.Any(n=>n.Options.Any(o=>o.Action?.Type=="openShop"&&o.Action.Shop==id))
            &&QuestRuntime.Evaluate(player,shop.Unlock);
    }
    internal static bool Open(Player player,int npc,string id)
    {
        if(!CanOpen(player,npc,id))return false;
        selected=id;selectedNpc=npc;
        Main.playerInventory=true;Main.stackSplit=9999;Main.npcChatText="";
        Main.SetNPCShopIndex(1);
        Main.instance.shop[1].SetupShop(NPCShopDatabase.GetShopName(Main.npc[npc].type,AdapterName),Main.npc[npc]);
        return true;
    }
    internal static void Fill(NPC npc,Item[] items)
    {
        Array.Clear(items);
        if(npc.whoAmI!=selectedNpc||!CanOpen(Main.LocalPlayer,selectedNpc,selected))return;
        int i=0;
        foreach(var product in AdventureCatalog.Shops[selected].Products)
        {
            var item=new Item();item.SetDefaults(AdventureCatalog.Items[product.Item]);
            item.shopCustomPrice=product.Price;item.shopSpecialCurrency=-1;items[i++]=item;
        }
    }
    internal static bool CanBuy(Player player,NPC npc,Item item)
        => npc.whoAmI==selectedNpc&&CanOpen(player,selectedNpc,selected)
            &&AdventureCatalog.Shops[selected].Products.Any(p=>AdventureCatalog.Items[p.Item]==item.type&&item.shopCustomPrice==p.Price&&item.shopSpecialCurrency==-1&&item.stack>0);
}
public sealed class ConfiguredShopPlayer : ModPlayer
{
    public override bool CanBuyItem(NPC vendor,Item[] shopInventory,Item item)
        => vendor.ModNPC is not ConfiguredCharacterNpc||ShopService.CanBuy(Player,vendor,item);
    public override bool CanSellItem(NPC vendor,Item[] shopInventory,Item item)
        => vendor.ModNPC is not ConfiguredCharacterNpc; // Minimal fixed catalogue; no buyback or sale economy.
    public override void OnEnterWorld()=>ShopService.Reset();
    public override void PostUpdate()
    {
        if(Main.dedServ||Player.whoAmI!=Main.myPlayer||Main.npcShop==0)return;
        if(Player.talkNPC>=0&&Main.npc[Player.talkNPC].ModNPC is ConfiguredCharacterNpc
            &&(Main.netMode!=NetmodeID.SinglePlayer||!CharacterSystem.CanInteract(Player,Player.talkNPC,out _)))
        {Main.SetNPCShopIndex(0);ShopService.Reset();}
    }
}
