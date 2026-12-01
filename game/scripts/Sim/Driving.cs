using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>
/// How trucks and cars drive (playtest): along the lane of the road, through bends in arcs instead of square corners,
/// slower in a bend and picking up speed after it, and backing up to a loading dock in a curve from a side road like a
/// real lorry driver. Every arc is checked against the paving, so no vehicle cuts over grass or through a fence.
/// </summary>
public partial class Simulation
{
    /// <summary>Turning radius a truck and a car aim for in a bend (tighter where the road does not allow it).</summary>
    public const double TruckTurn = 7.5, CarTurn = 4.5;
    /// <summary>Half the width that must stay on paving through an arc.</summary>
    public const double TruckMargin = 0.9, CarMargin = 0.7;
    /// <summary>Slowest share of full speed in a sharp bend, and the speed share while backing up.</summary>
    public const double BendSpeed = 0.4, ReverseSpeed = 0.35;

    /// <summary>A drive with its corners rounded for this kind of vehicle, as waypoints on the ground floor.</summary>
    List<(double x, double z, int f)> Smooth(IReadOnlyList<(double x, double z)> pts, bool truck) =>
        Nav.Round(pts, truck ? TruckTurn : CarTurn, truck ? TruckMargin : CarMargin).Select(p => (p.x, p.z, 0)).ToList();

    /// <summary>
    /// The point <paramref name="reach"/> metres further along the way still to drive (past its end straight on), seen
    /// from where the vehicle is now: where the trailer's rear runs while backing up, as the trailer leads the way.
    /// </summary>
    public static (double x, double z) AheadOnWay(Agent a, double reach)
    {
        double px = a.X, pz = a.Z, left = reach, lx = 0, lz = 0;
        for (var i = a.WayI; i < a.Way.Count; i++)
        {
            var (tx, tz, _) = a.Way[i];
            var seg = Math.Sqrt((tx - px) * (tx - px) + (tz - pz) * (tz - pz));
            if (seg < 1e-9) continue;
            lx = (tx - px) / seg; lz = (tz - pz) / seg;
            if (seg >= left) return (px + lx * left, pz + lz * left);
            left -= seg; px = tx; pz = tz;
        }
        if (lx == 0 && lz == 0) { lx = -Math.Sin(a.Heading); lz = -Math.Cos(a.Heading); }
        return (px + lx * left, pz + lz * left);
    }

    public static bool Reversing(Agent a) => a.ReverseFrom >= 0 && a.WayI >= a.ReverseFrom || a.WayI < a.ReverseTo;

    /// <summary>
    /// Share of full speed for what lies ahead: the more the way turns within the next few metres, the slower.
    /// Backing up is always slow.
    /// </summary>
    double SpeedShare(Agent a)
    {
        if (Reversing(a)) return ReverseSpeed;
        var truck = a.Role == Role.Truck;
        var look = truck ? 14.0 : 9.0;
        // a bend of this radius or wider is taken at full speed; tighter ones slower (sqrt of the radius, as with grip)
        var easy = truck ? 30.0 : 18.0;
        double px = a.X, pz = a.Z, hx = Math.Sin(a.Heading), hz = Math.Cos(a.Heading), travelled = 0, prevLen = 1, share = 1;
        for (var i = a.WayI; i < a.Way.Count && travelled < look; i++)
        {
            if (a.ReverseFrom >= 0 && i >= a.ReverseFrom) { share = Math.Min(share, ReverseSpeed + (1 - ReverseSpeed) * travelled / look); break; }
            var (tx, tz, _) = a.Way[i];
            var seg = Math.Sqrt((tx - px) * (tx - px) + (tz - pz) * (tz - pz));
            if (seg < 1e-6) continue;
            double nx = (tx - px) / seg, nz = (tz - pz) / seg;
            var ang = Math.Acos(Math.Clamp(hx * nx + hz * nz, -1, 1));
            if (ang > 1e-3)
            {
                var radius = Math.Clamp(Math.Min(prevLen, seg), 0.5, 2) / ang;
                var bend = Math.Max(BendSpeed, Math.Min(1, Math.Sqrt(radius / easy)));
                // brake in time: the further away the bend, the less it holds the speed down now
                share = Math.Min(share, bend + (1 - bend) * travelled / look);
            }
            travelled += seg; px = tx; pz = tz; hx = nx; hz = nz; prevLen = seg;
        }
        return share;
    }

    /// <summary>Speed to drive at now: the share for the bend ahead, never faster than allowed, picking up speed gently.</summary>
    double Throttle(Agent a, double full, double allowed, double dt)
    {
        var want = Math.Min(full * SpeedShare(a), allowed);
        // from standstill to full speed in about two game minutes; braking is immediate
        var accel = full / 0.035;
        a.Speed = a.Speed < 0 ? want : Math.Min(want, a.Speed + accel * dt);
        return Math.Max(a.Speed, 0);
    }

    /// <summary>
    /// The way in for a truck to a loading bay: forwards past the dock into a side road (or the far part of the apron),
    /// then backing round in an arc onto the line of the door and straight back to it. Returns the cell path driven
    /// forwards, the forward lane and the reversing points, or null when there is no room for that (the truck then turns
    /// on the apron as before).
    /// </summary>
    (List<Pt> path, List<(double x, double z)> lane, List<(double x, double z)> back)? DockApproach((int x, int z) apron, List<(int x, int z)> entries)
    {
        if (ParkSpot(apron) is not { } spot) return null;
        double ox = Math.Sin(spot.heading), oz = Math.Cos(spot.heading);
        (double x, double z) sp = (spot.x, spot.z);
        var tried = 0;
        // candidate places to drive to, off the dock's line: nearest first
        var cands = new List<(int x, int z, double score)>();
        for (var z = 0; z < S.PlotSize; z++)
            for (var x = 0; x < S.PlotSize; x++)
            {
                if (!Nav.TruckCell(x, z)) continue;
                double rx = x + 0.5 - sp.x, rz = z + 0.5 - sp.z;
                var along = rx * ox + rz * oz; var across = Math.Abs(rx * oz - rz * ox);
                if (along < 3.5 || along > 18 || across < 6 || across > 15 || Nav.InBay(x + 0.5, z + 0.5)) continue;
                cands.Add((x, z, along + Math.Abs(across - 9) + (S.SurfaceAt(x, z) == Surface.Parking ? 8 : 0)));
            }
        foreach (var c in cands.OrderBy(c => c.score))
        {
            if (++tried > 24) break;
            var path = Nav.FindOnFloor(entries, 0, (x, z) => x == c.x && z == c.z, NavMode.Truck);
            if (path == null || path.Count < 2) continue;
            var lane = Nav.CenterLane(path);
            if (lane.Count < 2) continue;
            // the leg (one of the last few) that crosses the dock's line and runs on well past it
            (double x, double z) q = default, C = default;
            double k = 0, away = 0;
            var cut = -1;
            for (var j = lane.Count - 2; j >= Math.Max(0, lane.Count - 5) && cut < 0; j--)
            {
                var p0 = lane[j]; var p1 = lane[j + 1];
                var len = Math.Sqrt((p1.x - p0.x) * (p1.x - p0.x) + (p1.z - p0.z) * (p1.z - p0.z));
                if (len < 3) continue;
                double dx = (p1.x - p0.x) / len, dz = (p1.z - p0.z) / len;
                if (Math.Abs(dx * ox + dz * oz) > 0.15) continue;
                k = (p0.x - sp.x) * ox + (p0.z - sp.z) * oz;
                C = (sp.x + ox * k, sp.z + oz * k);
                var a0 = (p0.x - C.x) * dx + (p0.z - C.z) * dz; var a1 = (p1.x - C.x) * dx + (p1.z - C.z) * dz;
                if (k < 2.5 || a0 > 0.5 || a1 < 3.5) continue;
                away = Math.Min(a1, TruckTurn + 3);
                q = (C.x + dx * away, C.z + dz * away);
                // a side road at least as wide as the truck
                if (!Nav.SegmentClear(C.x, C.z, q.x, q.z, Nav.HalfWidth + 0.15)) continue;
                cut = j;
            }
            if (cut < 0) continue;
            lane = lane.Take(cut + 1).ToList();
            lane.Add(q);
            var reach = Nav.ArcReach(q, C, sp, 1);
            List<(double x, double z, double hx, double hz)> arc = null;
            for (var r = Math.Min(TruckTurn, Math.Min(away, k) * 0.95 / reach); r >= 2.0; r *= 0.85)
            {
                var cand = Nav.Arc(q, C, sp, r);
                if (cand != null && cand.All(p => Nav.Clear(p.x, p.z, p.hx, p.hz, TruckMargin * 0.8))) { arc = cand; break; }
            }
            if (arc == null) continue;
            if (!Nav.SegmentClear(arc[^1].x, arc[^1].z, sp.x, sp.z, TruckMargin * 0.8)) continue;
            var back = arc.Select(p => (p.x, p.z)).ToList();
            back.Add(sp);
            return (path, lane, back);
        }
        return null;
    }

    /// <summary>
    /// The aisle in front of a parking bay: the unit vector from the bay towards the aisle, and the point a car
    /// steers in from (the middle of the aisle where there is room). Null when neither end of the bay opens onto an aisle.
    /// </summary>
    (double dx, double dz, double x, double z)? BayMouth(ParkingLayout.Bay bay)
    {
        double ux = Math.Sin(bay.Yaw), uz = Math.Cos(bay.Yaw);
        foreach (var sg in new[] { 1, -1 })
        {
            double dx = ux * sg, dz = uz * sg;
            // across the aisle from the end of the bay to its far kerb (or 6 m), and take the middle
            double from = -1, to = -1;
            for (var d = bay.Depth / 2 + 0.3; d <= bay.Depth / 2 + 6.01; d += 0.3)
            {
                double x = bay.X + dx * d, z = bay.Z + dz * d;
                if (!Nav.Drivable(x, z) || Nav.InBay(x, z) || x < 0 || z < 0 || x >= S.PlotSize || z >= S.PlotSize) { if (from > 0) break; if (d > bay.Depth / 2 + 1.5) break; continue; }
                if (from < 0) from = d;
                to = d;
            }
            if (from > 0 && to - from >= 1.4)
            {
                var mid = (from + to) / 2;
                return (dx, dz, bay.X + dx * mid, bay.Z + dz * mid);
            }
        }
        return null;
    }

    /// <summary>
    /// The way off the site from where a vehicle stands: forwards along the road (with a loop to turn round where it
    /// points the wrong way and there is room), then out onto the street.
    /// </summary>
    List<(double x, double z, int f)> WayOut(Agent a, bool truck)
    {
        var entries = Entries().ToHashSet();
        var cell = Cell(a);
        double hx = Math.Sin(a.Heading), hz = Math.Cos(a.Heading);
        var start = new List<(double x, double z)> { (a.X, a.Z) };
        var path = entries.Count == 0 ? null : Nav.FindOnFloor(new[] { cell }, 0, (x, z) => entries.Contains((x, z)), NavMode.Truck);
        var lane = path == null ? new List<(double x, double z)>() : Nav.CenterLane(path);
        // pointing away from the way out: drive a loop round to turn, where the paving allows one
        if (lane.Count > 0)
        {
            var first = lane.FirstOrDefault(p => Math.Abs(p.x - a.X) + Math.Abs(p.z - a.Z) > 1.5);
            if (first != default && (first.x - a.X) * hx + (first.z - a.Z) * hz < -0.3 * Math.Sqrt((first.x - a.X) * (first.x - a.X) + (first.z - a.Z) * (first.z - a.Z))
                && TurnLoop(a, truck) is { } loop)
            {
                start.AddRange(loop);
                var (ex, ez) = loop[^1];
                var path2 = Nav.FindOnFloor(new[] { ((int)Math.Floor(ex), (int)Math.Floor(ez)) }, 0, (x, z) => entries.Contains((x, z)), NavMode.Truck);
                if (path2 != null) lane = Nav.CenterLane(path2);
            }
        }
        // points of the lane right next to where the vehicle stands are skipped: it steers for the lane further on
        var (sx0, sz0) = start[^1];
        while (lane.Count > 1 && Math.Sqrt((lane[0].x - sx0) * (lane[0].x - sx0) + (lane[0].z - sz0) * (lane[0].z - sz0)) < 4
               && Nav.SegmentClear(sx0, sz0, lane[1].x, lane[1].z, (truck ? TruckMargin : CarMargin) * 0.7))
            lane.RemoveAt(0);
        // pointing across the way out: pull forward a little before steering round
        if (start.Count == 1 && lane.Count > 0)
        {
            var first = lane.FirstOrDefault(p => Math.Abs(p.x - a.X) + Math.Abs(p.z - a.Z) > 1.5);
            if (first != default)
            {
                double fx = first.x - a.X, fz = first.z - a.Z; var fl = Math.Sqrt(fx * fx + fz * fz);
                var ahead = Math.Min(3.0, fl * 0.5);
                if ((fx * hx + fz * hz) / fl < 0.95 && Nav.SegmentClear(a.X, a.Z, a.X + hx * ahead, a.Z + hz * ahead, truck ? TruckMargin * 0.7 : CarMargin * 0.7))
                    start.Add((a.X + hx * ahead, a.Z + hz * ahead));
            }
        }
        start.AddRange(lane);
        var exit = lane.Count > 0 ? lane[^1].x : a.X;
        start.Add((exit, S.PlotSize + 0.5));
        start.Add((exit, S.PlotSize + 3.2));
        start.Add((S.PlotSize + 40, S.PlotSize + 3.2));
        // the first leg starts in the direction the vehicle points
        var res = Smooth(start, truck);
        if (res.Count > 0 && Math.Abs(res[0].x - a.X) + Math.Abs(res[0].z - a.Z) < 1e-6) res.RemoveAt(0);
        return res;
    }

    /// <summary>A U-turn loop from where the vehicle stands, ending beside it pointing the other way; null when it does not fit.</summary>
    List<(double x, double z)> TurnLoop(Agent a, bool truck)
    {
        double hx = Math.Sin(a.Heading), hz = Math.Cos(a.Heading);
        foreach (var r in truck ? new[] { 6.0, 5.0, 4.0, 3.2 } : new[] { 4.0, 3.0, 2.4 })
            foreach (var side in new[] { 1, -1 })
            {
                // the centre of the loop on one side, the loop runs forwards and round through 180 degrees
                double nx = -hz * side, nz = hx * side;
                double cx = a.X + nx * r, cz = a.Z + nz * r;
                var pts = new List<(double x, double z)>();
                var ok = true;
                var steps = (int)Math.Ceiling(Math.PI * r / 0.5);
                for (var j = 1; j <= steps && ok; j++)
                {
                    var phi = Math.PI * j / steps;
                    double c = Math.Cos(phi), s = Math.Sin(phi);
                    double dx = hx * c + nx * s, dz = hz * c + nz * s;
                    double mx = nx * c - hx * s, mz = nz * c - hz * s;
                    double px = cx - mx * r, pz = cz - mz * r;
                    ok = Nav.Clear(px, pz, dx, dz, (truck ? TruckMargin : CarMargin) * 0.7);
                    pts.Add((px, pz));
                }
                if (ok) return pts;
            }
        return null;
    }
}
