using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

public enum NavMode { Walk, Carry, Truck }

public readonly record struct Pt(int X, int Z, int F);

/// <summary>
/// Grid pathfinding on the site. Walls sit on cell edges and can only be crossed through a door;
/// a rack on a trolley fits through every door but the mantrap; narrow doors cost a bit more when carrying. Trucks stay on asphalt, parking and the yard.
/// Floors are joined by freight lifts.
/// </summary>
public class Nav
{
    readonly GameState _s;
    int _rev = -1, _n;
    bool[][] _walk;
    bool[] _truck;
    float[] _cost;
    HashSet<(int, int, int)>[] _walls;
    Dictionary<(int, int, int), int>[] _doors;

    public Nav(GameState s) { _s = s; }

    // the grid as the layout leaves it, before devices block cells: placing or removing a device (a state change that
    // keeps the layout) only redoes the device cells instead of the whole grid
    int _layoutRev = -1;
    bool[][] _open, _blocked;
    bool[] _truckBase;

    void Rebuild()
    {
        if (_rev == _s.Revision && _walk != null) return;
        if (_walk != null && _layoutRev == _s.LayoutRevision && _n == _s.PlotSize) { _rev = _s.Revision; Devices(); return; }
        _rev = _s.Revision;
        _layoutRev = _s.LayoutRevision;
        _n = _s.PlotSize;
        _areas.Clear();
        var floors = GameState.BasementFloor + 1;
        _walk = new bool[floors][];
        _open = new bool[floors][];
        _blocked = new bool[floors][];
        _walls = new HashSet<(int, int, int)>[floors];
        _doors = new Dictionary<(int, int, int), int>[floors];
        _truck = new bool[_n * _n];
        _cost = new float[_n * _n];
        // which building stands on each cell (the first in the list wins, as in GameState.BuildingAt): one pass over
        // the buildings instead of a search through them for every cell of every floor
        var bAt = new Building[_n * _n];
        foreach (var b in _s.Buildings)
            for (var z = Math.Max(0, b.Z); z < Math.Min(_n, b.Z + b.D); z++)
                for (var x = Math.Max(0, b.X); x < Math.Min(_n, b.X + b.W); x++)
                    if (b.Contains(x, z)) bAt[z * _n + x] ??= b;
        foreach (var f in GameState.FloorIds)
        {
            var w = new bool[_n * _n];
            // upper floors and the basement only exist inside buildings that have them
            if (f != 0 && !_s.Buildings.Any(b => b.Stage == Stage.Done && b.HasFloor(f)))
            {
                _walls[f] = new();
                _doors[f] = new();
                _walk[f] = w;
                continue;   // no _open: devices on a floor that does not exist never block anything
            }
            for (var z = 0; z < _n; z++)
                for (var x = 0; x < _n; x++)
                {
                    bool ok;
                    if (f == 0) ok = !_s.InStation(x, z);
                    else { var b = bAt[z * _n + x]; ok = b != null && b.Stage == Stage.Done && b.HasFloor(f); }
                    if (ok && f == 0 && _s.FenceAt(x, z) != FenceType.None)
                    {
                        var g = _s.ObjectAt(x, z);
                        ok = g != null && Catalog.IsGate(g.Kind);
                    }
                    w[z * _n + x] = ok;
                }
            _walls[f] = _s.WallEdges(f, true);
            _doors[f] = new();
            foreach (var d in _s.Doors.Where(d => d.Floor == f))
                foreach (var e in d.Edges()) _doors[f][e] = Catalog.Doors[d.Type].Carry ? Catalog.Doors[d.Type].Width : 0;
            _walk[f] = w;
            _open[f] = (bool[])w.Clone();
            _blocked[f] = new bool[_n * _n];
        }
        MarkDevices();
        for (var f = 0; f < floors; f++)
            if (_open[f] != null)
                for (var i = 0; i < _n * _n; i++) if (_blocked[f][i]) _walk[f][i] = false;
        _truckBase = new bool[_n * _n];
        for (var z = 0; z < _n; z++)
            for (var x = 0; x < _n; x++)
            {
                var i = z * _n + x;
                var surf = _s.SurfaceAt(x, z);
                _cost[i] = surf == Surface.Grass ? 1f : 0.8f;
                var t = Catalog.Surfaces[surf].Trucks && bAt[i] == null;
                if (t && _s.FenceAt(x, z) != FenceType.None) t = _s.ObjectAt(x, z) is { } gate && Catalog.IsVehicleGate(gate.Kind);
                _truckBase[i] = t;
                _truck[i] = t && _walk[0][i];
            }
        TruckCosts();
    }

    /// <summary>Cells blocked by devices, per floor that exists.</summary>
    void MarkDevices()
    {
        foreach (var b in _blocked) if (b != null) Array.Clear(b);
        foreach (var o in _s.Objects)
        {
            if (!o.Def.Blocks || o.Floor < 0 || o.Floor >= _blocked.Length || _blocked[o.Floor] == null || (o.Def.Chain && o.Status < ObjStatus.Placed)) continue;
            foreach (var (x, z) in GameState.Cells(o))
                if (_s.InPlot(x, z)) _blocked[o.Floor][z * _n + x] = true;
        }
    }

    /// <summary>Only devices changed since the last rebuild: walkable cells follow them, the rest of the grid stays.</summary>
    void Devices()
    {
        MarkDevices();
        bool any = false, trucks = false;
        for (var f = 0; f < _open.Length; f++)
        {
            var open = _open[f];
            if (open == null) continue;
            var walk = _walk[f]; var blocked = _blocked[f];
            for (var i = 0; i < open.Length; i++)
            {
                var v = open[i] && !blocked[i];
                if (v == walk[i]) continue;
                walk[i] = v; any = true;
                if (f == 0) { var t = v && _truckBase[i]; if (t != _truck[i]) { _truck[i] = t; trucks = true; } }
            }
        }
        if (any) _areas.Clear();
        if (trucks) TruckCosts();
    }

    void TruckCosts()
    {
        // trucks prefer the middle of a road: cells next to the edge cost a bit more
        _truckCost = new float[_n * _n];
        for (var z = 0; z < _n; z++)
            for (var x = 0; x < _n; x++)
            {
                var i = z * _n + x;
                if (!_truck[i]) continue;
                var edge = 3;
                for (var r = 1; r <= 2 && edge == 3; r++)
                    foreach (var (dx, dz) in Dirs)
                        if (!_s.InPlot(x + dx * r, z + dz * r) ? false : !_truck[(z + dz * r) * _n + x + dx * r]) { edge = r; break; }
                _truckCost[i] = 1f + (3 - edge) * 0.35f;
            }
        // painted parking bays: drive along the aisles, not across the bays
        _bay = new bool[_n * _n];
        foreach (var bay in ParkingLayout.SiteBays(_s))
        {
            double ux = Math.Sin(bay.Yaw), uz = Math.Cos(bay.Yaw);
            var reach = (int)Math.Ceiling(Math.Max(bay.Depth, bay.Width));
            for (var z = (int)bay.Z - reach; z <= (int)bay.Z + reach; z++)
                for (var x = (int)bay.X - reach; x <= (int)bay.X + reach; x++)
                {
                    if (!_s.InPlot(x, z) || !_truck[z * _n + x]) continue;
                    double rx = x + 0.5 - bay.X, rz = z + 0.5 - bay.Z;
                    if (Math.Abs(rx * ux + rz * uz) < bay.Depth / 2 - 0.4 && Math.Abs(rx * uz - rz * ux) <= bay.Width / 2) { _truckCost[z * _n + x] = 5f; _bay[z * _n + x] = true; }
                }
        }
    }

    float[] _truckCost;
    bool[] _bay;

    /// <summary>Inside a painted parking bay (not the aisle).</summary>
    public bool InBay(double x, double z)
    {
        Rebuild();
        int cx = (int)Math.Floor(x), cz = (int)Math.Floor(z);
        return _s.InPlot(cx, cz) && _bay[cz * _n + cx];
    }

    /// <summary>Roads at least this wide (in metres) get a centre line, and traffic keeps to the right lane.</summary>
    public const int TwoLaneWidth = 6;

    /// <summary>Half the width of a truck or car, used to keep its body on the paving when picking a lane.</summary>
    public const double HalfWidth = 1.1;

    /// <summary>
    /// Turns a route of cells into the line a vehicle drives: on a road of <see cref="TwoLaneWidth"/> m or more the middle
    /// of the right-hand half (traffic keeps right, as in the Netherlands), on a narrower strip the middle of it, so it no
    /// longer scrapes along a fence or kerb. The route is cut into straight runs; each run gets one lane line, measured
    /// across the direction of travel on the same surface (up to 8 m each way) at every cell of the run and kept within
    /// the narrowest spot, so a side road or a junction half way never pulls the line off the paving. The result holds the
    /// start, the corners where two lane lines meet, and the end. Short zigzag steps (a diagonal across a yard) are pulled
    /// straight where the vehicle fits.
    /// </summary>
    public List<(double x, double z)> CenterLane(IReadOnlyList<Pt> path)
    {
        Rebuild();
        var res = new List<(double x, double z)>();
        if (path.Count == 0) return res;
        if (path.Count == 1) { res.Add((path[0].X + 0.5, path[0].Z + 0.5)); return res; }
        // straight runs: [from, to] inclusive, a corner cell belongs to both runs
        var runs = new List<(int from, int to, int dx, int dz)>();
        var start = 0;
        for (var i = 1; i < path.Count; i++)
        {
            int dx = Math.Sign(path[i].X - path[i - 1].X), dz = Math.Sign(path[i].Z - path[i - 1].Z);
            var next = i + 1 < path.Count ? (Math.Sign(path[i + 1].X - path[i].X), Math.Sign(path[i + 1].Z - path[i].Z)) : (dx, dz);
            if (next != (dx, dz) || i == path.Count - 1) { runs.Add((start, i, dx, dz)); start = i; }
        }
        var offsets = new double[runs.Count];
        for (var k = 0; k < runs.Count; k++)
        {
            var (from, to, dx, dz) = runs[k];
            // the driver's right-hand side in world space (y up): (-dz, dx)
            int rx = -dz, rz = dx;
            var wants = new List<double>();
            double lo = double.MinValue, hi = double.MaxValue;
            for (var i = from; i <= to; i++)
            {
                var p = path[i];
                if (!_s.InPlot(p.X, p.Z)) continue;
                var surf = _s.SurfaceAt(p.X, p.Z);
                // the road ends at a kerb, a fence, other paving or a row of parking bays
                bool Same(int x, int z) => _s.InPlot(x, z) && _truck[z * _n + x] && !_bay[z * _n + x] && _s.SurfaceAt(x, z) == surf;
                int left = 0, right = 0;
                while (left < 8 && Same(p.X - rx * (left + 1), p.Z - rz * (left + 1))) left++;
                while (right < 8 && Same(p.X + rx * (right + 1), p.Z + rz * (right + 1))) right++;
                var width = left + right + 1;
                var shift = (right - left) / 2.0;
                if (width >= TwoLaneWidth) shift += width / 4.0;
                // corner cells look down the crossing road; they only count when the run has nothing else
                var corner = (i == from && k > 0) || (i == to && k < runs.Count - 1);
                if (!corner || to - from <= 1) wants.Add(shift);
                lo = Math.Max(lo, -(left + 0.5 - HalfWidth));
                hi = Math.Min(hi, right + 0.5 - HalfWidth);
            }
            // a run of a single step (into a cell beside the road, a turn into a bay) has no road of its own to measure
            if (wants.Count == 0 || to - from <= 1) { offsets[k] = 0; continue; }
            wants.Sort();
            var want = wants[wants.Count / 2];
            offsets[k] = lo > hi ? (lo + hi) / 2 : Math.Clamp(want, lo, hi);
        }
        (double x, double z) On(int k, int i) => (path[i].X + 0.5 - runs[k].dz * offsets[k], path[i].Z + 0.5 + runs[k].dx * offsets[k]);
        // every lane line and the corner where two of them meet must lie on the paving: a run measured across an open
        // yard can ask for a lane metres aside, past a fence or over the grass. Such runs move back toward their cells.
        for (var pass = 0; pass < 8; pass++)
        {
            var bad = false;
            for (var k = 0; k + 1 < runs.Count; k++)
            {
                var inc = On(k, runs[k].to); var outg = On(k + 1, runs[k + 1].from);
                (double x, double z) corner = runs[k].dz == 0 ? (outg.x, inc.z) : (inc.x, outg.z);
                var a = On(k, runs[k].from); var b = On(k + 1, runs[k + 1].to);
                if (SegmentClear(a.x, a.z, corner.x, corner.z, 0.3) && SegmentClear(corner.x, corner.z, b.x, b.z, 0.3)) continue;
                bad = true;
                foreach (var j in new[] { k, k + 1 }) offsets[j] = pass >= 5 || Math.Abs(offsets[j]) < 0.3 ? 0 : offsets[j] * 0.5;
            }
            if (!bad) break;
        }
        // a single sideways step between two runs going the same way is a lane change, not a road of its own
        bool Step(int k) => k > 0 && k + 1 < runs.Count && runs[k].to - runs[k].from == 1
            && runs[k - 1].dx == runs[k + 1].dx && runs[k - 1].dz == runs[k + 1].dz;
        res.Add(On(0, 0));
        for (var k = 0; k + 1 < runs.Count; k++)
        {
            if (Step(k + 1))
            {
                // from the end of this lane straight over to the start of the lane after the step
                res.Add(On(k, runs[k].to)); res.Add(On(k + 2, runs[k + 2].from));
                k++;
                continue;
            }
            // the corner sits on the line of this run's lane and on the line of the next one
            var inc = On(k, runs[k].to); var outg = On(k + 1, runs[k + 1].from);
            var horizontalIn = runs[k].dz == 0;
            res.Add(horizontalIn ? (outg.x, inc.z) : (inc.x, outg.z));
        }
        res.Add(On(runs.Count - 1, path.Count - 1));
        // drop points that do not bend the line (two runs with the same lane, a zero-length step)
        var simple = new List<(double x, double z)>();
        foreach (var q in res)
        {
            if (simple.Count >= 1 && Math.Abs(simple[^1].x - q.x) + Math.Abs(simple[^1].z - q.z) < 1e-6) continue;
            if (simple.Count >= 2)
            {
                var (ax, az) = simple[^2]; var (bx, bz) = simple[^1];
                var cross = (bx - ax) * (q.z - az) - (bz - az) * (q.x - ax);
                if (Math.Abs(cross) < 1e-6 && (bx - ax) * (q.x - bx) + (bz - az) * (q.z - bz) >= 0) { simple[^1] = q; continue; }
            }
            simple.Add(q);
        }
        // a small sideways step (the route moves over a cell, or the lane line of the next run lies a bit aside):
        // change lanes gently over a few metres instead of a square jog
        for (var i = 1; i + 2 < simple.Count; i++)
        {
            var a = simple[i - 1]; var b = simple[i]; var c = simple[i + 1]; var d = simple[i + 2];
            var mid = Dist(b, c);
            if (mid > 1.6 || Dist(a, b) < 3 || Dist(c, d) < 3) continue;
            double ux = (b.x - a.x) / Dist(a, b), uz = (b.z - a.z) / Dist(a, b), vx = (d.x - c.x) / Dist(c, d), vz = (d.z - c.z) / Dist(c, d);
            // only a step between two legs that run the same way
            if (ux * vx + uz * vz < 0.95) continue;
            var run = Math.Min(4.0, Math.Min(Dist(a, b), Dist(c, d)) - 0.5);
            (double x, double z) b2 = (b.x - ux * run / 2, b.z - uz * run / 2), c2 = (c.x + vx * run / 2, c.z + vz * run / 2);
            if (!SegmentClear(b2.x, b2.z, c2.x, c2.z, HalfWidth * 0.8)) continue;
            simple[i] = b2; simple[i + 1] = c2;
        }
        // a loop (the route runs past a turn and comes back round to it): cut it off where the line crosses itself
        for (var changed = true; changed;)
        {
            changed = false;
            for (var i = 0; i + 3 < simple.Count && !changed; i++)
                for (var j = i + 2; j <= i + 5 && j + 1 < simple.Count && !changed; j++)
                {
                    if (Cross(simple[i], simple[i + 1], simple[j], simple[j + 1]) is not { } p) continue;
                    if (!SegmentClear(simple[i].x, simple[i].z, p.x, p.z, HalfWidth * 0.8) || !SegmentClear(p.x, p.z, simple[j + 1].x, simple[j + 1].z, HalfWidth * 0.8)) continue;
                    simple.RemoveRange(i + 1, j - i);
                    simple.Insert(i + 1, p);
                    changed = true;
                }
        }
        // zigzags: a corner between two short legs goes when the straight line past it is clear
        for (var changed = true; changed;)
        {
            changed = false;
            for (var i = 1; i + 1 < simple.Count; i++)
            {
                var a = simple[i - 1]; var b = simple[i]; var c = simple[i + 1];
                if (Dist(a, b) > 2.6 || Dist(b, c) > 2.6) continue;
                if (!SegmentClear(a.x, a.z, c.x, c.z, HalfWidth * 0.8)) continue;
                simple.RemoveAt(i); changed = true; break;
            }
        }
        return simple;
    }

    /// <summary>Where segment a-b crosses segment c-d (not at their very ends), or null.</summary>
    static (double x, double z)? Cross((double x, double z) a, (double x, double z) b, (double x, double z) c, (double x, double z) d)
    {
        double rx = b.x - a.x, rz = b.z - a.z, sx = d.x - c.x, sz = d.z - c.z;
        var den = rx * sz - rz * sx;
        if (Math.Abs(den) < 1e-9) return null;
        var t = ((c.x - a.x) * sz - (c.z - a.z) * sx) / den;
        var u = ((c.x - a.x) * rz - (c.z - a.z) * rx) / den;
        if (t <= 1e-6 || t >= 1 - 1e-6 || u <= 1e-6 || u >= 1 - 1e-6) return null;
        return (a.x + rx * t, a.z + rz * t);
    }

    static double Dist((double x, double z) a, (double x, double z) b) => Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));

    /// <summary>
    /// A vehicle may stand here: on paving a truck may use on the plot, or on the public road beyond its south edge.
    /// </summary>
    public bool Drivable(double x, double z)
    {
        Rebuild();
        int cx = (int)Math.Floor(x), cz = (int)Math.Floor(z);
        if (_s.InPlot(cx, cz)) return _truck[cz * _n + cx];
        return z >= _n;
    }

    /// <summary>The middle of a vehicle and both its sides (<paramref name="margin"/> across the direction hx, hz) are drivable.</summary>
    public bool Clear(double x, double z, double hx, double hz, double margin) =>
        Drivable(x, z) && (margin <= 0 || Drivable(x - hz * margin, z + hx * margin) && Drivable(x + hz * margin, z - hx * margin));

    /// <summary>A straight drive from a to b keeps the vehicle (half its width <paramref name="margin"/>) on drivable ground.</summary>
    public bool SegmentClear(double ax, double az, double bx, double bz, double margin)
    {
        var len = Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
        if (len < 1e-9) return Clear(ax, az, 0, 1, 0);
        double hx = (bx - ax) / len, hz = (bz - az) / len;
        for (var d = 0.0; d <= len + 1e-9; d += 0.3)
        {
            var t = Math.Min(d, len);
            if (!Clear(ax + hx * t, az + hz * t, hx, hz, margin)) return false;
        }
        return Clear(bx, bz, hx, hz, margin);
    }

    /// <summary>
    /// The arc that rounds the corner p of a drive from a over p to b with radius r, as points with their direction of
    /// travel (tangent at the ends to both straight legs). Null when the bend is too slight to round, or a U-turn.
    /// </summary>
    public static List<(double x, double z, double hx, double hz)> Arc((double x, double z) a, (double x, double z) p, (double x, double z) b, double r)
    {
        double lin = Dist(a, p), lout = Dist(p, b);
        if (lin < 1e-6 || lout < 1e-6 || r <= 0) return null;
        double ux = (p.x - a.x) / lin, uz = (p.z - a.z) / lin, vx = (b.x - p.x) / lout, vz = (b.z - p.z) / lout;
        var cos = Math.Clamp(ux * vx + uz * vz, -1, 1);
        var theta = Math.Acos(cos);
        if (theta < 0.03 || theta > Math.PI * 0.94) return null;
        var t = r * Math.Tan(theta / 2);
        // the normal of the incoming leg on the inside of the bend
        double nx = -uz, nz = ux;
        if (nx * vx + nz * vz < 0) { nx = -nx; nz = -nz; }
        double t1x = p.x - ux * t, t1z = p.z - uz * t;
        double cx = t1x + nx * r, cz = t1z + nz * r;
        var steps = Math.Max(2, (int)Math.Ceiling(theta * r / 0.5));
        var res = new List<(double, double, double, double)>(steps + 1);
        for (var j = 0; j <= steps; j++)
        {
            var phi = theta * j / steps;
            double c = Math.Cos(phi), s = Math.Sin(phi);
            // direction turns from u towards the inside normal; the normal turns from n towards -u
            double hx = ux * c + nx * s, hz = uz * c + nz * s;
            double mx = nx * c - ux * s, mz = nz * c - uz * s;
            res.Add((cx - mx * r, cz - mz * r, hx, hz));
        }
        return res;
    }

    /// <summary>How far before (and after) the corner the arc of radius r starts, for the bend a, p, b.</summary>
    public static double ArcReach((double x, double z) a, (double x, double z) p, (double x, double z) b, double r)
    {
        double lin = Dist(a, p), lout = Dist(p, b);
        if (lin < 1e-6 || lout < 1e-6) return 0;
        var cos = Math.Clamp(((p.x - a.x) * (b.x - p.x) + (p.z - a.z) * (b.z - p.z)) / lin / lout, -1, 1);
        return r * Math.Tan(Math.Acos(cos) / 2);
    }

    /// <summary>
    /// Rounds every corner of a drive into an arc, as a driver steers through a bend: as wide as <paramref name="radius"/>
    /// where the paving allows, tighter where it does not (the vehicle, half its width <paramref name="margin"/>, stays on
    /// drivable ground all through the arc), and a plain corner only where even a tight arc does not fit.
    /// </summary>
    public List<(double x, double z)> Round(IReadOnlyList<(double x, double z)> pts, double radius, double margin)
    {
        Rebuild();
        var clean = new List<(double x, double z)>();
        foreach (var q in pts)
            if (clean.Count == 0 || Dist(clean[^1], q) > 1e-3) clean.Add(q);
        // a tiny leg between two corners (a small sideways step) folds into one point, so it bends once instead of jogging
        for (var changed = true; changed;)
        {
            changed = false;
            for (var i = 1; i + 2 < clean.Count; i++)
            {
                var p = clean[i]; var q = clean[i + 1];
                if (Dist(p, q) > 0.9 || Dist(clean[i - 1], p) < Dist(p, q) || Dist(q, clean[i + 2]) < Dist(p, q)) continue;
                (double x, double z) m = ((p.x + q.x) / 2, (p.z + q.z) / 2);
                if (!SegmentClear(clean[i - 1].x, clean[i - 1].z, m.x, m.z, margin * 0.7) || !SegmentClear(m.x, m.z, clean[i + 2].x, clean[i + 2].z, margin * 0.7)) continue;
                clean[i] = m; clean.RemoveAt(i + 1); changed = true; break;
            }
        }
        // a spike (the line runs on and then straight back over itself) goes, where the short cut is clear
        for (var changed = true; changed;)
        {
            changed = false;
            for (var i = 1; i + 1 < clean.Count; i++)
            {
                var a = clean[i - 1]; var p = clean[i]; var b = clean[i + 1];
                double l1 = Dist(a, p), l2 = Dist(p, b);
                if (l1 > 2.5 && l2 > 2.5) continue;
                var cos = ((p.x - a.x) * (b.x - p.x) + (p.z - a.z) * (b.z - p.z)) / Math.Max(1e-9, l1 * l2);
                if (cos > -0.35 || !SegmentClear(a.x, a.z, b.x, b.z, margin * 0.6)) continue;
                clean.RemoveAt(i); changed = true; break;
            }
        }
        if (clean.Count < 3) return clean;
        var res = new List<(double x, double z)> { clean[0] };
        for (var i = 1; i + 1 < clean.Count; i++)
        {
            var a = clean[i - 1]; var p = clean[i]; var b = clean[i + 1];
            // an arc may use half of a leg between two corners, all of the first and the last
            var room = Math.Min(Dist(a, p) * (i == 1 ? 0.95 : 0.5), Dist(p, b) * (i + 2 == clean.Count ? 0.95 : 0.5));
            var reach = ArcReach(a, p, b, 1);
            List<(double x, double z, double hx, double hz)> arc = null;
            if (reach > 0.02)
                for (var r = Math.Min(radius, room / reach); r >= 0.9; r *= 0.8)
                {
                    var cand = Arc(a, p, b, r);
                    if (cand == null) break;
                    if (cand.All(c => Clear(c.x, c.z, c.hx, c.hz, margin))) { arc = cand; break; }
                }
            if (arc == null) res.Add(p);
            else res.AddRange(arc.Select(c => (c.x, c.z)));
        }
        res.Add(clean[^1]);
        return Relax(res, margin * 0.7);
    }

    /// <summary>
    /// Evens out what is left of kinks (two bends close together, a small sideways step) the way a driver's steering
    /// would: the line is cut into half-metre steps and each point is drawn a little towards the middle of its
    /// neighbours, a few rounds over, only where the vehicle stays on drivable ground. The ends stay where they are.
    /// </summary>
    List<(double x, double z)> Relax(List<(double x, double z)> pts, double margin)
    {
        if (pts.Count < 3) return pts;
        var dense = new List<(double x, double z)> { pts[0] };
        for (var i = 1; i < pts.Count; i++)
        {
            var a = pts[i - 1]; var b = pts[i];
            var len = Dist(a, b);
            var n = Math.Max(1, (int)Math.Ceiling(len / 0.5));
            for (var j = 1; j <= n; j++) dense.Add((a.x + (b.x - a.x) * j / n, a.z + (b.z - a.z) * j / n));
        }
        // the first and last metre stay put, so the vehicle sets off and arrives in the direction it was given
        for (var round = 0; round < 8; round++)
            for (var i = 3; i + 3 < dense.Count; i++)
            {
                var p = dense[i]; var a = dense[i - 1]; var b = dense[i + 1];
                (double x, double z) q = (p.x + ((a.x + b.x) / 2 - p.x) * 0.5, p.z + ((a.z + b.z) / 2 - p.z) * 0.5);
                if (Math.Abs(q.x - p.x) + Math.Abs(q.z - p.z) < 1e-4) continue;
                var hl = Dist(a, b);
                if (hl < 1e-6 || !Clear(q.x, q.z, (b.x - a.x) / hl, (b.z - a.z) / hl, margin)) continue;
                dense[i] = q;
            }
        // drop points on a straight line again, so long straights stay a single leg
        var res = new List<(double x, double z)> { dense[0] };
        for (var i = 1; i + 1 < dense.Count; i++)
        {
            var a = res[^1]; var p = dense[i]; var b = dense[i + 1];
            var cross = (p.x - a.x) * (b.z - a.z) - (p.z - a.z) * (b.x - a.x);
            if (Math.Abs(cross) < 1e-4 && Dist(a, p) < 30) continue;
            res.Add(p);
        }
        res.Add(dense[^1]);
        return res;
    }

    public bool Walkable(int x, int z, int f)
    {
        Rebuild();
        return _s.InPlot(x, z) && f >= 0 && f < _walk.Length && _walk[f] != null && _walk[f][z * _n + x];
    }

    /// <summary>
    /// One step for the first-person walker from a cell to a neighbouring one (also diagonal): the target must be walkable
    /// and a wall may only be crossed through a door. Outside the plot the walker may roam the grass on the ground floor.
    /// </summary>
    public bool CanStep(int x, int z, int nx, int nz, int f)
    {
        Rebuild();
        if (x == nx && z == nz) return true;
        if (f < 0 || f >= _walk.Length || _walk[f] == null) return false;
        bool Open(int cx, int cz) => _s.InPlot(cx, cz) ? _walk[f][cz * _n + cx] : f == 0;
        bool Edge(int ax, int az, int dx, int dz) => Cross(f, EdgeBetween(ax, az, dx, dz), NavMode.Walk);
        if (f < 0 || f >= _walk.Length || !Open(nx, nz)) return false;
        int sx = Math.Sign(nx - x), sz = Math.Sign(nz - z);
        if (Math.Abs(nx - x) > 1 || Math.Abs(nz - z) > 1) return false;
        if (sx != 0 && sz != 0)
            // diagonal: one of the two L-shaped routes must be open
            return Open(x + sx, z) && Edge(x, z, sx, 0) && Edge(x + sx, z, 0, sz) || Open(x, z + sz) && Edge(x, z, 0, sz) && Edge(x, z + sz, sx, 0);
        return Edge(x, z, sx, sz);
    }

    public bool TruckCell(int x, int z) { Rebuild(); return _s.InPlot(x, z) && _truck[z * _n + x]; }

    bool Pass(int x, int z, int f, NavMode m) => m == NavMode.Truck ? _truck[z * _n + x] : _walk[f][z * _n + x];

    bool Cross(int f, (int, int, int) edge, NavMode m)
    {
        if (m == NavMode.Truck || !_walls[f].Contains(edge)) return true;
        return _doors[f].TryGetValue(edge, out var width) && (m == NavMode.Walk || width > 0);
    }

    /// <summary>Wheeling a rack through a single door is slower (tilt, one leaf): carriers prefer a double door when there is one.</summary>
    public const float NarrowDoorCost = 3f;
    float NarrowCost(int f, (int, int, int) edge) => _doors[f].TryGetValue(edge, out var w) && w == 1 ? NarrowDoorCost : 0f;

    static readonly (int dx, int dz)[] Dirs = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    static (int, int, int) EdgeBetween(int x, int z, int dx, int dz) =>
        dx == 1 ? (x + 1, z, 0) : dx == -1 ? (x, z, 0) : dz == 1 ? (x, z + 1, 1) : (x, z, 1);

    // connected areas per floor and mode: cells with the same label can reach each other
    readonly Dictionary<(int f, NavMode m), int[]> _areas = new();

    int[] Areas(int f, NavMode m)
    {
        if (_areas.TryGetValue((f, m), out var label)) return label;
        label = new int[_n * _n];
        var next = 0;
        var stack = new Stack<int>();
        for (var i = 0; i < label.Length; i++)
        {
            if (label[i] != 0 || !Pass(i % _n, i / _n, f, m)) continue;
            label[i] = ++next; stack.Push(i);
            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                int cx = cur % _n, cz = cur / _n;
                foreach (var (dx, dz) in Dirs)
                {
                    int nx = cx + dx, nz = cz + dz;
                    if (!_s.InPlot(nx, nz)) continue;
                    var ni = nz * _n + nx;
                    if (label[ni] != 0 || !Pass(nx, nz, f, m) || !Cross(f, EdgeBetween(cx, cz, dx, dz), m)) continue;
                    label[ni] = next; stack.Push(ni);
                }
            }
        }
        _areas[(f, m)] = label;
        return label;
    }

    /// <summary>
    /// False when no path can join the two cells on this floor (for example a spot boxed in between racks, or a hall
    /// without a door). Answers from a labelling of connected areas that is made once per layout change, so walkers
    /// do not search the whole site again and again for a place they cannot reach.
    /// </summary>
    public bool Connected(int ax, int az, int bx, int bz, int f, NavMode m)
    {
        Rebuild();
        if (!_s.InPlot(ax, az) || !_s.InPlot(bx, bz) || f < 0 || f >= _walk.Length) return false;
        var label = Areas(f, m);
        var a = label[az * _n + ax]; var b = label[bz * _n + bx];
        // a start or target that is not itself passable is left to the full search, which has its own rules for it
        return a == 0 || b == 0 || a == b;
    }

    // search buffers, reused between searches: a cell counts as unvisited unless its stamp is the current one
    float[] _dist = Array.Empty<float>();
    int[] _prev = Array.Empty<int>(), _stampOf = Array.Empty<int>();
    int _stamp;
    readonly PriorityQueue<int, float> _queue = new();

    /// <summary>
    /// Shortest path on one floor from any start to any cell matching goal. Returns cells after the start, or null.
    /// With <paramref name="target"/> (the one cell the goal accepts) the search is aimed at it (A*), which finds a
    /// path of the same length while looking at far fewer cells in big halls.
    /// </summary>
    public List<Pt> FindOnFloor(IEnumerable<(int x, int z)> starts, int f, Func<int, int, bool> goal, NavMode m, (int x, int z)? target = null)
    {
        Rebuild();
        if (f < 0 || f >= _walk.Length || _walk[f] == null) return null;
        if (target is { } tg && starts is (int, int)[] { Length: 1 } one && !Connected(one[0].Item1, one[0].Item2, tg.x, tg.z, f, m)) return null;
        var size = _n * _n;
        if (_dist.Length != size) { _dist = new float[size]; _prev = new int[size]; _stampOf = new int[size]; _stamp = 0; }
        if (++_stamp == int.MaxValue) { Array.Clear(_stampOf); _stamp = 1; }
        var dist = _dist; var prev = _prev; var seen = _stampOf; var stamp = _stamp;
        // cheapest cell cost, so the estimate never overshoots and the path stays the shortest
        var minCost = m == NavMode.Truck ? 1f : 0.8f;
        float H(int x, int z) => target is { } t ? (Math.Abs(t.x - x) + Math.Abs(t.z - z)) * minCost : 0f;
        var q = _queue; q.Clear();
        foreach (var (x, z) in starts)
        {
            if (!_s.InPlot(x, z)) continue;
            var i = z * _n + x;
            dist[i] = 0; prev[i] = -1; seen[i] = stamp; q.Enqueue(i, H(x, z));
        }
        while (q.TryDequeue(out var cur, out var pri))
        {
            int cx = cur % _n, cz = cur / _n;
            var d = dist[cur];
            if (pri > d + H(cx, cz)) continue; // a stale entry: this cell was reached cheaper since
            if (goal(cx, cz))
            {
                var path = new List<Pt>();
                for (var i = cur; prev[i] != -1; i = prev[i]) path.Add(new Pt(i % _n, i / _n, f));
                path.Reverse();
                return path;
            }
            foreach (var (dx, dz) in Dirs)
            {
                int nx = cx + dx, nz = cz + dz;
                if (!_s.InPlot(nx, nz)) continue;
                if (!Pass(nx, nz, f, m) && !goal(nx, nz)) continue;
                if (!Cross(f, EdgeBetween(cx, cz, dx, dz), m)) continue;
                var ni = nz * _n + nx;
                var nd = d + (m == NavMode.Truck ? _truckCost[ni] : _cost[ni]) + (m == NavMode.Carry ? NarrowCost(f, EdgeBetween(cx, cz, dx, dz)) : 0);
                if (seen[ni] == stamp && nd >= dist[ni]) continue;
                seen[ni] = stamp; dist[ni] = nd; prev[ni] = cur; q.Enqueue(ni, nd + H(nx, nz));
            }
        }
        return null;
    }

    /// <summary>Path that may change floors through stairs or a lift. Walkers take whichever link gives the shortest
    /// trip (stairs win for a floor or two, a lift for more); carried loads need the freight lift.</summary>
    public List<Pt> Find(Pt start, int goalFloor, Func<int, int, bool> goal, NavMode m, (int x, int z)? target = null)
    {
        var starts = new[] { (start.X, start.Z) };
        if (start.F == goalFloor) return FindOnFloor(starts, start.F, goal, m, target);
        List<Pt> best = null; var bestCost = double.MaxValue;
        var floors = Math.Abs(GameState.Level(goalFloor) - GameState.Level(start.F));
        foreach (var link in _s.Objects.Where(o => Catalog.ShaftAllows(o.Kind, m)))
        {
            var b = _s.BuildingAt(link.X, link.Z);
            if (b == null || b.Stage != Stage.Done || !b.HasFloor(start.F) || !b.HasFloor(goalFloor)) continue;
            var cells = GameState.Cells(link).ToHashSet();
            var a = FindOnFloor(starts, start.F, (x, z) => cells.Contains((x, z)), m);
            if (a == null) continue;
            var at = a.Count > 0 ? a[^1] : start;
            var c = FindOnFloor(new[] { (at.X, at.Z) }, goalFloor, goal, m, target);
            if (c == null) continue;
            var cost = a.Count + c.Count + LinkCost(link.Kind, floors);
            if (cost >= bestCost) continue;
            a.Add(new Pt(at.X, at.Z, goalFloor));
            a.AddRange(c);
            best = a; bestCost = cost;
        }
        return best;
    }

    /// <summary>Extra steps a floor link is worth: waiting for a lift, or climbing stairs floor by floor.</summary>
    public static double LinkCost(ObjKind k, int floors) => k == ObjKind.Stairs ? 7 * floors : 12 + 2 * floors;
}
