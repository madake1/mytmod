using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace madake1.Common.Quests.Definitions;

internal sealed record DefinitionSource(string Path, string Json);
internal sealed record DefinitionReferences(IReadOnlySet<string> Items, IReadOnlySet<string> Characters, IReadOnlySet<string> Monsters,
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
            QuestReferences(q.Prerequisites, "$.prerequisites")
                .Concat(QuestReferences(q.Trigger, "$.triggers.condition"))
                .Concat(QuestReferences(q.Completion, "$.completion.condition"))
                .Concat(q.Objectives.SelectMany((o,i) => o.Delivery == null ? Enumerable.Empty<(string Id,string Field)>() : QuestReferences(o.Delivery,$"$.objectives[{i}].delivery"))).ToArray());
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
        if (condition.Type is "questCompleted" or "questStage") yield return (condition.Target, path + ".target");
        for (int i = 0; i < condition.Children.Count; i++)
            foreach (var reference in QuestReferences(condition.Children[i], path + $".conditions[{i}]"))
                yield return reference;
    }

    internal static void RejectDuplicateProperties(JsonElement value, string file, string path)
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

    internal sealed class Parser
    {
        private readonly string file;
        private readonly DefinitionReferences refs;
        internal Parser(string file, DefinitionReferences refs) { this.file = file; this.refs = refs; }
        private DefinitionException Error(string path, string message) => new(file, path, message);
        internal void Shape(JsonElement value, string path, params string[] fields)
        {
            if (value.ValueKind != JsonValueKind.Object) throw Error(path, "expected object");
            foreach (var property in value.EnumerateObject())
                if (!fields.Contains(property.Name, StringComparer.Ordinal)) throw Error(path + "." + property.Name, "unknown field");
        }
        internal JsonElement Required(JsonElement value, string key, string path)
            => value.TryGetProperty(key, out var child) ? child : throw Error(path + "." + key, "required field");
        internal string Text(JsonElement value, string path, bool id = false)
        {
            if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString())) throw Error(path, "expected nonempty string");
            string text = value.GetString();
            if (text.Length > 2048 || (id && !IdPattern.IsMatch(text))) throw Error(path, "invalid stable ID or oversized text");
            return text;
        }
        internal int Count(JsonElement value, string path)
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int count) || count < 1 || count > 9999) throw Error(path, "expected integer 1..9999");
            return count;
        }
        internal bool Boolean(JsonElement value, string key, string path)
        {
            var field = Required(value, key, path);
            if (field.ValueKind != JsonValueKind.True && field.ValueKind != JsonValueKind.False) throw Error(path + "." + key, "expected boolean");
            return field.GetBoolean();
        }
        internal List<T> Array<T>(JsonElement value, string path, Func<JsonElement, string, T> parse)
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
                "npcInteraction" => refs.Characters,
                "kill" => refs.Monsters,
                "region" or "regionEntered" => refs.Regions,
                "dialogueCompleted" or "dialogue" => refs.Dialogues,
                _ => null
            };
            if (set != null && !set.Contains(target)) throw Error(path, "missing " + type + " reference: " + target);
            if (type == "bossDefeated" && target != "eyeOfCthulhu") throw Error(path, "unsupported historical boss predicate");
        }
        internal Condition Condition(JsonElement value, string path, bool allowEvents)
        {
            string type = Text(Required(value, "type", path), path + ".type");
            if (type is "all" or "any")
            {
                Shape(value, path, "type", "conditions");
                var children = Array(Required(value, "conditions", path), path + ".conditions", (v, p) => Condition(v, p, allowEvents));
                if (children.Count == 0) throw Error(path + ".conditions", "empty combination is forbidden; use always explicitly");
                var result = new Condition(type, "", 1, children);
                ValidateEventCombinations(result, path);
                return result;
            }
            if (!Conditions.Predicates.Contains(type) && !(allowEvents && Conditions.Events.Contains(type)))
                throw Error(path + ".type", "unsupported condition or event in predicate-only context");
            if (type == "always")
            {
                Shape(value, path, "type");
                return new(type, "", 1, System.Array.Empty<Condition>());
            }
            bool counted = type is "questStage" or "inventory" or "held" or "equipped" or "kill";
            Shape(value, path, counted ? new[] { "type", "target", "count" } : new[] { "type", "target" });
            string target = Text(Required(value, "target", path), path + ".target", type != "inventory" && type != "held" && type != "equipped" && type != "kill" && type != "bossDefeated");
            Reference(type, target, path + ".target");
            int count = counted ? (type == "questStage" ? StageCount(Required(value,"count",path),path+".count") : Count(Required(value, "count", path), path + ".count")) : 1;
            return new(type, target, count, System.Array.Empty<Condition>());
        }
        private int StageCount(JsonElement value, string path)
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int stage) || stage < 0 || stage > 3) throw Error(path,"expected stage 0..3");
            return stage;
        }
        // DNF event signatures: one dispatch cannot be both an NPC interaction and a region entry.
        // Keep combinations bounded to avoid exponential configuration expansion.
        private HashSet<string> EventAlternatives(Condition condition, string path)
        {
            if (Conditions.Events.Contains(condition.Type)) return new() { condition.Type + ":" + condition.Target };
            if (condition.Type != "all" && condition.Type != "any") return new() { "" };
            var result = condition.Type == "all" ? new HashSet<string> { "" } : new HashSet<string>();
            foreach (var child in condition.Children)
            {
                var alternatives = EventAlternatives(child,path);
                if (condition.Type == "any") result.UnionWith(alternatives);
                else
                {
                    var next = new HashSet<string>();
                    foreach (var a in result) foreach (var b in alternatives)
                        if (a == "" || b == "" || a == b) next.Add(a == "" ? b : a);
                    result = next;
                }
                if (result.Count > 128) throw Error(path,"too many event alternatives");
            }
            return result;
        }
        private void ValidateEventCombinations(Condition condition,string path)
        {
            if (EventAlternatives(condition,path).Count == 0) throw Error(path,"events cannot occur in the same dispatch; use persistent objectives");
        }
        internal QuestDefinition Parse(JsonElement value)
        {
            const string path = "$";
            Shape(value, path, "$schema", "version", "id", "name", "description", "scope", "prerequisites", "triggers", "objectiveMode", "objectives", "completion", "rewards", "dialogues");
            if (Count(Required(value, "version", path), "$.version") != 1) throw Error("$.version", "unsupported definition version");
            if (value.TryGetProperty("$schema", out var schema)) Text(schema, "$.$schema");
            string id = Text(Required(value, "id", path), "$.id", true);
            string scope = Text(Required(value, "scope", path), "$.scope");
            if (scope != "personal") throw Error("$.scope", "only personal scope is implemented; world scope is reserved");
            var prerequisites = Condition(Required(value, "prerequisites", path), "$.prerequisites", false);
            string mode = Text(Required(value, "objectiveMode", path), "$.objectiveMode");
            if (mode != "all" && mode != "any") throw Error("$.objectiveMode", "expected all or any");
            var trigger = Required(value, "triggers", path);
            Shape(trigger, "$.triggers", "autoAccept", "condition");
            var completion = Required(value, "completion", path);
            Shape(completion, "$.completion", "autoClaim", "condition", "text");
            var objectives = Array(Required(value, "objectives", path), "$.objectives", (v,p) =>
            {
                Shape(v,p,"id","type","target","count","delivery","text");
                string type = Text(Required(v,"type",p),p+".type");
                if (type != "delivery" && !Conditions.Events.Contains(type)) throw Error(p+".type", "objective must be a delivery or persistent event counter");
                string target = Text(Required(v,"target",p),p+".target");
                Reference(type,target,p+".target");
                Condition delivery = null;
                if (type == "delivery") delivery = Condition(Required(v,"delivery",p),p+".delivery",true);
                else if (v.TryGetProperty("delivery", out _)) throw Error(p+".delivery", "only delivery objectives have entry conditions");
                return new Objective(Text(Required(v,"id",p),p+".id",true),type,target,Count(Required(v,"count",p),p+".count"),delivery,v.TryGetProperty("text",out var ot)?Text(ot,p+".text"):"");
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
                prerequisites,Condition(Required(trigger,"condition","$.triggers"),"$.triggers.condition",true),objectives,mode,
                Condition(Required(completion,"condition","$.completion"),"$.completion.condition",true),
                Boolean(trigger,"autoAccept","$.triggers"),Boolean(completion,"autoClaim","$.completion"),rewards,dialogues,completion.TryGetProperty("text",out var ct)?Text(ct,"$.completion.text"):"");
        }
    }
}
