using Terraria.ID;

namespace madake1.Common.Quests;

// Prototype balance only. IDs are save/protocol keys, not localized display names.
internal static class TravelerQuest
{
    internal const string CharacterId = "prototype-traveler";
    internal const string Id = "prototype-traveler.supplies.v1";
    internal const int RequiredItem = ItemID.Gel;
    internal const int RequiredCount = 10;
    internal const int RewardItem = ItemID.LesserHealingPotion;
    internal const int RewardCount = 3;
}
