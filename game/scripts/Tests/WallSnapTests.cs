using System.Linq;
using DatacenterArchitect.Sim;

namespace DatacenterArchitect.Tests;

/// <summary>Forgiving walls and doors (Reinder, 2026-12-03): walls join the wall they stop next to, doors slide onto a wall.</summary>
public static partial class TestRunner
{
    static void WallSnapTests()
    {
        var s = GameState.New(new NewGameOptions { Difficulty = 0, AiCompetitors = false, Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
        s.AddBuilding(BuildingKind.Datacenter, 4, 4, 24, 14, 1);
        s.AddWalls(0, 16, 4, 16, 18);
        var walls = s.WallEdges(0, false);

        // corners: a corner on a wall wins when the cursor is near it, otherwise the nearest corner
        Check(WallSnap.SnapCorner(walls, 16.6f, 10.2f) == (16, 10), "a corner on the wall close by wins over the nearest free corner");
        Check(WallSnap.SnapCorner(walls, 17.2f, 10.1f) == (17, 10), "away from walls the nearest corner is used");
        Check(WallSnap.SnapCorner(walls, 9.4f, 4.3f) == (9, 4), "the facade counts as a wall");

        // auto-join: an end one metre short of a wall is stretched to it, at both ends
        Check(WallSnap.Join(walls, (8, 10), (15, 10)) == ((8, 10), (16, 10)), "a wall stopping one metre short of the cross wall is joined to it");
        Check(WallSnap.Join(walls, (5, 10), (15, 10)) == ((4, 10), (16, 10)), "both ends join: the facade and the cross wall");
        Check(WallSnap.Join(walls, (15, 10), (5, 10)) == ((16, 10), (4, 10)), "dragging the other way joins too");
        Check(WallSnap.Join(walls, (8, 10), (14, 10)) == ((8, 10), (16, 10)), "two metres short is joined too (playtest 2026-12-05)");
        Check(WallSnap.Join(walls, (8, 10), (13, 10)) == ((8, 10), (13, 10)), "three metres short is left alone (that is on purpose)");
        Check(WallSnap.Join(walls, (8, 10), (16, 10)) == ((8, 10), (16, 10)), "an end on a wall stays");
        Check(WallSnap.Join(walls, (8, 10), (15, 11)) == ((8, 10), (16, 10)), "a sideways wobble at the end does not leave the line");
        Check(WallSnap.Join(walls, (10, 5), (10, 17)) == ((10, 4), (10, 18)), "a wall across the hall joins both facades");
        var (ja, jb) = WallSnap.Join(walls, (5, 10), (15, 10));
        Check(s.AddWalls(0, ja.x, ja.z, jb.x, jb.z).Count == 1, "the joined wall goes up");
        var after = s.WallEdges(0, false);
        Check(after.Contains((4, 10, 1)) && after.Contains((15, 10, 1)), "the joined wall closes the gaps at both ends");
        { var m = s.Spaces(0, false); Check(m.At(5, 5) != 0 && m.At(5, 5) != m.At(5, 15), "the joined wall closes off a space"); }

        // the mouse ray: pointing at the wall top hits the wall, not the floor a metre behind it
        var hit = WallSnap.OnWall(after, (15.2f, 12.3f), (16.6f, 12.3f));
        Check(hit is { } h && h.edge == (16, 12, 0) && System.MathF.Abs(h.at.x - 16) < 0.01f, "the ray from the wall top down meets the wall it passes");
        Check(WallSnap.OnWall(after, (11.2f, 14.3f), (12.4f, 14.3f)) == null, "a ray over open floor meets no wall");

        // doors slide onto the nearest wall where they fit
        walls = s.WallEdges(0, false);
        var doorEdges = s.Doors.SelectMany(d => d.Edges()).ToHashSet();
        bool Fits(Door d) => WallSnap.Fits(d, walls, doorEdges);
        var d1 = WallSnap.SnapDoor(DoorType.Single, 1, 0, 16.4f, 13.5f, Fits);
        Check(d1 != null && d1.Dir == 0 && d1.X == 16 && d1.Z == 13, "a door next to the wall snaps onto it");
        var d2 = WallSnap.SnapDoor(DoorType.Single, 1, 0, 15.2f, 13.5f, Fits);
        Check(d2 != null && d2.X == 16 && d2.Z == 13, "a door aimed most of a metre off the wall still finds it");
        Check(WallSnap.SnapDoor(DoorType.Single, 1, 0, 22.5f, 14.5f, Fits) == null, "in the middle of a room there is nothing to snap to");
        var dd = WallSnap.SnapDoor(DoorType.Double, 2, 0, 16.3f, 13.1f, Fits);
        Check(dd != null && dd.Dir == 0 && dd.X == 16 && dd.Edges().Contains((16, 13, 0)), "a double door centres on the cursor along the wall");
        var x = WallSnap.SnapDoor(DoorType.Double, 2, 0, 10.5f, 10.4f, Fits);
        Check(x != null && x.Dir == 1 && x.Z == 10 && x.Edges().All(walls.Contains), "a door finds the new wall too");
        s.AddDoor(DoorType.Single, 16, 13, 0, 0);
        doorEdges = s.Doors.SelectMany(d => d.Edges()).ToHashSet();
        var d3 = WallSnap.SnapDoor(DoorType.Single, 1, 0, 16.2f, 13.4f, Fits);
        Check(d3 != null && d3.X == 16 && (d3.Z == 12 || d3.Z == 14), "a taken spot slides the door to the free spot next to it");
        Check(s.CanDoor(d3) == null, "and the game agrees it can go there");

        WallBoxTests();
    }

    /// <summary>Walls as a box (Reinder, 2026-12-03): corner to corner gives every missing side and a door on offer.</summary>
    static void WallBoxTests()
    {
        Check(GameState.WallBox(5, 5, 6, 12) == null, "a drag one metre wide stays a straight wall");
        Check(GameState.WallBox(9, 12, 5, 5) == (5, 5, 4, 7), "corner to corner (any direction) is a box");
        Check(GameState.WallDragEdges(5, 5, 9, 12).Count == 2 * (4 + 7), "a box has all four sides");

        var s = GameState.New(new NewGameOptions { Difficulty = 0, AiCompetitors = false, Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
        s.AddBuilding(BuildingKind.Office, 4, 4, 20, 12, 1);
        s.AddRoom(RoomType.Corridor, 4, 9, 20, 2, 0);
        s.AddDoor(DoorType.Double, 10, 16, 1, 0);
        // a box against the corridor wall: only three new sides, the corridor side already stands
        var walls = s.WallEdges(0, false);
        var box = GameState.WallDragEdges(8, 4, 13, 9).Where(e => !walls.Contains(e)).ToList();
        Check(box.Count == 5 + 5, "against the corridor and the facade only two sides are new: " + box.Count);
        var box2 = GameState.WallDragEdges(8, 11, 14, 14).Where(e => !walls.Contains(e)).ToList();
        Check(box2.Count == 6 + 3 + 3, "a box off the facade against the corridor gets its three missing sides: " + box2.Count);
        Check(s.AddWallEdges(0, box2).Count == 3, "three new walls go up");
        Check(s.BoxDoorType(9, 12) == DoorType.Single, "an office box gets a single door");
        var door = s.SuggestDoor(0, 8, 11, 6, 3, DoorType.Single);
        Check(door != null && door.Dir == 1 && door.Z == 11 && door.X >= 9 && door.X <= 12, $"the door opens onto the corridor, in the middle of that side ({door?.X},{door?.Z},{door?.Dir})");
        Check(s.CanDoor(door) == null, "the offered door can be placed");
        s.AddDoor(door.Type, door.X, door.Z, door.Dir, 0);
        Check(s.SuggestDoor(0, 8, 11, 6, 3, DoorType.Single) == null, "a box that has its door gets no second offer");

        // in a datacenter the box offers a double door; a box in the open hall opens onto the open floor
        var t = GameState.New(new NewGameOptions { Difficulty = 0, AiCompetitors = false, Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
        t.AddBuilding(BuildingKind.Datacenter, 4, 4, 24, 14, 1);
        Check(t.BoxDoorType(10, 10) == DoorType.Double, "a datacenter box gets a double door (racks go through)");
        var edges = GameState.WallDragEdges(10, 8, 16, 13);
        Check(t.AddWallEdges(0, edges).Count == 4, "a box in the open hall puts up four walls");
        var dd = t.SuggestDoor(0, 10, 8, 6, 5, DoorType.Double);
        Check(dd != null && t.CanDoor(dd) == null && dd.Edges().All(e => edges.Contains(e)), "and offers a double door in one of them");

        // the corner of a painted hall with rows of racks next to it (the screenshot demo)
        var g = GameState.New(new NewGameOptions { Difficulty = 0, AiCompetitors = false, Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
        g.AddBuilding(BuildingKind.Datacenter, 4, 4, 24, 14, 1);
        g.AddWalls(0, 16, 4, 16, 18);
        g.PaintRoom(RoomType.DataHall, 4, 4, 12, 14, 0, fill: true);
        g.Touch(); g.RefreshRooms();
        for (var x = 6; x <= 13; x++) { g.AddObject(ObjKind.Rack, x, 8, 0, 0); g.AddObject(ObjKind.Rack, x, 12, 2, 0); }
        g.AddObject(ObjKind.Crah, 5, 16, 0, 0);
        var corner = GameState.WallDragEdges(4, 13, 10, 18).Where(e => !g.WallEdges(0, false).Contains(e)).ToList();
        Check(g.AddWallEdges(0, corner).Count == 2, "a box in the hall's corner adds two walls");
        var cd = g.SuggestDoor(0, 4, 13, 6, 5, g.BoxDoorType(4, 13));
        Check(cd != null && g.CanDoor(cd) == null, $"the corner box gets a door offer ({cd?.X},{cd?.Z},{cd?.Dir})");
    }
}
