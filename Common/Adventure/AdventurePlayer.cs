using System.Collections.Generic;
using System.Linq;
using madake1.Common.WorldRules;
using madake1.Common.Quests;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace madake1.Common.Adventure;

public sealed class AdventurePlayer : ModPlayer
{
    private sealed class WorldProgress
    {
        public readonly HashSet<string> crystals = new();
        public readonly Dictionary<string, int> quests = new();
        public readonly Dictionary<string, int> questCounts = new();
    }

    private readonly Dictionary<string, WorldProgress> worlds = new();

    private WorldProgress Current
    {
        get
        {
            string scope = AdventureWorldSystem.ProgressScope;
            if (string.IsNullOrEmpty(scope))
                return null;
            if (!worlds.TryGetValue(scope, out var progress))
                worlds[scope] = progress = new WorldProgress();
            return progress;
        }
    }

    internal bool QuestSessionInitialized { get; set; }
    public override void Initialize() => QuestSessionInitialized = false;
    public override void PlayerDisconnect() => QuestSessionInitialized = false;

    internal QuestProgress TravelerProgress
    {
        get => QuestProgress.Restore(QuestStage(TravelerQuest.Id),
            Current?.questCounts.GetValueOrDefault(TravelerQuest.Id) ?? 0, TravelerQuest.RequiredCount);
        set
        {
            var current = Current;
            if (current == null) return;
            current.quests[TravelerQuest.Id] = (int)value.Stage;
            current.questCounts[TravelerQuest.Id] = value.Delivered;
        }
    }

    public bool HasCrystal(string id) => Current?.crystals.Contains(id) == true;
    public bool UnlockCrystal(string id) => Current?.crystals.Add(id) == true;
    public bool RemoveCrystal(string id) => Current?.crystals.Remove(id) == true;

    private void PruneMissingCrystals()
        => Current?.crystals.RemoveWhere(id => !CrystalWorldSystem.TryGetStation(id, out _));
    // Legacy stages: 0 = not accepted, 1 = active, 2 = claimed. New stage 3 = ready.
    public int QuestStage(string id) => Current?.quests.GetValueOrDefault(id) ?? 0;
    public void SetQuestStage(string id, int stage)
    {
        if (Current != null)
            Current.quests[id] = stage;
    }

    public override void SaveData(TagCompound tag)
    {
        tag["worldProgress"] = worlds.Select(pair => new TagCompound
        {
            ["scope"] = pair.Key,
            ["crystals"] = pair.Value.crystals.ToList(),
            ["quests"] = pair.Value.quests.Select(q => new TagCompound { ["id"] = q.Key, ["stage"] = q.Value, ["count"] = pair.Value.questCounts.GetValueOrDefault(q.Key) }).ToList()
        }).ToList();
    }

    public override void LoadData(TagCompound tag)
    {
        worlds.Clear();
        if (!tag.ContainsKey("worldProgress"))
            return;
        foreach (var entry in tag.GetList<TagCompound>("worldProgress"))
        {
            string scope = entry.GetString("scope");
            if (string.IsNullOrWhiteSpace(scope))
                continue;
            var progress = new WorldProgress();
            foreach (string id in entry.GetList<string>("crystals"))
                progress.crystals.Add(id);
            foreach (var quest in entry.GetList<TagCompound>("quests"))
            {
                string id = quest.GetString("id");
                progress.quests[id] = quest.GetInt("stage");
                progress.questCounts[id] = quest.GetInt("count");
            }
            worlds[scope] = progress;
        }
    }

    public override void OnEnterWorld()
    {
        if (!AdventureWorldSystem.IsAdventureWorld) return;
        if (Main.netMode == NetmodeID.SinglePlayer)
            PruneMissingCrystals();
        else if (Main.netMode == NetmodeID.MultiplayerClient)
        {
            AdventurePackets.SendPlayerState(Player);
            QuestPackets.SendHello(Player);
        }
    }

    internal IEnumerable<string> CurrentCrystals => Current?.crystals ?? Enumerable.Empty<string>();
    internal IEnumerable<KeyValuePair<string, int>> CurrentQuests => Current?.quests.Where(q => q.Key != TravelerQuest.Id)
        ?? Enumerable.Empty<KeyValuePair<string, int>>();

    internal void ReplaceCurrent(IEnumerable<string> crystals, IEnumerable<KeyValuePair<string, int>> quests)
    {
        var current = Current;
        if (current == null)
            return;
        var traveler = TravelerProgress;
        current.crystals.Clear();
        current.quests.Clear();
        foreach (string id in crystals)
            if (CrystalWorldSystem.IsStationKey(id, out _)
                && (Main.netMode != NetmodeID.Server || CrystalWorldSystem.TryGetStation(id, out _)))
                current.crystals.Add(id);
        foreach (var quest in quests)
            if (quest.Key != TravelerQuest.Id && !string.IsNullOrWhiteSpace(quest.Key) && quest.Key.Length <= 80
                && quest.Value >= 0 && quest.Value <= 2)
                current.quests[quest.Key] = quest.Value;
        // Legacy crystal/state uploads cannot overwrite the live quest session.
        TravelerProgress = traveler;
    }
}
