using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>Which overhead system a route carries: fibre trays to the meet-me room, power ladders to the UPS or switch room.</summary>
public enum RouteKind { Fiber, Power }

/// <summary>A run of racks in one row: same turn, same line, no gap wider than <see cref="CableRoutes.MaxGap"/>.</summary>
public sealed class RackRun
{
    public int Rot, Line, From, To;
    /// <summary>Cells in the run without a rack (short gaps), where the trays carry on without a drop.</summary>
    public readonly List<int> Gaps = new();
    public bool AlongX => Rot % 2 == 0;
    public (int x, int z) Cell(int a) => AlongX ? (a, Line) : (Line, a);
}

/// <summary>The piece where a row ends and its run joins the route: fibre tray, power ladder rise or busbar feed.</summary>
public readonly record struct RowEnd(int Floor, RouteKind Kind, int X, int Z, int Dx, int Dz, int Rot, bool Busbar);

/// <summary>A run passing a wall: the edge (x, z, dir as in <see cref="GameState.WallEdges"/>) and the run's sideways offset in metres.</summary>
public readonly record struct RouteSleeve(int Floor, RouteKind Kind, int X, int Z, int Dir, float Ox, float Oz);

/// <summary>A run climbing between floors (or down onto equipment) in a cell: heights over the floor of that storey.</summary>
public readonly record struct RouteRiser(int Floor, RouteKind Kind, int X, int Z, float From, float To);

/// <summary>Everything the overhead routes need to be drawn: links per cell, row ends, wall sleeves and risers.</summary>
public sealed class RouteMap
{
    /// <summary>Per floor and system: cell -> links (1 = +x, 2 = -x, 4 = +z, 8 = -z).</summary>
    public readonly Dictionary<(int floor, RouteKind kind), Dictionary<(int x, int z), int>> Links = new();
    public readonly List<RowEnd> Ends = new();
    public readonly List<RouteSleeve> Sleeves = new();
    public readonly List<RouteRiser> Risers = new();

    public Dictionary<(int x, int z), int> LinksOn(int floor, RouteKind kind)
    {
        if (!Links.TryGetValue((floor, kind), out var d)) Links[(floor, kind)] = d = new();
        return d;
    }
}

/// <summary>
/// Overhead routes out of the data halls (Reinder, 2026-12-03): the fibre trays and power runs that end at the rows
/// carry on along the ceiling to the right rooms. Fibre goes to the meet-me room, power (ladders, or the feed units of a
/// busbar) to the UPS room, else the switch room. Inside a building the route is found on the cell grid: it prefers
/// corridors and the hall's own aisles, keeps off the tops of rack rows, turns as little as it can and passes walls
/// through fire-stop sleeves. Rows join the nearest part of the route already laid, so many rows share one trunk.
/// A target on another floor is reached through a riser; a target in another building through the outer wall.
/// Pure data, drawn by WorldView.CableRoutes.cs.
/// </summary>
public static class CableRoutes
{
    /// <summary>Widest gap (cells without a rack) a row run bridges.</summary>
    public const int MaxGap = 3;
    /// <summary>Heights of the routes over the floor: fibre with the row trays, power on the tier above.</summary>
    public const float FiberY = 2.6f, PowerY = 3.0f, StoreyH = 3.6f, EquipmentTop = 2.1f;
    const float Turn = 1.5f, WallCost = 3f, Blocked = float.PositiveInfinity;

    static readonly (int dx, int dz, int bit)[] Dirs = { (1, 0, 1), (-1, 0, 2), (0, 1, 4), (0, -1, 8) };
    public static int Bit(int dx, int dz) => dx > 0 ? 1 : dx < 0 ? 2 : dz > 0 ? 4 : 8;

    /// <summary>Wall edge crossed when stepping from (x, z) by (dx, dz).</summary>
    public static (int, int, int) Edge(int x, int z, int dx, int dz) =>
        dx == 1 ? (x + 1, z, 0) : dx == -1 ? (x, z, 0) : dz == 1 ? (x, z + 1, 1) : (x, z, 1);

    static bool Counts(GameState s, PlacedObject o) => o.Status >= ObjStatus.Placed && !s.IsPlanned(o);

    /// <summary>The rows of racks in a hall, each split into runs.</summary>
    public static List<RackRun> Rows(GameState s, Room hall, IEnumerable<PlacedObject> racks)
    {
        var runs = new List<RackRun>();
        foreach (var g in racks.GroupBy(o => (o.Rot % 4, o.Rot % 2 == 0 ? o.Z : o.X)))
        {
            var along = g.Select(o => g.Key.Item1 % 2 == 0 ? o.X : o.Z).Distinct().OrderBy(a => a).ToList();
            RackRun cur = null;
            foreach (var a in along)
            {
                if (cur != null && a - cur.To - 1 <= MaxGap && Enumerable.Range(cur.To + 1, a - cur.To - 1).All(k => hall.Contains(cur.Cell(k).x, cur.Cell(k).z)))
                {
                    for (var k = cur.To + 1; k < a; k++) cur.Gaps.Add(k);
                    cur.To = a;
                    continue;
                }
                cur = new RackRun { Rot = g.Key.Item1, Line = g.Key.Item2, From = a, To = a };
                runs.Add(cur);
            }
        }
        return runs;
    }

    static bool IsTargetRoom(Room r, RouteKind kind, bool second) => r.Stage == Stage.Done && (kind == RouteKind.Fiber
        ? r.Type == RoomType.MeetMe
        : r.Type == (second ? RoomType.Switchgear : RoomType.UpsRoom));

    static bool IsTargetKit(ObjKind k, RouteKind kind) => kind == RouteKind.Fiber
        ? k is ObjKind.Odf or ObjKind.CoreRouter or ObjKind.DistSwitch
        : k is ObjKind.Ups or ObjKind.Switchgear;

    /// <summary>Rooms a system runs to: meet-me rooms, or UPS rooms (switch rooms when there are none).</summary>
    static List<Room> Targets(GameState s, IEnumerable<Room> rooms, RouteKind kind)
    {
        var list = rooms.Where(r => IsTargetRoom(r, kind, false)).ToList();
        if (list.Count == 0 && kind == RouteKind.Power) list = rooms.Where(r => IsTargetRoom(r, kind, true)).ToList();
        return list;
    }

    /// <summary>Plans every route on the site.</summary>
    public static RouteMap Plan(GameState s)
    {
        var map = new RouteMap();
        var built = s.Buildings.Where(b => b.Stage == Stage.Done && !s.IsPlanned(b)).ToList();
        var rooms = s.Rooms.Where(r => r.Stage == Stage.Done).ToList();
        var objects = s.Objects.Where(o => Counts(s, o)).ToList();
        foreach (var b in built)
        {
            var halls = rooms.Where(r => r.BuildingId == b.Id && r.Type == RoomType.DataHall).ToList();
            if (halls.Count == 0) continue;
            var grids = new Dictionary<int, Grid>();
            Grid GridOf(int f) => grids.TryGetValue(f, out var g) ? g : grids[f] = new Grid(s, b, f, rooms, objects);
            foreach (var kind in new[] { RouteKind.Fiber, RouteKind.Power })
            {
                var own = Targets(s, rooms.Where(r => r.BuildingId == b.Id), kind);
                // sources per floor: the end of every row run, and the PDUs in the halls (power)
                var sources = new Dictionary<int, List<Source>>();
                foreach (var hall in halls)
                {
                    var racks = objects.Where(o => o.Kind == ObjKind.Rack && o.Floor == hall.Floor && hall.Contains(o.X, o.Z)).ToList();
                    if (racks.Count == 0) continue;
                    if (own.Count == 0 && Targets(s, rooms, kind).Count == 0) continue;
                    if (!sources.TryGetValue(hall.Floor, out var list)) sources[hall.Floor] = list = new();
                    foreach (var run in Rows(s, hall, racks)) list.Add(new Source(run, hall));
                    if (kind == RouteKind.Power)
                        foreach (var p in objects.Where(o => Catalog.IsPdu(o.Kind) && o.Floor == hall.Floor && hall.Contains(o.X, o.Z)))
                            list.Add(new Source(p.X, p.Z));
                }
                if (sources.Count == 0) continue;
                var targetFloors = own.Select(r => r.Floor).Distinct().ToList();
                var arrivals = new Dictionary<int, List<Source>>();
                foreach (var (floor, list) in sources.OrderBy(k => GameState.Level(k.Key)))
                {
                    var grid = GridOf(floor);
                    HashSet<(int, int)> goal;
                    if (own.Count == 0)
                    {
                        // the room is in another building: leave through the outer wall that faces it
                        var far = Targets(s, rooms, kind).OrderBy(r => Dist(b, r)).First();
                        goal = new HashSet<(int, int)> { grid.Exit(far, kind, map) };
                    }
                    else if (targetFloors.Contains(floor))
                        goal = grid.Goal(own.Where(r => r.Floor == floor), kind);
                    else
                    {
                        // climb (or drop) to the nearest floor that has the room, through a riser beside it
                        var tf = targetFloors.OrderBy(t => Math.Abs(GameState.Level(t) - GameState.Level(floor))).First();
                        var hallsHere = list.Where(x => x.Hall != null).Select(x => x.Hall).Distinct().ToList();
                        var (cx, cz) = (hallsHere.Average(h => h.X + h.W / 2.0), hallsHere.Average(h => h.Z + h.D / 2.0));
                        var riser = GridOf(tf).RiserSpot(own.Where(r => r.Floor == tf), grid, cx, cz);
                        goal = new HashSet<(int, int)> { riser };
                        AddRisers(map, b, kind, riser, floor, tf);
                        if (!arrivals.TryGetValue(tf, out var arr)) arrivals[tf] = arr = new();
                        if (!arr.Any(a => (a.X, a.Z) == riser)) arr.Add(new Source(riser.Item1, riser.Item2));
                    }
                    grid.Route(map, kind, list, goal);
                }
                foreach (var (floor, list) in arrivals)
                {
                    var grid = GridOf(floor);
                    var goal = grid.Goal(own.Where(r => r.Floor == floor), kind);
                    var links = map.LinksOn(floor, kind);
                    // a riser that arrives on a floor where routes already run just joins them
                    grid.Route(map, kind, list, goal, links.Keys);
                }
            }
        }
        return map;
    }

    static double Dist(Building b, Room r) => Math.Abs(b.X + b.W / 2.0 - (r.X + r.W / 2.0)) + Math.Abs(b.Z + b.D / 2.0 - (r.Z + r.D / 2.0));

    static void AddRisers(RouteMap map, Building b, RouteKind kind, (int x, int z) at, int from, int to)
    {
        var y = kind == RouteKind.Fiber ? FiberY : PowerY;
        int lf = GameState.Level(from), lt = GameState.Level(to), step = Math.Sign(lt - lf);
        for (var l = lf; ; l += step)
        {
            var floor = l < 0 ? GameState.BasementFloor : l;
            float lo, hi;
            if (l == lf) (lo, hi) = step < 0 ? (0f, y) : (y, StoreyH);
            else if (l == lt) (lo, hi) = step < 0 ? (y, StoreyH) : (0f, y);
            else (lo, hi) = (0f, StoreyH);
            map.Risers.Add(new RouteRiser(floor, kind, at.x, at.z, lo, hi));
            if (l == lt) break;
        }
    }

    sealed class Source
    {
        public readonly int X, Z, Dx, Dz;
        public readonly RackRun Run;
        public readonly Room Hall;
        public Source(int x, int z) { X = x; Z = z; }
        public Source(RackRun run, Room hall) { Run = run; Hall = hall; }
        Source(int x, int z, int dx, int dz, RackRun run, Room hall) { X = x; Z = z; Dx = dx; Dz = dz; Run = run; Hall = hall; }
        /// <summary>The two ends of a run: the cell past each end and the way out.</summary>
        public IEnumerable<Source> Ends()
        {
            var (dx, dz) = Run.AlongX ? (1, 0) : (0, 1);
            var (ax, az) = Run.Cell(Run.To + 1);
            yield return new Source(ax, az, dx, dz, Run, Hall);
            var (bx, bz) = Run.Cell(Run.From - 1);
            yield return new Source(bx, bz, -dx, -dz, Run, Hall);
        }
    }

    /// <summary>The cells of one floor of a building with what it costs to run cabling over each.</summary>
    sealed class Grid
    {
        readonly GameState _s;
        readonly Building _b;
        readonly int _floor, _w, _d;
        readonly float[] _cost;
        readonly HashSet<(int, int, int)> _walls;
        readonly List<Room> _rooms;
        readonly List<PlacedObject> _objects;

        public Grid(GameState s, Building b, int floor, List<Room> rooms, List<PlacedObject> objects)
        {
            _s = s; _b = b; _floor = floor; _w = b.W; _d = b.D;
            _rooms = rooms.Where(r => r.BuildingId == b.Id && r.Floor == floor).ToList();
            _objects = objects.Where(o => o.Floor == floor && b.Contains(o.X, o.Z)).ToList();
            _walls = s.WallEdges(floor, false);
            _cost = new float[_w * _d];
            for (var i = 0; i < _cost.Length; i++) _cost[i] = 1.2f;            // open floor
            foreach (var r in _rooms)
            {
                var c = r.Type switch
                {
                    RoomType.Corridor => 0.8f,
                    RoomType.DataHall => 1.1f,
                    RoomType.MeetMe or RoomType.UpsRoom or RoomType.Switchgear or RoomType.Transformer or RoomType.Battery => 1.5f,
                    RoomType.Storage or RoomType.LoadingDock or RoomType.Warehouse or RoomType.BurnIn or RoomType.Refurbish => 1.6f,
                    _ => 3f,
                };
                foreach (var (x, z) in r.CellList()) if (In(x, z)) _cost[I(x, z)] = c;
            }
            foreach (var o in _objects.Where(o => o.Kind == ObjKind.Rack)) if (In(o.X, o.Z)) _cost[I(o.X, o.Z)] = 6f;
            // lift shafts and stairs run through every floor: no cabling across them
            foreach (var o in objects.Where(o => Catalog.IsShaft(o.Kind) && b.Contains(o.X, o.Z)))
                foreach (var (x, z) in GameState.Cells(o)) if (In(x, z)) _cost[I(x, z)] = Blocked;
        }

        bool In(int x, int z) => x >= _b.X && z >= _b.Z && x < _b.X + _w && z < _b.Z + _d;
        int I(int x, int z) => (z - _b.Z) * _w + (x - _b.X);
        (int x, int z) XZ(int i) => (_b.X + i % _w, _b.Z + i / _w);
        float Step(int x, int z, int dx, int dz) => _walls.Contains(Edge(x, z, dx, dz)) ? WallCost : 0f;

        /// <summary>Equipment cells in the target rooms, or all their cells while they have no equipment yet.</summary>
        public HashSet<(int, int)> Goal(IEnumerable<Room> targets, RouteKind kind)
        {
            var set = new HashSet<(int, int)>();
            foreach (var r in targets)
            {
                var kit = _objects.Where(o => IsTargetKit(o.Kind, kind) && r.Contains(o.X, o.Z)).ToList();
                if (kit.Count > 0) foreach (var o in kit) set.Add((o.X, o.Z));
                else foreach (var c in r.CellList()) if (In(c.x, c.z) && _cost[I(c.x, c.z)] < Blocked) set.Add(c);
            }
            return set;
        }

        /// <summary>The cell where a riser comes up: in the target room on the target floor, as close to the halls as can be.</summary>
        public (int, int) RiserSpot(IEnumerable<Room> targets, Grid source, double cx, double cz)
        {
            var best = (0, 0); var bestD = double.MaxValue;
            foreach (var r in targets)
                foreach (var (x, z) in r.CellList())
                {
                    if (!In(x, z) || _cost[I(x, z)] >= Blocked || source._cost[source.I(x, z)] >= Blocked) continue;
                    var d = Math.Abs(x + 0.5 - cx) + Math.Abs(z + 0.5 - cz) + (_objects.Any(o => o.X == x && o.Z == z) ? 0.5 : 0);
                    if (d < bestD) { bestD = d; best = (x, z); }
                }
            return best;
        }

        /// <summary>A cell on the outer wall facing a room in another building; the run passes the wall through a sleeve.</summary>
        public (int, int) Exit(Room far, RouteKind kind, RouteMap map)
        {
            double tx = far.X + far.W / 2.0, tz = far.Z + far.D / 2.0;
            var best = (_b.X, _b.Z, 0, 0); var bestD = double.MaxValue;
            for (var x = _b.X; x < _b.X + _w; x++)
                for (var z = _b.Z; z < _b.Z + _d; z++)
                {
                    if (x != _b.X && z != _b.Z && x != _b.X + _w - 1 && z != _b.Z + _d - 1) continue;
                    if (_cost[I(x, z)] >= Blocked) continue;
                    int dx = x == _b.X ? -1 : x == _b.X + _w - 1 ? 1 : 0, dz = dx != 0 ? 0 : z == _b.Z ? -1 : 1;
                    var d = Math.Abs(x + 0.5 + dx - tx) + Math.Abs(z + 0.5 + dz - tz);
                    if (d < bestD) { bestD = d; best = (x, z, dx, dz); }
                }
            var (ex, ez, odx, odz) = best;
            var links = map.LinksOn(_floor, kind);
            links[(ex, ez)] = links.GetValueOrDefault((ex, ez)) | Bit(odx, odz);
            var (wx, wz, wd) = Edge(ex, ez, odx, odz);
            map.Sleeves.Add(new RouteSleeve(_floor, kind, wx, wz, wd, 0, 0));
            return (ex, ez);
        }

        // search buffers, reused with a stamp
        float[] _g; int[] _from; int[] _seen; int _stamp;

        /// <summary>Joins every source to the goal, nearest first; later sources join what is already laid.</summary>
        public void Route(RouteMap map, RouteKind kind, List<Source> sources, HashSet<(int, int)> goal, IEnumerable<(int x, int z)> laid = null)
        {
            var tree = new HashSet<int>();
            foreach (var (x, z) in goal) if (In(x, z)) tree.Add(I(x, z));
            if (laid != null) foreach (var (x, z) in laid) if (In(x, z)) tree.Add(I(x, z));
            if (tree.Count == 0) return;
            var field = Field(tree);
            // pick the end of each run nearest the goal
            var picked = new List<(Source s, float d)>();
            foreach (var src in sources)
            {
                if (src.Run == null) { if (In(src.X, src.Z)) picked.Add((src, field[I(src.X, src.Z)])); continue; }
                Source best = null; var bd = float.MaxValue;
                foreach (var e in src.Ends())
                {
                    if (!In(e.X, e.Z)) continue;
                    var d = field[I(e.X, e.Z)];
                    if (d < bd) { bd = d; best = e; }
                }
                if (best != null && bd < float.MaxValue) picked.Add((best, bd));
            }
            var links = map.LinksOn(_floor, kind);
            foreach (var (src, _) in picked.OrderBy(p => p.d))
            {
                var path = Search(src, tree);
                if (path == null) continue;
                for (var k = 0; k + 1 < path.Count; k++)
                {
                    var (ax, az) = XZ(path[k]); var (bx, bz) = XZ(path[k + 1]);
                    int dx = bx - ax, dz = bz - az;
                    links[(ax, az)] = links.GetValueOrDefault((ax, az)) | Bit(dx, dz);
                    links[(bx, bz)] = links.GetValueOrDefault((bx, bz)) | Bit(-dx, -dz);
                    var e = Edge(ax, az, dx, dz);
                    if (_walls.Contains(e)) map.Sleeves.Add(new RouteSleeve(_floor, kind, e.Item1, e.Item2, e.Item3, 0, 0));
                }
                foreach (var i in path) tree.Add(i);
                var end = XZ(path[^1]);
                if (path.Count == 1) links[end] = links.GetValueOrDefault(end);
                // power drops from the trunk onto the UPS or switchboard it reaches
                if (kind == RouteKind.Power && goal.Contains(end) && _objects.Any(o => IsTargetKit(o.Kind, kind) && o.X == end.x && o.Z == end.z)
                    && !map.Risers.Any(r => r.Floor == _floor && r.Kind == kind && (r.X, r.Z) == end))
                    map.Risers.Add(new RouteRiser(_floor, kind, end.x, end.z, EquipmentTop, PowerY));
                if (src.Run == null) continue;
                map.Ends.Add(new RowEnd(_floor, kind, src.X, src.Z, src.Dx, src.Dz, src.Run.Rot, src.Hall.Busbar));
                // the run leaves the row through a wall when the row stands against it
                var lastX = src.X - src.Dx; var lastZ = src.Z - src.Dz;
                var we = Edge(lastX, lastZ, src.Dx, src.Dz);
                if (_walls.Contains(we))
                {
                    var (fx, fz) = Front(src.Run.Rot);
                    var off = kind == RouteKind.Fiber ? 0.22f : -0.3f;
                    map.Sleeves.Add(new RouteSleeve(_floor, kind, we.Item1, we.Item2, we.Item3, fx * off, fz * off));
                }
            }
        }

        /// <summary>Cheapest cost from every cell to the tree, without turns (to pick run ends and the order).</summary>
        float[] Field(HashSet<int> tree)
        {
            var dist = new float[_cost.Length];
            Array.Fill(dist, float.MaxValue);
            var q = new PriorityQueue<int, float>();
            foreach (var i in tree) { dist[i] = 0; q.Enqueue(i, 0); }
            while (q.TryDequeue(out var i, out var d))
            {
                if (d > dist[i]) continue;
                var (x, z) = XZ(i);
                foreach (var (dx, dz, _) in Dirs)
                {
                    int nx = x + dx, nz = z + dz;
                    if (!In(nx, nz)) continue;
                    var n = I(nx, nz);
                    var c = _cost[n];
                    if (c >= Blocked) continue;
                    var nd = d + c + Step(x, z, dx, dz);
                    if (nd < dist[n]) { dist[n] = nd; q.Enqueue(n, nd); }
                }
            }
            return dist;
        }

        /// <summary>Cheapest path with turn costs from a source to any tree cell (cell indices, source first).</summary>
        List<int> Search(Source src, HashSet<int> tree)
        {
            var start = I(src.X, src.Z);
            if (tree.Contains(start)) return new List<int> { start };
            var n4 = _cost.Length * 4;
            if (_g == null || _g.Length != n4) { _g = new float[n4]; _from = new int[n4]; _seen = new int[n4]; _stamp = 0; }
            _stamp++;
            var q = new PriorityQueue<int, float>();
            for (var d = 0; d < 4; d++)
            {
                // a row end leaves straight on; turning at once costs a turn
                var c = src.Run == null || (Dirs[d].dx == src.Dx && Dirs[d].dz == src.Dz) ? 0f : Turn;
                var st = start * 4 + d;
                _g[st] = c; _from[st] = -1; _seen[st] = _stamp;
                q.Enqueue(st, c);
            }
            while (q.TryDequeue(out var st, out var g))
            {
                if (g > _g[st]) continue;
                var i = st / 4; var dir = st % 4;
                if (tree.Contains(i))
                {
                    var path = new List<int>();
                    for (var k = st; k >= 0; k = _from[k]) path.Add(k / 4);
                    path.Reverse();
                    return path;
                }
                var (x, z) = XZ(i);
                for (var d = 0; d < 4; d++)
                {
                    var (dx, dz, _) = Dirs[d];
                    int nx = x + dx, nz = z + dz;
                    if (!In(nx, nz)) continue;
                    var n = I(nx, nz);
                    var c = _cost[n];
                    if (c >= Blocked) continue;
                    var ng = g + c + Step(x, z, dx, dz) + (d != dir ? Turn : 0f);
                    var ns = n * 4 + d;
                    if (_seen[ns] == _stamp && ng >= _g[ns]) continue;
                    _seen[ns] = _stamp; _g[ns] = ng; _from[ns] = st;
                    q.Enqueue(ns, ng);
                }
            }
            return null;
        }
    }

    /// <summary>Front of a rack (same as WorldView.FrontOffset).</summary>
    public static (int dx, int dz) Front(int rot) => (rot % 4) switch { 1 => (-1, 0), 2 => (0, -1), 3 => (1, 0), _ => (0, 1) };
}
