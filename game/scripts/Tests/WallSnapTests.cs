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
        Check(WallSnap.Join(walls, (8, 10), (14, 10)) == ((8, 10), (14, 10)), "two metres short is left alone (that is on purpose)");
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
    }
}
