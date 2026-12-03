using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>
/// Walls as a box (Reinder, 2026-12-03: "drag from bottom left to top right like the fence and get all wall lines at once,
/// then straight away the right door"). A wall drag whose short side is at least <see cref="BoxFrom"/> metres builds
/// the four sides of the rectangle; sides that already stand (another wall, the facade) are left as they are, so against
/// a corridor wall you get three new lines. <see cref="SuggestDoor"/> then picks the spot for its door.
/// </summary>
public partial class GameState
{
    /// <summary>A wall drag this many metres wide both ways becomes a box; narrower stays a straight wall (a wobble while
    /// drawing a line must not turn it into a box).</summary>
    public const int BoxFrom = 2;

    /// <summary>The cell rectangle of a box dragged between grid corners a and b, or null when the drag is a straight wall.</summary>
    public static (int x, int z, int w, int d)? WallBox(int ax, int az, int bx, int bz)
    {
        int w = Math.Abs(bx - ax), d = Math.Abs(bz - az);
        if (Math.Min(w, d) < BoxFrom) return null;
        return (Math.Min(ax, bx), Math.Min(az, bz), w, d);
    }

    /// <summary>The edges a wall drag covers: the sides of a box, or a straight line along the longer direction.</summary>
    public static List<(int x, int z, int dir)> WallDragEdges(int ax, int az, int bx, int bz) =>
        WallBox(ax, az, bx, bz) is { } r ? Perimeter(r.x, r.z, r.w, r.d).ToList() : WallLine(ax, az, bx, bz);

    /// <summary>The door a new box of walls opens with: inner doors carry racks in a datacenter or warehouse (double),
    /// a single door in an office.</summary>
    public DoorType BoxDoorType(int x, int z) =>
        BuildingAt(x, z)?.Kind is BuildingKind.Datacenter or BuildingKind.Warehouse ? DoorType.Double : DoorType.Single;

    /// <summary>How good a cell just outside a new box is to open its door onto: a corridor or the lobby best, then open
    /// floor, then any other room; nothing outside the building or onto equipment.</summary>
    double OutsideScore(int x, int z, int floor)
    {
        var b = BuildingAt(x, z);
        if (b == null || !b.HasFloor(floor)) return 0;
        if (ObjectAt(x, z, floor) is { } o && (o.Def.Blocks || Catalog.IsShaft(o.Kind))) return 0;
        return RoomAt(x, z, floor)?.Type switch
        {
            null => 1,
            RoomType.Corridor or RoomType.Reception => 3,
            _ => 0.3,
        };
    }

    /// <summary>
    /// The best spot for the door of a walled box: on one of its walls (never the facade), opening onto a corridor or the
    /// lobby first, else the open floor or a space that already has a way in, then any room; never onto a blocked cell; on a side in the middle. Null when no side can take one (or the box already has a door).
    /// </summary>
    public Door SuggestDoor(int floor, int x0, int z0, int w, int d, DoorType type)
    {
        var walls = WallEdges(floor, false);
        var doorEdges = Doors.Where(o => o.Floor == floor).SelectMany(o => o.Edges()).ToHashSet();
        var box = Perimeter(x0, z0, w, d).ToHashSet();
        if (box.Any(doorEdges.Contains)) return null;
        var spaces = Spaces(floor, false);
        var dw = Catalog.Doors[type].Width;
        Door best = null; var bestScore = 0.0;
        // sides: 0 = +z, 1 = -z, 2 = +x, 3 = -x (as SideDoor)
        var room = new Room { X = x0, Z = z0, W = w, D = d, Floor = floor };
        for (var side = 0; side < 4; side++)
        {
            var len = SideLength(room, side);
            for (var p = 0; p + dw <= len; p++)
            {
                var (door, inside, outside) = SideDoor(room, side, p, type);
                if (!door.Edges().All(e => walls.Contains(e) && !doorEdges.Contains(e) && !IsOuterEdge(e))) continue;
                var score = 0.0; var ok = true;
                for (var k = 0; k < dw; k++)
                {
                    var o = side < 2 ? (outside.x + k, outside.z) : (outside.x, outside.z + k);
                    var i = side < 2 ? (inside.x + k, inside.z) : (inside.x, inside.z + k);
                    var s = OutsideScore(o.Item1, o.Item2, floor);
                    if (s <= 0 || (ObjectAt(i.Item1, i.Item2, floor) is { } io && io.Def.Blocks)) { ok = false; break; }
                    score += s;
                    var label = spaces.At(o.Item1, o.Item2);
                    if (label > 0 && label < spaces.Access.Count && spaces.Access[label]) score += 0.5;
                }
                if (!ok) continue;
                // the middle of a side reads as the obvious place for a door
                score -= 0.04 * Math.Abs(p + dw / 2.0 - len / 2.0);
                if (score > bestScore) { bestScore = score; best = door; }
            }
        }
        if (best != null) best.Floor = floor;
        return best;
    }
}
