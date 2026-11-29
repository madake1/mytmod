using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using madake1.Common.Quests.Definitions;
using madake1.Common.Dialogue;
using madake1.Common.Shops;
using madake1.Common.Regions;
using madake1.Common.NpcBehavior;
using Terraria.ID;
using Terraria.ModLoader;

namespace madake1.Common.Data;

// Catalog publication is atomic; throwing fails mod load rather than running a partial configuration.
public sealed class AdventureCatalog : ModSystem
{
    internal static IReadOnlyDictionary<string,QuestDefinition> Quests { get; private set; } = new Dictionary<string,QuestDefinition>();
    internal static Dictionary<string,DialogueDefinition> Dialogues { get; private set; } = new();
    internal static Dictionary<string,CharacterDefinition> Characters { get; private set; } = new();
    internal static Dictionary<string,RegionDefinition> Regions { get; private set; } = new();
    internal static Dictionary<string,AnchorDefinition> Anchors { get; private set; } = new();
    internal static Dictionary<string,int> Items { get; private set; } = new();
    internal static Dictionary<string,int> Monsters { get; private set; } = new();
    internal static Dictionary<string,ShopDefinition> Shops { get; private set; } = new();
    internal static string Hash { get; private set; } = "";

    internal static int ResolveItem(string key)
    {
        if (key.StartsWith("Terraria/",StringComparison.Ordinal))
        {
            var field = typeof(ItemID).GetField(key[9..]);
            if (field != null && field.FieldType == typeof(short)) return (short)field.GetValue(null);
            if (field != null && field.FieldType == typeof(int)) return (int)field.GetValue(null);
        }
        else if (ModContent.TryFind<ModItem>(key,out var item)) return item.Type;
        throw new ArgumentException("Unknown item resource: "+key);
    }
    internal static int ResolveNpc(string key)
    {
        if (key.StartsWith("Terraria/",StringComparison.Ordinal))
        {
            var field = typeof(NPCID).GetField(key[9..]);
            if (field != null && field.FieldType == typeof(short)) return (short)field.GetValue(null);
            if (field != null && field.FieldType == typeof(int)) return (int)field.GetValue(null);
        }
        else if (ModContent.TryFind<ModNPC>(key,out var npc)) return npc.Type;
        throw new ArgumentException("Unknown NPC resource: "+key);
    }

    public override void PostSetupContent()
    {
        var files = Mod.GetFileNames().Where(p=>p.EndsWith(".json",StringComparison.Ordinal) &&
            new[]{"Data/Quests/","Data/Dialogue/","Data/NPCs/","Data/Regions/","Data/Shops/"}.Any(prefix=>p.StartsWith(prefix,StringComparison.Ordinal)))
            .OrderBy(p=>p,StringComparer.Ordinal).Select(p=>new DefinitionSource(p,Encoding.UTF8.GetString(Mod.GetFileBytes(p)))).ToArray();
        Load(files);
    }

    internal static void Load(IReadOnlyList<DefinitionSource> files)
    {
        var docs = new List<(DefinitionSource Source,JsonDocument Document)>();
        try
        {
            foreach (var file in files)
            {
                try { var document=JsonDocument.Parse(file.Json,new JsonDocumentOptions{MaxDepth=32}); QuestDefinitionLoader.RejectDuplicateProperties(document.RootElement,file.Path,"$"); docs.Add((file,document)); }
                catch(JsonException ex) { throw new DefinitionException(file.Path,ex.Path??"$",ex.Message); }
            }
            var empty = new HashSet<string>();
            var refs = new DefinitionReferences(empty,empty,empty,empty,empty);
            var shopIds=new HashSet<string>();var regionIds=new HashSet<string>();var anchorIds=new HashSet<string>();var characterIds=new HashSet<string>();var dialogueIds=new HashSet<string>();
            foreach(var (file,doc) in docs)
            {
                if(file.Path.StartsWith("Data/Quests/")) continue;
                var p=new QuestDefinitionLoader.Parser(file.Path,refs);
                string id=p.Text(p.Required(doc.RootElement,"id","$"),"$.id",true);
                var ids=file.Path.StartsWith("Data/Regions/") ? (doc.RootElement.TryGetProperty("kind",out var kind) && kind.GetString()=="anchor" ? anchorIds:regionIds)
                    :file.Path.StartsWith("Data/Shops/")?shopIds:file.Path.StartsWith("Data/NPCs/")?characterIds:dialogueIds;
                if(!ids.Add(id))throw new DefinitionException(file.Path,"$.id","duplicate ID: "+id);
            }
            var items=new Dictionary<string,int>();var monsters=new Dictionary<string,int>();
            void Scan(JsonElement value,string path,string file)
            {
                if(value.ValueKind==JsonValueKind.Object)
                {
                    foreach(var property in value.EnumerateObject())
                    {
                        if(property.Name is "target" or "item" or "npc" && property.Value.ValueKind==JsonValueKind.String)
                        {
                            string key=property.Value.GetString();
                            // Resource IDs use Mod/Name; stable character/region/dialogue IDs never use '/'.
                            if(key.Contains('/'))
                            {
                                bool npc=property.Name=="npc" || (value.TryGetProperty("type",out var type)&&type.GetString()=="kill");
                                try { if(npc)monsters[key]=ResolveNpc(key);else items[key]=ResolveItem(key); }
                                catch(ArgumentException ex){throw new DefinitionException(file,path+"."+property.Name,ex.Message);}
                            }
                        }
                        Scan(property.Value,path+"."+property.Name,file);
                    }
                }
                else if(value.ValueKind==JsonValueKind.Array){int i=0;foreach(var c in value.EnumerateArray())Scan(c,path+$"[{i++}]",file);}
            }
            foreach(var (file,doc) in docs)Scan(doc.RootElement,"$",file.Path);
            refs=new(items.Keys.ToHashSet(),characterIds,monsters.Keys.ToHashSet(),regionIds,dialogueIds);
            var regions=new Dictionary<string,RegionDefinition>();var anchors=new Dictionary<string,AnchorDefinition>();
            var characters=new Dictionary<string,CharacterDefinition>();var dialogues=new Dictionary<string,DialogueDefinition>();
            foreach(var (file,doc) in docs.Where(d=>d.Source.Path.StartsWith("Data/Regions/")))
            {
                var p=new QuestDefinitionLoader.Parser(file.Path,refs);var v=doc.RootElement;
                string T(string key)=>p.Text(p.Required(v,key,"$"),"$."+key);
                int N(string key){var field=p.Required(v,key,"$");if(!field.TryGetInt32(out int n)||n<0||n>20000)throw new DefinitionException(file.Path,"$."+key,"expected integer 0..20000");return n;}
                if(T("units")!="tiles")throw new DefinitionException(file.Path,"$.units","only tiles supported");
                if(T("kind")=="anchor") {p.Shape(v,"$","$schema","id","kind","map","units","x","y");anchors.Add(T("id"),new(T("id"),T("map"),N("x"),N("y")));}
                else if(T("kind")=="region") {p.Shape(v,"$","$schema","id","kind","map","units","x","y","width","height");int w=N("width"),h=N("height");if(w==0||h==0)throw new DefinitionException(file.Path,"$.width/height","nonempty region required");regions.Add(T("id"),new(T("id"),T("map"),N("x"),N("y"),w,h));}
                else throw new DefinitionException(file.Path,"$.kind","expected anchor or region");
            }
            foreach(var (file,doc) in docs.Where(d=>d.Source.Path.StartsWith("Data/NPCs/")))
            {
                var p=new QuestDefinitionLoader.Parser(file.Path,refs);var v=doc.RootElement;
                p.Shape(v,"$","$schema","id","npc","anchor","dialogue","name");
                string T(string key)=>p.Text(p.Required(v,key,"$"),"$."+key);
                if(!anchors.ContainsKey(T("anchor")))throw new DefinitionException(file.Path,"$.anchor","missing anchor");
                if(!dialogueIds.Contains(T("dialogue")))throw new DefinitionException(file.Path,"$.dialogue","missing dialogue");
                if(characters.Values.Any(c=>c.Npc==T("npc")))throw new DefinitionException(file.Path,"$.npc","one registered character per NPC type");
                characters.Add(T("id"),new(T("id"),T("npc"),T("anchor"),T("dialogue"),T("name")));
            }
            foreach(var c in characters.Values)
                if(!ModContent.TryFind<ModNPC>(c.Npc,out var registered)||registered is not ConfiguredCharacterNpc)throw new DefinitionException("Data/NPCs/"+c.Id,"$.npc","character must use a ConfiguredCharacterNpc appearance adapter");
            var quests=QuestDefinitionLoader.Load(files.Where(f=>f.Path.StartsWith("Data/Quests/")),refs);
            var shops=ShopDefinition.Load(docs.Where(d=>d.Source.Path.StartsWith("Data/Shops/")).Select(d=>d.Source),refs);
            foreach(var (file,doc) in docs.Where(d=>d.Source.Path.StartsWith("Data/Dialogue/")))
            {
                var p=new QuestDefinitionLoader.Parser(file.Path,refs);var v=doc.RootElement;
                p.Shape(v,"$","$schema","id","character","start","nodes","routes");
                string T(string key)=>p.Text(p.Required(v,key,"$"),"$."+key);
                if(!characters.ContainsKey(T("character")))throw new DefinitionException(file.Path,"$.character","missing character");
                var nodes=new Dictionary<string,DialogueNode>();
                foreach(var node in p.Array(p.Required(v,"nodes","$"),"$.nodes",(n,path)=>
                {
                    p.Shape(n,path,"id","text","condition","options");
                    string id=p.Text(p.Required(n,"id",path),path+".id",true);
                    var options=p.Array(p.Required(n,"options",path),path+".options",(o,op)=>
                    {
                        p.Shape(o,op,"id","text","condition","next","action","complete");
                        string next=o.TryGetProperty("next",out var nn)?p.Text(nn,op+".next",true):"";
                        DialogueAction action=null;
                        if(o.TryGetProperty("action",out var a))
                        {
                            p.Shape(a,op+".action","type","quest","objective","shop");
                            string type=p.Text(p.Required(a,"type",op+".action"),op+".action.type");
                            if(type is not ("accept" or "deliver" or "claim" or "openShop"))throw new DefinitionException(file.Path,op+".action.type","action not whitelisted");
                            if(type=="openShop")
                            {
                                if(a.TryGetProperty("quest",out _)||a.TryGetProperty("objective",out _))throw new DefinitionException(file.Path,op+".action","shop action accepts only shop");
                                string shop=p.Text(p.Required(a,"shop",op+".action"),op+".action.shop",true);
                                if(!shops.ContainsKey(shop))throw new DefinitionException(file.Path,op+".action.shop","missing shop");
                                action=new(type,"","",shop);
                            }
                            else
                            {
                            if(a.TryGetProperty("shop",out _))throw new DefinitionException(file.Path,op+".action.shop","only openShop accepts shop");
                            string quest=p.Text(p.Required(a,"quest",op+".action"),op+".action.quest",true);
                            if(!quests.ContainsKey(quest))throw new DefinitionException(file.Path,op+".action.quest","missing quest");
                            string objective=a.TryGetProperty("objective",out var ob)?p.Text(ob,op+".action.objective",true):"";
                            if(type=="deliver" && !quests[quest].Objectives.Any(x=>x.Id==objective&&x.Type=="delivery"))throw new DefinitionException(file.Path,op+".action.objective","missing delivery objective");
                            if(type!="deliver"&&objective!="")throw new DefinitionException(file.Path,op+".action.objective","only deliver accepts objective");
                            action=new(type,quest,objective);
                            }
                        }
                        return new DialogueOption(p.Text(p.Required(o,"id",op),op+".id",true),p.Text(p.Required(o,"text",op),op+".text"),p.Condition(p.Required(o,"condition",op),op+".condition",false),next,action,o.TryGetProperty("complete",out _)?p.Boolean(o,"complete",op):false);
                    });
                    if(options.Count>2||options.Select(o=>o.Id).Distinct().Count()!=options.Count)throw new DefinitionException(file.Path,path+".options","at most two unique options per node (vanilla chat UI)");
                    return new DialogueNode(id,p.Text(p.Required(n,"text",path),path+".text"),p.Condition(p.Required(n,"condition",path),path+".condition",false),options);
                })) if(!nodes.TryAdd(node.Id,node))throw new DefinitionException(file.Path,"$.nodes","duplicate node ID");
                if(!nodes.ContainsKey(T("start")))throw new DefinitionException(file.Path,"$.start","missing node");
                var routes=new Dictionary<string,IReadOnlyList<string>>();
                if(v.TryGetProperty("routes",out var routeObject))
                {
                    if(routeObject.ValueKind!=JsonValueKind.Object)throw new DefinitionException(file.Path,"$.routes","expected object");
                    foreach(var route in routeObject.EnumerateObject())
                    {
                        p.Text(JsonSerializer.SerializeToElement(route.Name),"$.routes."+route.Name,true);
                        var targets=p.Array(route.Value,"$.routes."+route.Name,(r,rp)=>p.Text(r,rp,true));
                        if(nodes.ContainsKey(route.Name)||targets.Count==0||targets.Any(id=>!nodes.ContainsKey(id)))throw new DefinitionException(file.Path,"$.routes."+route.Name,"route must have nonempty existing node targets and a unique ID");
                        routes.Add(route.Name,targets);
                    }
                }
                foreach(var n in nodes.Values)foreach(var o in n.Options)if(o.Next!=""&&!nodes.ContainsKey(o.Next)&&!routes.ContainsKey(o.Next))throw new DefinitionException(file.Path,"$.nodes."+n.Id+".options."+o.Id+".next","missing node");
                // Node transitions only run on a new user click; no recursive execution, cycles are harmless navigation.
                dialogues.Add(T("id"),new(T("id"),T("character"),T("start"),nodes,routes));
            }
            void ValidateDialogueCondition(Condition condition,string file,string field)
            {
                if(condition.Type is "questCompleted" or "questStage" && !quests.ContainsKey(condition.Target))throw new DefinitionException(file,field+".target","missing quest");
                for(int i=0;i<condition.Children.Count;i++)ValidateDialogueCondition(condition.Children[i],file,field+$".conditions[{i}]");
            }
            if(quests.Values.Sum(q=>q.Objectives.Count)>256)throw new DefinitionException("Data/Quests","$.objectives","at most 256 total objectives supported by bounded state packets");
            if(quests.Count>256)throw new DefinitionException("Data/Quests","$","at most 256 quest definitions supported by protocol");
            foreach(var q in quests.Values)
                foreach(var reward in q.Rewards)
                    if(reward.Count > Terraria.ID.ContentSamples.ItemsByType[items[reward.Item]].maxStack)
                        throw new DefinitionException("Data/Quests/"+q.Id,"$.rewards","reward count exceeds item maxStack; split into several entries");
            foreach(var dialogue in dialogues.Values)foreach(var node in dialogue.Nodes.Values)
            {
                ValidateDialogueCondition(node.Condition,"Data/Dialogue/"+dialogue.Id,"$.nodes."+node.Id+".condition");
                foreach(var option in node.Options)ValidateDialogueCondition(option.Condition,"Data/Dialogue/"+dialogue.Id,"$.nodes."+node.Id+".options."+option.Id+".condition");
            }
            foreach(var c in characters.Values)if(dialogues[c.Dialogue].Character!=c.Id)throw new DefinitionException("Data/NPCs/"+c.Id,"$.dialogue","dialogue belongs to another character");
            foreach(var (file,doc) in docs.Where(d=>d.Source.Path.StartsWith("Data/Shops/")))ValidateDialogueCondition(shops[doc.RootElement.GetProperty("id").GetString()].Unlock,file.Path,"$.unlock");
            Quests=quests;Shops=shops;Dialogues=dialogues;Characters=characters;Regions=regions;Anchors=anchors;Items=items;Monsters=monsters;
            Hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",files.OrderBy(f=>f.Path).Select(f=>f.Path+"\n"+f.Json)))));
        }
        finally {foreach(var d in docs)d.Document.Dispose();}
    }
    public override void Unload(){Quests=new Dictionary<string,QuestDefinition>();Shops.Clear();Dialogues.Clear();Characters.Clear();Regions.Clear();Anchors.Clear();Items.Clear();Monsters.Clear();Hash="";}
}
