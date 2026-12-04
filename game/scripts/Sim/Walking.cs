using System;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>What a person on site is doing right now, for the figure's pose (purely visual).</summary>
public enum Activity { None, Desk, Seat, Coffee, Chat }

/// <summary>
/// Natural walking (people pass): walkers take straight lines across open floor instead of the grid's zigzag steps,
/// everyone keeps an own pace, and office people stroll at an everyday walking speed. What they are doing at a spot
/// (typing at a desk, sitting at a table, chatting) is read from the office life for the figures' poses.
/// </summary>
public partial class Simulation
{
    /// <summary>Office people walk at about 2 m/s at game speed 1 (a stroll in game time), calmer than the working crews.</summary>
    public const double OfficePace = 0.55;
    /// <summary>How far walkers keep from walls and corners when they cut straight across (metres).</summary>
    public const double WalkMargin = 0.22;

    /// <summary>Own walking pace of a person: staff and visitors differ by up to 10 % either way; crews and vehicles keep the set speed.</summary>
    public static double Pace(Agent a)
    {
        if (a.Role is not (Role.Staff or Role.Visitor or Role.Guest) || a.Ride || a.Car) return 1;
        var pace = 0.9 + Mix(a.Id, 0x51ed) % 100 / 100.0 * 0.2;
        // office life (desk, coffee, lunch, meetings) at a stroll; the walk in from the car park stays brisk
        return a.Desk != 0 && a.Phase <= 4 ? pace * OfficePace : pace;
    }

    /// <summary>
    /// Pulls a walker's cell path tight: from each point the walker heads straight for the farthest later point on the
    /// same floor that it can reach in a straight line, keeping <see cref="WalkMargin"/> from walls and only crossing walls
    /// through doors. Floor links (stairs, lifts) stay where they are.
    /// </summary>
    void PullString(Agent a)
    {
        var w = a.Way;
        if (w.Count < 3) return;
        var res = new System.Collections.Generic.List<(double x, double z, int f)>(w.Count);
        double ax = a.X, az = a.Z; var af = a.Floor;
        var i = 0;
        while (i < w.Count)
        {
            // a floor change is kept as it is, with the point before it
            if (w[i].f != af) { res.Add(w[i]); ax = w[i].x; az = w[i].z; af = w[i].f; i++; continue; }
            var best = i;
            for (var j = i + 1; j < w.Count && j <= i + 14; j++)
            {
                if (w[j].f != af) break;
                if (Straight(af, ax, az, w[j].x, w[j].z)) best = j;
            }
            res.Add(w[best]);
            ax = w[best].x; az = w[best].z;
            i = best + 1;
        }
        w.Clear();
        w.AddRange(res);
    }

    /// <summary>Whether a walker can go straight from a to b on a floor, with a margin around them.</summary>
    bool Straight(int f, double ax, double az, double bx, double bz)
    {
        var len = Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
        var n = Math.Max(1, (int)Math.Ceiling(len / 0.1));
        Span<int> px = stackalloc int[4], pz = stackalloc int[4];
        for (var k = 0; k <= n; k++)
        {
            var t = k / (double)n;
            var x = ax + (bx - ax) * t; var z = az + (bz - az) * t;
            for (var o = 0; o < 4; o++)
            {
                var cx = (int)Math.Floor(x + (o % 2 == 0 ? -WalkMargin : WalkMargin));
                var cz = (int)Math.Floor(z + (o < 2 ? -WalkMargin : WalkMargin));
                if (k > 0 && (cx != px[o] || cz != pz[o]) && !Nav.CanStep(px[o], pz[o], cx, cz, f)) return false;
                px[o] = cx; pz[o] = cz;
            }
        }
        return true;
    }

    /// <summary>What a person is doing at the spot they reached: at their desk, on a chair, at the coffee machine or with a colleague.</summary>
    public Activity ActivityOf(Agent a)
    {
        // round Z1: a group's leader talks at a stop, the others have a drink in the canteen
        if (a.Role == Role.Guest) return a.Moving ? Activity.None : a.Working ? Activity.Chat : a.Stay > 0 ? Activity.Coffee : Activity.None;
        if (a.Role != Role.Staff || a.Moving) return Activity.None;
        var (x, z) = Cell(a);
        var here = S.ObjectAt(x, z, a.Floor);
        // staff at a fixed post with a chair: the guard at the monitors, the receptionist, NOC/SOC at their consoles
        if (a.Desk == 0) return a.AtPost && a.Phase == 2 && here?.Kind == ObjKind.Chair ? Activity.Desk : Activity.None;
        if (a.Phase == 2) return here?.Kind == ObjKind.Chair ? Activity.Desk : Activity.None;
        if (a.Phase != 4) return Activity.None;
        if (here != null && Catalog.IsSeat(here.Kind)) return Activity.Seat;
        if (CoffeeSpots().Any(c => c.x == x && c.z == z && c.f == a.Floor)) return Activity.Coffee;
        return Activity.Chat;
    }

    /// <summary>
    /// Office people on a break like company: now and then someone walks up to a colleague who is already standing
    /// somewhere and joins them for a chat (both stay a little longer).
    /// </summary>
    bool JoinColleague(Agent a)
    {
        var mates = Agents.Where(m => m != a && m.Desk != 0 && m.Phase == 4 && m.Timer > 0.08 && m.Floor >= 0
                                      && S.ObjectAt((int)Math.Floor(m.X), (int)Math.Floor(m.Z), m.Floor) == null).ToList();
        if (mates.Count == 0) return false;
        var m = mates[_rng.Next(mates.Count)];
        var (mx, mz) = Cell(m);
        var taken = Agents.Where(o => o != a && o.Desk != 0).Select(o => (o.Goal.x, o.Goal.z)).ToHashSet();
        foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) }.OrderBy(_ => _rng.Next()))
        {
            int x = mx + dx, z = mz + dz;
            if (!Nav.Walkable(x, z, m.Floor) || !Nav.CanStep(mx, mz, x, z, m.Floor) || S.ObjectAt(x, z, m.Floor) != null || taken.Contains((x, z))) continue;
            if (!SendTo(a, (x, z, m.Floor, Math.Atan2(-dx, -dz)), 0.15 + _rng.NextDouble() * 0.25)) return false;
            m.Timer += 0.12;
            return true;
        }
        return false;
    }
}
