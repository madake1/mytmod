using System;
using System.Linq;
using System.Collections.Generic;
using madake1.Common.Data;
using madake1.Common.NpcBehavior;
using madake1.Common.Quests;
using madake1.Common.Quests.Definitions;
using Terraria;
using madake1.Common.Shops;
using Terraria.ID;
namespace madake1.Common.Dialogue;
internal static class DialogueService
{
    internal static DialogueNode Node(Player player,DialogueDefinition dialogue,string preferred="")
    {
        if(dialogue.Routes.TryGetValue(preferred,out var candidates))
            preferred=candidates.FirstOrDefault(id=>QuestRuntime.Evaluate(player,dialogue.Nodes[id].Condition))??"";
        if(preferred!=""&&dialogue.Nodes.TryGetValue(preferred,out var node)&&QuestRuntime.Evaluate(player,node.Condition))return node;
        if(dialogue.Nodes.TryGetValue(dialogue.Start,out var start)&&QuestRuntime.Evaluate(player,start.Condition))return start;
        return dialogue.Nodes.Values.FirstOrDefault(n=>QuestRuntime.Evaluate(player,n.Condition));
    }
    internal static string Open(Player player,int npcIndex)
    {
        if(!CharacterSystem.CanInteract(player,npcIndex,out var character))return "无法交互：请靠近存活的角色。";
        var state=player.GetModPlayer<QuestPlayer>();
        if(!state.Initialized)return "任务同步尚未完成。";
        // Reopening after a failed event-based settlement produces a fresh trusted interaction.
        // Duplicate open packets in the same game tick do not replay objectives.
        if(state.LastInteractionTick==Main.GameUpdateCount&&state.ChatNpc==npcIndex)return "";
        state.LastInteractionTick=Main.GameUpdateCount;
        QuestRuntime.Dispatch(player,"npcInteraction",character.Id);
        var dialogue=AdventureCatalog.Dialogues[character.Dialogue];
        state.ChatNpc=npcIndex;state.Dialogue=dialogue.Id;state.Node=Node(player,dialogue)?.Id??"";state.Revision++;
        return "";
    }
    internal static string Choose(Player player,int npcIndex,string dialogueId,string nodeId,string optionId,int revision)
    {
        if(!CharacterSystem.CanInteract(player,npcIndex,out var character))return "操作被拒绝：距离或角色不符。";
        var state=player.GetModPlayer<QuestPlayer>();
        if(!state.Initialized||state.ChatNpc!=npcIndex||state.Dialogue!=dialogueId||state.Node!=nodeId||state.Revision!=revision||character.Dialogue!=dialogueId)return "对话已更新，请重新交互。";
        var dialogue=AdventureCatalog.Dialogues[dialogueId];var node=dialogue.Nodes[nodeId];
        if(!QuestRuntime.Evaluate(player,node.Condition))return "对话条件已变化，请重新交互。";
        var option=node.Options.FirstOrDefault(o=>o.Id==optionId);
        if(option==null||!QuestRuntime.Evaluate(player,option.Condition))return "当前选项不可用。";
        state.Revision++; // Consume the menu revision before any side effect.
        var context=new QuestEvent(++state.Sequence,"npcInteraction",character.Id);
        bool success=option.Action==null || (option.Action.Type=="openShop"
            ? ShopService.Open(player,npcIndex,option.Action.Shop)
            : QuestRuntime.Execute(player,option.Action.Quest,option.Action.Type,option.Action.Objective,context));
        if(success&&option.Complete)QuestRuntime.Dispatch(player,"dialogueCompleted",dialogue.Id);
        state.Node=Node(player,dialogue,success?option.Next:nodeId)?.Id??"";
        return success?"":option.Action?.Type=="openShop"?"商店暂不可用：请靠近补给员并完成解锁任务。":"条件未满足，未交付或领奖；请检查任务与背包。";
    }
    internal static string Format(Player player,string text)
    {
        // Data placeholders, no script evaluation. A JSON count/reward change updates displayed text too.
        foreach(var q in AdventureCatalog.Quests.Values)
        {
            text=text.Replace("{name:"+q.Id+"}",q.Name);
            var stage=player.GetModPlayer<QuestPlayer>().StageOf(q.Id);
            string status=stage switch {QuestStage.Active=>"进行中",QuestStage.Ready=>"可领奖",QuestStage.Claimed=>"已完成",_=>QuestRuntime.Evaluate(player,q.Prerequisites)?"可接取":"未解锁"};
            text=text.Replace("{status:"+q.Id+"}",status);
            text=text.Replace("{rewards:"+q.Id+"}",string.Join("、",q.Rewards.Select(r=>Terraria.Lang.GetItemNameValue(AdventureCatalog.Items[r.Item])+" × "+r.Count)));
            foreach(var o in q.Objectives)
            {
                text=text.Replace("{required:"+q.Id+":"+o.Id+"}",o.Count.ToString());
                text=text.Replace("{count:"+q.Id+":"+o.Id+"}",(player.GetModPlayer<QuestPlayer>().ReadCurrent.TryGetValue(q.Id,out var progress)?progress.Counts.GetValueOrDefault(o.Id):0).ToString());
            }
        }
        return text;
    }
    internal static string Chat(int npcIndex)
    {
        var player=Main.LocalPlayer;var state=player.GetModPlayer<QuestPlayer>();
        if(Main.netMode==NetmodeID.SinglePlayer)Open(player,npcIndex);else QuestPackets.Open(npcIndex);
        return CurrentText(player);
    }
    internal static string CurrentText(Player player)
    {
        var state=player.GetModPlayer<QuestPlayer>();
        return AdventureCatalog.Dialogues.TryGetValue(state.Dialogue,out var d)&&d.Nodes.TryGetValue(state.Node,out var n)?Format(player,n.Text):"正在同步对话……";
    }
    internal static void Buttons(ref string first,ref string second)
    {
        var player=Main.LocalPlayer;var state=player.GetModPlayer<QuestPlayer>();first="";second="";
        if(!AdventureCatalog.Dialogues.TryGetValue(state.Dialogue,out var d)||!d.Nodes.TryGetValue(state.Node,out var n))return;
        var options=n.Options.Where(o=>QuestRuntime.Evaluate(player,o.Condition)).ToArray();
        if(options.Length>0)first=options[0].Text;if(options.Length>1)second=options[1].Text;
    }
    internal static void Click(int npcIndex,bool first)
    {
        var player=Main.LocalPlayer;var state=player.GetModPlayer<QuestPlayer>();
        if(!AdventureCatalog.Dialogues.TryGetValue(state.Dialogue,out var d)||!d.Nodes.TryGetValue(state.Node,out var n))return;
        var options=n.Options.Where(o=>QuestRuntime.Evaluate(player,o.Condition)).ToArray();int index=first?0:1;
        if(index>=options.Length)return;
        if(Main.netMode==NetmodeID.SinglePlayer)
        {
            string result=Choose(player,npcIndex,d.Id,n.Id,options[index].Id,state.Revision);
            if(Main.npcShop==0)Main.npcChatText=(result==""?"":result+"\n")+CurrentText(player);
        }
        else QuestPackets.Choose(npcIndex,d.Id,n.Id,options[index].Id,state.Revision);
    }
}
