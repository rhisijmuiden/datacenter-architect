using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Draws the overhead routes from <see cref="CableRoutes"/>: where the rows end, the fibre tray carries on to the
/// meet-me room and the power ladder (or the busbar feed cables) climbs to the power trunk and runs to the UPS or switch
/// room. Straight cells get a whole 1 m segment, turns and branches two or more half segments with a junction piece,
/// walls a fire-stop sleeve and floors a riser. Everything goes into the same chunked MultiMeshes as the hall cabling,
/// so it shares its near/far switch. The plan is only made again when something it depends on changes.
/// </summary>
public partial class WorldView
{
    RouteMap _routes;
    int _routeSig;

    /// <summary>A cheap fingerprint of everything the routes depend on.</summary>
    int RouteSig()
    {
        var h = new HashCode();
        h.Add(_state.LayoutRevision);
        foreach (var b in _state.Buildings) { h.Add(b.Id); h.Add(b.Stage); h.Add(b.Floors); h.Add(b.Basement); h.Add(_state.IsPlanned(b)); }
        foreach (var r in _state.Rooms) { h.Add(r.Id); h.Add(r.Type); h.Add(r.Stage); h.Add(r.Busbar); h.Add(r.X); h.Add(r.Z); h.Add(r.W); h.Add(r.D); h.Add(r.Cells.Count); }
        foreach (var o in _state.Objects)
        {
            if (o.Kind is not (ObjKind.Rack or ObjKind.Ups or ObjKind.Switchgear or ObjKind.Odf or ObjKind.CoreRouter or ObjKind.DistSwitch)
                && !Catalog.IsPdu(o.Kind) && !Catalog.IsShaft(o.Kind)) continue;
            h.Add(o.Id); h.Add(o.X); h.Add(o.Z); h.Add(o.Rot); h.Add(o.Floor); h.Add(o.Status >= ObjStatus.Placed); h.Add(_state.IsPlanned(o));
        }
        return h.ToHashCode();
    }

    RouteMap Routes()
    {
        var sig = RouteSig();
        if (_routes == null || sig != _routeSig) { _routes = CableRoutes.Plan(_state); _routeSig = sig; }
        return _routes;
    }

    /// <summary>Turns a route piece (modelled along +X) to run along (dx, dz), optionally squashed to a half segment.</summary>
    static Basis Along(int dx, int dz, float length = 1f) =>
        new Basis(Vector3.Up, Mathf.Atan2(-dz, dx)) * Basis.FromScale(new Vector3(length, 1, 1));

    void RouteCabling(CableRuns runs)
    {
        var map = Routes();
        var y = Base(_viewFloor);
        bool Shown(int x, int z) => _state.Buildings.FirstOrDefault(b => b.Contains(x, z) && b.Stage == Stage.Done) is { } b && Open(b);
        foreach (var kind in new[] { RouteKind.Fiber, RouteKind.Power })
        {
            var fiber = kind == RouteKind.Fiber;
            string seg = fiber ? "route_tray" : "route_ladder", node = seg + "_node", hanger = fiber ? "route_hanger_tray" : "route_hanger_ladder";
            var ends = map.Ends.Where(e => e.Floor == _viewFloor && e.Kind == kind && Shown(e.X, e.Z)).ToList();
            var stubs = ends.Select(e => (e.X, e.Z)).ToHashSet();
            var rowSide = new Dictionary<(int, int), (int, int)>();
            foreach (var e in ends) rowSide[(e.X, e.Z)] = (e.Dx, e.Dz);
            var risers = map.Risers.Where(r => r.Floor == _viewFloor && r.Kind == kind).Select(r => (r.X, r.Z)).ToHashSet();
            if (map.Links.TryGetValue((_viewFloor, kind), out var links))
                foreach (var ((x, z), mask) in links)
                {
                    if (!Shown(x, z)) continue;
                    var p = new Vector3(x + 0.5f, y, z + 0.5f);
                    if ((mask == 3 || mask == 12) && !stubs.Contains((x, z)))
                    {
                        var xf = new Transform3D(mask == 3 ? Along(1, 0) : Along(0, 1), p);
                        runs.Add(true, seg, x, z, xf);
                        runs.Add(false, seg + "_far", x, z, xf);
                        if ((x + z) % 2 == 0) runs.Add(true, hanger, x, z, xf);
                        continue;
                    }
                    for (var d = 0; d < 4; d++)
                    {
                        var bit = 1 << d;
                        if ((mask & bit) == 0) continue;
                        var (dx, dz) = bit switch { 1 => (1, 0), 2 => (-1, 0), 4 => (0, 1), _ => (0, -1) };
                        var xf = new Transform3D(Along(dx, dz, 0.5f), p + new Vector3(dx, 0, dz) * 0.25f);
                        runs.Add(true, seg, x, z, xf);
                        runs.Add(false, seg + "_far", x, z, xf);
                    }
                    // the open sides of a junction or dead end of the fibre trunk get an end cap, except the side
                    // where the row tray comes in and where a riser climbs
                    if (fiber && !risers.Contains((x, z)))
                        for (var d = 0; d < 4; d++)
                        {
                            var bit = 1 << d;
                            if ((mask & bit) != 0) continue;
                            var (dx, dz) = bit switch { 1 => (1, 0), 2 => (-1, 0), 4 => (0, 1), _ => (0, -1) };
                            if (rowSide.TryGetValue((x, z), out var rs) && rs == (-dx, -dz)) continue;
                            var cf = new Transform3D(Along(dx, dz), p);
                            runs.Add(true, "route_tray_cap", x, z, cf);
                        }
                    var nf = new Transform3D(Basis.Identity, p);
                    runs.Add(true, node, x, z, nf);
                    runs.Add(false, node + "_far", x, z, nf);
                    runs.Add(true, hanger, x, z, new Transform3D((mask & 3) != 0 ? Along(0, 1) : Along(1, 0), p));
                }
            foreach (var e in ends)
            {
                var p = new Vector3(e.X + 0.5f, y, e.Z + 0.5f);
                var (fx, fz) = FrontOffset(e.Rot);
                var front = new Vector3(fx, 0, fz);
                if (fiber)
                {
                    // the row tray carries on to the middle of the cell, where the trunk crosses
                    var xf = new Transform3D(Along(e.Dx, e.Dz, 0.5f), p - new Vector3(e.Dx, 0, e.Dz) * 0.25f + front * 0.22f);
                    runs.Add(true, "route_tray", e.X, e.Z, xf);
                    runs.Add(false, "route_tray_far", e.X, e.Z, xf);
                }
                else if (e.Busbar)
                {
                    runs.Add(true, "route_busbar_feed_a", e.X, e.Z, new Transform3D(Along(e.Dx, e.Dz), p - front * 0.22f));
                    runs.Add(true, "route_busbar_feed_b", e.X, e.Z, new Transform3D(Along(e.Dx, e.Dz), p - front * 0.38f));
                }
                else runs.Add(true, "route_ladder_rise", e.X, e.Z, new Transform3D(Along(e.Dx, e.Dz), p - front * 0.3f));
            }
            foreach (var s in map.Sleeves.Where(s => s.Floor == _viewFloor && s.Kind == kind))
            {
                var p = s.Dir == 0 ? new Vector3(s.X, y, s.Z + 0.5f) : new Vector3(s.X + 0.5f, y, s.Z);
                var (cx, cz) = (s.X, s.Z);
                if (!Shown(cx, cz) && !Shown(s.Dir == 0 ? s.X - 1 : s.X, s.Dir == 0 ? s.Z : s.Z - 1)) continue;
                // a row that stands against the wall passes it at row height; the trunk passes higher
                var low = !fiber && (s.Ox != 0 || s.Oz != 0) ? -(CableRoutes.PowerY - 2.66f) : 0f;
                var xf = new Transform3D(s.Dir == 0 ? Along(1, 0) : Along(0, 1), p + new Vector3(s.Ox, low, s.Oz));
                runs.Add(true, fiber ? "route_sleeve_tray" : "route_sleeve_ladder", cx, cz, xf);
            }
            foreach (var r in map.Risers.Where(r => r.Floor == _viewFloor && r.Kind == kind && Shown(r.X, r.Z)))
            {
                var basis = Basis.FromScale(new Vector3(1, r.To - r.From, 1));
                runs.Add(true, fiber ? "route_riser_tray" : "route_riser_ladder", r.X, r.Z, new Transform3D(basis, new Vector3(r.X + 0.5f, y + r.From, r.Z + 0.5f)));
            }
        }
    }
}
