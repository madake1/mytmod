using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
namespace madake1.Common.Shops;
public sealed class ConfiguredShopTooltip : GlobalItem
{
    public override void ModifyTooltips(Item item,List<TooltipLine> tooltips)
    {
        if(Main.dedServ||!item.isAShopItem||Main.LocalPlayer.talkNPC<0)return;
        var player=Main.LocalPlayer;var npc=Main.npc[player.talkNPC];
        int index=ShopService.Product(player,npc,item);if(index<0)return;
        int price=madake1.Common.Data.AdventureCatalog.Shops[ShopService.State(player).Shop].Products[index].Price;
        var line=tooltips.FirstOrDefault(t=>t.Mod=="Terraria"&&t.Name=="Price");
        string text=$"售价：{price} 铜币（固定价）";
        if(line!=null){line.Text=text;line.OverrideColor=Color.White;}
        else tooltips.Add(new TooltipLine(Mod,"ConfiguredPrice",text));
        tooltips.Add(new TooltipLine(Mod,"ConfiguredPurchase","每次点击购买 1 个，直接放入背包；仅使用随身钱币"));
    }
}
