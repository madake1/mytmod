using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace madake1.Common.Quests.Definitions;

internal sealed record DefinitionSource(string Path, string Json);
internal sealed record DefinitionReferences(IReadOnlySet<string> Items, IReadOnlySet<string> Npcs,
    IReadOnlySet<string> Regions, IReadOnlySet<string> Dialogues);
internal sealed class DefinitionException : Exception
{
    internal DefinitionException(string path, string field, string message) : base($"{path}:{field}: {message}") { }
}

internal static class QuestDefinitionLoader
{
    private static readonly Regex IdPattern = new("^[a-z0-9][a-z0-9._-]{0,79}$", RegexOptions.CultureInvariant);

    // Fail as a whole: never publish a partially loaded catalog.
    internal static IReadOnlyDictionary<string, QuestDefinition> Load(IEnumerable<DefinitionSource> sources,
        DefinitionReferences references)
    {
        var catalog = new Dictionary<string, QuestDefinition>(StringComparer.Ordinal);
        var locations = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var source in sources.OrderBy(s => s.Path, StringComparer.Ordinal))
        {
            try
            {
                using var doc = JsonDocument.Parse(source.Json, new JsonDocumentOptions { MaxDepth = 32 });
                RejectDuplicateProperties(doc.RootElement, source.Path, "$");
                var parser = new Parser(source.Path, references);
                var definition = parser.Parse(doc.RootElement);
                if (!catalog.TryAdd(definition.Id, definition))
                    throw new DefinitionException(source.Path, "$.id", "duplicate ID; first declared in " + locations[definition.Id]);
                locations.Add(definition.Id, source.Path);
            }
            catch (JsonException ex)
            {
                throw new DefinitionException(source.Path, ex.Path ?? "$", $"invalid JSON at line {ex.LineNumber}, byte {ex.BytePositionInLine}: {ex.Message}");
            }
        }
        var dependencies = catalog.Values.ToDictionary(q => q.Id, q =>
            q.Prerequisites.Select((id, i) => (Id: id, Field: $"$.prerequisites[{i}]"))
                .Concat(QuestReferences(q.Trigger, "$.triggers.condition"))
                .Concat(QuestReferences(q.Completion, "$.completion.condition")).ToArray());
        foreach (var definition in catalog.Values)
            foreach (var reference in dependencies[definition.Id])
                if (!catalog.ContainsKey(reference.Id))
                    throw new DefinitionException(locations[definition.Id], reference.Field, "missing quest reference: " + reference.Id);
        // Include questCompleted condition edges, not just the explicit prerequisites array.
        var visited = new HashSet<string>();
        var active = new HashSet<string>();
        void Visit(string id)
        {
            if (!visited.Add(id)) return;
            active.Add(id);
            foreach (var dependency in dependencies[id])
            {
                if (active.Contains(dependency.Id))
                    throw new DefinitionException(locations[id], dependency.Field,
                        "quest dependency cycle: " + string.Join(" -> ", active) + " -> " + dependency.Id);
                Visit(dependency.Id);
            }
            active.Remove(id);
        }
        foreach (string id in catalog.Keys) Visit(id);
        return catalog;
    }

    private static IEnumerable<(string Id, string Field)> QuestReferences(Condition condition, string path)
    {
        if (condition.Type == "questCompleted") yield return (condition.Target, path + ".target");
        for (int i = 0; i < condition.Children.Count; i++)
            foreach (var reference in QuestReferences(condition.Children[i], path + $".conditions[{i}]"))
                yield return reference;
    }

    private static void RejectDuplicateProperties(JsonElement value, string file, string path)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject())
            {
                if (!seen.Add(property.Name)) throw new DefinitionException(file, path + "." + property.Name, "duplicate property");
                RejectDuplicateProperties(property.Value, file, path + "." + property.Name);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            int i = 0;
            foreach (var child in value.EnumerateArray()) RejectDuplicateProperties(child, file, path + $"[{i++}]");
        }
    }

    private sealed class Parser
    {
        private readonly string file;
        private readonly DefinitionReferences refs;
        internal Parser(string file, DefinitionReferences refs) { this.file = file; this.refs = refs; }
        private DefinitionException Error(string path, string message) => new(file, path, message);
        private void Shape(JsonElement value, string path, params string[] fields)
        {
            if (value.ValueKind != JsonValueKind.Object) throw Error(path, "expected object");
            foreach (var property in value.EnumerateObject())
                if (!fields.Contains(property.Name, StringComparer.Ordinal)) throw Error(path + "." + property.Name, "unknown field");
        }
        private JsonElement Required(JsonElement value, string key, string path)
            => value.TryGetProperty(key, out var child) ? child : throw Error(path + "." + key, "required field");
        private string Text(JsonElement value, string path, bool id = false)
        {
            if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString())) throw Error(path, "expected nonempty string");
            string text = value.GetString();
            if (text.Length > 2048 || (id && !IdPattern.IsMatch(text))) throw Error(path, "invalid stable ID or oversized text");
            return text;
        }
        private int Count(JsonElement value, string path)
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int count) || count < 1 || count > 9999) throw Error(path, "expected integer 1..9999");
            return count;
        }
        private bool Boolean(JsonElement value, string key, string path)
        {
            var field = Required(value, key, path);
            if (field.ValueKind != JsonValueKind.True && field.ValueKind != JsonValueKind.False) throw Error(path + "." + key, "expected boolean");
            return field.GetBoolean();
        }
        private List<T> Array<T>(JsonElement value, string path, Func<JsonElement, string, T> parse)
        {
            if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > 128) throw Error(path, "expected array, at most 128 entries");
            var result = new List<T>();
            int i = 0;
            foreach (var child in value.EnumerateArray()) result.Add(parse(child, path + $"[{i++}]"));
            return result;
        }
        private void Reference(string type, string target, string path)
        {
            var set = type switch
            {
                "inventory" or "held" or "equipped" or "delivery" or "reward" => refs.Items,
                "npcInteraction" or "kill" => refs.Npcs,
                "region" or "regionEntered" => refs.Regions,
                "dialogueCompleted" or "dialogue" => refs.Dialogues,
                _ => null
            };
            if (set != null && !set.Contains(target)) throw Error(path, "missing " + type + " reference: " + target);
            if (type == "bossDefeated" && target != "eyeOfCthulhu") throw Error(path, "unsupported historical boss predicate");
        }
        private Condition Condition(JsonElement value, string path, bool allowEvents)
        {
            string type = Text(Required(value, "type", path), path + ".type");
            if (type is "all" or "any")
            {
                Shape(value, path, "type", "conditions");
                var children = Array(Required(value, "conditions", path), path + ".conditions", (v, p) => Condition(v, p, allowEvents));
                if (children.Count == 0) throw Error(path + ".conditions", "empty combination is forbidden; use always explicitly");
                return new(type, "", 1, children);
            }
            if (!Conditions.Predicates.Contains(type) && !(allowEvents && Conditions.Events.Contains(type)))
                throw Error(path + ".type", "unsupported condition or event in predicate-only context");
            if (type == "always")
            {
                Shape(value, path, "type");
                return new(type, "", 1, System.Array.Empty<Condition>());
            }
            bool counted = type is "inventory" or "held" or "equipped" or "kill";
            Shape(value, path, counted ? new[] { "type", "target", "count" } : new[] { "type", "target" });
            string target = Text(Required(value, "target", path), path + ".target", type != "inventory" && type != "held" && type != "equipped" && type != "kill");
            Reference(type, target, path + ".target");
            int count = counted ? Count(Required(value, "count", path), path + ".count") : 1;
            return new(type, target, count, System.Array.Empty<Condition>());
        }
        internal QuestDefinition Parse(JsonElement value)
        {
            const string path = "$";
            Shape(value, path, "$schema", "version", "id", "name", "description", "scope", "prerequisites", "triggers", "objectives", "completion", "rewards", "dialogues");
            if (Count(Required(value, "version", path), "$.version") != 1) throw Error("$.version", "unsupported definition version");
            if (value.TryGetProperty("$schema", out var schema)) Text(schema, "$.$schema");
            string id = Text(Required(value, "id", path), "$.id", true);
            string scope = Text(Required(value, "scope", path), "$.scope");
            if (scope != "personal") throw Error("$.scope", "only personal scope is implemented; world scope is reserved");
            var prerequisites = Array(Required(value, "prerequisites", path), "$.prerequisites", (v,p) => Text(v,p,true));
            if (prerequisites.Distinct().Count() != prerequisites.Count) throw Error("$.prerequisites", "duplicate prerequisite");
            var trigger = Required(value, "triggers", path);
            Shape(trigger, "$.triggers", "autoAccept", "condition");
            var completion = Required(value, "completion", path);
            Shape(completion, "$.completion", "autoClaim", "condition");
            var objectives = Array(Required(value, "objectives", path), "$.objectives", (v,p) =>
            {
                Shape(v,p,"id","type","target","count");
                string type = Text(Required(v,"type",p),p+".type");
                if (type != "delivery" && !Conditions.Events.Contains(type)) throw Error(p+".type", "objective must be a delivery or persistent event counter");
                string target = Text(Required(v,"target",p),p+".target");
                Reference(type,target,p+".target");
                return new Objective(Text(Required(v,"id",p),p+".id",true),type,target,Count(Required(v,"count",p),p+".count"));
            });
            if (objectives.Select(o => o.Id).Distinct().Count() != objectives.Count) throw Error("$.objectives", "duplicate objective ID");
            var rewards = Array(Required(value,"rewards",path),"$.rewards",(v,p) =>
            {
                Shape(v,p,"item","count");
                string item = Text(Required(v,"item",p),p+".item");
                Reference("reward",item,p+".item");
                return new Reward(item,Count(Required(v,"count",p),p+".count"));
            });
            var dialogues = value.TryGetProperty("dialogues",out var ds) ? Array(ds,"$.dialogues",(v,p) =>
            {
                string target=Text(v,p,true); Reference("dialogue",target,p); return target;
            }) : new List<string>();
            return new(id,Text(Required(value,"name",path),"$.name"),Text(Required(value,"description",path),"$.description"),scope,
                prerequisites,Condition(Required(trigger,"condition","$.triggers"),"$.triggers.condition",true),objectives,
                Condition(Required(completion,"condition","$.completion"),"$.completion.condition",false),
                Boolean(trigger,"autoAccept","$.triggers"),Boolean(completion,"autoClaim","$.completion"),rewards,dialogues);
        }
    }
}
