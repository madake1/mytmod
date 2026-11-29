namespace madake1.Common.Networking
{
    // Keep numeric values compatible with the existing prototype.
    public enum MyMessageType : byte
    {
        GachaRequest = 0,
        GachaResult = 1,
        GoldDrop = 2,
        AdventureState = 3,
        AdventureAction = 4,
        AdventureNotice = 5,
        QuestHello = 6,
        QuestAction = 7,
        QuestState = 8,
        ShopBuy = 9,
        ShopState = 10
    }
}
