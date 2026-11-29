using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
    private static object Call(string type,string method,params object[] args)=>T(type).GetMethod(method,Flags).Invoke(null,args);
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
        player.active=true;player.dead=false;player.statLife=100;player.statLifeMax=100;
    }
    private static string Open(Player player,NPC npc)=>(string)Call("Dialogue.DialogueService","Open",player,npc.whoAmI);
    private static string Choose(Player p,NPC npc,string option)
    {
        var state=QP(p);return (string)Call("Dialogue.DialogueService","Choose",p,npc.whoAmI,Field(state,"Dialogue"),Field(state,"Node"),option,Field(state,"Revision"));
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
            Check(Choose(player,traveler,"accept")==""&&Stage(player,quest)==1,"accept via JSON dialogue action");
            Check(Stage(other,quest)==0,"second player independent");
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
            other.Center=traveler.Center;Open(other,traveler);Choose(other,traveler,"smalltalk");Choose(other,traveler,"finish");
            Check(Stage(other,"sample.after-supplies.v1")==3,"independent dialogue completion event finishes any objective");
            Check(Count(other,"sample.after-supplies.v1","slime")==0,"unused any branch remains zero");
            other.Center=quartermaster.Center;Open(other,quartermaster);other.inventory[0].TurnToAir();
            Check(Choose(other,quartermaster,"claim-equipment")!=""&&Stage(other,"sample.after-supplies.v1")==3,"live held item rechecked at completion");
            other.inventory[0].SetDefaults(ItemID.WoodenSword);
            Check(Choose(other,quartermaster,"claim-equipment")==""&&Stage(other,"sample.after-supplies.v1")==2,"equipment quest reward");
            Check(Stage(player,"sample.after-supplies.v1")==0,"other player's tasks unaffected");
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
