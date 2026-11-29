using System;
using System.Collections.Generic;
using System.Linq;

namespace madake1.Common.Quests.Definitions;

// Pure domain types. The game adapter supplies authoritative predicates/events and performs side effects.
internal sealed record Condition(string Type, string Target, int Count, IReadOnlyList<Condition> Children);
internal enum QuestStage : byte { NotAccepted = 0, Active = 1, Claimed = 2, Ready = 3 }
internal sealed record Objective(string Id, string Type, string Target, int Count, Condition Delivery, string Text = "");
internal sealed record Reward(string Item, int Count);
internal sealed record QuestDefinition(string Id, string Name, string Description, string Scope,
    Condition Prerequisites, Condition Trigger, IReadOnlyList<Objective> Objectives, string ObjectiveMode,
    Condition Completion, bool AutoAccept, bool AutoClaim, IReadOnlyList<Reward> Rewards,
    IReadOnlyList<string> Dialogues, string CompletionText = "");
internal sealed record QuestEvent(long Sequence, string Type, string Target, int Count = 1);

internal static class Conditions
{
    internal static readonly HashSet<string> Predicates = new(StringComparer.Ordinal)
        { "always", "questStage", "questCompleted", "bossDefeated", "inventory", "held", "equipped", "region" };
    internal static readonly HashSet<string> Events = new(StringComparer.Ordinal)
        { "npcInteraction", "regionEntered", "kill", "dialogueCompleted" };

    // No event history is inferred here. One event is only visible in this dispatch context.
    internal static bool Evaluate(Condition condition, Func<string, string, int, bool> predicate, QuestEvent current = null)
        => condition.Type switch
        {
            "all" => condition.Children.All(c => Evaluate(c, predicate, current)),
            "any" => condition.Children.Any(c => Evaluate(c, predicate, current)),
            "always" => true,
            _ when Events.Contains(condition.Type) => current != null && current.Type == condition.Type
                && current.Target == condition.Target && current.Count >= condition.Count,
            _ when Predicates.Contains(condition.Type) => predicate(condition.Type, condition.Target, condition.Count),
            _ => throw new InvalidOperationException("Unknown condition: " + condition.Type)
        };
}

internal sealed class ObjectiveProgress
{
    internal QuestStage Stage { get; private set; }
    internal Dictionary<string, int> Counts { get; } = new(StringComparer.Ordinal);
    // Runtime connection-local deduplication, not a client supplied or persistent sequence.
    private long lastEvent = -1;

    internal ObjectiveProgress(QuestDefinition definition, int stage = 0, IReadOnlyDictionary<string, int> counts = null)
    {
        Stage = stage is >= 0 and <= 3 ? (QuestStage)stage : QuestStage.NotAccepted;
        foreach (var objective in definition.Objectives)
            Counts[objective.Id] = Stage != QuestStage.NotAccepted ? Math.Clamp(counts?.GetValueOrDefault(objective.Id) ?? 0, 0, objective.Count) : 0;
        Refresh(definition);
    }

    internal bool Available(QuestDefinition definition, Func<string, string, int, bool> predicate)
        => Stage == QuestStage.NotAccepted && Conditions.Evaluate(definition.Prerequisites, predicate);

    internal bool Accept(QuestDefinition definition, Func<string, string, int, bool> predicate, QuestEvent trigger = null)
    {
        if (!Available(definition, predicate) || !Conditions.Evaluate(definition.Trigger, predicate, trigger)) return false;
        Stage = QuestStage.Active;
        // The accepting event never also counts toward objectives.
        if (trigger != null) lastEvent = Math.Max(lastEvent, trigger.Sequence);
        Refresh(definition);
        return true;
    }

    internal bool Observe(QuestDefinition definition, QuestEvent current)
    {
        if (Stage != QuestStage.Active || current.Sequence <= lastEvent || current.Count <= 0) return false;
        lastEvent = current.Sequence;
        bool changed = false;
        foreach (var objective in definition.Objectives)
        {
            if (objective.Type == "delivery" || objective.Type != current.Type || objective.Target != current.Target) continue;
            int before = Counts[objective.Id];
            Counts[objective.Id] = (int)Math.Min(objective.Count, (long)before + current.Count);
            changed |= before != Counts[objective.Id];
        }
        Refresh(definition);
        return changed;
    }

    // Caller must atomically consume this returned amount on the authoritative inventory.
    // Queries (inventory/held/equipped) never consume or increment this counter.
    internal int Deliver(QuestDefinition definition, string objectiveId, int available)
    {
        if (Stage != QuestStage.Active || available <= 0) return 0;
        var objective = definition.Objectives.SingleOrDefault(o => o.Id == objectiveId && o.Type == "delivery");
        if (objective == null) return 0;
        int amount = Math.Min(available, objective.Count - Counts[objective.Id]);
        Counts[objective.Id] += amount;
        Refresh(definition);
        return amount;
    }

    internal bool Claim(QuestDefinition definition, Func<string, string, int, bool> predicate, QuestEvent current = null)
    {
        // Ready locks historical objective progress, but completion predicates must still hold NOW.
        if (Stage != QuestStage.Ready || !Conditions.Evaluate(definition.Completion, predicate, current)) return false;
        Stage = QuestStage.Claimed;
        return true;
    }

    private void Refresh(QuestDefinition definition)
    {
        if (Stage == QuestStage.Active && (definition.Objectives.Count == 0 || (definition.ObjectiveMode == "all"
                ? definition.Objectives.All(o => Counts[o.Id] >= o.Count)
                : definition.Objectives.Any(o => Counts[o.Id] >= o.Count))))
            Stage = QuestStage.Ready;
    }
}
