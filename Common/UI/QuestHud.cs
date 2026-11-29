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
    public override void OnWorldUnload() { expanded.Clear(); scope=""; owner=null; offset=0;rows.Clear();PointerOverText=false; }
    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        int index=layers.FindIndex(l=>l.Name=="Vanilla: Mouse Text");
        if(index>=0)layers.Insert(index,new LegacyGameInterfaceLayer("madake1: Quest text",Draw,InterfaceScaleType.UI));
    }
    private sealed record Row(string Text,Color Color,string Toggle,Vector2 Position,Rectangle Bounds);
    private readonly List<Row> rows=new();
    private bool Visible => !Main.gameMenu && !Main.playerInventory && AdventureWorldSystem.IsAdventureWorld;
    internal static bool PointerOverText { get; private set; }
    private int capacity,total;
    public override void UpdateUI(GameTime gameTime)
    {
        bool clicked=Main.mouseLeft&&!wasDown;wasDown=Main.mouseLeft;
        int delta=Terraria.GameInput.PlayerInput.ScrollWheelValue-wheel;wheel=Terraria.GameInput.PlayerInput.ScrollWheelValue;
        BuildRows();PointerOverText=false;
        if(!Visible)return;
        // UpdateUI has physical mouse coordinates; transform once, using the same matrix as the UI layer.
        Vector2 mouse=Vector2.Transform(Main.MouseScreen,Matrix.Invert(Main.UIScaleMatrix));
        var hit=rows.FirstOrDefault(r=>r.Bounds.Contains(mouse.ToPoint()));
        if(hit==null)return;
        PointerOverText=true;Main.LocalPlayer.mouseInterface=true;
        if(delta!=0)offset=Math.Clamp(offset-Math.Sign(delta)*3,0,Math.Max(0,total-capacity));
        else if(clicked&&hit.Toggle=="@page")offset=offset+capacity>=total?0:offset+capacity;
        else if(clicked&&hit.Toggle!=null){if(!expanded.Add(hit.Toggle))expanded.Remove(hit.Toggle);}
        BuildRows();
    }
    private void BuildRows()
    {
        rows.Clear();var player=Main.LocalPlayer;
        string current=AdventureWorldSystem.ProgressScope;
        if(owner!=player||scope!=current){expanded.Clear();offset=0;owner=player;scope=current;}
        if(!Visible)return;
        var entries=player.GetModPlayer<QuestPlayer>().ReadCurrent;
        float width=Math.Min(340,Main.screenWidth/Main.UIScale*0.34f),y=Main.screenHeight/Main.UIScale*0.4f;
        float lineHeight=Math.Max(24,FontAssets.MouseText.Value.LineSpacing);
        int max=Math.Max(2,(int)((Main.screenHeight/Main.UIScale*0.9f-y)/lineHeight));
        var lines=new List<(string Text,Color Color,string Toggle)>();
        void Add(string value,Color color,string toggle)
        {
            string line="";
            foreach(char c in value)
            {
                if(c=='\n'||FontAssets.MouseText.Value.MeasureString(line+c).X>width){if(line!="")lines.Add((line,color,toggle));line="";if(c=='\n')continue;}
                line+=c;
            }
            if(line!="")lines.Add((line,color,toggle));
        }
        foreach(var q in AdventureCatalog.Quests.Values)
        {
            if(!entries.TryGetValue(q.Id,out var p)||p.Stage is not (QuestStage.Active or QuestStage.Ready))continue;
            Add((expanded.Contains(q.Id)?"− ":"+ ")+q.Name,Color.Gold,q.Id);
            if(!expanded.Contains(q.Id))continue;
            Add(q.Description,Color.White,null);
            if(q.Objectives.Count>0)Add(q.ObjectiveMode=="any"?"任一目标：":"全部目标：",Color.White,null);
            foreach(var o in q.Objectives)Add($"{ObjectiveText(o)}  {p.Counts.GetValueOrDefault(o.Id)}/{o.Count}",Color.White,null);
            Add((p.Stage==QuestStage.Ready?"待结算：":"结算：")+(q.CompletionText!=""?q.CompletionText:ConditionText(q.Completion)),p.Stage==QuestStage.Ready?Color.LightGreen:Color.White,null);
        }
        total=lines.Count;capacity=total>max?max-1:max;offset=Math.Clamp(offset,0,Math.Max(0,total-capacity));
        void Row(string text,Color color,string toggle)
        {
            var size=FontAssets.MouseText.Value.MeasureString(text);
            rows.Add(new(text,color,toggle,new Vector2(20,y),new Rectangle(20,(int)y,(int)Math.Ceiling(size.X),(int)Math.Ceiling(size.Y))));y+=lineHeight;
        }
        foreach(var line in lines.Skip(offset).Take(capacity))Row(line.Text,line.Color,line.Toggle);
        if(total>max)Row($"{offset+1}–{Math.Min(total,offset+capacity)}/{total}（滚轮 / 点击翻页）",Color.White,"@page");
    }
    private bool Draw()
    {
        if(!Visible)return true;
        // UI drawing temporarily transforms Main.mouseX/Y in the engine: use update-time hit testing only.
        foreach(var row in rows)Utils.DrawBorderString(Main.spriteBatch,row.Text,row.Position,row.Color);
        if(PointerOverText)
        {
            Main.LocalPlayer.mouseInterface=true;
            Main.instance.MouseText("点击任务标题展开 / 收起；滚轮滚动");
        }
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

public sealed class QuestHudInput : GlobalItem
{
    public override bool CanUseItem(Item item,Player player)
        => player.whoAmI!=Main.myPlayer || !QuestHud.PointerOverText;
}
