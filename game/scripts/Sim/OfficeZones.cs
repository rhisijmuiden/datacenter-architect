using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>Where a zone's own door goes on the wall it picked: near a corner, in the middle, or at the far end.</summary>
public enum DoorSpot { Corner, Center, Back }

/// <summary>
/// Office zones (Reinder, 2026-12-01, sketch "Kantoorzones"): every office room type is a zone. Drag it and it gets its
/// walls, its own door on the side that faces a corridor (the right door type for the room, a fire door as well when it
/// is big) and, once the builders are done, an interior laid out for its size: islands of four desks in a team office
/// (one island is one team), rows facing a wall in a helpdesk (an office in the Tech style), a CEO office or a shared
/// directors' room, joined meeting tables, canteen tables for six, sofa corners, NOC/SOC rows facing the video walls, a
/// security room behind its camera wall and lab bench islands. Bigger zones simply hold more. Repainting a zone bigger or
/// smaller, or switching an office between Standard and Tech, lays it out again. No micromanagement: the player drags the
/// zone, the game does the rest.
/// </summary>
public partial class GameState
{
    /// <summary>Room types that are self-building office zones (the lobby has its own layout in Lobby.cs).</summary>
    public static bool IsZone(RoomType t) => t is RoomType.Office or RoomType.Executive or RoomType.Meeting or RoomType.Canteen
        or RoomType.Lounge or RoomType.Noc or RoomType.Soc or RoomType.Security or RoomType.Lab or RoomType.SupportFloor or RoomType.BurnIn or RoomType.Gallery or RoomType.Refurbish;

    /// <summary>Room types that get their own walls and door when dragged on open floor: the office zones and the lobby
    /// (playtest 2026-12-05: the lobby's back wall was not a wall, you had to put a loose wall against it).</summary>
    public static bool OwnWalls(RoomType t) => IsZone(t) || t == RoomType.Reception;

    /// <summary>The door a zone puts in by itself, and where on the wall.</summary>
    public static (DoorType type, DoorSpot spot) ZoneDoor(RoomType t) => t switch
    {
        RoomType.Meeting => (DoorType.Single, DoorSpot.Center),
        RoomType.Reception => (DoorType.Double, DoorSpot.Center),
        RoomType.Canteen or RoomType.Lounge => (DoorType.Double, DoorSpot.Center),
        RoomType.Noc or RoomType.Soc => (DoorType.Badge, DoorSpot.Back),
        RoomType.Security => (DoorType.Badge, DoorSpot.Corner),
        RoomType.Lab => (DoorType.BadgeDouble, DoorSpot.Corner),
        RoomType.SupportFloor => (DoorType.Double, DoorSpot.Back),
        RoomType.BurnIn => (DoorType.BadgeDouble, DoorSpot.Corner),
        RoomType.Refurbish => (DoorType.BadgeDouble, DoorSpot.Corner),
        _ => (DoorType.Single, DoorSpot.Corner),
    };

    /// <summary>A zone this big gets a second door as a fire exit.</summary>
    public static bool NeedsFireDoor(Room r) => r.Area >= 60 || Math.Max(r.W, r.D) >= 12;

    // the four sides of a room's bounding box: 0 = +z, 1 = -z, 2 = +x, 3 = -x
    static readonly int[] SideRot = { 0, 2, 3, 1 };

    /// <summary>How good a cell outside the room is to open a door onto (0 = no door here).</summary>
    double DoorScore(int x, int z, int floor, bool fire)
    {
        var b = BuildingAt(x, z);
        if (b == null || !b.HasFloor(floor)) return fire && floor == 0 ? 2 : 0;
        if (ObjectAt(x, z, floor) is { } o && (o.Def.Blocks || Catalog.IsShaft(o.Kind))) return 0;
        var room = RoomAt(x, z, floor);
        // a fire exit leads to a corridor, the open floor or straight outside, never through another room
        if (fire) return room == null ? 1 : room.Type is RoomType.Corridor or RoomType.Reception ? 3 : 0;
        return room?.Type switch
        {
            null => 1,
            RoomType.Corridor or RoomType.Reception => 3,
            RoomType.Lounge or RoomType.Canteen or RoomType.Office => 0.4,
            RoomType.Meeting or RoomType.Executive => 0.3,
            _ => 0,
        };
    }

    /// <summary>The door on one side of a room at position p along it, the cell just inside and the cell just outside.</summary>
    static (Door door, (int x, int z) inside, (int x, int z) outside) SideDoor(Room r, int side, int p, DoorType t)
    {
        return side switch
        {
            0 => (new Door { Type = t, X = r.X + p, Z = r.Z + r.D, Dir = 1, Floor = r.Floor }, (r.X + p, r.Z + r.D - 1), (r.X + p, r.Z + r.D)),
            1 => (new Door { Type = t, X = r.X + p, Z = r.Z, Dir = 1, Floor = r.Floor }, (r.X + p, r.Z), (r.X + p, r.Z - 1)),
            2 => (new Door { Type = t, X = r.X + r.W, Z = r.Z + p, Dir = 0, Floor = r.Floor }, (r.X + r.W - 1, r.Z + p), (r.X + r.W, r.Z + p)),
            _ => (new Door { Type = t, X = r.X, Z = r.Z + p, Dir = 0, Floor = r.Floor }, (r.X, r.Z + p), (r.X - 1, r.Z + p)),
        };
    }

    static int SideLength(Room r, int side) => side < 2 ? r.W : r.D;

    /// <summary>
    /// Put a dragged zone's own door(s) in: the main door on the side that faces a corridor (else the lobby or an open
    /// floor; never a data hall or technical room), at the zone's spot on that wall; a fire door on another side for big
    /// zones. Returns the doors placed; none when the zone already has a door or nothing around it can take one.
    /// </summary>
    public List<Door> PlaceZoneDoors(Room r)
    {
        var placed = new List<Door>();
        // (a fire door of the zone next door does not count: every zone gets its own way in)
        // (a lobby's entrance in the facade does not count either: it still needs its way into the building)
        if (r == null || !OwnWalls(r.Type) || !r.Walled || DoorsOf(r).Any(d => d.Type != DoorType.Fire && !(r.Type == RoomType.Reception && IsEntrance(d)))) return placed;
        var (type, spot) = ZoneDoor(r.Type);
        // score every side by what lies behind it
        var best = -1; var bestScore = 0.0;
        for (var side = 0; side < 4; side++)
        {
            var len = SideLength(r, side);
            var score = 0.0;
            for (var p = 0; p < len; p++) { var (_, _, o) = SideDoor(r, side, p, type); score += DoorScore(o.x, o.z, r.Floor, false); }
            if (score > bestScore + 1e-6 || (Math.Abs(score - bestScore) < 1e-6 && best >= 0 && len > SideLength(r, best))) { best = side; bestScore = score; }
        }
        if (best < 0)
        {
            if (r.Stage == Stage.Done) RoomFinished(r);
            return placed;
        }
        _zoneDoors = true;
        try { PlaceZoneDoorsOn(r, best, type, spot, placed); }
        finally { _zoneDoors = false; }
        // an instantly built zone is finished already: lay it out now that all its doors are in
        if (r.Stage == Stage.Done) RoomFinished(r);
        return placed;
    }

    /// <summary>
    /// Whether a zone dragged with the paint tool (the default room tool) should be built as a room with its own walls
    /// and door: the brush lies in one building, on no other room, and does not cover exactly a space that is already
    /// closed in by walls (painting a closed space just gives it the type). Bug fix 2026-12-02: painted zones on open
    /// floor used to get neither walls nor a door.
    /// </summary>
    public bool ZoneWantsWalls(RoomType t, int x, int z, int w, int d, int floor)
    {
        if (!OwnWalls(t) || w < 2 || d < 2) return false;
        var b = BuildingAt(x, z);
        if (b == null || !b.HasFloor(floor) || !b.Contains(x + w - 1, z + d - 1)) return false;
        var drawn = Spaces(floor, false);
        var labels = new HashSet<int>();
        for (var j = z; j < z + d; j++)
            for (var i = x; i < x + w; i++)
            {
                if (RoomAt(i, j, floor) != null) return false;
                labels.Add(drawn.At(i, j));
            }
        return !(labels.Count == 1 && drawn.Size[labels.First()] == w * d);
    }

    /// <summary>
    /// Drag an office zone: the room with its walls, then its own door(s) on the corridor side. Returns the room (null with
    /// the reason when it cannot be built). doorless is true when nothing around the zone could take a door.
    /// </summary>
    public Room DragZone(RoomType t, int x, int z, int w, int d, int floor, out string why, out bool doorless)
    {
        doorless = false;
        why = CanRoom(t, x, z, w, d, floor);
        if (why != null) return null;
        var r = AddRoom(t, x, z, w, d, floor);
        if (r == null) { why = "msg_nothing_changed"; return null; }
        if (OwnWalls(t)) doorless = PlaceZoneDoors(r).Count == 0 && !DoorsOf(r).Any();
        return Rooms.FirstOrDefault(q => q.Id == r.Id) ?? r;
    }

    /// <summary>
    /// A painted zone that lies open on the floor (painted before zones built their own walls, e.g. in v0.11.0 saves)
    /// can still get its walls and door: true when it is a rectangle and its space is bigger than the zone itself.
    /// </summary>
    public bool CanWallZone(Room r)
    {
        if (r == null || r.Walled || !IsZone(r.Type) || IsPlanned(r) || r.Area != r.W * r.D || r.W < 2 || r.D < 2) return false;
        var drawn = Spaces(r.Floor, false);
        var labels = r.CellList().Select(c => drawn.At(c.x, c.z)).ToHashSet();
        return labels.Count > 1 || labels.Contains(0) || drawn.Size[labels.First()] > r.Area;
    }

    /// <summary>
    /// Give an open painted zone its own walls and door (button in the inspector). The room keeps its id, type, style and
    /// furniture; the walls are paid like a dragged room. A zone that was working already stays in use; one the designer
    /// laid out is laid out again so the new doorway stays clear. Returns null or the reason.
    /// </summary>
    public string WallZone(Room r)
    {
        if (!CanWallZone(r)) return "msg_nothing_changed";
        if (!CanAfford(Catalog.RoomCost(r.W, r.D))) return "msg_no_money";
        var b = BuildingAt(r.X, r.Z);
        if (b == null || !b.Contains(r.X + r.W - 1, r.Z + r.D - 1)) return "msg_room_in_building";
        Spend(Catalog.RoomCost(r.W, r.D));
        var n = r.Copy();
        n.Walled = true;
        n.Cells = new List<int>();
        if (r.Stage != Stage.Done) n.Stage = Creative.InstantBuild ? Stage.Done : Stage.Walls;
        n.Material = 0; n.Work = 0;
        Rooms[Rooms.IndexOf(r)] = n;
        RoomIssues.Remove(r.Id);
        Touch();
        PlaceZoneDoors(n);
        n = Rooms.First(q => q.Id == r.Id);
        if (n.Stage == Stage.Done && n.AutoArea > 0) Refurnish(n);
        return null;
    }

    /// <summary>True while a zone puts its own doors in, so the first door does not lay the zone out before the fire door.</summary>
    bool _zoneDoors;

    void PlaceZoneDoorsOn(Room r, int best, DoorType type, DoorSpot spot, List<Door> placed)
    {
        var main = PlaceOnSide(r, best, type, spot, false);
        if (main != null) placed.Add(main);
        if (main != null && r.Type != RoomType.Reception && NeedsFireDoor(r))
        {
            // the fire exit on the best other side, near its corner so it takes as little of the interior as it can
            var others = Enumerable.Range(0, 4).Where(s => s != best)
                .Select(s => (s, score: Enumerable.Range(0, SideLength(r, s)).Sum(p => DoorScore(SideDoor(r, s, p, DoorType.Fire).outside.x, SideDoor(r, s, p, DoorType.Fire).outside.z, r.Floor, true))))
                .Where(x => x.score > 0).OrderByDescending(x => x.score).ToList();
            foreach (var (s, _) in others)
                if (PlaceOnSide(r, s, DoorType.Fire, DoorSpot.Corner, true) is { } fd) { placed.Add(fd); break; }
        }
    }

    Door PlaceOnSide(Room r, int side, DoorType type, DoorSpot spot, bool fire)
    {
        var len = SideLength(r, side);
        var w = Catalog.Doors[type].Width;
        if (len < w) return null;
        double Target(int p) => spot switch
        {
            DoorSpot.Center => Math.Abs(p - (len - w) / 2.0),
            DoorSpot.Back => Math.Abs(p - (len - w - 1)),
            _ => Math.Abs(p - 1) + (p == 0 ? 0.5 : 0),
        };
        foreach (var p in Enumerable.Range(0, len - w + 1).OrderBy(Target).ThenBy(p => p))
        {
            var ok = true;
            for (var i = 0; i < w && ok; i++)
            {
                var (_, _, o) = SideDoor(r, side, p + i, type);
                if (DoorScore(o.x, o.z, r.Floor, fire) <= 0) ok = false;
            }
            if (!ok) continue;
            var (door, _, _) = SideDoor(r, side, p, type);
            if (CanDoor(door) != null) continue;
            if (AddDoor(type, door.X, door.Z, door.Dir, r.Floor) is { } added) return added;
        }
        return null;
    }

    // ---------------- layouts ----------------

    /// <summary>
    /// A frame that turns a room so its main door is at the front (+z, the last row) and the back wall is row 0, so one
    /// layout serves every orientation. Local rotations add the frame's turn.
    /// </summary>
    readonly struct ZoneFrame
    {
        public readonly int W, D, Side, X, Z, RW, RD;
        public ZoneFrame(Room r, int side)
        {
            Side = side; X = r.X; Z = r.Z; RW = r.W; RD = r.D;
            (W, D) = side < 2 ? (r.W, r.D) : (r.D, r.W);
        }
        public (int x, int z) World(int lx, int lz) => Side switch
        {
            0 => (X + lx, Z + lz),
            1 => (X + RW - 1 - lx, Z + RD - 1 - lz),
            2 => (X + lz, Z + RD - 1 - lx),
            _ => (X + RW - 1 - lz, Z + lx),
        };
        public int Rot(int localRot) => ((localRot + SideRot[Side]) % 4 + 4) % 4;
    }

    /// <summary>
    /// Zones with a glass front (sketch "Kantoorzones"): team offices, the shared directors' room, meeting rooms, the NOC
    /// and the lab show their door side as a glass partition (aluminium frame, frosted band). The CEO office, the
    /// helpdesk, canteen, lounge, SOC and security room keep solid walls.
    /// </summary>
    public bool HasGlassFront(Room r) => r != null && r.Walled && r.Stage == Stage.Done && r.Type switch
    {
        RoomType.Office => StyleOf(r) != InteriorStyle.Tech,
        RoomType.Executive => ExecRooms.FirstOrDefault() is { } ceo && ceo != r,
        RoomType.Meeting or RoomType.Noc or RoomType.Lab => true,
        _ => false,
    };

    /// <summary>The wall edges of a zone's glass front (the whole side with its main door), or none.</summary>
    public IEnumerable<(int x, int z, int dir)> GlassFront(Room r)
    {
        // a viewing gallery: every wall onto a hall, the NOC or the MMR is glass (round Z1)
        if (r is { Type: RoomType.Gallery, Stage: Stage.Done })
        {
            foreach (var e in GalleryGlass(r)) yield return (e.x, e.z, e.dir);
            yield break;
        }
        if (!HasGlassFront(r) || !DoorsOf(r).Any(d => d.Type != DoorType.Fire)) yield break;
        var side = MainSide(r);
        var len = SideLength(r, side);
        for (var p = 0; p < len; p++)
            yield return side switch
            {
                0 => (r.X + p, r.Z + r.D, 1),
                1 => (r.X + p, r.Z, 1),
                2 => (r.X + r.W, r.Z + p, 0),
                _ => (r.X, r.Z + p, 0),
            };
    }

    /// <summary>The side of the room that holds its main (non-fire) door; +z when it has none yet.</summary>
    int MainSide(Room r)
    {
        var door = DoorsOf(r).OrderBy(d => d.Type == DoorType.Fire ? 1 : 0).ThenBy(d => d.Id).FirstOrDefault();
        if (door == null) return 0;
        foreach (var e in door.Edges())
        {
            if (e.dir == 1 && e.z == r.Z + r.D) return 0;
            if (e.dir == 1 && e.z == r.Z) return 1;
            if (e.dir == 0 && e.x == r.X + r.W) return 2;
            if (e.dir == 0 && e.x == r.X) return 3;
            // painted rooms: a door inside the bounding box, judge by which neighbour is in the room
            if (e.dir == 1) return r.Contains(e.x, e.z - 1) ? 0 : 1;
            return r.Contains(e.x - 1, e.z) ? 2 : 3;
        }
        return 0;
    }

    /// <summary>Lay out an office zone in a pattern that suits its type and size. Returns the pieces placed.</summary>
    int FurnishZone(Room r, HashSet<(int, int)> keep)
    {
        var f = new ZoneFrame(r, MainSide(r));
        var cells = r.CellList().ToHashSet();
        var doorCells = DoorCells(r).Select(d => d.cell).Distinct().ToList();
        // a zone keeps its doorways and the cells beside them free; the cell straight in may hold a chair (the
        // reachability check below makes sure nobody is walled in)
        keep = new HashSet<(int, int)>();
        foreach (var (_, c, dir) in DoorCells(r))
        {
            keep.Add(c);
            keep.Add((c.x + dir.dz, c.z + dir.dx));
            keep.Add((c.x - dir.dz, c.z - dir.dx));
        }
        var seats = new List<(int x, int z)>();
        var placed = 0;
        int W = f.W, D = f.D;

        // place a group of pieces (local x, z of the piece's corner, local rotation) all together or not at all
        bool Group(params (ObjKind k, int x, int z, int rot)[] parts)
        {
            var added = new List<PlacedObject>();
            var newSeats = new List<(int, int)>();
            foreach (var (k, lx, lz, lrot) in parts)
            {
                var def = Catalog.Objects[k];
                var (lw, ld) = lrot % 2 == 0 ? (def.W, def.D) : (def.D, def.W);
                var world = new List<(int x, int z)>();
                for (var i = 0; i < lw; i++) for (var j = 0; j < ld; j++) world.Add(f.World(lx + i, lz + j));
                var ok = world.All(c => cells.Contains(c) && !keep.Contains(c));
                PlacedObject o = null;
                if (ok) o = AddObject(k, world.Min(c => c.x), world.Min(c => c.z), f.Rot(lrot), r.Floor);
                if (o == null || Cells(o).Any(c => !world.Contains(c)))
                {
                    if (o != null) added.Add(o);
                    Undo(added);
                    return false;
                }
                added.Add(o);
                if (Catalog.IsSeat(k)) newSeats.Add(world[0]);
            }
            if (!Reachable(r, cells, doorCells.Concat(seats).Concat(newSeats)))
            {
                Undo(added);
                return false;
            }
            seats.AddRange(newSeats);
            placed += added.Count;
            return true;
        }
        void Undo(List<PlacedObject> added)
        {
            foreach (var o in added) { Objects.Remove(o); Refund(o.Def.Cost); }
            Touch();
        }
        bool Put(ObjKind k, int x, int z, int rot = 0) => Group((k, x, z, rot));
        // the first spot that takes the piece (small extras like a printer or a whiteboard fit wherever there is room)
        bool Any(ObjKind k, params (int x, int z, int rot)[] spots) => spots.Any(p => Put(k, p.x, p.z, p.rot));
        // a desk with its chair: the chair on the desk's front side (rot 0 = chair behind it, toward the door)
        bool Seat(ObjKind desk, int x, int z, int rot) => rot == 0
            ? Group((desk, x, z, 0), (ObjKind.Chair, x, z + 1, 2))
            : Group((ObjKind.Chair, x, z - 1, 0), (desk, x, z, 2));
        void Plants() { Put(ObjKind.Plant, 0, 0); Put(ObjKind.Plant, W - 1, 0); Put(ObjKind.Plant, 0, D - 1); Put(ObjKind.Plant, W - 1, D - 1); }
        // a row of desks shoulder to shoulder, centred, operators facing the back wall
        void Rows(ObjKind desk, int from, int margin)
        {
            var k = Math.Max(1, (W - 2 * margin) / 2);
            var sx = (W - 2 * k) / 2;
            for (var z = from; z + 1 <= D - 2; z += 3)
                for (var i = 0; i < k; i++) Seat(desk, sx + i * 2, z, 0);
        }
        // a table for six (3 x 2) with three chairs on each long side
        bool Table(int x, int z, bool heads = false)
        {
            if (!Put(ObjKind.MeetingTable, x, z)) return false;
            for (var i = 0; i < 3; i++) { Put(ObjKind.Chair, x + i, z - 1, 0); Put(ObjKind.Chair, x + i, z + 2, 2); }
            if (heads) { Put(ObjKind.Chair, x - 1, z, 3); Put(ObjKind.Chair, x + 3, z, 1); }
            return true;
        }

        switch (r.Type)
        {
            case RoomType.Office when StyleOf(r) == InteriorStyle.Tech:
                // helpdesk / support floor: rows of desks shoulder to shoulder, everyone facing the back wall
                Rows(ObjKind.Desk, 0, 1);
                Put(ObjKind.Cabinet, W - 1, D - 2);
                Any(ObjKind.Printer, (0, D - 2, 3), (W - 1, D - 3, 1), (0, D - 3, 3));
                Plants();
                break;
            case RoomType.Office:
            {
                // team office: islands of four desks (two facing two), a metre of walkway round each; one island is one team
                var cols = new List<(int x, int n)>();
                var x = 1;
                while (x + 4 <= W - 1) { cols.Add((x, 2)); x += 5; }
                if (x + 2 <= W - 1) cols.Add((x, 1));
                for (var z = 1; z + 4 <= D - 1; z += 5)
                    foreach (var (px, n) in cols)
                        for (var i = 0; i < n; i++)
                        {
                            var dx = px + i * 2;
                            if (!Group((ObjKind.Chair, dx, z, 0), (ObjKind.Desk, dx, z + 1, 2), (ObjKind.Desk, dx, z + 2, 0), (ObjKind.Chair, dx, z + 3, 2)))
                            { Seat(ObjKind.Desk, dx, z + 1, 2); Seat(ObjKind.Desk, dx, z + 2, 0); }
                        }
                // too shallow for an island: one row of desks against the back wall
                if (placed == 0)
                    for (var dx = 0; dx + 2 <= W; dx += 2) Seat(ObjKind.Desk, dx, 0, 0);
                Put(ObjKind.Cabinet, W - 1, 0); Put(ObjKind.Cabinet, 0, 0);
                // a printer and a whiteboard for the teams, wherever the islands leave room
                Any(ObjKind.Printer, (W - 2, 0, 0), (1, 0, 0), (W - 1, D - 2, 1), (0, D - 2, 3));
                if (W >= 6) Any(ObjKind.Whiteboard, (W / 2 - 1, 0, 0), (0, D / 2 - 1, 3), (W - 1, D / 2 - 1, 1));
                Plants();
                break;
            }
            case RoomType.Executive when ExecRooms.Any(x => x != r) && W >= 5 && D >= 5:
                // the CEO already has an office: a shared directors' room, desks in pairs with a walkway, one per board member
                for (var z = 0; z + 1 <= D - 2; z += 3)
                    for (var g = 0; g * 5 < W; g++)
                        for (var j = 0; j < 2; j++)
                        {
                            var dx = g * 5 + j * 2;
                            if (dx + 2 <= W) Seat(ObjKind.Desk, dx, z, 0);
                        }
                if (W >= 11 && D >= 8) Table(W - 4, D - 4);
                Put(ObjKind.Coffee, W - 1, D - 2); Put(ObjKind.Cabinet, 0, D - 2);
                Any(ObjKind.Printer, (W - 1, D - 3, 1), (0, D - 3, 3));
                Plants();
                break;
            case RoomType.Executive:
            {
                // the CEO behind a desk facing the door, two visitor chairs, a bookcase, a sofa and a meeting table in bigger rooms
                var cx = W / 2;
                if (Put(ObjKind.Desk, cx - 1, 1, 2)) { Put(ObjKind.Chair, cx - 1, 0, 0); Put(ObjKind.Chair, cx - 1, 2, 2); Put(ObjKind.Chair, cx, 2, 2); }
                Put(ObjKind.Cabinet, 0, 0);
                if (W >= 5 && D >= 5 && Put(ObjKind.Sofa, 0, D - 1, 2)) Any(ObjKind.Armchair, (2, D - 1, 2), (0, D - 2, 3));
                if (W >= 8 && D >= 7) Table(W - 4, D - 4);
                Plants();
                break;
            }
            case RoomType.Meeting:
            {
                // tables pushed together to a boardroom (up to three), chairs along both sides and at the heads
                var n = Math.Clamp((W - 2) / 3, 1, 3);
                var tx = Math.Max(0, (W - 3 * n) / 2);
                for (var tz = 1; tz + 2 <= D - 2; tz += 5)
                {
                    var any = false;
                    for (var i = 0; i < n; i++) any |= Table(tx + 3 * i, tz);
                    if (any) { Put(ObjKind.Chair, tx - 1, tz, 3); Put(ObjKind.Chair, tx + 3 * n, tz, 1); }
                }
                Put(ObjKind.Cabinet, 0, 0);
                // a whiteboard on a free stretch of wall: the back, a side, else beside the door
                Any(ObjKind.Whiteboard, (W / 2 - 1, 0, 0), (0, D / 2 - 1, 3), (W - 1, D / 2 - 1, 1), (W - 3, D - 1, 2), (1, D - 1, 2));
                Plants();
                break;
            }
            case RoomType.Canteen:
                // the pantry along the back wall, tables for six with a walkway between the rows of chairs
                Put(ObjKind.Coffee, W - 2, 0); Put(ObjKind.Vending, W - 3, 0); Put(ObjKind.Microwave, W - 4, 0);
                for (var tz = 2; tz + 2 <= D - 2; tz += 5)
                    for (var tx = 1; tx + 3 <= W - 1; tx += 4) Table(tx, tz);
                Plants();
                break;
            case RoomType.Lounge:
                // sofa corners: two sofas facing each other with an easy chair at each end
                Put(ObjKind.Coffee, W - 1, 0);
                for (var gz = 1; gz + 3 <= D - 2; gz += 4)
                    for (var gx = 1; gx + 4 <= W; gx += 5)
                        if (Group((ObjKind.Sofa, gx + 1, gz, 0), (ObjKind.Sofa, gx + 1, gz + 2, 2)))
                        { Put(ObjKind.Armchair, gx, gz + 1, 3); Put(ObjKind.Armchair, gx + 3, gz + 1, 1); }
                Plants();
                break;
            case RoomType.Noc:
            {
                // video walls along the back wall, rows of consoles facing them, the door behind the operators
                var n = Math.Clamp((W - 1) / 3, 1, 3);
                for (var i = 0; i < n; i++) Put(ObjKind.NocWall, (W - 3 * n) / 2 + 3 * i, 0);
                Rows(ObjKind.Desk, 2, 1);
                Put(ObjKind.Cabinet, W - 1, D - 2);
                Plants();
                break;
            }
            case RoomType.Soc:
                // analyst desks in rows; a big SOC gets an incident table in the back corner
                if (W >= 12 && D >= 9) Table(W - 4, 1);
                Rows(ObjKind.SocDesk, 1, 1);
                Put(ObjKind.Cabinet, 0, D - 2);
                if (W >= 12 && D >= 9) Any(ObjKind.Whiteboard, (W - 4, 4, 0), (W - 1, 4, 1));
                Plants();
                break;
            case RoomType.Security:
            {
                // camera wall(s) on the back wall, up to three consoles in front, lockers along the side, a glass lodge in big rooms
                var n = W >= 8 ? 2 : 1;
                for (var i = 0; i < n; i++) Put(ObjKind.SecurityWall, (W - 3 * n) / 2 + 3 * i, 0);
                var k = Math.Clamp((W - 1) / 2, 1, 3);
                for (var i = 0; i < k; i++) Seat(ObjKind.Desk, (W - 2 * k) / 2 + 2 * i, 1, 0);
                if (W >= 9 && D >= 7) Put(ObjKind.GlassLodge, W - 3, D - 4);
                // a row of staff lockers along the side wall (uniforms, radios, keys)
                for (var z = 3; z <= D - 2; z++) Put(ObjKind.Lockers, 0, z, 3);
                Plants();
                break;
            }
            case RoomType.Lab:
                // islands of two lab benches back to back, a stool on each side; cabinets along the back wall
                Put(ObjKind.Cabinet, 0, 0); Put(ObjKind.Cabinet, 1, 0); Put(ObjKind.Lockers, W - 1, 0);
                for (var z = 2; z + 2 <= D - 2; z += 5)
                    for (var x = 1; x + 2 <= W - 1; x += 3)
                        Group((ObjKind.Chair, x, z - 1, 0), (ObjKind.LabBench, x, z, 2), (ObjKind.LabBench, x, z + 1, 0), (ObjKind.Chair, x, z + 2, 2));
                if (W >= 6) Any(ObjKind.Whiteboard, (W - 4, 0, 0), (0, D / 2 - 1, 3), (W - 1, D / 2 - 1, 1));
                Plants();
                break;
            case RoomType.SupportFloor:
            {
                // hosting phase C: the hosting wall (traffic map, node status, ticket queue) on the back wall, rows of
                // headset desks facing it, the gong in a front corner, coffee within reach
                var n = Math.Clamp((W - 1) / 4, 1, 2);
                for (var i = 0; i < n; i++) Put(ObjKind.HostingWall, (W - 3 * n - (n - 1)) / 2 + 4 * i, 0);
                Rows(ObjKind.Desk, 2, 1);
                Any(ObjKind.Gong, (W - 1, D - 2, 1), (0, D - 2, 3), (W - 1, 1, 1), (0, 1, 3));
                Any(ObjKind.Coffee, (0, D - 1, 3), (W - 1, D - 1, 1), (0, 0, 0));
                Plants();
                break;
            }
            case RoomType.Gallery:
                // round Z1: the viewing gallery stays open along the glass; exhibit stands at the ends, a plant
                Any(ObjKind.InfoStand, (0, 0, 0), (W - 1, 0, 0), (0, D - 1, 2));
                if (Math.Max(W, D) >= 10) Any(ObjKind.InfoStand, (W - 1, D - 1, 2), (W - 1, 0, 0));
                Any(ObjKind.Plant, (W - 1, D - 1, 0), (0, D - 1, 0));
                break;
            case RoomType.Refurbish:
                // round Z2: test and wipe benches in rows facing the walkway, pallet racks for incoming kit along the back
                // wall, the shredder by the door (the disks of what fails go straight in)
                for (var x = 0; x + 3 <= W && D >= 6; x += 4) Put(ObjKind.PalletRack, x, 0, 0);
                for (var z = D >= 6 ? 2 : 0; z + 1 <= D - 2; z += 3)
                    for (var x = 0; x + 2 <= W; x += 3)
                        Put(ObjKind.RefurbBench, x, z, 0);
                if (!Objects.Any(o => o.Kind == ObjKind.RefurbBench && o.Floor == r.Floor && r.Contains(o.X, o.Z)))
                    for (var x = 0; x + 2 <= W; x += 3) Put(ObjKind.RefurbBench, x, 0, 0);
                Any(ObjKind.Shredder, (W - 1, D - 1, 2), (0, D - 1, 2), (W - 1, 0, 0));
                break;
            case RoomType.BurnIn:
                // burn-in shelves back to back in rows with a walkway between, a workbench by the door to unbox and swap parts
                for (var z = 1; z + 1 <= D - 2; z += 4)
                    for (var x = 0; x + 2 <= W; x += 3)
                        Group((ObjKind.BurnInRack, x, z, 2), (ObjKind.BurnInRack, x, z + 1, 0));
                // too shallow for back-to-back rows: one row against the back wall
                if (placed == 0)
                    for (var x = 0; x + 2 <= W; x += 3) Put(ObjKind.BurnInRack, x, 0, 0);
                Any(ObjKind.Workbench, (W - 2, D - 1, 2), (0, D - 1, 2), (W - 2, 0, 0));
                break;
        }
        if (placed > 0) r.AutoArea = r.Area;
        return placed;
    }

    /// <summary>Pieces the interior designer places and takes away again when a zone is laid out anew.</summary>
    public static readonly ObjKind[] ZoneKinds = { ObjKind.Desk, ObjKind.Chair, ObjKind.Plant, ObjKind.Cabinet, ObjKind.MeetingTable,
        ObjKind.Vending, ObjKind.Microwave, ObjKind.Coffee, ObjKind.Sofa, ObjKind.NocWall, ObjKind.SecurityWall, ObjKind.GlassLodge,
        ObjKind.SocDesk, ObjKind.LabBench, ObjKind.Printer, ObjKind.Whiteboard, ObjKind.Armchair, ObjKind.Lockers,
        ObjKind.BurnInRack, ObjKind.Workbench, ObjKind.Gong, ObjKind.HostingWall, ObjKind.InfoStand, ObjKind.RefurbBench, ObjKind.PalletRack, ObjKind.Shredder };

    /// <summary>
    /// Lay a zone out again: its loose furniture goes (half its price back) and the designer furnishes it for its current
    /// size and style. Returns the pieces placed, or -1 when the zone cannot be laid out (not finished, not a zone).
    /// </summary>
    public int Refurnish(Room r)
    {
        if (r == null || !IsZone(r.Type) || r.Stage != Stage.Done) return -1;
        foreach (var o in Objects.Where(o => o.Floor == r.Floor && ZoneKinds.Contains(o.Kind) && r.Contains(o.X, o.Z)).ToList())
        {
            Objects.Remove(o);
            if (!IsPlanned(o)) Refund(o.Def.Cost / 2);
        }
        r.AutoArea = 0;
        Touch();
        return AutoFurnish(r);
    }

    /// <summary>
    /// After painting a zone bigger or smaller: every laid-out zone on the floor whose size changed is laid out anew.
    /// Returns how many zones were redone.
    /// </summary>
    public int RefurnishResized(int floor)
    {
        RefreshRooms();
        var redo = Rooms.Where(r => r.Floor == floor && IsZone(r.Type) && r.AutoArea > 0 && r.Stage == Stage.Done && r.Area != r.AutoArea && AutoInterior).ToList();
        foreach (var r in redo) Refurnish(r);
        return redo.Count;
    }
}
