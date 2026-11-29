using Condition = madake1.Common.Quests.Definitions.Condition;
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using Terraria.UI;
using madake1.Common.Data;
using madake1.Common.Quests;
using madake1.Common.Quests.Definitions;
using madake1.Common.WorldRules;

namespace madake1.Common.UI;

// Presentation only. No packets, save fields, Progress() calls or task mutations.
public sealed class QuestHud : ModSystem
{
    private readonly HashSet<string> expanded = new();
    private string scope = "";
    private Player owner;
    private int offset, wheel;
    private bool wasDown;
    public override void OnWorldUnload() { expanded.Clear(); scope=""; owner=null; offset=0; }
    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        int index=layers.FindIndex(l=>l.Name=="Vanilla: Mouse Text");
        if(index>=0)layers.Insert(index,new LegacyGameInterfaceLayer("madake1: Quest text",Draw,InterfaceScaleType.UI));
    }
    private bool Draw()
    {
        var player=Main.LocalPlayer;
        string current=AdventureWorldSystem.ProgressScope;
        if(owner!=player||scope!=current) { expanded.Clear();offset=0;owner=player;scope=current; }
        bool down=Main.mouseLeft, clicked=down&&!wasDown;wasDown=down;
        int delta=Terraria.GameInput.PlayerInput.ScrollWheelValue-wheel;wheel=Terraria.GameInput.PlayerInput.ScrollWheelValue;
        if(!AdventureWorldSystem.IsAdventureWorld||Main.playerInventory||Main.gameMenu)return true;
        var entries=player.GetModPlayer<QuestPlayer>().ReadCurrent;
        float scale=Main.UIScale;
        float width=Math.Min(340,Main.screenWidth/scale*0.34f), y=Main.screenHeight/scale*0.4f;
        int max=Math.Max(2,(int)((Main.screenHeight/scale*0.9f-y)/24));
        var lines=new List<(string Text,Color Color,string Toggle)>();
        foreach(var q in AdventureCatalog.Quests.Values)
        {
            if(!entries.TryGetValue(q.Id,out var p)||p.Stage is not (QuestStage.Active or QuestStage.Ready))continue;
            Add((expanded.Contains(q.Id)?"− ":"+ ")+q.Name,Color.Gold,q.Id);
            if(!expanded.Contains(q.Id))continue;
            Add(q.Description,Color.White,null);
            Add(q.ObjectiveMode=="any"?"任一目标：":"全部目标：",Color.White,null);
            foreach(var o in q.Objectives)Add($"{ObjectiveText(o)}  {p.Counts.GetValueOrDefault(o.Id)}/{o.Count}",Color.White,null);
            Add((p.Stage==QuestStage.Ready?"待结算：":"结算：")+(q.CompletionText!=""?q.CompletionText:ConditionText(q.Completion)),p.Stage==QuestStage.Ready?Color.LightGreen:Color.White,null);
        }
        void Add(string value,Color color,string toggle)
        {
            string line="";
            foreach(char c in value)
            {
                if(c=='\n'||FontAssets.MouseText.Value.MeasureString(line+c).X>width) { lines.Add((line,color,toggle));line="";if(c=='\n')continue; }
                line+=c;
            }
            if(line!="")lines.Add((line,color,toggle));
        }
        if(lines.Count==0)return true;
        int capacity=lines.Count>max?max-1:max;
        offset=Math.Clamp(offset,0,Math.Max(0,lines.Count-capacity));
        float mx=Main.mouseX/scale,my=Main.mouseY/scale;
        int scroll=0;
        for(int i=offset;i<Math.Min(lines.Count,offset+capacity);i++)
        {
            var line=lines[i];float textWidth=FontAssets.MouseText.Value.MeasureString(line.Text).X;
            bool hover=mx>=20&&mx<=20+textWidth&&my>=y&&my<y+24;
            if(hover) { player.mouseInterface=true;if(delta!=0)scroll=-Math.Sign(delta)*3;if(clicked&&line.Toggle!=null){if(!expanded.Add(line.Toggle))expanded.Remove(line.Toggle);} }
            Utils.DrawBorderString(Main.spriteBatch,line.Text,new Vector2(20,y),line.Color);y+=24;
        }
        if(lines.Count>max)
        {
            string hint=$"↑↓ {offset+1}–{Math.Min(lines.Count,offset+capacity)}/{lines.Count}（滚轮 / 点击）";
            float w=FontAssets.MouseText.Value.MeasureString(hint).X;
            if(mx>=20&&mx<=20+w&&my>=y&&my<y+24) {player.mouseInterface=true;if(delta!=0)scroll=-Math.Sign(delta)*3;else if(clicked)scroll=offset+capacity>=lines.Count?-offset:capacity;}
            Utils.DrawBorderString(Main.spriteBatch,hint,new Vector2(20,y),Color.White);
        }
        offset=Math.Clamp(offset+scroll,0,Math.Max(0,lines.Count-capacity));
        return true;
    }
    internal static string ObjectiveText(Objective o) => o.Text!=""?o.Text:o.Type switch
    {
        "delivery"=>"交付 "+ItemName(o.Target), "kill"=>"击败 "+Lang.GetNPCNameValue(AdventureCatalog.Monsters[o.Target]),
        "npcInteraction"=>"交谈 "+CharacterName(o.Target),"regionEntered"=>"进入 "+RegionName(o.Target),
        "dialogueCompleted"=>"完成对话："+CharacterName(AdventureCatalog.Dialogues[o.Target].Character),_=>o.Type
    };
    private static string ItemName(string id)=>Lang.GetItemNameValue(AdventureCatalog.Items[id]);
    private static string CharacterName(string id)=>AdventureCatalog.Characters.TryGetValue(id,out var c)?c.Name:id;
    private static string RegionName(string id) {var r=AdventureCatalog.Regions[id];return $"{id}（{r.X}, {r.Y}）";}
    internal static string ConditionText(Condition c)=>c.Type switch
    {
        "all"=>"（"+string.Join(" 且 ",c.Children.Select(ConditionText))+"）",
        "any"=>"（"+string.Join(" 或 ",c.Children.Select(ConditionText))+"）",
        "always"=>"确认领取", "npcInteraction"=>"与 "+CharacterName(c.Target)+" 交谈",
        "region" or "regionEntered"=>"前往 "+RegionName(c.Target),
        "inventory"=>"持有 "+ItemName(c.Target)+" ×"+c.Count,"held"=>"手持 "+ItemName(c.Target)+" ×"+c.Count,
        "equipped"=>"装备 "+ItemName(c.Target)+" ×"+c.Count,
        "questCompleted"=>"完成 "+AdventureCatalog.Quests[c.Target].Name,
        "questStage"=>AdventureCatalog.Quests[c.Target].Name+" 阶段 "+c.Count,
        "bossDefeated"=>"世界已击败克苏鲁之眼","kill"=>"击败 "+Lang.GetNPCNameValue(AdventureCatalog.Monsters[c.Target])+" ×"+c.Count,
        "dialogueCompleted"=>"完成 "+CharacterName(AdventureCatalog.Dialogues[c.Target].Character)+" 的对话",_=>c.Type
    };
}
