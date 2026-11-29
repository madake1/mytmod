using System.Reflection;
using System.Runtime.Loader;
using madake1.Common.Adventure;
using madake1.Common.WorldRules;
using Terraria;
using Terraria.ModLoader.IO;

// Run with the installed game's deps file/probing path, as documented in QUESTS.md.
string tml = args[0];
string mod = Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    string path = name.Name == "madake1" ? mod : Directory.EnumerateFiles(tml, name.Name + ".dll", SearchOption.AllDirectories).FirstOrDefault();
    return path == null ? null : AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
};
typeof(Terraria.Program).GetField("SavePath", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, Path.GetTempPath());
PersistenceChecks.Run();

static class PersistenceChecks
{
    static int checks;
    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        checks++;
    }
    static void SetWorldField(string name, object value)
        => typeof(AdventureWorldSystem).GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, value);
    static TagCompound Entry(string scope, int stage, int? count = null)
    {
        var quest = new TagCompound { ["id"] = "prototype-traveler.supplies.v1", ["stage"] = stage };
        if (count.HasValue) quest["count"] = count.Value;
        return new TagCompound { ["scope"] = scope, ["crystals"] = new List<string>(), ["quests"] = new List<TagCompound> { quest } };
    }
    internal static void Run()
    {
        Main.netMode = 0;
        SetWorldField("savedMapId", "madake-adventure");
        SetWorldField("savedMapVersion", 1);
        SetWorldField("instanceId", "test-map-a");
        string a = AdventureWorldSystem.ProgressScope;
        SetWorldField("instanceId", "test-map-b");
        string b = AdventureWorldSystem.ProgressScope;
        Check(a != b, "map scopes must differ");
        var original = new AdventurePlayer();
        original.LoadData(new TagCompound { ["worldProgress"] = new List<TagCompound> { Entry(a, 1, 4), Entry(b, 2) } });
        // Round-trip the real tModLoader TagIO format, not a fake dictionary serializer.
        var saved = new TagCompound();
        original.SaveData(saved);
        using var stream = new MemoryStream();
        TagIO.ToStream(saved, stream);
        stream.Position = 0;
        var restored = new AdventurePlayer();
        restored.LoadData(TagIO.FromStream(stream));
        var progressProperty = typeof(AdventurePlayer).GetProperty("TravelerProgress", BindingFlags.NonPublic | BindingFlags.Instance)!;
        int Delivered(AdventurePlayer player)
        {
            object progress = progressProperty.GetValue(player)!;
            return (int)progress.GetType().GetProperty("Delivered")!.GetValue(progress)!;
        }
        SetWorldField("instanceId", "test-map-a");
        Check(restored.QuestStage("prototype-traveler.supplies.v1") == 1 && Delivered(restored) == 4, "partial progress round-trip");
        typeof(AdventurePlayer).GetMethod("ReplaceCurrent", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(restored,
            new object[] { Array.Empty<string>(), new[] { new KeyValuePair<string,int>("prototype-traveler.supplies.v1",0), new KeyValuePair<string,int>("legacy-other",1) } });
        Check(restored.QuestStage("prototype-traveler.supplies.v1") == 1 && Delivered(restored) == 4, "legacy upload must not overwrite live quest");
        Check(restored.QuestStage("legacy-other") == 1, "other legacy quests retained");
        var playerB = new AdventurePlayer();
        Check(playerB.QuestStage("prototype-traveler.supplies.v1") == 0, "player isolation");
        SetWorldField("instanceId", "test-map-b");
        Check(restored.QuestStage("prototype-traveler.supplies.v1") == 2 && Delivered(restored) == 10, "legacy claimed stage 2, missing count, map isolation");
        typeof(AdventurePlayer).GetProperty("QuestSessionInitialized",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(restored, true);
        restored.PlayerDisconnect();
        Check(!(bool)typeof(AdventurePlayer).GetProperty("QuestSessionInitialized",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(restored)!, "disconnect resets handshake");
        Console.WriteLine($"PASS: {checks} real TagIO/persistence assertions");
    }
}


