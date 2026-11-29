using System.Collections.Generic;
using madake1.Common.Quests.Definitions;
namespace madake1.Common.Dialogue;
internal sealed record DialogueAction(string Type, string Quest, string Objective, string Shop = "");
internal sealed record DialogueOption(string Id, string Text, Condition Condition, string Next, DialogueAction Action, bool Complete = false);
internal sealed record DialogueNode(string Id, string Text, Condition Condition, IReadOnlyList<DialogueOption> Options);
internal sealed record DialogueDefinition(string Id, string Character, string Start, IReadOnlyDictionary<string,DialogueNode> Nodes, IReadOnlyDictionary<string,IReadOnlyList<string>> Routes);
