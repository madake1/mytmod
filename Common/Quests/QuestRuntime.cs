using Condition = madake1.Common.Quests.Definitions.Condition;
using System;
using System.Linq;
using madake1.Common.Data;
using madake1.Common.Quests.Definitions;
using madake1.Common.NpcBehavior;
using Terraria;
using Terraria.ID;

namespace madake1.Common.Quests;

internal static class QuestRuntime
{
    internal static bool Predicate(Player player,string type,string target,int count)
    {
        var state=player.GetModPlayer<QuestPlayer>();
        return type switch
        {
            "questCompleted"=>AdventureCatalog.Quests.ContainsKey(target)&&state.Progress(target).Stage==QuestStage.Claimed,
            "questStage"=>AdventureCatalog.Quests.ContainsKey(target)&&(int)state.Progress(target).Stage==count,
            "bossDefeated"=>target=="eyeOfCthulhu"&&NPC.downedBoss1,
            "inventory"=>InventoryCount(player,AdventureCatalog.Items[target])>=count,
            "held"=>player.HeldItem.type==AdventureCatalog.Items[target]&&player.HeldItem.stack>=count,
            "equipped"=>player.armor.Take(10).Where(i=>i.type==AdventureCatalog.Items[target]).Sum(i=>i.stack)>=count,
            "region"=>AdventureCatalog.Regions[target].Contains(player.Center),
            _=>false
        };
    }
    internal static int InventoryCount(Player player,int type)=>player.inventory.Take(58).Where(i=>i.type==type).Sum(i=>Math.Max(0,i.stack));
    internal static bool Evaluate(Player player,Condition condition,QuestEvent ev=null)=>Conditions.Evaluate(condition,(t,id,n)=>Predicate(player,t,id,n),ev);
    internal static void Tick(Player player)
    {
        var state=player.GetModPlayer<QuestPlayer>();
        foreach(string region in player.GetModPlayer<madake1.Common.Regions.RegionPlayer>().Poll())
            Dispatch(player,"regionEntered",region);
        Dispatch(player,null,null);
    }
    internal static void Dispatch(Player player,string type,string target,int amount=1)
    {
        if(Main.netMode==NetmodeID.MultiplayerClient)return;
        var state=player.GetModPlayer<QuestPlayer>();if(!state.Initialized||!player.active||player.dead)return;
        var ev=type==null?null:new QuestEvent(++state.Sequence,type,target,amount);
        bool changed=false;
        foreach(var q in AdventureCatalog.Quests.Values)
        {
            var progress=state.Progress(q.Id);
            bool accepted=q.AutoAccept&&progress.Accept(q,(t,id,n)=>Predicate(player,t,id,n),ev);
            if(accepted)changed=true;
            else if(ev!=null)changed|=progress.Observe(q,ev);
            // A dispatch may finish an existing objective, then auto-claim. A newly accepted task
            // cannot also claim on the accepting event (even with zero objectives).
            if(!accepted&&q.AutoClaim&&progress.Stage==QuestStage.Ready&&Evaluate(player,q.Completion,ev))changed|=Claim(player,q,ev);
        }
        if(changed)QuestPackets.Sync(player);
    }
    internal static bool Execute(Player player,string questId,string action,string objective,QuestEvent context)
    {
        if(Main.netMode==NetmodeID.MultiplayerClient||!player.active||player.dead||!AdventureCatalog.Quests.TryGetValue(questId,out var q))return false;
        var state=player.GetModPlayer<QuestPlayer>();if(!state.Initialized)return false;
        var progress=state.Progress(questId);
        if(action=="accept")return progress.Accept(q,(t,id,n)=>Predicate(player,t,id,n),context);
        if(action=="claim")return Claim(player,q,context);
        if(action!="deliver"||progress.Stage!=QuestStage.Active)return false;
        var goal=q.Objectives.SingleOrDefault(o=>o.Id==objective&&o.Type=="delivery");
        if(goal==null||!Evaluate(player,goal.Delivery,context))return false;
        int type=AdventureCatalog.Items[goal.Target];
        int amount=progress.Deliver(q,goal.Id,InventoryCount(player,type));
        if(amount<=0)return false;
        int remaining=amount;
        for(int slot=0;slot<58&&remaining>0;slot++)
        {
            var item=player.inventory[slot];if(item.type!=type)continue;
            int take=Math.Min(item.stack,remaining);item.stack-=take;remaining-=take;
            if(item.stack<=0)item.TurnToAir();
            if(Main.netMode==NetmodeID.Server)NetMessage.SendData(MessageID.SyncEquipment,-1,-1,null,player.whoAmI,slot);
        }
        // Delivery is explicit, never automatically awards even if it makes Ready.
        return true;
    }
    private static bool Claim(Player player,QuestDefinition q,QuestEvent context)
    {
        var progress=player.GetModPlayer<QuestPlayer>().Progress(q.Id);
        if(progress.Stage!=QuestStage.Ready||!Evaluate(player,q.Completion,context))return false;
        // Reserve enough free world slots before committing so a full item pool loses no reward.
        if(Main.item.Take(Main.maxItems).Count(i=>!i.active)<q.Rewards.Count)return false;
        if(!progress.Claim(q,(t,id,n)=>Predicate(player,t,id,n),context))return false;
        foreach(var reward in q.Rewards)
        {
            int index=Item.NewItem(player.GetSource_Misc("ConfiguredQuestReward"),player.Hitbox,AdventureCatalog.Items[reward.Item],reward.Count,noBroadcast:true);
            Main.item[index].playerIndexTheItemIsReservedFor=player.whoAmI;
            if(Main.netMode==NetmodeID.Server){NetMessage.SendData(MessageID.SyncItem,-1,-1,null,index);NetMessage.SendData(MessageID.ItemOwner,-1,-1,null,index);}
        }
        return true;
    }
}
