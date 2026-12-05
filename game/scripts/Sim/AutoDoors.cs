using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>
/// Rooms that close themselves and open themselves (Reinder, 2026-12-05 playtest: "you draw the walls and then the door
/// comes by itself on the corridor side"; "painting a UPS room ran into the next room like a water stain because one
/// piece of wall was missing").
/// <list type="bullet">
/// <item><see cref="AutoDoors"/>: a space that a wall drag (or painting) closes in without any door gets one at once, on the
/// side facing a corridor or the lobby (else the open floor), never in the facade. The player can still move it: a door
/// placed by hand on the same room replaces the automatic one (see Main.PlaceDoor).</item>
/// <item><see cref="SealPainted"/>: the cells you paint are the room, wall or no wall. Where a painted room touches another
/// room of another type without a wall between them, the missing wall goes up there.</item>
/// </list>
/// </summary>
public partial class GameState
{
    /// <summary>
    /// The best spot for a door of a space of any shape (the given cells): on one of its inner walls, opening onto a corridor
    /// or the lobby first, then open floor, then another room; never onto a blocked cell, never in the facade; the middle of
    /// a straight stretch of wall reads best. Null when no wall can take the door.
    /// </summary>
    public Door SuggestSpaceDoor(int floor, ICollection<(int x, int z)> cells, DoorType type)
    {
        var set = cells as HashSet<(int x, int z)> ?? cells.ToHashSet();
        var walls = WallEdges(floor, false);
        var doorEdges = Doors.Where(o => o.Floor == floor).SelectMany(o => o.Edges()).ToHashSet();
        var spaces = Spaces(floor, false);
        var dw = Catalog.Doors[type].Width;
        // the boundary: edge -> (cell inside, cell outside)
        var bound = new Dictionary<(int x, int z, int dir), ((int x, int z) i, (int x, int z) o)>();
        foreach (var c in set)
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var n = (x: c.x + dx, z: c.z + dz);
                if (set.Contains(n)) continue;
                var e = dx == 1 ? (c.x + 1, c.z, 0) : dx == -1 ? (c.x, c.z, 0) : dz == 1 ? (c.x, c.z + 1, 1) : (c.x, c.z, 1);
                bound[e] = (c, n);
            }
        bool Wall((int x, int z, int dir) e) => bound.ContainsKey(e) && walls.Contains(e) && !doorEdges.Contains(e) && !IsOuterEdge(e);
        (int dx, int dz) Out((int x, int z, int dir) e) { var (i, o) = bound[e]; return (o.x - i.x, o.z - i.z); }
        (int x, int z, int dir) Step((int x, int z, int dir) e, int k) => e.dir == 0 ? (e.x, e.z + k, 0) : (e.x + k, e.z, 1);
        Door best = null; var bestScore = 0.0;
        foreach (var start in bound.Keys.OrderBy(e => e.dir).ThenBy(e => e.x).ThenBy(e => e.z))
        {
            var door = new Door { Type = type, Dir = start.dir, X = start.x, Z = start.z, Floor = floor };
            var edges = door.Edges().ToList();
            if (!edges.All(Wall)) continue;
            var outward = Out(start);
            if (edges.Any(e => Out(e) != outward)) continue;
            var score = 0.0; var ok = true;
            foreach (var e in edges)
            {
                var (i, o) = bound[e];
                var s = OutsideScore(o.x, o.z, floor);
                if (s <= 0 || (ObjectAt(i.x, i.z, floor) is { } io && io.Def.Blocks)) { ok = false; break; }
                score += s;
                var label = spaces.At(o.x, o.z);
                if (label > 0 && label < spaces.Access.Count && spaces.Access[label]) score += 0.5;
            }
            if (!ok) continue;
            // the straight stretch of wall this door sits in, on the same side: the middle of it is the obvious spot
            int lo = 0, hi = dw - 1;
            while (bound.ContainsKey(Step(start, lo - 1)) && walls.Contains(Step(start, lo - 1)) && Out(Step(start, lo - 1)) == outward) lo--;
            while (bound.ContainsKey(Step(start, hi + 1)) && walls.Contains(Step(start, hi + 1)) && Out(Step(start, hi + 1)) == outward) hi++;
            score -= 0.04 * Math.Abs(dw / 2.0 - (lo + hi + 1) / 2.0);
            if (score > bestScore + 1e-9) { bestScore = score; best = door; }
        }
        return best;
    }

    /// <summary>Whether this space is the building floor's single biggest one (or its only one).</summary>
    static bool IsMainSpace(SpaceMap m, Building b, int label)
    {
        var labels = new HashSet<int>();
        for (var z = b.Z; z < b.Z + b.D; z++)
            for (var x = b.X; x < b.X + b.W; x++)
                if (m.At(x, z) is var l && l > 0) labels.Add(l);
        var max = labels.Max(l => m.Size[l]);
        return m.Size[label] == max && labels.Count(l => m.Size[l] == max) == 1;
    }

    /// <summary>The cells of the space with this label on a floor (drawn walls), in the buildings on that floor.</summary>
    List<(int x, int z)> SpaceCells(SpaceMap m, int floor, int label)
    {
        var list = new List<(int x, int z)>();
        foreach (var b in Buildings.Where(b => b.HasFloor(floor)))
            for (var z = b.Z; z < b.Z + b.D; z++)
                for (var x = b.X; x < b.X + b.W; x++)
                    if (m.At(x, z) == label) list.Add((x, z));
        return list;
    }

    /// <summary>The door a space closed in by the player gets: the zone's own door type when it is painted as one, a double
    /// door (racks go through) in a datacenter or warehouse, else a single door.</summary>
    public DoorType AutoDoorType(int x, int z, int floor)
    {
        var room = RoomAt(x, z, floor);
        if (room != null && IsZone(room.Type)) return ZoneDoor(room.Type).type;
        if (room?.Type == RoomType.Reception) return DoorType.Double;
        return BoxDoorType(x, z);
    }

    /// <summary>
    /// Give the room the player just closed in its door (see <see cref="SuggestSpaceDoor"/>): of the closed spaces without a
    /// door next to these cells, the one whose boundary is most made of the walls just drawn (<paramref name="drawn"/>; without
    /// them the smallest), so a box gets the door and not the leftover floor around it. A space the facade closes in on all
    /// sides is left alone, and so is the main floor of a building without any door yet (it waits for the player's
    /// entrance). Stairs or a lift inside do not count as a way in here. Returns the door placed (one at most).
    /// </summary>
    public List<Door> AutoDoors(int floor, IEnumerable<(int x, int z)> near, ICollection<(int x, int z, int dir)> drawn = null)
    {
        var placed = new List<Door>();
        var m = Spaces(floor, false);
        var doorEdges = Doors.Where(o => o.Floor == floor).SelectMany(o => o.Edges()).ToHashSet();
        var drawnSet = drawn == null ? null : drawn as HashSet<(int x, int z, int dir)> ?? drawn.ToHashSet();
        var options = new List<(HashSet<(int x, int z)> cells, double share, int size)>();
        foreach (var label in near.Select(c => m.At(c.x, c.z)).Where(l => l > 0).Distinct())
        {
            var cells = SpaceCells(m, floor, label);
            if (cells.Count == 0) continue;
            var b = BuildingAt(cells[0].x, cells[0].z);
            if (b != null && IsMainSpace(m, b, label) && !doorEdges.Any(e => { var (p, q) = Sides(e); return b.Contains(p.x, p.z) || b.Contains(q.x, q.z); })) continue;
            var set = cells.ToHashSet();
            var boundary = 0; var mine = 0; var hasDoor = false;
            foreach (var c in set)
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    if (set.Contains((c.x + dx, c.z + dz))) continue;
                    var e = dx == 1 ? (c.x + 1, c.z, 0) : dx == -1 ? (c.x, c.z, 0) : dz == 1 ? (c.x, c.z + 1, 1) : (c.x, c.z, 1);
                    boundary++;
                    if (drawnSet != null && drawnSet.Contains(e)) mine++;
                    if (doorEdges.Contains(e)) hasDoor = true;
                }
            if (hasDoor || (drawnSet != null && mine == 0)) continue;
            options.Add((set, boundary == 0 ? 0 : mine / (double)boundary, set.Count));
        }
        foreach (var (cells, _, _) in options.OrderByDescending(o => o.share).ThenBy(o => o.size))
        {
            var c0 = cells.OrderBy(c => c.x).ThenBy(c => c.z).First();
            var type = AutoDoorType(c0.x, c0.z, floor);
            var door = SuggestSpaceDoor(floor, cells, type);
            if (door == null && type != DoorType.Single) door = SuggestSpaceDoor(floor, cells, DoorType.Single);
            if (door == null) continue;
            var added = AddDoor(door.Type, door.X, door.Z, door.Dir, floor);
            if (added == null) continue;
            placed.Add(added);
            RefreshRooms();
            break;
        }
        return placed;
    }

    /// <summary>The cells on both sides of these edges.</summary>
    public static IEnumerable<(int x, int z)> EdgeCells(IEnumerable<(int x, int z, int dir)> edges) =>
        edges.SelectMany(e => { var (a, b) = Sides(e); return new[] { a, b }; }).Distinct();

    /// <summary>
    /// The cells of a painted room are the room, with or without a wall: where it borders a room of another type on open
    /// floor (a missing piece of wall), the wall goes up there. Returns the new walls (none when the money is short).
    /// </summary>
    public List<Wall> SealPainted(Room r)
    {
        if (r == null || r.Walled) return new List<Wall>();
        var cells = r.CellList().ToHashSet();
        var walls = WallEdges(r.Floor, false);
        var gaps = new List<(int x, int z, int dir)>();
        foreach (var c in cells)
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var n = (x: c.x + dx, z: c.z + dz);
                if (cells.Contains(n)) continue;
                var e = dx == 1 ? (c.x + 1, c.z, 0) : dx == -1 ? (c.x, c.z, 0) : dz == 1 ? (c.x, c.z + 1, 1) : (c.x, c.z, 1);
                if (walls.Contains(e) || InnerEdgeBuilding(e, r.Floor) == null) continue;
                var other = RoomAt(n.x, n.z, r.Floor);
                if (other != null && other.Id != r.Id && other.Type != r.Type) gaps.Add(e);
            }
        if (gaps.Count == 0) return new List<Wall>();
        return AddWallEdges(r.Floor, gaps);
    }

    /// <summary>
    /// The paint tool as the player uses it: paint the cells (<see cref="PaintRoom"/>), then close the painted room off from
    /// rooms of other types where a wall is missing (<see cref="SealPainted"/>) and give a closed space without a way in its
    /// door (<see cref="AutoDoors"/>). walls/doors say what went up. Returns null or the reason nothing was painted.
    /// </summary>
    public string PaintAndClose(RoomType t, int x0, int z0, int w, int d, int floor, bool fill, out int walls, out List<Door> doors)
    {
        walls = 0; doors = new List<Door>();
        var why = PaintRoom(t, x0, z0, w, d, floor, fill);
        if (why != null) return why;
        bool In(int x, int z) => x >= x0 && z >= z0 && x < x0 + w && z < z0 + d;
        var ids = Rooms.Where(r => r.Floor == floor && !r.Walled && r.Type == t && r.CellList().Any(c => In(c.x, c.z))).Select(r => r.Id).ToList();
        var near = new List<(int x, int z)>();
        var drawn = new HashSet<(int x, int z, int dir)>();
        foreach (var id in ids)
        {
            var r = Rooms.FirstOrDefault(q => q.Id == id);
            if (r == null) continue;
            var added = SealPainted(r);
            walls += added.Sum(x => x.Len);
            near.AddRange(r.CellList());
            foreach (var e in added.SelectMany(x => x.Edges())) drawn.Add(e);
        }
        if (walls > 0) RefreshRooms();
        // the painted room itself first; the walls that sealed it count as drawn for the room behind them
        doors = AutoDoors(floor, near);
        if (doors.Count == 0 && drawn.Count > 0) doors = AutoDoors(floor, EdgeCells(drawn), drawn);
        return null;
    }

    /// <summary>Take a door out (the walls stay). With refund the full price comes back: used when the player moves a door
    /// the game placed by itself.</summary>
    public void RemoveDoor(Door d, bool refund)
    {
        if (!Doors.Remove(d)) return;
        if (refund) RefundRemoved(d.Id, Catalog.Doors[d.Type].Cost);
        else if (IsPlanned(d.Id)) Planned.Remove(d.Id);
        Touch();
        RefreshRooms();
    }
}
