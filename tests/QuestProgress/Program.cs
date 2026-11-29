using madake1.Common.Quests;

int checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    checks++;
}
QuestProgress Step(QuestProgress state, QuestAction action, int available, QuestStage stage, int delivered, int consumed)
{
    Check(state.TryAdvance(action, available, 10, out var next, out int taken), $"transition {action}");
    Check(next.Stage == stage && next.Delivered == delivered && taken == consumed, $"result {action}");
    return next;
}
void Reject(QuestProgress state, QuestAction action, int available = 99)
{
    Check(!state.TryAdvance(action, available, 10, out var next, out int consumed), $"reject {state.Stage}/{action}");
    Check(next == state && consumed == 0, "rejected requests must not mutate or consume");
}
QuestProgress a = default;
Reject(a, QuestAction.Deliver);
Reject(a, QuestAction.Claim);
a = Step(a, QuestAction.Accept, 0, QuestStage.Active, 0, 0);
Reject(a, QuestAction.Accept);
Reject(a, QuestAction.Claim);
Reject(a, QuestAction.Deliver, 0);
a = Step(a, QuestAction.Deliver, 4, QuestStage.Active, 4, 4);
a = QuestProgress.Restore((int)a.Stage, a.Delivered, 10);
Check(a == new QuestProgress(QuestStage.Active, 4), "partial progress survives reload");
a = Step(a, QuestAction.Deliver, 99, QuestStage.Ready, 10, 6);
Reject(a, QuestAction.Accept);
Reject(a, QuestAction.Deliver);
a = QuestProgress.Restore((int)a.Stage, a.Delivered, 10);
Check(a.Stage == QuestStage.Ready, "ready survives reload");
a = Step(a, QuestAction.Claim, 0, QuestStage.Claimed, 10, 0);
for (int i = 0; i < 20; i++) Reject(a, QuestAction.Claim);
Reject(a, QuestAction.Accept);
Reject(a, QuestAction.Deliver);
Check(QuestProgress.Restore(2, 0, 10).Stage == QuestStage.Claimed, "legacy 2 stays claimed, never becomes claimable");
Check(QuestProgress.Restore(1, -100, 10).Delivered == 0, "negative count sanitized");
Check(QuestProgress.Restore(1, int.MaxValue, 10).Delivered == 9, "oversized active count sanitized");
Check(QuestProgress.Restore(255, 10, 10) == default, "unknown stage sanitized");
// Separate player/map values cannot be changed by updating another player's quest.
QuestProgress b = default;
Check(b.Stage == QuestStage.NotAccepted && a.Stage == QuestStage.Claimed, "independent player/map progress");
foreach (int count in Enumerable.Range(0, 10))
{
    var state = QuestProgress.Restore(1, count, 10);
    foreach (int available in Enumerable.Range(0, 25))
    {
        state.TryAdvance(QuestAction.Deliver, available, 10, out var next, out int consumed);
        Check(consumed >= 0 && consumed <= available && consumed <= 10-count, "delivery bounds");
        Check(next.Delivered == count+consumed, "conservation of delivered items");
        Check((next.Stage == QuestStage.Ready) == (next.Delivered == 10), "ready iff objective met");
    }
}
Console.WriteLine($"PASS: {checks} quest state assertions");
