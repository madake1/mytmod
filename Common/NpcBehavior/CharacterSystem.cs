using System.Linq;
using madake1.Common.Data;
using madake1.Common.WorldRules;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
namespace madake1.Common.NpcBehavior;
public sealed class CharacterSystem : ModSystem
{
    internal static CharacterDefinition Character(NPC npc)=>AdventureCatalog.Characters.Values.FirstOrDefault(c=>AdventureCatalog.Monsters[c.Npc]==npc.type);
    internal static bool CanInteract(Player player,int index,out CharacterDefinition character)
    {
        character=null;
        if(!AdventureWorldSystem.IsAdventureWorld||!player.active||player.dead||index<0||index>=Main.maxNPCs)return false;
        var npc=Main.npc[index];if(!npc.active||Vector2.DistanceSquared(player.Center,npc.Center)>160*160)return false;
        character=Character(npc);return character!=null;
    }
    public override void PostUpdateWorld()
    {
        if(Main.netMode==NetmodeID.MultiplayerClient||!AdventureWorldSystem.IsAdventureWorld||Main.GameUpdateCount%60!=0)return;
        Maintain();
    }
    internal static void Maintain()
    {
        foreach(var c in AdventureCatalog.Characters.Values)
        {
            var anchor=AdventureCatalog.Anchors[c.Anchor];
            if(anchor.Map!=AdventureWorldSystem.MapId||!WorldGen.InWorld(anchor.X,anchor.Y,10))continue;
            int type=AdventureCatalog.Monsters[c.Npc];NPC selected=null;
            foreach(var npc in Main.npc.Where(n=>n.active&&n.type==type))
            {
                if(selected==null)selected=npc;
                else{npc.active=false;if(Main.netMode==NetmodeID.Server)NetMessage.SendData(MessageID.SyncNPC,-1,-1,null,npc.whoAmI);}
            }
            {
                // Anchor is a preferred bottom-center; search nearby floor without moving with players.
                int floor=-1;
                for(int y=anchor.Y-10;y<=anchor.Y+30;y++)
                    if(WorldGen.InWorld(anchor.X,y,10)&&WorldGen.SolidTile(anchor.X,y)
                        &&!Collision.SolidCollision(new Vector2(anchor.X*16-9,y*16-40),18,40)){floor=y;break;}
                if(floor<0)continue;
                anchor=anchor with { Y=floor };
            }
            if(selected==null)
            {
                int index=NPC.NewNPC(new EntitySource_Misc("ConfiguredCharacter"),anchor.X*16,anchor.Y*16,type);
                if(index>=Main.maxNPCs)continue;
                selected=Main.npc[index];
            }
            var position=new Vector2(anchor.X*16-selected.width/2,anchor.Y*16-selected.height);
            if(Collision.SolidCollision(position,selected.width,selected.height))continue;
            selected.GivenName=c.Name;
            if(Vector2.DistanceSquared(selected.position,position)>16*16){selected.position=position;selected.velocity=Vector2.Zero;selected.netUpdate=true;}
        }
    }
}
