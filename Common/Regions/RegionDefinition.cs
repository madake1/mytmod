using Microsoft.Xna.Framework;
using Terraria;
using madake1.Common.WorldRules;
namespace madake1.Common.Regions;
// Tile rectangles are half-open; anchors are NPC bottom-center positions in tiles.
internal sealed record RegionDefinition(string Id, string Map, int X, int Y, int Width, int Height)
{
    internal bool Contains(Vector2 position) => AdventureWorldSystem.MapId == Map
        && position.X >= X*16 && position.X < (X+Width)*16 && position.Y >= Y*16 && position.Y < (Y+Height)*16;
    internal bool InWorld => X >= 0 && Y >= 0 && X+Width < Main.maxTilesX && Y+Height < Main.maxTilesY;
}
internal sealed record AnchorDefinition(string Id, string Map, int X, int Y);
