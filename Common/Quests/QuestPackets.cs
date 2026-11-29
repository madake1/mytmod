using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using madake1.Common.Data;
using madake1.Common.Dialogue;
using madake1.Common.Networking;
using madake1.Common.Quests.Definitions;
using madake1.Common.WorldRules;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
namespace madake1.Common.Quests;
internal static class QuestPackets
{
    private const byte Version=2; // Unreleased PR protocol v1 is intentionally incompatible. Non-task 0..5 unchanged.
    private static ModPacket Packet(MyMessageType type)
    {
        var packet=ModContent.GetInstance<MDK>().GetPacket();packet.Write((byte)type);packet.Write(Version);
        packet.Write(AdventureCatalog.Hash);packet.Write(AdventureWorldSystem.ProgressScope);return packet;
    }
    private static void WriteProgress(BinaryWriter writer,QuestPlayer state)
    {
        writer.Write((ushort)state.Current.Count);
        foreach(var pair in state.Current)
        {
            writer.Write(pair.Key);writer.Write((byte)pair.Value.Stage);writer.Write((ushort)pair.Value.Counts.Count);
            foreach(var o in pair.Value.Counts){writer.Write(o.Key);writer.Write(o.Value);}
        }
    }
    private static Dictionary<string,ObjectiveProgress> ReadProgress(BinaryReader reader)
    {
        int count=reader.ReadUInt16();if(count>256)throw new InvalidDataException("Too many quests");
        var entries=new Dictionary<string,ObjectiveProgress>();
        for(int i=0;i<count;i++)
        {
            string id=reader.ReadString();int stage=reader.ReadByte();int n=reader.ReadUInt16();
            if(id.Length>80||stage>3||n>128||!AdventureCatalog.Quests.TryGetValue(id,out var definition)||entries.ContainsKey(id))throw new InvalidDataException("Invalid quest record");
            var counts=new Dictionary<string,int>();
            for(int j=0;j<n;j++)
            {
                string key=reader.ReadString();int amount=reader.ReadInt32();
                var o=definition.Objectives.FirstOrDefault(x=>x.Id==key);
                if(o==null||amount<0||amount>o.Count||!counts.TryAdd(key,amount))throw new InvalidDataException("Invalid objective record");
            }
            entries[id]=new(definition,stage,counts);
        }
        return entries;
    }
    internal static void SendHello(Player player){var p=Packet(MyMessageType.QuestHello);WriteProgress(p,player.GetModPlayer<QuestPlayer>());p.Send();}
    internal static void Open(int npcIndex)=>Request(npcIndex,"","","",-1);
    internal static void Choose(int npcIndex,string dialogue,string node,string option,int revision)=>Request(npcIndex,dialogue,node,option,revision);
    private static void Request(int npcIndex,string dialogue,string node,string option,int revision)
    {
        var p=Packet(MyMessageType.QuestAction);p.Write((short)npcIndex);p.Write(dialogue);p.Write(node);p.Write(option);p.Write(revision);p.Send();
    }
    internal static void Sync(Player player,string result="")
    {
        if(Main.netMode!=NetmodeID.Server)return;
        var state=player.GetModPlayer<QuestPlayer>();var p=Packet(MyMessageType.QuestState);WriteProgress(p,state);
        p.Write((short)state.ChatNpc);p.Write(state.Dialogue);p.Write(state.Node);p.Write(state.Revision);p.Write(result);p.Send(player.whoAmI);
    }
    internal static void Handle(MyMessageType type,BinaryReader reader,int whoAmI)
    {
        byte version=reader.ReadByte();string hash=reader.ReadString();string scope=reader.ReadString();
        if(version!=Version||hash!=AdventureCatalog.Hash)
        {
            if(Main.netMode==NetmodeID.Server&&whoAmI>=0&&whoAmI<Main.maxPlayers)NetMessage.BootPlayer(whoAmI,Terraria.Localization.NetworkText.FromLiteral("任务配置/协议不一致，请安装同版本模组。"));
            return;
        }
        if(scope==""||scope!=AdventureWorldSystem.ProgressScope)return;
        if(Main.netMode==NetmodeID.Server)
        {
            if(whoAmI<0||whoAmI>=Main.maxPlayers||!Main.player[whoAmI].active)return;
            var player=Main.player[whoAmI];var state=player.GetModPlayer<QuestPlayer>();
            if(type==MyMessageType.QuestHello)
            {
                var entries=ReadProgress(reader);if(state.Initialized)return;
                state.ReplaceCurrent(entries);state.Initialized=true;player.GetModPlayer<madake1.Common.Regions.RegionPlayer>().Reset();state.Dialogue="";state.ChatNpc=-1;Sync(player);
            }
            else if(type==MyMessageType.QuestAction)
            {
                int npc=reader.ReadInt16();string d=reader.ReadString(),n=reader.ReadString(),o=reader.ReadString();int revision=reader.ReadInt32();
                if(d.Length>80||n.Length>80||o.Length>80||!state.Initialized)return;
                string result=revision==-1&&d==""&&n==""&&o==""?DialogueService.Open(player,npc):DialogueService.Choose(player,npc,d,n,o,revision);
                Sync(player,result);
            }
        }
        else if(Main.netMode==NetmodeID.MultiplayerClient&&type==MyMessageType.QuestState)
        {
            var state=Main.LocalPlayer.GetModPlayer<QuestPlayer>();state.ReplaceCurrent(ReadProgress(reader));state.Initialized=true;
            int npc=reader.ReadInt16();string d=reader.ReadString(),n=reader.ReadString();int rev=reader.ReadInt32();string result=reader.ReadString();
            if(d!=""&&(!AdventureCatalog.Dialogues.TryGetValue(d,out var dialogue)||!dialogue.Nodes.ContainsKey(n)))return;
            state.ChatNpc=npc;state.Dialogue=d;state.Node=n;state.Revision=rev;
            if(Main.LocalPlayer.talkNPC==npc)Main.npcChatText=(result==""?"":result+"\n")+DialogueService.CurrentText(Main.LocalPlayer);
        }
    }
}
