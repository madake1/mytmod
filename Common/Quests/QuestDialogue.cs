using madake1.Common.Adventure;
using madake1.Common.WorldRules;
using Terraria;
using Terraria.Localization;

namespace madake1.Common.Quests;

internal static class QuestDialogue
{
    internal static string Text(string key, params object[] args)
        => Language.GetTextValue("Mods.madake1.Quests.Traveler." + key, args);

    internal static string Chat(Player player)
    {
        if (!AdventureWorldSystem.IsAdventureWorld) return Text("Unavailable");
        var progress = player.GetModPlayer<AdventurePlayer>().TravelerProgress;
        return Text(progress.Stage switch
        {
            QuestStage.Active => "Active", QuestStage.Ready => "Ready",
            QuestStage.Claimed => "Claimed", _ => "Offer"
        }, progress.Delivered, TravelerQuest.RequiredCount);
    }

    internal static QuestAction Action(Player player)
        => player.GetModPlayer<AdventurePlayer>().TravelerProgress.Stage switch
        {
            QuestStage.NotAccepted => QuestAction.Accept,
            QuestStage.Active => QuestAction.Deliver,
            _ => QuestAction.Claim
        };

    internal static string Button(Player player)
    {
        if (!AdventureWorldSystem.IsAdventureWorld) return "";
        var stage = player.GetModPlayer<AdventurePlayer>().TravelerProgress.Stage;
        return stage == QuestStage.Claimed ? "" : Text(Action(player).ToString());
    }
}
