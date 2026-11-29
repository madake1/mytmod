using System.IO;
using madake1.Common.Data;
using madake1.Common.Networking;
using madake1.Common.WorldRules;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
namespace madake1.Common.Shops;
internal static class ShopPackets
{
    private const byte Version=1;
    private static ModPacket Packet(MyMessageType type)
    {
        var p=ModContent.GetInstance<MDK>().GetPacket();p.Write((byte)type);p.Write(Version);
        p.Write(AdventureCatalog.Hash);p.Write(AdventureWorldSystem.ProgressScope);return p;
    }
    internal static void Buy(Player player,int product)
    {
        var s=ShopService.State(player);var p=Packet(MyMessageType.ShopBuy);
        p.Write((short)s.Npc);p.Write(s.Shop);p.Write(s.Token);p.Write((short)product);p.Send();
    }
    internal static void SendState(Player player,bool open,string result)
    {
        if(Main.netMode!=NetmodeID.Server||Netplay.Clients[player.whoAmI]?.Socket==null||!Netplay.Clients[player.whoAmI].IsConnected())return;
        var s=ShopService.State(player);var p=Packet(MyMessageType.ShopState);
        p.Write(open);p.Write((short)s.Npc);p.Write(s.Shop);p.Write(s.Token);p.Write(result);p.Send(player.whoAmI);
    }
    internal static void Handle(MyMessageType type,BinaryReader reader,int sender)
    {
        byte version=reader.ReadByte();string hash=reader.ReadString(),scope=reader.ReadString();
        if(version!=Version||hash!=AdventureCatalog.Hash||scope==""||scope!=AdventureWorldSystem.ProgressScope)return;
        if(Main.netMode==NetmodeID.Server&&type==MyMessageType.ShopBuy)
        {
            if(sender<0||sender>=Main.maxPlayers||!Main.player[sender].active)return;
            int npc=reader.ReadInt16();string shop=reader.ReadString(),token=reader.ReadString();int product=reader.ReadInt16();
            if(shop.Length>80||token.Length!=32)return;
            var player=Main.player[sender];var s=ShopService.State(player);
            // Stale/replayed requests receive no token: an old packet must not unlock another pending request.
            if(s.Token!=token)return;
            string result=ShopService.Purchase(player,npc,shop,token,product);
            SendState(player,false,result);
        }
        else if(Main.netMode==NetmodeID.MultiplayerClient&&type==MyMessageType.ShopState)
        {
            bool open=reader.ReadBoolean();int npc=reader.ReadInt16();string shop=reader.ReadString(),token=reader.ReadString(),result=reader.ReadString();
            if(shop.Length>80||token.Length!=32||!AdventureCatalog.Shops.ContainsKey(shop))return;
            var player=Main.LocalPlayer;var s=ShopService.State(player);
            if(player.talkNPC!=npc||(!open&&(s.Npc!=npc||s.Shop!=shop)))return;
            s.Shop=shop;s.Npc=npc;s.Scope=scope;s.Token=token;s.Pending=false;
            if(open)ShopService.Show(player);
            if(result!="")Main.NewText(result);
        }
    }
}
