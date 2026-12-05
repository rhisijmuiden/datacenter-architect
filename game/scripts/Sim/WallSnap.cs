using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>
/// Forgiving wall and door placement (Reinder, 2026-12-03: "a new wall skips the block where it meets the other wall,
/// and I keep wiggling the mouse before a door turns green"). Everything here works on grid corners and cell edges, so
/// it is plain sim code the tests can drive.
/// <list type="bullet">
/// <item><see cref="OnWall"/> finds the wall the mouse ray actually touches (the walls are drawn 1.5 m tall in the build
/// view, so the ground point under the cursor lies a metre or more behind the wall top the player points at).</item>
/// <item><see cref="SnapCorner"/> prefers a corner on an existing wall when the cursor is near one.</item>
/// <item><see cref="Join"/> stretches a drawn wall by one metre when that closes the gap to a wall it stops just short of.</item>
/// <item><see cref="SnapDoor"/> slides a door onto the nearest stretch of wall where it fits.</item>
/// </list>
/// </summary>
public static class WallSnap
{
    /// <summary>How close (metres) the cursor must be to a corner on a wall for that corner to win over the nearest corner.</summary>
    public const float CornerReach = 0.7f;
    /// <summary>How far (metres) a door may slide from the cursor to find a spot where it fits.</summary>
    public const float DoorReach = 1.6f;
    /// <summary>Half the thickness used to hit a wall with the mouse ray (inner walls are 0.14 m, facades 0.25 m).</summary>
    public const float HitHalf = 0.16f;
    /// <summary>How many metres short of another wall a dragged wall may stop and still be joined to it (Reinder, 2026-12-05:
    /// "I keep missing the last piece of wall"; was 1 m).</summary>
    public const int JoinReach = 2;

    /// <summary>The four edges that meet at grid corner (x, z).</summary>
    public static IEnumerable<(int x, int z, int dir)> EdgesAt(int x, int z)
    {
        yield return (x, z, 0);
        yield return (x, z - 1, 0);
        yield return (x, z, 1);
        yield return (x - 1, z, 1);
    }

    /// <summary>Whether a wall (or facade) touches grid corner (x, z), not counting the given edges.</summary>
    public static bool Touches(ISet<(int x, int z, int dir)> walls, int x, int z, ICollection<(int x, int z, int dir)> except = null)
    {
        foreach (var e in EdgesAt(x, z))
            if (walls.Contains(e) && (except == null || !except.Contains(e))) return true;
        return false;
    }

    /// <summary>The wall edge a point lies on (within <see cref="HitHalf"/> of its centre line), or null.</summary>
    public static (int x, int z, int dir)? EdgeAt(ISet<(int x, int z, int dir)> walls, float px, float pz)
    {
        var rx = (int)MathF.Round(px); var rz = (int)MathF.Round(pz);
        (int x, int z, int dir)? best = null; var bestD = float.MaxValue;
        if (MathF.Abs(px - rx) < HitHalf && walls.Contains((rx, (int)MathF.Floor(pz), 0))) { best = (rx, (int)MathF.Floor(pz), 0); bestD = MathF.Abs(px - rx); }
        if (MathF.Abs(pz - rz) < HitHalf && walls.Contains(((int)MathF.Floor(px), rz, 1)) && MathF.Abs(pz - rz) < bestD) best = ((int)MathF.Floor(px), rz, 1);
        return best;
    }

    /// <summary>
    /// Where the mouse ray meets a wall. <paramref name="top"/> is the ray's point at wall-top height, <paramref name="ground"/>
    /// at floor height (x, z each). The ray is walked from the top down; the first spot inside a wall comes back, pulled onto
    /// the wall's centre line, together with that edge. Null when the ray passes no wall.
    /// </summary>
    public static ((float x, float z) at, (int x, int z, int dir) edge)? OnWall(ISet<(int x, int z, int dir)> walls, (float x, float z) top, (float x, float z) ground)
    {
        var len = MathF.Sqrt((ground.x - top.x) * (ground.x - top.x) + (ground.z - top.z) * (ground.z - top.z));
        var steps = Math.Clamp((int)MathF.Ceiling(len / 0.05f), 1, 400);
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var x = top.x + (ground.x - top.x) * t; var z = top.z + (ground.z - top.z) * t;
            if (EdgeAt(walls, x, z) is not { } e) continue;
            return (e.dir == 0 ? (e.x, z) : (x, e.z), e);
        }
        return null;
    }

    /// <summary>The grid corner a wall drag starts or ends at: the nearest corner, unless a corner on an existing wall lies
    /// within <see cref="CornerReach"/> (then the closest of those).</summary>
    public static (int x, int z) SnapCorner(ISet<(int x, int z, int dir)> walls, float px, float pz)
    {
        var near = ((int)MathF.Round(px), (int)MathF.Round(pz));
        (int x, int z)? best = null; var bestD = CornerReach;
        for (var x = near.Item1 - 1; x <= near.Item1 + 1; x++)
            for (var z = near.Item2 - 1; z <= near.Item2 + 1; z++)
            {
                var d = MathF.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z));
                if (d <= bestD && Touches(walls, x, z)) { best = (x, z); bestD = d; }
            }
        return best ?? near;
    }

    /// <summary>
    /// Auto-join: a wall dragged from corner a to corner b (along the longer direction, like <see cref="GameState.WallLine"/>)
    /// whose end stops up to <see cref="JoinReach"/> metres short of another wall is stretched to meet it, at either end. An end that already
    /// touches a wall stays where it is. Returns the (possibly moved) corners.
    /// </summary>
    public static ((int x, int z) a, (int x, int z) b) Join(ISet<(int x, int z, int dir)> walls, (int x, int z) a, (int x, int z) b)
    {
        var alongX = Math.Abs(b.x - a.x) >= Math.Abs(b.z - a.z);
        // the line is straight: the end takes the start's row (or column)
        if (alongX) b = (b.x, a.z); else b = (a.x, b.z);
        var line = GameState.WallLine(a.x, a.z, b.x, b.z).ToHashSet();
        if (line.Count == 0) return (a, b);
        var step = alongX ? (Math.Sign(b.x - a.x), 0) : (0, Math.Sign(b.z - a.z));
        (int x, int z) Stretch((int x, int z) end, int sign)
        {
            if (Touches(walls, end.x, end.z, line)) return end;
            var at = end;
            for (var k = 1; k <= JoinReach; k++)
            {
                var next = (x: at.x + sign * step.Item1, z: at.z + sign * step.Item2);
                var extra = GameState.WallLine(at.x, at.z, next.x, next.z);
                // only across open floor: never through a wall that already runs along the line
                if (extra.Count != 1 || walls.Contains(extra[0])) return end;
                if (Touches(walls, next.x, next.z)) return next;
                at = next;
            }
            return end;
        }
        return (Stretch(a, -1), Stretch(b, 1));
    }

    /// <summary>
    /// Loose wall ends: grid corners where exactly one wall edge ends and nothing else meets it. The wall tool marks them, so
    /// a gap that keeps a room open is easy to see.
    /// </summary>
    public static List<(int x, int z)> OpenEnds(ISet<(int x, int z, int dir)> walls)
    {
        var count = new Dictionary<(int x, int z), int>();
        foreach (var e in walls)
        {
            var (a, b) = e.dir == 0 ? ((e.x, e.z), (e.x, e.z + 1)) : ((e.x, e.z), (e.x + 1, e.z));
            count[a] = count.GetValueOrDefault(a) + 1;
            count[b] = count.GetValueOrDefault(b) + 1;
        }
        return count.Where(kv => kv.Value == 1).Select(kv => kv.Key).OrderBy(c => c.x).ThenBy(c => c.z).ToList();
    }

    /// <summary>Whether a door could stand here as far as the walls go: every edge is a wall without another door on it.</summary>
    public static bool Fits(Door d, ISet<(int x, int z, int dir)> walls, ISet<(int x, int z, int dir)> doorEdges) =>
        d.Edges().All(e => walls.Contains(e) && !doorEdges.Contains(e));

    /// <summary>
    /// Door positions near the cursor, best first: every way to put a door of width <paramref name="w"/> on the wall lines
    /// around (px, pz), scored by the distance from the cursor to the door's middle (being off the wall line counts double,
    /// sliding along it counts once). Only positions within <see cref="DoorReach"/>.
    /// </summary>
    public static IEnumerable<Door> Candidates(DoorType type, int w, int floor, float px, float pz)
    {
        var list = new List<(Door d, float score)>();
        var cx = (int)MathF.Floor(px); var cz = (int)MathF.Floor(pz);
        for (var line = (int)MathF.Round(px) - 1; line <= (int)MathF.Round(px) + 1; line++)
            for (var s = cz - w - 1; s <= cz + 2; s++)
                list.Add((new Door { Type = type, Dir = 0, X = line, Z = s, Floor = floor }, 2 * MathF.Abs(px - line) + MathF.Abs(pz - (s + w / 2f))));
        for (var line = (int)MathF.Round(pz) - 1; line <= (int)MathF.Round(pz) + 1; line++)
            for (var s = cx - w - 1; s <= cx + 2; s++)
                list.Add((new Door { Type = type, Dir = 1, X = s, Z = line, Floor = floor }, 2 * MathF.Abs(pz - line) + MathF.Abs(px - (s + w / 2f))));
        return list.Where(c => c.score <= DoorReach * 2).OrderBy(c => c.score).Select(c => c.d);
    }

    /// <summary>
    /// The door spot nearest the cursor where the door fits (<paramref name="ok"/> decides, e.g. a fit or a door that can be
    /// swapped), or null when there is none within reach.
    /// </summary>
    public static Door SnapDoor(DoorType type, int w, int floor, float px, float pz, Func<Door, bool> ok) =>
        Candidates(type, w, floor, px, pz).FirstOrDefault(ok);
}
