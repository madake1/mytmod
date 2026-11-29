using System.Text.Json.Nodes;
using madake1.Common.Quests.Definitions;
int checks=0;
void Check(bool value,string label){if(!value)throw new Exception(label);checks++;}
var refs=new DefinitionReferences(new HashSet<string>{"Terraria/Wood","Terraria/Gel","Terraria/LesserHealingPotion","Terraria/Torch","Terraria/WoodenSword","Terraria/WoodHelmet","Terraria/WoodBreastplate","Terraria/WoodGreaves","madake1/YuanShi"},new HashSet<string>{"prototype-traveler","test-quartermaster"},new HashSet<string>{"Terraria/BlueSlime"},new HashSet<string>{"quartermaster-area"},new HashSet<string>{"traveler-chat","quartermaster-chat"});
var sources=Directory.GetFiles(Path.Combine(args[0],"Data/Quests"),"*.json",SearchOption.AllDirectories).Select(p=>new DefinitionSource(p,File.ReadAllText(p))).ToArray();
var catalog=QuestDefinitionLoader.Load(sources,refs);
var q=catalog["prototype-traveler.supplies.v1"];
var equipment=catalog["sample.after-supplies.v1"];
Check(catalog.Count==6,"six playable definitions");
bool equipped=false,completed=false;
bool Predicate(string type,string target,int n)=>type switch{"questCompleted"=>completed,"held" or "equipped"=>equipped,_=>false};
var progress=new ObjectiveProgress(q);
Check(!progress.Accept(q,Predicate),"NPC trigger needs event");
var ev=new QuestEvent(1,"npcInteraction","prototype-traveler");
Check(progress.Accept(q,Predicate,ev),"accept event");
Check(!progress.Observe(q,ev),"accept event excluded");
Check(progress.Deliver(q,"gel",4)==4,"partial delivery");
progress=new(q,(int)progress.Stage,new Dictionary<string,int>(progress.Counts));
Check(progress.Counts["gel"]==4,"partial roundtrip");
Check(progress.Deliver(q,"gel",100)==6&&progress.Stage==QuestStage.Ready,"cap delivery");
Check(!progress.Claim(q,Predicate),"completion NPC not always");
Check(!progress.Claim(q,Predicate,new(2,"npcInteraction","test-quartermaster")),"wrong NPC");
Check(progress.Claim(q,Predicate,new(3,"npcInteraction","prototype-traveler")),"correct NPC claim");
Check(!progress.Claim(q,Predicate,new(4,"npcInteraction","prototype-traveler")),"duplicate claim");
var b=new ObjectiveProgress(equipment);
Check(!b.Available(equipment,Predicate),"locked prerequisite");
completed=true;Check(b.Available(equipment,Predicate),"available predicate");
Check(!b.Accept(equipment,Predicate),"gear predicate false");
equipped=true;Check(b.Accept(equipment,Predicate),"gear auto trigger");
Check(b.Observe(equipment,new(5,"dialogueCompleted","traveler-chat")),"any dialogue branch");
Check(b.Stage==QuestStage.Ready&&b.Counts["slime"]==0,"any does not fabricate kill count");
b=new(equipment,(int)b.Stage,new Dictionary<string,int>(b.Counts));
Check(b.Stage==QuestStage.Ready&&b.Counts["slime"]==0&&b.Counts["conversation"]==1,"ready any roundtrip");
equipped=false;Check(!b.Claim(equipment,Predicate,new(6,"npcInteraction","test-quartermaster"))&&b.Stage==QuestStage.Ready,"ready locks but live completion rechecks");
equipped=true;Check(b.Claim(equipment,Predicate,new(7,"npcInteraction","test-quartermaster")),"claim any");
b=new(equipment,(int)b.Stage,new Dictionary<string,int>(b.Counts));Check(b.Counts["slime"]==0&&b.Stage==QuestStage.Claimed,"claimed any roundtrip");
var empty=catalog["sample.region-tour.v1"];var instant=new ObjectiveProgress(empty);
Check(instant.Accept(empty,Predicate,new(8,"regionEntered","quartermaster-area"))&&instant.Stage==QuestStage.Ready,"empty objectives ready not claimed");
Check(!instant.Claim(empty,Predicate,new(8,"regionEntered","quartermaster-area")),"accept event cannot satisfy NPC completion");
var all=equipment with{ObjectiveMode="all"};var counter=new ObjectiveProgress(all,1);
Check(counter.Observe(all,new(9,"kill","Terraria/BlueSlime")),"post accept kill");
Check(!counter.Observe(all,new(9,"kill","Terraria/BlueSlime")),"duplicate event sequence");
Check(counter.Stage==QuestStage.Active,"all needs both");
Check(counter.Observe(all,new(10,"dialogueCompleted","traveler-chat"))&&counter.Stage==QuestStage.Ready,"all complete");
for(int i=0;i<10;i++)for(int amount=0;amount<25;amount++)
{
 var p=new ObjectiveProgress(q,1,new Dictionary<string,int>{{"gel",i}});int taken=p.Deliver(q,"gel",amount);
 Check(taken==Math.Min(10-i,amount)&&p.Counts["gel"]==i+taken,"delivery conservation");
}
void Invalid(string name,Action<JsonObject> mutate,string field)
{
 var node=JsonNode.Parse(sources.Single(s=>s.Path.EndsWith("traveler-supplies.json")).Json)!.AsObject();mutate(node);
 try{QuestDefinitionLoader.Load(new[]{new DefinitionSource(name,node.ToJsonString())},refs);throw new Exception("invalid accepted: "+name);}
 catch(DefinitionException ex){Check(ex.Message.Contains(name+":$")&&ex.Message.Contains(field),ex.Message);}
}
Invalid("unknown",n=>n["extra"]=true,"extra");
Invalid("scope",n=>n["scope"]="world","scope");
Invalid("empty",n=>n["prerequisites"]=JsonNode.Parse("{\"type\":\"any\",\"conditions\":[]}"),"conditions");
Invalid("cycle",n=>n["prerequisites"]=JsonNode.Parse("{\"type\":\"questCompleted\",\"target\":\""+q.Id+"\"}"),"cycle");
Invalid("mixed-events",n=>n["completion"]!["condition"]=JsonNode.Parse("{\"type\":\"all\",\"conditions\":[{\"type\":\"npcInteraction\",\"target\":\"prototype-traveler\"},{\"type\":\"regionEntered\",\"target\":\"quartermaster-area\"}]}"),"same dispatch");
Invalid("missing-delivery",n=>n["objectives"]![0]!.AsObject().Remove("delivery"),"delivery");
Invalid("monster-not-character",n=>n["triggers"]!["condition"]!["target"]="Terraria/BlueSlime","target");
Invalid("bad-item",n=>n["objectives"]![0]!["target"]="Terraria/Missing","target");
Invalid("zero",n=>n["objectives"]![0]!["count"]=0,"count");
Invalid("fraction",n=>n["rewards"]![0]!["count"]=1.1,"count");
Invalid("duplicate-goal",n=>n["objectives"]!.AsArray().Add(n["objectives"]![0]!.DeepClone()),"duplicate objective");
Invalid("missing-dialogue",n=>n["dialogues"]=new JsonArray("missing"),"dialogues");
var pred=JsonNode.Parse(sources.Single(s=>s.Path.EndsWith("traveler-supplies.json")).Json)!.AsObject();
pred["prerequisites"]=JsonNode.Parse("{\"type\":\"any\",\"conditions\":[{\"type\":\"bossDefeated\",\"target\":\"eyeOfCthulhu\"},{\"type\":\"always\"}]}");
Check(QuestDefinitionLoader.Load(new[]{new DefinitionSource("boss",pred.ToJsonString())},refs).Count==1,"generic any prerequisite tree");
var custom=JsonNode.Parse(sources.Single(s=>s.Path.EndsWith("traveler-supplies.json")).Json)!.AsObject();
custom["objectives"]![0]!["text"]="自定义目标";custom["completion"]!["text"]="自定义结算";
var customQuest=QuestDefinitionLoader.Load(new[]{new DefinitionSource("custom",custom.ToJsonString())},refs).Values.Single();
Check(customQuest.Objectives[0].Text=="自定义目标"&&customQuest.CompletionText=="自定义结算","optional display text parsed");
Invalid("blank-objective-text",n=>n["objectives"]![0]!["text"]=" ","text");
Invalid("blank-completion-text",n=>n["completion"]!["text"]=" ","text");
Check(!q.AutoAccept,"traveler requires explicit consent");
Check(catalog["sample.traveler-patrol.v1"].Prerequisites.Type=="always"&&catalog["sample.traveler-followup.v1"].Prerequisites.Target==q.Id,"independent task and followup chain");
Console.WriteLine($"PASS: {checks} generic definition and state assertions");
