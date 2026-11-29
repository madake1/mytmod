using System;

namespace madake1.Common.Quests;

// Preserve the legacy meaning of 2; ready-to-claim is a new value.
internal enum QuestStage : byte { NotAccepted = 0, Active = 1, Claimed = 2, Ready = 3 }
internal enum QuestAction : byte { Accept, Deliver, Claim }

internal readonly record struct QuestProgress(QuestStage Stage, int Delivered)
{
    internal static QuestProgress Restore(int stage, int delivered, int required)
        => stage switch
        {
            1 => new(QuestStage.Active, Math.Clamp(delivered, 0, required - 1)),
            2 => new(QuestStage.Claimed, required),
            3 => new(QuestStage.Ready, required),
            _ => default
        };

    internal bool TryAdvance(QuestAction action, int available, int required,
        out QuestProgress next, out int consumed)
    {
        next = this;
        consumed = 0;
        if (action == QuestAction.Accept && Stage == QuestStage.NotAccepted)
            next = new(QuestStage.Active, 0);
        else if (action == QuestAction.Deliver && Stage == QuestStage.Active && available > 0)
        {
            consumed = Math.Min(available, required - Delivered);
            next = new(Delivered + consumed == required ? QuestStage.Ready : QuestStage.Active,
                Delivered + consumed);
        }
        else if (action == QuestAction.Claim && Stage == QuestStage.Ready)
            next = new(QuestStage.Claimed, required);
        return next != this;
    }
}
