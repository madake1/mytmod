using System;
using System.Collections.Generic;
using System.Linq;
using madake1.Common.Data;
using madake1.Common.Quests.Definitions;
using madake1.Common.WorldRules;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace madake1.Common.Quests;

public sealed class QuestPlayer : ModPlayer
{
    private readonly Dictionary<string,Dictionary<string,ObjectiveProgress>> worlds=new(StringComparer.Ordinal);
    internal bool Initialized;
    internal long Sequence;
    internal string Dialogue="", Node="";
    internal int ChatNpc=-1;
    internal int Revision;
    internal ulong LastInteractionTick=ulong.MaxValue;
    private string helloScope="";
    internal Dictionary<string,ObjectiveProgress> Current
    {
        get
        {
            string scope=AdventureWorldSystem.ProgressScope;
            if(string.IsNullOrEmpty(scope))return new();
            if(!worlds.TryGetValue(scope,out var current))worlds[scope]=current=new(StringComparer.Ordinal);
            return current;
        }
    }
    // Read-only view: HUD/text queries must not create a world or quest entry.
    internal IReadOnlyDictionary<string,ObjectiveProgress> ReadCurrent
        => worlds.TryGetValue(AdventureWorldSystem.ProgressScope,out var entries) ? entries : Empty;
    private static readonly IReadOnlyDictionary<string,ObjectiveProgress> Empty = new Dictionary<string,ObjectiveProgress>();
    internal QuestStage StageOf(string id) => ReadCurrent.TryGetValue(id,out var p) ? p.Stage : QuestStage.NotAccepted;
    internal ObjectiveProgress Progress(string id)
    {
        var current=Current;
        if(!current.TryGetValue(id,out var progress))current[id]=progress=new(AdventureCatalog.Quests[id]);
        return progress;
    }
    public override void Initialize(){Initialized=false;Sequence=0;Dialogue="";Node="";ChatNpc=-1;helloScope="";Revision=0;LastInteractionTick=ulong.MaxValue;}
    public override void PlayerDisconnect()=>Initialize();
    public override void OnEnterWorld(){Initialized=Main.netMode==NetmodeID.SinglePlayer;Dialogue="";ChatNpc=-1;helloScope="";}
    public override void PostUpdate()
    {
        if(!AdventureWorldSystem.IsAdventureWorld||!Player.active)return;
        if(Main.netMode==NetmodeID.MultiplayerClient)
        {
            if(Player.whoAmI==Main.myPlayer && !Initialized && Main.GameUpdateCount%60==0 && helloScope!=AdventureWorldSystem.ProgressScope)
            {helloScope=AdventureWorldSystem.ProgressScope;QuestPackets.SendHello(Player);}
            return;
        }
        if(Initialized && !Player.dead && Main.GameUpdateCount%15==0) QuestRuntime.Tick(Player);
    }
    public override void SaveData(TagCompound tag)
        => tag["questWorlds"]=worlds.Select(w=>new TagCompound{["scope"]=w.Key,["quests"]=SaveEntries(w.Value)}).ToList();
    internal static List<TagCompound> SaveEntries(Dictionary<string,ObjectiveProgress> entries)
        => entries.Select(q=>new TagCompound{["id"]=q.Key,["stage"]=(int)q.Value.Stage,["objectives"]=q.Value.Counts.Select(o=>new TagCompound{["id"]=o.Key,["count"]=o.Value}).ToList()}).ToList();
    internal static Dictionary<string,ObjectiveProgress> ReadEntries(IEnumerable<TagCompound> entries)
    {
        var result=new Dictionary<string,ObjectiveProgress>(StringComparer.Ordinal);
        foreach(var q in entries)
        {
            string id=q.GetString("id");if(!AdventureCatalog.Quests.TryGetValue(id,out var definition))continue;
            var counts=new Dictionary<string,int>();
            foreach(var o in q.GetList<TagCompound>("objectives"))counts[o.GetString("id")]=o.GetInt("count");
            result[id]=new(definition,q.GetInt("stage"),counts);
        }
        return result;
    }
    public override void LoadData(TagCompound tag)
    {
        worlds.Clear();
        foreach(var w in tag.GetList<TagCompound>("questWorlds"))worlds[w.GetString("scope")]=ReadEntries(w.GetList<TagCompound>("quests"));
    }
    internal void ImportLegacy(string scope,string id,int stage,int count)
    {
        if(!AdventureCatalog.Quests.TryGetValue(id,out var definition))return;
        if(!worlds.TryGetValue(scope,out var entries))worlds[scope]=entries=new(StringComparer.Ordinal);
        if(entries.ContainsKey(id))return;
        // Only compatibility adapter knows the old single count key; execution is entirely generic.
        var delivery=definition.Objectives.FirstOrDefault(o=>o.Type=="delivery");
        var counts=new Dictionary<string,int>();
        if(delivery!=null)counts[delivery.Id]=stage is 2 or 3 ? delivery.Count:count;
        entries[id]=new(definition,stage,counts);
    }
    internal void ReplaceCurrent(Dictionary<string,ObjectiveProgress> entries)=>worlds[AdventureWorldSystem.ProgressScope]=entries;
}
