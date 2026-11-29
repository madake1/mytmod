using System.Text.Json.Nodes;
using madake1.Common.Quests;
using madake1.Common.Quests.Definitions;

int checks = 0;
void Check(bool result, string label) { if (!result) throw new Exception(label); checks++; }
var refs = new DefinitionReferences(
    new HashSet<string> { "Terraria/Gel", "Terraria/LesserHealingPotion", "Terraria/WoodenSword", "Terraria/WoodHelmet", "Terraria/WoodBreastplate", "Terraria/WoodGreaves" },
    new HashSet<string> { "prototype-traveler", "Terraria/BlueSlime" }, new HashSet<string> { "spawn" }, new HashSet<string> { "greeting" });
string root = args[0];
var sources = Directory.GetFiles(Path.Combine(root,"Data/Quests"),"*.json",SearchOption.AllDirectories)
    .Select(file=>new DefinitionSource(Path.GetRelativePath(root,file).Replace('\\','/'),File.ReadAllText(file))).ToArray();
var catalog = QuestDefinitionLoader.Load(sources,refs);
Check(catalog.Count == 2,"load actual JSON without task-specific code");
var q = catalog["prototype-traveler.supplies.v1"];
var second = catalog["sample.after-supplies.v1"];
bool hasSword=false, completed=false, equipped=false;
bool Predicate(string type,string target,int count) => type switch { "held"=>hasSword,"equipped"=>equipped,"questCompleted"=>completed,_=>false };
var a=new ObjectiveProgress(q);
Check(!a.Accept(q,Predicate),"event trigger not a persistent boolean");
Check(a.Accept(q,Predicate,new(1,"npcInteraction","prototype-traveler")),"event accepts quest");
Check(!a.Accept(q,Predicate,new(2,"npcInteraction","prototype-traveler")),"no repeated accept");
Check(a.Deliver(q,"gel",4)==4,"partial delivery");
a=new ObjectiveProgress(q,(int)a.Stage,new Dictionary<string,int>(a.Counts));
Check(a.Counts["gel"]==4,"stable objective ID restoration");
Check(a.Deliver(q,"gel",999)==6 && a.Stage==QuestStage.Ready,"delivery cap");
Check(a.Deliver(q,"gel",1)==0,"ready locks objectives");
Check(a.Claim(q,Predicate) && !a.Claim(q,Predicate),"claim exactly once per session");
Check(new ObjectiveProgress(q,2).Stage==QuestStage.Claimed,"legacy 2 remains claimed");
Check(new ObjectiveProgress(q,3).Stage==QuestStage.Ready,"legacy 3 remains ready");
var b=new ObjectiveProgress(second);
Check(!b.Available(second,Predicate),"prerequisite locked");
completed=true;
Check(b.Available(second,Predicate) && !b.Accept(second,Predicate),"available is not active; live trigger still required");
hasSword=true;equipped=true;
Check(b.Accept(second,Predicate),"equipment conjunction permits accept");
Check(!b.Accept(second,Predicate),"satisfied predicate does not reaccept each tick");
Check(!b.Observe(second,new(2,"kill","Terraria/OtherSlime")),"wrong target ignored");
Check(b.Observe(second,new(3,"kill","Terraria/BlueSlime")),"post-accept kill counted");
hasSword=false;
Check(b.Stage==QuestStage.Ready && !b.Claim(second,Predicate),"ready stays ready when live completion fails");
hasSword=true;
Check(b.Claim(second,Predicate),"live completion reevaluated");
var eventQuest=q with { Trigger=new("kill","Terraria/BlueSlime",1,Array.Empty<Condition>()), Objectives=new[]{new Objective("kill","kill","Terraria/BlueSlime",2)} };
var e=new ObjectiveProgress(eventQuest);
Check(!e.Observe(eventQuest,new(1,"kill","Terraria/BlueSlime")),"historical/preaccept event ignored");
var accepting=new QuestEvent(2,"kill","Terraria/BlueSlime");
Check(e.Accept(eventQuest,Predicate,accepting),"kill trigger accepts");
Check(!e.Observe(eventQuest,accepting) && e.Counts["kill"]==0,"accepting event excluded from objectives");
Check(e.Observe(eventQuest,new(3,"kill","Terraria/BlueSlime")),"next event counted");
Check(!e.Observe(eventQuest,new(3,"kill","Terraria/BlueSlime")),"duplicate event sequence ignored");
Check(e.Observe(eventQuest,new(4,"kill","Terraria/BlueSlime",int.MaxValue)) && e.Counts["kill"]==2,"count overflow capped");
var noObjectives=q with { Trigger=new("always","",1,Array.Empty<Condition>()),Objectives=Array.Empty<Objective>() };
var instant=new ObjectiveProgress(noObjectives);
Check(instant.Accept(noObjectives,Predicate) && instant.Stage==QuestStage.Ready,"zero objectives immediately ready, not auto-claimed");
var mixed=new Condition("all","",1,new[]{new Condition("held","Terraria/WoodenSword",1,Array.Empty<Condition>()),new Condition("regionEntered","spawn",1,Array.Empty<Condition>())});
Check(!Conditions.Evaluate(mixed,Predicate) && Conditions.Evaluate(mixed,Predicate,new(10,"regionEntered","spawn")),"event/predicate all only at event dispatch");
var any=mixed with {Type="any"};
Check(Conditions.Evaluate(any,Predicate),"any live predicate true without event");
void Invalid(string name, Action<JsonObject> mutate, string field)
{
    var node=JsonNode.Parse(sources.Single(s=>s.Json.Contains("prototype-traveler.supplies.v1") && !s.Json.Contains("sample.after-supplies.v1")).Json)!.AsObject();
    mutate(node);
    try { QuestDefinitionLoader.Load(new[]{new DefinitionSource(name,node.ToJsonString())},refs); throw new Exception("accepted invalid config: "+name); }
    catch(DefinitionException ex) { Check(ex.Message.Contains(name+":$") && ex.Message.Contains(field),ex.Message); }
}
Invalid("unknown.json",n=>n["typo"]=true,"typo");
Invalid("scope.json",n=>n["scope"]="world","scope");
Invalid("missing.json",n=>n.Remove("name"),"name");
Invalid("number.json",n=>n["objectives"]![0]!["count"]="10","count");
Invalid("zero.json",n=>n["rewards"]![0]!["count"]=0,"count");
Invalid("reference.json",n=>n["objectives"]![0]!["target"]="Missing/Item","target");
Invalid("empty-all.json",n=>n["triggers"]!["condition"]=JsonNode.Parse("{\"type\":\"all\",\"conditions\":[]}"),"conditions");
Invalid("event-completion.json",n=>n["completion"]!["condition"]=JsonNode.Parse("{\"type\":\"regionEntered\",\"target\":\"spawn\"}"),"type");
Invalid("missing-quest.json",n=>n["prerequisites"]=new JsonArray("missing"),"missing quest");
Invalid("cycle.json",n=>n["prerequisites"]=new JsonArray(q.Id),"cycle");
Invalid("condition-cycle.json",n=>n["completion"]!["condition"]=JsonNode.Parse("{\"type\":\"questCompleted\",\"target\":\""+q.Id+"\"}"),"cycle");
Invalid("duplicate-objective.json",n=>n["objectives"]!.AsArray().Add(n["objectives"]![0]!.DeepClone()),"duplicate objective");
Invalid("empty-any.json",n=>n["completion"]!["condition"]=JsonNode.Parse("{\"type\":\"any\",\"conditions\":[]}"),"conditions");
try { QuestDefinitionLoader.Load(new[]{sources[0],sources[0] with {Path="duplicate.json"}},refs);throw new Exception("duplicate accepted"); }
catch(DefinitionException ex) { Check(ex.Message.Contains("duplicate ID"),"duplicate global ID"); }
try { QuestDefinitionLoader.Load(new[]{new DefinitionSource("duplicate-property.json","{\"id\":1,\"id\":2}")},refs);throw new Exception("duplicate property accepted"); }
catch(DefinitionException ex) { Check(ex.Message.Contains("$.id") && ex.Message.Contains("duplicate property"),"duplicate fields rejected"); }
try { QuestDefinitionLoader.Load(new[]{new DefinitionSource("syntax.json","{")},refs);throw new Exception("syntax accepted"); }
catch(DefinitionException ex) { Check(ex.Message.Contains("syntax.json:$") && ex.Message.Contains("line"),"syntax diagnostic path and line"); }
var legacyActive=new ObjectiveProgress(q,1,new Dictionary<string,int>{{"gel",4},{"removed-objective",999}});
Check(legacyActive.Counts.Count==1 && legacyActive.Counts["gel"]==4,"known objective keys only");
Check(new ObjectiveProgress(q,0,new Dictionary<string,int>{{"gel",9}}).Counts["gel"]==0,"unaccepted imported counters discarded");
Check(new ObjectiveProgress(q,1,new Dictionary<string,int>{{"gel",-3}}).Counts["gel"]==0,"negative imported counters clamped");
Check(new ObjectiveProgress(q,1,new Dictionary<string,int>{{"gel",int.MaxValue}}).Stage==QuestStage.Ready,"complete restored objectives become ready");
Invalid("duplicate-prerequisite.json",n=>n["prerequisites"]=new JsonArray("missing","missing"),"duplicate prerequisite");
Invalid("missing-region.json",n=>n["triggers"]!["condition"]=JsonNode.Parse("{\"type\":\"regionEntered\",\"target\":\"unknown-region\"}"),"target");
Invalid("missing-dialogue.json",n=>n["dialogues"]=new JsonArray("missing-dialogue"),"dialogues[0]");
Invalid("fraction.json",n=>n["objectives"]![0]!["count"]=1.5,"count");
Invalid("unsupported-objective.json",n=>n["objectives"]![0]!["type"]="inventory","type");
Check(Conditions.Evaluate(new("bossDefeated","eyeOfCthulhu",1,Array.Empty<Condition>()),(t,id,c)=>t=="bossDefeated"),"historical world predicate independent of kill event");
Check(!Conditions.Evaluate(new("kill","Terraria/BlueSlime",1,Array.Empty<Condition>()),(_,_,_)=>true),"predicate resolver cannot make absent event true");
Console.WriteLine($"PASS: {checks} data definition/state-machine assertions");
