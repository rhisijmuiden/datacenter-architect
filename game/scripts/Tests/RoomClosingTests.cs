using System.Linq;
using DatacenterArchitect.Sim;

namespace DatacenterArchitect.Tests;

/// <summary>Playtest 2026-12-05 (Reinder): drawn walls get their door by themselves, painting does not run into the room
/// next door, the lobby gets real walls, walls join from two metres, and the bulldozer shows what goes.</summary>
public static partial class TestRunner
{
    static GameState ClosingSite(BuildingKind kind = BuildingKind.Office)
    {
        var s = GameState.New(new NewGameOptions { Difficulty = 0, AiCompetitors = false, Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
        s.Options.Events = false;
        s.AddBuilding(kind, 4, 4, 24, 14, 1);
        return s;
    }

    static void RoomClosingTests()
    {
        // 1. a box of walls against the facade, next to a corridor: the door goes in at once, on the corridor side
        var s = ClosingSite();
        s.AddRoom(RoomType.Corridor, 4, 10, 24, 2, 0);
        s.AddDoor(DoorType.Double, 10, 18, 1, 0);
        var walls = s.WallEdges(0, false);
        var box = GameState.WallDragEdges(8, 4, 14, 10).Where(e => !walls.Contains(e)).ToList();
        s.AddWallEdges(0, box);
        var doors = s.AutoDoors(0, GameState.EdgeCells(box), box);
        Check(doors.Count == 1, $"a closed box gets one door by itself ({doors.Count})");
        Check(doors.Count == 1 && doors[0].Dir == 1 && doors[0].Z == 10 && doors[0].Type == DoorType.Single, "on the corridor wall, a single door in an office");
        Check(doors.Count == 1 && !doors[0].Edges().Any(s.IsOuterEdge), "never in the facade");
        Check(s.AutoDoors(0, new[] { (10, 6) }).Count == 0, "a room with a door gets no second one");

        // 2. walls drawn line by line: the door comes with the line that closes the room, not before
        var l = ClosingSite();
        l.AddDoor(DoorType.Double, 10, 18, 1, 0);
        foreach (var (ax, az, bx, bz, closes) in new[] { (16, 4, 16, 10, false), (16, 10, 20, 10, false), (20, 4, 20, 10, true) })
        {
            var line = l.AddWalls(0, ax, az, bx, bz).SelectMany(w => w.Edges()).ToList();
            var got = l.AutoDoors(0, GameState.EdgeCells(line), line);
            Check(got.Count == (closes ? 1 : 0), $"wall {ax},{az}-{bx},{bz}: " + (closes ? "the closing wall brings the door" : "no door yet"));
            if (closes) Check(got.Count == 1 && !got[0].Edges().Any(l.IsOuterEdge) && l.Spaces(0, false).Access[l.Spaces(0, false).At(18, 6)], "onto the open floor around the room");
        }

        // 3. a building without any door yet: the box opens onto the rest of the building, the rest waits for its entrance
        var e = ClosingSite();
        var eb = GameState.WallDragEdges(4, 4, 10, 9).Where(x => !e.WallEdges(0, false).Contains(x)).ToList();
        e.AddWallEdges(0, eb);
        var ed = e.AutoDoors(0, GameState.EdgeCells(eb), eb);
        Check(ed.Count == 1 && !ed[0].Edges().Any(e.IsOuterEdge), "a box in an empty building gets one inner door");
        Check(!e.Doors.Any(x => x.Edges().Any(e.IsOuterEdge)), "and no entrance is made for the player");

        // 4. datacenter with a gap in the wall: painting a UPS room no longer turns the hall into one
        var p = ClosingSite(BuildingKind.Datacenter);
        p.AddWalls(0, 16, 4, 16, 16); // two metres short of the facade
        p.AddDoor(DoorType.BadgeDouble, 8, 18, 1, 0);
        Check(p.PaintAndClose(RoomType.DataHall, 4, 4, 12, 14, 0, false, out _, out _) == null, "paint the hall");
        Check(p.PaintAndClose(RoomType.UpsRoom, 16, 4, 12, 14, 0, false, out var sealedM, out var pd) == null, "paint the UPS room next to it");
        var hall = p.RoomAt(6, 6, 0); var ups = p.RoomAt(20, 6, 0);
        Check(hall?.Type == RoomType.DataHall && ups?.Type == RoomType.UpsRoom && hall.Id != ups.Id, "the hall stays a hall, the UPS room is its own room");
        Check(sealedM == 2 && p.WallEdges(0, false).Contains((16, 16, 0)) && p.WallEdges(0, false).Contains((16, 17, 0)), $"the two missing metres of wall went up ({sealedM})");
        Check(pd.Count == 1 && pd[0].X == 16 && pd[0].Type == DoorType.Double, "and the UPS room got a double door to the hall");
        p.RefreshRooms();
        Check(p.RoomIssue(p.RoomAt(20, 6, 0)) == null && p.RoomIssue(p.RoomAt(6, 6, 0)) == null, "both rooms work");
        // painting the same type again just grows the room
        Check(p.PaintAndClose(RoomType.UpsRoom, 20, 10, 2, 2, 0, false, out var again, out var pd2) == "msg_nothing_changed" || (again == 0 && pd2.Count == 0), "painting inside a room adds nothing");

        // 5. the lobby is dragged with its own walls, and a door into the building
        var o = ClosingSite();
        o.AddRoom(RoomType.Corridor, 4, 10, 24, 2, 0);
        Check(GameState.OwnWalls(RoomType.Reception) && o.ZoneWantsWalls(RoomType.Reception, 4, 12, 8, 6, 0), "a lobby on open floor wants walls");
        var lobby = o.DragZone(RoomType.Reception, 4, 12, 8, 6, 0, out var lwhy, out var ldoorless);
        Check(lwhy == null && lobby != null && lobby.Walled && !ldoorless, $"the lobby is built with walls ({lwhy})");
        Check(lobby != null && o.DoorsOf(lobby).Any(d => d.Z == 12 && d.Dir == 1 && !d.Edges().Any(o.IsOuterEdge)), "with an inner door on the corridor");
        Check(lobby != null && o.WallEdges(0, false).Contains((8, 12, 1)), "its back wall is a real wall");

        // 6. loose wall ends are found
        var ends = WallSnap.OpenEnds(p.WallEdges(0, false).ToHashSet());
        Check(ends.Count == 0, "a closed layout has no loose ends");
        var q = ClosingSite();
        q.AddWalls(0, 16, 4, 16, 12);
        Check(WallSnap.OpenEnds(q.WallEdges(0, false).ToHashSet()).SequenceEqual(new[] { (16, 12) }), "a wall into the hall has one loose end");

        // 7. the bulldozer preview lists what goes and changes nothing
        var objs = p.Objects.Count; var nd = p.Doors.Count; var nw = p.Walls.Count; var money = p.Money;
        p.AddObject(ObjKind.Ups, 20, 6, 0, 0);
        var pw = p.ErasePreview(EraseKind.Wall, 15, 4, 2, 14, 0);
        Check(pw.Walls.Count == 14 && pw.Doors.Count == 1, $"wall mode: the 14 m wall and the door in it ({pw.Walls.Count}, {pw.Doors.Count})");
        var pr = p.ErasePreview(EraseKind.Room, 20, 6, 1, 1, 0);
        Check(pr.Rooms == 1 && pr.RoomCells.Count == 12 * 14 && pr.Objects.Count == 1, "room mode: the whole UPS room and its UPS");
        var pa = p.ErasePreview(EraseKind.All, 20, 6, 1, 1, 0);
        Check(pa.Objects.Count == 1 && pa.Walls.Count == 0, "everything: objects first, like the bulldozer");
        Check(p.Objects.Count == objs + 1 && p.Doors.Count == nd && p.Walls.Count == nw && p.Money == money, "the preview changes nothing");
        Check(p.ErasePreview(EraseKind.Door, 40, 40, 1, 1, 0).Empty, "nothing under the drag, nothing listed");
        LandWallTests();
    }

    /// <summary>Bug 2026-12-05 (Reinder): all walls of a data hall vanished in one go. Cause: buying land moved buildings and
    /// rooms but not the free walls (or the cells of painted rooms). Also: plan mode must not take real things with a discard.</summary>
    static void LandWallTests()
    {
        // buying land moves the free walls and painted floors with their building
        var s = ClosingSite(BuildingKind.Datacenter);
        s.AddWalls(0, 16, 4, 16, 18);
        s.PaintRoom(RoomType.DataHall, 4, 4, 12, 14, 0, fill: true);
        var size = s.PlotSize;
        s.Grow(Countries.LandSizes.First(l => l > size));
        var d = s.PlotSize - size;
        var b = s.Buildings[0];
        Check(s.Walls.All(w => w.Edges().All(e => { var (p, q) = GameState.Sides(e); return b.Contains(p.x, p.z) && b.Contains(q.x, q.z); })), "the walls moved with the building");
        Check(s.WallEdges(0, false).Contains((16 + d, 4 + d, 0)), $"the wall is where it was, {d} m further in");
        var hall = s.Rooms.First(r => r.Type == RoomType.DataHall);
        Check(hall.CellList().All(c => hall.Contains(c.x, c.z)) && hall.Contains(4 + d, 4 + d) && hall.Area == 12 * 14, "the painted hall moved with its cells");
        Check(s.RepairLandShift() == 0, "nothing to repair after a good land purchase");

        // a save hit by the old bug: walls and cells were left behind; loading puts them back
        var o = ClosingSite(BuildingKind.Datacenter);
        o.AddWalls(0, 16, 4, 16, 18);
        o.PaintRoom(RoomType.DataHall, 4, 4, 12, 14, 0, fill: true);
        var sz = o.PlotSize;
        o.Grow(Countries.LandSizes.First(l => l > sz));
        var dd = o.PlotSize - sz;
        foreach (var w in o.Walls) { w.X -= dd; w.Z -= dd; }
        var h = o.Rooms.First(r => r.Type == RoomType.DataHall);
        var (hx, hz, hw, hd) = (h.X, h.Z, h.W, h.D);
        h.SetCells(h.CellList().Select(c => (c.x - dd, c.z - dd)).ToList());
        (h.X, h.Z, h.W, h.D) = (hx, hz, hw, hd);
        o.Touch();
        Check(!o.WallEdges(0, false).Contains((16 + dd, 4 + dd, 0)), "the broken save has lost its wall");
        Check(o.RepairLandShift() > 0, "the repair finds the left-behind wall and cells");
        Check(o.WallEdges(0, false).Contains((16 + dd, 4 + dd, 0)) && o.Rooms.First(r => r.Type == RoomType.DataHall).Contains(4 + dd, 4 + dd), "and puts them back");
        Check(o.RepairLandShift() == 0, "running it again changes nothing");

        // plan mode: a planned wall across a painted hall, then discard: the hall stays whole
        var p2 = ClosingSite(BuildingKind.Datacenter);
        p2.AddDoor(DoorType.BadgeDouble, 8, 18, 1, 0);
        p2.PaintRoom(RoomType.DataHall, 4, 4, 24, 14, 0, fill: true);
        var before = p2.LayoutIds();
        p2.Planning = true;
        p2.AddWalls(0, 16, 4, 16, 18);
        p2.RefreshRooms();
        p2.Planning = false;
        p2.MarkPlanned(before);
        p2.DiscardPlan();
        p2.Touch(); p2.RefreshRooms();
        Check(p2.Rooms.Where(r => r.Type == RoomType.DataHall).Sum(r => r.Area) == 24 * 14, "discarding a planned wall leaves the whole hall painted");
    }
}
