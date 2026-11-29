using System;
using System.Linq;
using madake1.Common.Data;
using madake1.Common.NpcBehavior;
using madake1.Common.Quests;
using madake1.Common.WorldRules;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace madake1.Common.Shops;
// The vanilla shop displays products only. Purchases always go through the authoritative service.
internal static class ShopService
{
    internal const string AdapterName="Configured";
    internal static ConfiguredShopPlayer State(Player p)=>p.GetModPlayer<ConfiguredShopPlayer>();
    internal static void Reset(){if(!Main.dedServ)State(Main.LocalPlayer).Clear();}
    internal static bool CanOpen(Player player,int npc,string id)
    {
        if(!player.GetModPlayer<QuestPlayer>().Initialized||!CharacterSystem.CanInteract(player,npc,out var c)
            ||!AdventureCatalog.Shops.TryGetValue(id,out var shop))return false;
        var dialogue=AdventureCatalog.Dialogues[c.Dialogue];
        return dialogue.Nodes.Values.Any(n=>QuestRuntime.Evaluate(player,n.Condition)&&n.Options.Any(o=>o.Action?.Type=="openShop"&&o.Action.Shop==id&&QuestRuntime.Evaluate(player,o.Condition)))
            &&QuestRuntime.Evaluate(player,shop.Unlock);
    }
    internal static bool Open(Player player,int npc,string id)
    {
        if(Main.netMode==NetmodeID.MultiplayerClient||!CanOpen(player,npc,id))return false;
        var s=State(player);s.Shop=id;s.Npc=npc;s.Scope=AdventureWorldSystem.ProgressScope;
        s.Token=Guid.NewGuid().ToString("N");s.Expires=Main.GameUpdateCount+3600;
        if(Main.netMode==NetmodeID.Server)ShopPackets.SendState(player,true,"");
        else Show(player);
        return true;
    }
    internal static void Show(Player player)
    {
        var s=State(player);
        if(player.talkNPC!=s.Npc||!CanOpen(player,s.Npc,s.Shop)){s.Clear();return;}
        Main.playerInventory=true;Main.stackSplit=9999;Main.npcChatText="";Main.SetNPCShopIndex(1);
        Main.instance.shop[1].SetupShop(NPCShopDatabase.GetShopName(Main.npc[s.Npc].type,AdapterName),Main.npc[s.Npc]);
    }
    internal static void Fill(NPC npc,Item[] items)
    {
        Array.Clear(items);var s=State(Main.LocalPlayer);
        if(npc.whoAmI!=s.Npc||!CanOpen(Main.LocalPlayer,s.Npc,s.Shop))return;
        int i=0;
        foreach(var product in AdventureCatalog.Shops[s.Shop].Products)
        {
            var item=new Item();item.SetDefaults(AdventureCatalog.Items[product.Item]);
            item.shopCustomPrice=product.Price;item.shopSpecialCurrency=-1;items[i++]=item;
        }
    }
    internal static int Product(Player player,NPC npc,Item item)
    {
        var s=State(player);
        if(s.Npc!=npc.whoAmI||!CanOpen(player,s.Npc,s.Shop)||item.shopSpecialCurrency!=-1)return -1;
        var products=AdventureCatalog.Shops[s.Shop].Products;
        for(int i=0;i<products.Count;i++)if(AdventureCatalog.Items[products[i].Item]==item.type&&item.shopCustomPrice==products[i].Price)return i;
        return -1;
    }
    internal static bool CanBuy(Player player,NPC npc,Item item)=>Product(player,npc,item)>=0;
    // A single-use connection-local token serializes one-unit purchases. No client prices/amounts/items accepted.
    internal static string Purchase(Player player,int npc,string shop,string token,int product)
    {
        if(Main.netMode==NetmodeID.MultiplayerClient)return "仅服务器可执行购买。";
        var s=State(player);
        if(token.Length!=32||token!=s.Token||npc!=s.Npc||shop!=s.Shop||s.Scope!=AdventureWorldSystem.ProgressScope
            ||Main.GameUpdateCount>=s.Expires||!CanOpen(player,npc,shop))return "商店会话已失效，请重新交谈。";
        s.Token=Guid.NewGuid().ToString("N");s.Expires=Main.GameUpdateCount+3600;
        if(product<0||product>=AdventureCatalog.Shops[shop].Products.Count)return "商品无效。";
        var entry=AdventureCatalog.Shops[shop].Products[product];
        if(!TryPlan(player.inventory,AdventureCatalog.Items[entry.Item],entry.Price,out var plan))return "钱币不足或背包空间不足（仅使用随身钱币）。";
        // Validate the complete debit/change/delivery before mutating any slot. Game-thread synchronous commit.
        for(int i=0;i<58;i++)
        {
            player.inventory[i]=plan[i];
            if(Main.netMode==NetmodeID.Server)NetMessage.SendData(MessageID.SyncEquipment,-1,-1,null,player.whoAmI,i);
        }
        return "";
    }
    internal static bool TryPlan(Item[] inventory,int type,int price,out Item[] plan)
    {
        var slots=inventory.Take(58).Select(i=>i.Clone()).ToArray();plan=slots;
        int[] coins={ItemID.CopperCoin,ItemID.SilverCoin,ItemID.GoldCoin,ItemID.PlatinumCoin};
        long[] values={1,100,10000,1000000};long money=0;
        for(int i=0;i<58;i++)for(int c=0;c<4;c++)if(slots[i].type==coins[c]){money+=(long)slots[i].stack*values[c];slots[i].TurnToAir();break;}
        if(price<=0||money<price)return false;
        long change=money-price;
        bool Add(int itemType,long quantity)
        {
            int max=ContentSamples.ItemsByType[itemType].maxStack;
            foreach(var item in slots.Where(i=>i.type==itemType&&i.stack<max)) {int n=(int)Math.Min(quantity,max-item.stack);item.stack+=n;quantity-=n;if(quantity==0)return true;}
            // Ordinary goods cannot be placed in coin/ammo slots; coin change may use coin slots.
            bool coin=coins.Contains(itemType);
            var available=coin?Enumerable.Range(50,4).Concat(Enumerable.Range(0,50)):Enumerable.Range(0,50);
            foreach(int i in available)if(quantity>0&&slots[i].IsAir){int n=(int)Math.Min(quantity,max);slots[i].SetDefaults(itemType);slots[i].stack=n;quantity-=n;}
            return quantity==0;
        }
        for(int c=3;c>=0;c--){long n=change/values[c];change%=values[c];if(n>0&&!Add(coins[c],n))return false;}
        return Add(type,1);
    }
}
public sealed class ConfiguredShopPlayer : ModPlayer
{
    internal string Shop="",Token="",Scope="";
    internal int Npc=-1;
    internal ulong Expires;
    internal bool Pending;
    private bool clickArmed=true;
    internal void Clear(){Shop="";Token="";Scope="";Npc=-1;Pending=false;Expires=0;}
    public override void Initialize()=>Clear();
    public override void PlayerDisconnect()=>Clear();
    public override void OnEnterWorld()=>Clear();
    public override bool CanBuyItem(NPC vendor,Item[] shopInventory,Item item)
    {
        if(vendor.ModNPC is not ConfiguredCharacterNpc)return true;
        int product=ShopService.Product(Player,vendor,item);
        if(product>=0&&!Pending&&clickArmed)
        {
            clickArmed=false;
            if(Main.netMode==NetmodeID.MultiplayerClient){Pending=true;Expires=Main.GameUpdateCount+180;ShopPackets.Buy(Player,product);}
            else if(Main.netMode==NetmodeID.SinglePlayer)
            {
                string result=ShopService.Purchase(Player,Npc,Shop,Token,product);
                if(result!="")Main.NewText(result);
            }
        }
        return false; // Never run the client-side vanilla debit or item creation, even in single player.
    }
    public override bool CanSellItem(NPC vendor,Item[] shopInventory,Item item)=>vendor.ModNPC is not ConfiguredCharacterNpc;
    public override void PostUpdate()
    {
        if(!Main.mouseLeft&&!Main.mouseRight)clickArmed=true;
        if(Shop=="")return;
        if(Main.netMode!=NetmodeID.MultiplayerClient)
        {
            if(Main.GameUpdateCount>=Expires||!ShopService.CanOpen(Player,Npc,Shop))
            {
                if(Main.netMode==NetmodeID.SinglePlayer&&Player.whoAmI==Main.myPlayer)Main.SetNPCShopIndex(0);
                Clear();
            }
            return;
        }
        if(Player.whoAmI!=Main.myPlayer)return;
        if((Pending&&Main.GameUpdateCount>=Expires)||Player.talkNPC!=Npc||!ShopService.CanOpen(Player,Npc,Shop))
        {Clear();Main.SetNPCShopIndex(0);}
    }
}
