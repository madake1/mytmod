using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace QuestRuntimeProbe;

// Separate opt-in test mod, never included in madake1. Runs inside a real dedicated server world.
public sealed class QuestRuntimeProbe : Mod { }
public sealed class ProbeSystem : ModSystem
{
    private bool ran;
    private static int checks;
    private static Assembly code;
    private static Mod target;
    private const BindingFlags Flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private static Type T(string name)=>code.GetType("madake1.Common."+name,true);
    private static object Call(string type,string method,params object[] args)=>T(type).GetMethods(Flags).Single(m=>m.Name==method&&m.IsStatic).Invoke(null,args);
    private static object Field(object obj,string name)=>obj.GetType().GetField(name,Flags).GetValue(obj);
    private static object Property(object obj,string name)=>obj.GetType().GetProperty(name,Flags).GetValue(obj);
    private static object QP(Player player)=>typeof(Player).GetMethods().Single(m=>m.Name=="GetModPlayer"&&m.IsGenericMethod&&m.GetParameters().Length==0).MakeGenericMethod(T("Quests.QuestPlayer")).Invoke(player,null);
    private static object Progress(Player player,string id)=>QP(player).GetType().GetMethod("Progress",Flags).Invoke(QP(player),new object[]{id});
    private static int Stage(Player p,string id)=>Convert.ToInt32(Property(Progress(p,id),"Stage"));
    private static int Count(Player p,string id,string objective)=>(int)((IDictionary)Property(Progress(p,id),"Counts"))[objective];
    private static void Check(bool value,string name){if(!value)throw new Exception("FAIL: "+name);checks++;}
    private static void Init(Player player)
    {
        typeof(PlayerLoader).GetMethod("SetupPlayer",Flags).Invoke(null,new object[]{player});
        var state=QP(player);state.GetType().GetField("Initialized",Flags).SetValue(state,true);
        player.whoAmI=Array.IndexOf(Main.player,player);
        player.active=true;player.dead=false;player.statLife=100;player.statLifeMax=100;
    }
    private static string Open(Player player,NPC npc)=>(string)Call("Dialogue.DialogueService","Open",player,npc.whoAmI);
    private static string RawChoose(Player p,NPC npc,string option)
    {
        var state=QP(p);return (string)Call("Dialogue.DialogueService","Choose",p,npc.whoAmI,Field(state,"Dialogue"),Field(state,"Node"),option,Field(state,"Revision"));
    }
    // Traverse only visible navigation edges. All steps still use the production validated service.
    private static string Choose(Player p,NPC npc,string option)
    {
        var state=QP(p);
        var dialogues=(IDictionary)T("Data.AdventureCatalog").GetProperty("Dialogues",Flags).GetValue(null);
        var dialogue=dialogues[Field(state,"Dialogue")];
        var nodes=(IDictionary)Property(dialogue,"Nodes");
        var pending=new Queue<(string Node,List<string> Path)>();var seen=new HashSet<string>();
        pending.Enqueue(((string)Field(state,"Node"),new()));
        while(pending.Count>0)
        {
            var current=pending.Dequeue();if(!seen.Add(current.Node))continue;
            var n=nodes[current.Node];
            var options=((IEnumerable)Property(n,"Options")).Cast<object>().Where(o=>(bool)Call("Quests.QuestRuntime","Evaluate",p,Property(o,"Condition"),null)).ToArray();
            if(options.Any(o=>(string)Property(o,"Id")==option))
            {
                foreach(string step in current.Path) {string result=RawChoose(p,npc,step);if(result!="")return result;}
                return RawChoose(p,npc,option);
            }
            foreach(var o in options)
            {
                string next=(string)Property(o,"Next");if(next==""||Property(o,"Action")!=null|| (bool)Property(o,"Complete"))continue;
                var targetNode=Call("Dialogue.DialogueService","Node",p,dialogue,next);if(targetNode==null)continue;
                pending.Enqueue(((string)Property(targetNode,"Id"),current.Path.Append((string)Property(o,"Id")).ToList()));
            }
        }
        return "option not reachable: "+option;
    }
    public override void PostWorldLoad()
    {
        if(ran||Main.netMode!=NetmodeID.Server)return;
        ran=true;
        try
        {
            target=ModLoader.GetMod("madake1");code=target.Code;
            Call("NpcBehavior.CharacterSystem","Maintain");
            Main.netMode=NetmodeID.SinglePlayer; // Real world/inventory integration; no simulated network sockets.
            var player=Main.player[0];var other=Main.player[1];Init(player);Init(other);
            var traveler=Main.npc.First(n=>n.active&&n.ModNPC?.Name=="PrototypeTraveler");
            var quartermaster=Main.npc.First(n=>n.active&&n.ModNPC?.Name=="TestQuartermaster");
            Check(Main.npc.Count(n=>n.active&&n.type==traveler.type)==1,"one traveler");
            Check(Main.npc.Count(n=>n.active&&n.type==quartermaster.type)==1,"one quartermaster");
            const string quest="prototype-traveler.supplies.v1";
            var catalog=(IDictionary)T("Data.AdventureCatalog").GetProperty("Quests",Flags).GetValue(null);
            var definition=catalog[quest];var objectives=(IEnumerable)Property(definition,"Objectives");var goal=objectives.Cast<object>().First();
            int required=(int)Property(goal,"Count");
            var reward=((IEnumerable)Property(definition,"Rewards")).Cast<object>().First();
            string rewardKey=(string)Property(reward,"Item");int rewardCount=(int)Property(reward,"Count");
            int rewardType=(int)Call("Data.AdventureCatalog","ResolveItem",rewardKey);
            player.Center=traveler.Center;other.Center=traveler.Center;
            Check(Open(player,traveler)=="","real NPC dialogue opens");
            Check(Stage(player,quest)==0,"opening does not autoaccept");
            Check(RawChoose(player,traveler,"supplies")==""&&Stage(player,quest)==0,"story round one");
            Check(RawChoose(player,traveler,"listen")==""&&Stage(player,quest)==0,"story round two");
            Check(RawChoose(player,traveler,"refuse")==""&&Stage(player,quest)==0,"refusal does not accept or finish conversation");
            Check(Choose(player,traveler,"accept")==""&&Stage(player,quest)==1,"accept via JSON dialogue action");
            Check(Stage(other,quest)==0,"second player independent");
            Check(Choose(player,traveler,"accept-patrol")==""&&Stage(player,quest)==1&&Stage(player,"sample.traveler-patrol.v1")==1,"two independent tasks active at same NPC");
            player.inventory[0].SetDefaults(ItemID.Gel);player.inventory[0].stack=4;
            Check(Choose(player,traveler,"deliver")==""&&Count(player,quest,"gel")==4,"partial actual inventory delivery");
            Check(player.inventory[0].IsAir,"four gel removed from real inventory");
            // Real save format round-trip for the active character's current world.
            var tag=new TagCompound();QP(player).GetType().GetMethod("SaveData").Invoke(QP(player),new object[]{tag});
            using(var stream=new System.IO.MemoryStream())
            {
                TagIO.ToStream(tag,stream);stream.Position=0;QP(player).GetType().GetMethod("LoadData").Invoke(QP(player),new object[]{TagIO.FromStream(stream)});
            }
            Check(Count(player,quest,"gel")==4&&Stage(player,quest)==1,"real TagIO partial objective restore");
            player.inventory[0].SetDefaults(ItemID.Gel);player.inventory[0].stack=required-4;
            // Wrong NPC rejects an existing dialog action without consuming inventory.
            int revision=(int)Field(QP(player),"Revision");
            string wrong=(string)Call("Dialogue.DialogueService","Choose",player,quartermaster.whoAmI,Field(QP(player),"Dialogue"),Field(QP(player),"Node"),"deliver",revision);
            Check(wrong!=""&&player.inventory[0].stack==required-4,"wrong character denied");
            player.position.X+=1000;
            Check(Choose(player,traveler,"deliver")!=""&&Count(player,quest,"gel")==4,"distance denied");
            player.Center=traveler.Center;
            Check(Choose(player,traveler,"deliver")==""&&Stage(player,quest)==3,"remaining configured quantity delivered");
            Check(player.inventory[0].IsAir&&Count(player,quest,"gel")==required,"configured total consumed");
            int Before()=>Main.item.Where(i=>i.active&&i.type==rewardType).Sum(i=>i.stack);
            int before=Before();int claimRevision=(int)Field(QP(player),"Revision");string d=(string)Field(QP(player),"Dialogue"),n=(string)Field(QP(player),"Node");
            Check(Choose(player,traveler,"claim")==""&&Stage(player,quest)==2,"claim through configured settlement NPC");
            Check(Before()-before==rewardCount,"actual configured reward spawned: "+rewardKey);
            string repeat=(string)Call("Dialogue.DialogueService","Choose",player,traveler.whoAmI,d,n,"claim",claimRevision);
            Check(repeat!=""&&Before()-before==rewardCount,"replayed menu revision grants no duplicate reward");
            // Region baseline then true outside->inside; no client-submitted event.
            other.Center=traveler.Center-new Microsoft.Xna.Framework.Vector2(400,0);Call("Quests.QuestRuntime","Tick",other);
            other.Center=quartermaster.Center;Call("Quests.QuestRuntime","Tick",other);
            Check(Stage(other,"sample.region-tour.v1")==3,"trusted region crossing autoaccepts empty-objective quest");
            Check(Open(other,quartermaster)==""&&Choose(other,quartermaster,"claim-tour")=="","different NPC region quest settlement");
            Check(Stage(other,"sample.region-tour.v1")==2,"region task claimed");
            other.inventory[0].SetDefaults(ItemID.WoodenSword);other.selectedItem=0;
            other.armor[0].SetDefaults(ItemID.WoodHelmet);other.armor[1].SetDefaults(ItemID.WoodBreastplate);other.armor[2].SetDefaults(ItemID.WoodGreaves);
            Call("Quests.QuestRuntime","Tick",other);
            Check(Stage(other,"sample.after-supplies.v1")==1,"equipment and prerequisite autoaccept");
            other.Center=traveler.Center;Open(other,traveler);
            Choose(other,traveler,"supplies");Choose(other,traveler,"listen");Choose(other,traveler,"refuse");
            Check(Count(other,"sample.after-supplies.v1","conversation")==0,"refusal and menu navigation do not finish dialogue objective");
            Choose(other,traveler,"smalltalk");Choose(other,traveler,"finish");
            Check(Stage(other,"sample.after-supplies.v1")==3,"independent dialogue completion event finishes any objective");
            Check(Count(other,"sample.after-supplies.v1","slime")==0,"unused any branch remains zero");
            other.Center=quartermaster.Center;Open(other,quartermaster);other.inventory[0].TurnToAir();
            Check(Choose(other,quartermaster,"claim-equipment")!=""&&Stage(other,"sample.after-supplies.v1")==3,"live held item rechecked at completion");
            other.inventory[0].SetDefaults(ItemID.WoodenSword);
            Check(Choose(other,quartermaster,"claim-equipment")==""&&Stage(other,"sample.after-supplies.v1")==2,"equipment quest reward");
            Check(Stage(player,"sample.after-supplies.v1")==0,"other player's tasks unaffected");
            // Independent optional shop module: enforce unlock/role/distance and fail closed in MP.
            Check(!(bool)Call("Shops.ShopService","CanOpen",player,quartermaster.whoAmI,"quartermaster-supplies"),"locked shop refused");
            Check(!(bool)Call("Shops.ShopService","CanOpen",other,traveler.whoAmI,"quartermaster-supplies"),"traveler has no shop");
            other.Center=quartermaster.Center;Open(other,quartermaster);
            Check(Choose(other,quartermaster,"accept-stock")==""&&Stage(other,"sample.quartermaster-stock.v1")==1,"second NPC chained task accessible");
            other.inventory[1].SetDefaults(ItemID.Wood);other.inventory[1].stack=5;
            Check(Choose(other,quartermaster,"deliver-stock")==""&&other.inventory[1].IsAir,"stock consumes actual wood");
            Check(Choose(other,quartermaster,"claim-stock")==""&&Stage(other,"sample.quartermaster-stock.v1")==2,"stock chain claimed");
            Check((bool)Call("Shops.ShopService","CanOpen",other,quartermaster.whoAmI,"quartermaster-supplies"),"personal stock completion unlocks shop");
            var product=new Item(ItemID.Torch);product.shopCustomPrice=25;product.shopSpecialCurrency=-1;
            Check(!(bool)Call("Shops.ShopService","CanBuy",other,quartermaster,product),"purchase without opened shop denied");
            // Real authoritative server purchases and adversarial request handling (no socket clients).
            var shopState=Call("Shops.ShopService","State",other);
            string ShopToken()=>(string)Field(shopState,"Token");
            void WipeInventory(Player p){for(int i=0;i<58;i++)p.inventory[i].TurnToAir();}
            long Coins(Player p)=>p.inventory.Take(58).Sum(i=>i.type switch {ItemID.CopperCoin=>(long)i.stack,ItemID.SilverCoin=>100L*i.stack,ItemID.GoldCoin=>10000L*i.stack,ItemID.PlatinumCoin=>1000000L*i.stack,_=>0L});
            string Buy(string token,int productIndex=1,int? npcOverride=null,string shopId="quartermaster-supplies")
                => (string)Call("Shops.ShopService","Purchase",other,npcOverride??quartermaster.whoAmI,shopId,token,productIndex);
            Main.netMode=NetmodeID.Server;
            Check((bool)Call("Shops.ShopService","CanOpen",other,quartermaster.whoAmI,"quartermaster-supplies"),"unlocked server shop enabled");
            Check((bool)Call("Shops.ShopService","Open",other,quartermaster.whoAmI,"quartermaster-supplies"),"server grants shop session");
            WipeInventory(other);other.inventory[50].SetDefaults(ItemID.SilverCoin);other.inventory[50].stack=1;
            string firstToken=ShopToken();int beforeTorch=other.inventory.Sum(i=>i.type==ItemID.Torch?i.stack:0);
            Check(Buy(firstToken)==""&&Coins(other)==75&&other.inventory.Sum(i=>i.type==ItemID.Torch?i.stack:0)==beforeTorch+1,"server debits 25 copper and delivers one torch with change");
            Check(Buy(firstToken)!=""&&Coins(other)==75&&other.inventory.Sum(i=>i.type==ItemID.Torch?i.stack:0)==1,"replayed token cannot debit or award twice");
            Check(!(bool)Call("Shops.ShopService","Open",player,quartermaster.whoAmI,"quartermaster-supplies"),"locked player cannot inherit session");
            string token=ShopToken();Check(Buy(token,npcOverride:traveler.whoAmI)!=""&&Coins(other)==75,"wrong NPC purchase denied");
            Check(Buy("00000000000000000000000000000000")!=""&&Coins(other)==75,"forged token denied");
            Check(Buy(ShopToken(),-1)!=""&&Coins(other)==75,"negative product denied");
            Check(Buy(ShopToken(),999)!=""&&Coins(other)==75,"unknown product denied");
            Check(Buy(ShopToken(),shopId:"missing-shop")!=""&&Coins(other)==75,"wrong shop denied");
            other.position.X+=1000;Check(Buy(ShopToken())!=""&&Coins(other)==75,"purchase distance rechecked");other.Center=quartermaster.Center;
            var sp=shopState.GetType();sp.GetField("Expires",Flags).SetValue(shopState,Main.GameUpdateCount);
            Check(Buy(ShopToken())!=""&&Coins(other)==75,"expired session rejected");
            Call("Shops.ShopService","Open",other,quartermaster.whoAmI,"quartermaster-supplies");
            WipeInventory(other);other.inventory[0].SetDefaults(ItemID.CopperCoin);other.inventory[0].stack=24;
            Check(Buy(ShopToken())!=""&&Coins(other)==24&&other.inventory[0].stack==24,"insufficient money no mutation");
            WipeInventory(other);for(int i=0;i<50;i++){other.inventory[i].SetDefaults(ItemID.DirtBlock);other.inventory[i].stack=other.inventory[i].maxStack;}
            other.inventory[50].SetDefaults(ItemID.GoldCoin);other.inventory[50].stack=1;
            Check(Buy(ShopToken())!=""&&Coins(other)==10000&&other.inventory[0].type==ItemID.DirtBlock,"full goods inventory does not debit even with coin change capacity");
            WipeInventory(other);other.inventory[50].SetDefaults(ItemID.CopperCoin);other.inventory[50].stack=25;
            // Exercise the packet handler, which derives identity from sender and never accepts a price.
            void BuyPacket(string requestToken,string requestScope,int sender)
            {
                using var stream=new System.IO.MemoryStream();using(var w=new System.IO.BinaryWriter(stream,System.Text.Encoding.UTF8,true))
                {w.Write((byte)1);w.Write((string)T("Data.AdventureCatalog").GetProperty("Hash",Flags).GetValue(null));w.Write(requestScope);w.Write((short)quartermaster.whoAmI);w.Write("quartermaster-supplies");w.Write(requestToken);w.Write((short)1);}
                stream.Position=0;Call("Shops.ShopPackets","Handle",Enum.ToObject(T("Networking.MyMessageType"),9),new System.IO.BinaryReader(stream),sender);
            }
            string buyScope=(string)T("WorldRules.AdventureWorldSystem").GetProperty("ProgressScope",Flags).GetValue(null);token=ShopToken();
            BuyPacket(token,buyScope+"-wrong",other.whoAmI);Check(Coins(other)==25,"wrong shop packet scope denied");
            BuyPacket(token,buyScope,player.whoAmI);Check(Coins(other)==25,"token bound to sender");
            BuyPacket(token,buyScope,other.whoAmI);Check(Coins(other)==0&&other.inventory.Any(i=>i.type==ItemID.Torch&&i.stack==1),"authoritative packet purchase and exact payment");
            BuyPacket(token,buyScope,other.whoAmI);Check(other.inventory.Where(i=>i.type==ItemID.Torch).Sum(i=>i.stack)==1,"packet replay awards once");
            WipeInventory(other);other.inventory[50].SetDefaults(ItemID.PlatinumCoin);other.inventory[50].stack=3000;
            Check(Buy(ShopToken())==""&&Coins(other)==2999999975L,"currency arithmetic exceeds int32 without overflow");
            Check(other.inventory.Where(i=>i.type==ItemID.Torch).Sum(i=>i.stack)==1,"purchase quantity fixed to one");
            Check(Buy(ShopToken())==""&&other.inventory.Where(i=>i.type==ItemID.Torch).Sum(i=>i.stack)==2,"successive valid tokens purchase and stack");
            other.dead=true;long heldCoins=Coins(other);
            Check(Buy(ShopToken())!=""&&Coins(other)==heldCoins,"dead player rejected without debit");other.dead=false;
            sp.GetField("Scope",Flags).SetValue(shopState,buyScope+"-other");
            Check(Buy(ShopToken())!=""&&Coins(other)==heldCoins,"session from another world scope rejected");sp.GetField("Scope",Flags).SetValue(shopState,buyScope);
            var completedStock=Progress(other,"sample.quartermaster-stock.v1");
            Property(QP(other),"Current").GetType().GetMethod("Remove",new[]{typeof(string)}).Invoke(Property(QP(other),"Current"),new object[]{"sample.quartermaster-stock.v1"});
            Check(Buy(ShopToken())!=""&&Coins(other)==heldCoins,"unlock rechecked for every purchase");
            ((IDictionary)Property(QP(other),"Current"))["sample.quartermaster-stock.v1"]=completedStock;
            Main.netMode=NetmodeID.MultiplayerClient;
            Check(Buy(ShopToken())!="","client cannot execute purchase locally");
            Main.netMode=NetmodeID.SinglePlayer;
            other.Center=quartermaster.Center;
            // Read-only state/text must not populate quest records for a fresh player.
            var untouched=Main.player[6];Init(untouched);
            var read=(IDictionary)Property(QP(untouched),"ReadCurrent");int originalCount=read.Count;
            Call("UI.QuestHud","ConditionText",Property(definition,"Completion"));
            Call("Quests.QuestRuntime","Predicate",untouched,"questStage",quest,0);
            Call("Dialogue.DialogueService","Format",untouched,"{count:"+quest+":gel}");
            Check(((IDictionary)Property(QP(untouched),"ReadCurrent")).Count==originalCount,"presentation queries create no task records");
            player.Center=traveler.Center;Open(player,traveler);
            Check(Stage(player,"sample.traveler-patrol.v1")==1,"independent task persists after supplies claimed");
            Check(Choose(player,traveler,"accept-followup")==""&&Stage(player,"sample.traveler-followup.v1")==3,"traveler followup accessible and empty goals ready");
            Check(Choose(player,traveler,"claim-followup")==""&&Stage(player,"sample.traveler-followup.v1")==2,"traveler chain completion");
            Check(Choose(player,traveler,"smalltalk")==""&&Choose(player,traveler,"finish")=="","chat remains available after quests");
            // Legacy count migration is the only old adapter; old Ready/Claimed preserve semantics.
            string scope=(string)T("WorldRules.AdventureWorldSystem").GetProperty("ProgressScope",Flags).GetValue(null);
            var fresh=Main.player[2];Init(fresh);
            QP(fresh).GetType().GetMethod("ImportLegacy",Flags).Invoke(QP(fresh),new object[]{scope,quest,1,4});
            Check(Stage(fresh,quest)==1&&Count(fresh,quest,"gel")==4,"legacy count migrated to gel objective");
            var fourth=Main.player[3];Init(fourth);QP(fourth).GetType().GetMethod("ImportLegacy",Flags).Invoke(QP(fourth),new object[]{scope,quest,2,0});
            Check(Stage(fourth,quest)==2,"legacy claimed preserved");
            // Same region on load is only a baseline, never fabricates an entry.
            var fifth=Main.player[4];Init(fifth);fifth.Center=quartermaster.Center;Call("Quests.QuestRuntime","Tick",fifth);
            Check(Stage(fifth,"sample.region-tour.v1")==0,"load inside does not fake region entry");
            var legacyReady=Main.player[5];Init(legacyReady);QP(legacyReady).GetType().GetMethod("ImportLegacy",Flags).Invoke(QP(legacyReady),new object[]{scope,quest,3,0});
            Check(Stage(legacyReady,quest)==3&&Count(legacyReady,quest,"gel")==required,"legacy ready retains delivery count");
            var worldType=T("WorldRules.AdventureWorldSystem");var instance=worldType.GetField("instanceId",Flags);var previous=instance.GetValue(null);
            instance.SetValue(null,"test-other-copy");Check(Stage(player,quest)==0,"different map scope has no shared quest state");instance.SetValue(null,previous);
            Check(Stage(player,quest)==2,"returning map keeps claimed state");
            // A correct protocol header with an incorrect map scope is ignored before any action.
            using(var stream=new System.IO.MemoryStream())
            {
                using(var writer=new System.IO.BinaryWriter(stream,System.Text.Encoding.UTF8,true))
                {writer.Write((byte)2);writer.Write((string)T("Data.AdventureCatalog").GetProperty("Hash",Flags).GetValue(null));writer.Write(scope+"-wrong");}
                stream.Position=0;Main.netMode=NetmodeID.Server;
                Call("Quests.QuestPackets","Handle",Enum.ToObject(T("Networking.MyMessageType"),7),new System.IO.BinaryReader(stream),0);
                Main.netMode=NetmodeID.SinglePlayer;Check(Stage(player,quest)==2,"wrong scope packet cannot mutate tasks");
            }
            // Invalid definitions must leave the published catalog/hash unchanged.
            var sourceType=T("Quests.Definitions.DefinitionSource");
            var originalFiles=target.GetFileNames().Where(f=>f.EndsWith(".json")&&new[]{"Data/Quests/","Data/Dialogue/","Data/NPCs/","Data/Regions/","Data/Shops/"}.Any(f.StartsWith)).ToArray();
            var originalHash=T("Data.AdventureCatalog").GetProperty("Hash",Flags).GetValue(null);
            void InvalidCatalog(string path,Action<JsonObject> mutate,string field)
            {
                var inputs=Array.CreateInstance(sourceType,originalFiles.Length);
                for(int i=0;i<originalFiles.Length;i++)
                {
                    string json=System.Text.Encoding.UTF8.GetString(target.GetFileBytes(originalFiles[i]));
                    if(originalFiles[i]==path){var value=JsonNode.Parse(json).AsObject();mutate(value);json=value.ToJsonString();}
                    inputs.SetValue(Activator.CreateInstance(sourceType,Flags,null,new object[]{originalFiles[i],json},null),i);
                }
                try{Call("Data.AdventureCatalog","Load",inputs);throw new Exception("invalid catalog accepted");}
                catch(TargetInvocationException ex){Check(ex.InnerException.Message.Contains(field),"invalid catalog diagnostic: "+field);}
                Check(Equals(originalHash,T("Data.AdventureCatalog").GetProperty("Hash",Flags).GetValue(null)),"atomic catalog retained");
            }
            InvalidCatalog("Data/Shops/quartermaster.json",v=>v["products"][0]["price"]=0,"price");
            InvalidCatalog("Data/Shops/quartermaster.json",v=>v["products"][0]["item"]="Terraria/Missing","item");
            InvalidCatalog("Data/Shops/quartermaster.json",v=>v["unlock"]["target"]="missing-quest","unlock");
            InvalidCatalog("Data/Dialogue/quartermaster.json",v=>v["nodes"].AsArray().First(n=>n["id"].GetValue<string>()=="shop-page")["options"][0]["action"]["shop"]="missing-shop","shop");
            InvalidCatalog("Data/Dialogue/traveler.json",v=>v["routes"]["supplies"][0]="missing-node","routes");
            InvalidCatalog("Data/Dialogue/traveler.json",v=>v["nodes"][0]["options"][0]["complete"]="yes","complete");
            string report=$"PASS: {checks} in-engine runtime assertions; gel={required}; reward={rewardKey} x{rewardCount}";
            Mod.Logger.Info(report);System.IO.File.WriteAllText(System.IO.Path.Combine(Main.SavePath,"probe-result.txt"),report);
        }
        catch(Exception ex)
        {
            string report="FAIL: "+ex;Mod.Logger.Error(report);System.IO.File.WriteAllText(System.IO.Path.Combine(Main.SavePath,"probe-result.txt"),report);
        }
        finally{foreach(var p in Main.player)p.active=false;Main.netMode=NetmodeID.Server;}
    }
}
