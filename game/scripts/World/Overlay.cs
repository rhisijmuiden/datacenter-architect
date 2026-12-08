using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

public enum OverlayMode { None, Power, Cooling, Network }

/// <summary>
/// X-ray overlay over the world. Power: amber lines from the grid connection via transformers, switchgear,
/// UPS and PDUs to the rack rows, with dots that run faster the busier a link is; overloaded links and racks
/// without power turn red. Cooling: cold air from the CRAH units to the rows, warm water to the chillers
/// and cooling towers, and racks coloured by the temperature of their hall. Network: orange fiber from the cable entries on
/// the plot border along your own main ducts (straight legs, 90° corners) to the meet-me room, then in straight tray runs to
/// the core routers, the distribution and hall switches and the rows;
/// dots run faster the busier a link is, congested links and offline racks turn red.
/// </summary>
public partial class Overlay : Node3D
{
    record struct Seg(Vector3 A, Vector3 B, float Speed, Color Color, int Dots, bool Wide = false);

    GameState _s;
    OverlayMode _mode;
    readonly List<Seg> _segs = new();
    MultiMesh _dots;
    float[] _dotBuf;
    double _rebuild, _refresh;
    (int, int) _sig = (-1, -1);
    float _t;
    Node3D _root;
    static StandardMaterial3D _mat;

    public OverlayMode Mode
    {
        get => _mode;
        set { _mode = value; _rebuild = 0; _refresh = 0; Visible = value != OverlayMode.None; }
    }

    static StandardMaterial3D Mat()
    {
        if (_mat != null) return _mat;
        _mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, NoDepthTest = true, RenderPriority = 10,
        };
        return _mat;
    }

    public void Sync(GameState s, double delta)
    {
        _s = s;
        if (_mode == OverlayMode.None || s == null) return;
        // a rebuild walks every rack (tens of milliseconds in a huge hall): straight away (at most twice a second) when
        // something was built or removed, otherwise every few seconds for the changing loads
        _rebuild -= delta;
        _refresh -= delta;
        var sig = (s.Revision, s.LayoutRevision);
        if (_rebuild <= 0 && (sig != _sig || _refresh <= 0)) { _rebuild = 0.5; _refresh = 3; _sig = sig; using (Prof.Go("ov.Rebuild")) Rebuild(); }
        _t += (float)delta;
        if (_dots == null || _dotBuf == null) return;
        // the dots move along their lines: one buffer for the engine per frame instead of a call per dot
        var i = 0;
        foreach (var seg in _segs)
        {
            for (var k = 0; k < seg.Dots; k++)
            {
                var f = (_t * seg.Speed / Math.Max(0.5f, seg.A.DistanceTo(seg.B)) * 3f + k / (float)seg.Dots) % 1f;
                var p = seg.A.Lerp(seg.B, f);
                var o = i++ * 16;
                _dotBuf[o + 3] = p.X; _dotBuf[o + 7] = p.Y; _dotBuf[o + 11] = p.Z;
            }
        }
        _dots.Buffer = _dotBuf;
    }

    // ---------------- geometry helpers ----------------
    static Vector3 Top(GameState s, PlacedObject o, float h)
    {
        var (w, d) = GameState.Footprint(o);
        return new Vector3(o.X + w / 2f, WorldView.ObjectY(s, o) + h, o.Z + d / 2f);
    }

    static T Nearest<T>(IEnumerable<T> list, Vector3 p, Func<T, Vector3> pos) where T : class
        => list.OrderBy(x => pos(x).DistanceSquaredTo(p)).FirstOrDefault();

    void Add(Vector3 a, Vector3 b, float ratio, Color c, bool flow = true, bool wide = false)
    {
        var len = a.DistanceTo(b);
        if (len < 0.05f) return;
        var speed = flow ? Mathf.Clamp(0.35f + ratio * 1.6f, 0.35f, 2.4f) : 0.12f;
        var dots = flow ? Mathf.Clamp((int)(len / (wide ? 1.3f : 2.2f)), 1, wide ? 16 : 10) : Mathf.Clamp((int)(len / 5f), 1, 3);
        _segs.Add(new Seg(a, b, speed, c, dots, wide));
    }

    /// <summary>Hosting traffic: a wide, bright orange stream with more dots (hosting phase D).</summary>
    static readonly Color HostFlow = new("ff6a10");
    static readonly Color WideDot = new("fff1c4");

    /// <summary>
    /// A straight run like a real cable tray: up (or down) to the higher of the two heights, along x, along z, then down.
    /// No diagonals through the air: fiber follows trays and ducts.
    /// </summary>
    void Ortho(Vector3 a, Vector3 b, float ratio, Color c, bool flow = true, bool wide = false)
    {
        var h = Math.Max(a.Y, b.Y);
        var p1 = new Vector3(a.X, h, a.Z);
        var p2 = new Vector3(b.X, h, a.Z);
        var p3 = new Vector3(b.X, h, b.Z);
        Add(a, p1, ratio, c, flow, wide); Add(p1, p2, ratio, c, flow, wide); Add(p2, p3, ratio, c, flow, wide); Add(p3, b, ratio, c, flow, wide);
    }

    static float DistToRect(Vector3 p, Building b)
    {
        var dx = Math.Max(Math.Max(b.X - p.X, 0), p.X - (b.X + b.W));
        var dz = Math.Max(Math.Max(b.Z - p.Z, 0), p.Z - (b.Z + b.D));
        return dx + dz;
    }

    /// <summary>The point on the building's wall straight across from p.</summary>
    static Vector3 OnRect(Vector3 p, Building b) =>
        new(Math.Clamp(p.X, b.X + 0.3f, b.X + b.W - 0.3f), p.Y, Math.Clamp(p.Z, b.Z + 0.3f, b.Z + b.D - 0.3f));

    static Transform3D LineXf(Vector3 a, Vector3 b, float thick)
    {
        var dir = b - a;
        var len = dir.Length();
        var x = dir / len;
        var up = Mathf.Abs(x.Dot(Vector3.Up)) > 0.95f ? Vector3.Forward : Vector3.Up;
        var z = x.Cross(up).Normalized();
        var y = z.Cross(x).Normalized();
        return new Transform3D(new Basis(x * len, y * thick, z * thick), (a + b) / 2);
    }

    /// <summary>Rows of racks: neighbouring racks in a hall on one line facing the same way.</summary>
    public static List<List<PlacedObject>> Rows(IEnumerable<PlacedObject> racks)
    {
        var rows = new List<List<PlacedObject>>();
        foreach (var g in racks.GroupBy(o => (o.Floor, o.Rot % 2, o.Rot % 2 == 0 ? o.Z : o.X)))
        {
            var along = g.OrderBy(o => o.Rot % 2 == 0 ? o.X : o.Z).ToList();
            var cur = new List<PlacedObject>();
            foreach (var o in along)
            {
                if (cur.Count > 0)
                {
                    var p = cur[^1];
                    var gap = (o.Rot % 2 == 0 ? o.X - p.X : o.Z - p.Z);
                    if (gap > 1) { rows.Add(cur); cur = new List<PlacedObject>(); }
                }
                cur.Add(o);
            }
            if (cur.Count > 0) rows.Add(cur);
        }
        return rows;
    }

    // rows only change when something is built, moved or removed: kept between the refreshes for the changing loads
    List<List<PlacedObject>> _rows;
    int _rowsSig;
    List<List<PlacedObject>> RowsOf(List<PlacedObject> racks)
    {
        var h = new HashCode();
        foreach (var o in racks) { h.Add(o); h.Add(o.X); h.Add(o.Z); h.Add(o.Rot); h.Add(o.Floor); }
        var sig = h.ToHashCode();
        if (_rows == null || sig != _rowsSig) using (Prof.Go("ov.rows")) { _rows = Rows(racks); _rowsSig = sig; }
        return _rows;
    }

    // ---------------- build ----------------
    void Rebuild()
    {
        _root?.QueueFree();
        _root = new Node3D(); AddChild(_root);
        _segs.Clear(); _dots = null; _dotBuf = null;
        var s = _s;
        InfraReport r; using (Prof.Go("ov.infra")) r = s.Infra;
        var lines = new List<(Transform3D, Color)>();
        var plates = new List<(Transform3D, Color)>();
        var pObjs = Prof.Go("ov.objs");
        var objs = s.Objects.Where(o => o.Status >= ObjStatus.Placed || !o.Def.Chain).ToList();
        var racks = objs.Where(o => o.Kind == ObjKind.Rack).ToList();
        var halls = s.Rooms.Where(x => x.Type == RoomType.DataHall).ToList();
        Room HallOf(PlacedObject o) => halls.FirstOrDefault(h => h.Floor == o.Floor && h.Contains(o.X, o.Z));
        var power = Brand.Power; var cool = Brand.Cooling; var bad = Brand.Critical;
        var standby = new Color(Brand.Power, 0.45f);
        pObjs.Dispose();

        if (_mode == OverlayMode.Power)
        {
            var g = s.GridStation;
            var station = new Vector3(g.x + g.w / 2f, 3.2f, g.z + g.d / 2f);
            var link = r.Links.ToDictionary(l => l.Link);
            Color C(PowerLink l) => link[l].Ratio > 1 ? bad : power;
            float R(PowerLink l) => (float)Math.Min(1.5, link[l].Ratio);
            var trafos = objs.Where(o => o.Kind == ObjKind.Transformer).ToList();
            var switches = objs.Where(o => o.Kind == ObjKind.Switchgear).ToList();
            var ups = objs.Where(o => o.Kind == ObjKind.Ups).ToList();
            var pdus = objs.Where(o => Catalog.IsPdu(o.Kind)).ToList();
            foreach (var t in trafos) Add(station, Top(s, t, 2.4f), R(PowerLink.Grid), C(PowerLink.Grid));
            foreach (var w in switches)
            {
                var p = Top(s, w, 2.4f);
                var src = trafos.Count == 0 ? station : Top(s, Nearest(trafos, p, t => Top(s, t, 2.4f)), 2.4f);
                Add(src, p, R(PowerLink.Transformers), C(PowerLink.Transformers));
            }
            foreach (var gen in objs.Where(o => o.Kind == ObjKind.Generator))
            {
                var p = Top(s, gen, 2.8f);
                var w = Nearest(switches, p, x => Top(s, x, 2.4f));
                if (w != null) Add(p, Top(s, w, 2.4f), 0, standby, false);
            }
            var gens = objs.Where(o => o.Kind == ObjKind.Generator).ToList();
            foreach (var tank in objs.Where(o => o.Kind is ObjKind.DieselTank or ObjKind.UndergroundTank))
            {
                var under = tank.Kind == ObjKind.UndergroundTank;
                var p = under ? Top(s, tank, -1.1f) : Top(s, tank, 1.4f);
                if (under)
                {
                    var (w, d) = GameState.Footprint(tank);
                    plates.Add((new Transform3D(Basis.Identity.Scaled(new Vector3(w - 0.2f, 1.6f, d - 0.2f)), p), new Color(Brand.Power, 0.3f)));
                }
                var gn = Nearest(gens, p, x => Top(s, x, 0.4f));
                if (gn != null) Add(p, Top(s, gn, 0.4f), 0, standby, false);
            }
            // feeders follow the power tree: every UPS to its switchboard, every PDU or busbar run to its UPS (or switchboard)
            var tree = r.Tree;
            Vector3? Upstream(PowerNode n, Vector3 p)
            {
                var up = n?.Parent?.Obj;
                if (up != null) return Top(s, up, 2.4f);
                return null;
            }
            foreach (var u in ups)
            {
                var p = Top(s, u, 2.4f);
                var src = Upstream(tree?.Node(u), p);
                if (src != null) Add(src.Value, p, R(PowerLink.Switchgear), C(PowerLink.Switchgear));
            }
            foreach (var b in objs.Where(o => o.Kind == ObjKind.Battery))
            {
                var p = Top(s, b, 2.2f);
                var u = Nearest(ups, p, x => Top(s, x, 2.4f));
                if (u != null) Add(p, Top(s, u, 2.4f), 0, standby, false);
            }
            foreach (var pd in pdus)
            {
                var p = Top(s, pd, 2.2f);
                var node = tree?.Node(pd);
                var src = Upstream(node, p);
                if (src != null) Add(src.Value, p, (float)Math.Min(1.5, node.FailoverRatio), node.FailoverShort ? bad : power);
            }
            using var pRows = Prof.Go("ov.powerRest");
            var busbarAt = new Dictionary<Room, Vector3>();
            foreach (var h in halls.Where(h => h.Busbar))
            {
                var p = new Vector3(h.X + h.W / 2f, WorldView.Base(h.Floor) + 2.6f, h.Z + 0.6f);
                busbarAt[h] = p;
                var run = tree?.SourcesIn(h).FirstOrDefault(n => n.Kind == PowerNodeKind.Busbar);
                var src = Upstream(run, p);
                if (src != null) Add(src.Value, p, R(PowerLink.Ups), C(PowerLink.Ups));
            }
            foreach (var row in RowsOf(racks))
            {
                var hall = HallOf(row[0]);
                var a = Top(s, row[0], 2.45f); var b = Top(s, row[^1], 2.45f);
                var mid = (a + b) / 2;
                var down = row.Any(o => r.Down.Contains(o.Id));
                Vector3? src = null;
                if (hall != null && busbarAt.TryGetValue(hall, out var bb)) src = bb;
                var pdu = hall == null ? null : Nearest(pdus.Where(p => HallOf(p) == hall), mid, x => Top(s, x, 2.2f));
                if (src == null && pdu != null) src = Top(s, pdu, 2.2f);
                var hi = hall == null ? null : r.Halls.FirstOrDefault(x => x.Room == hall);
                var ratio = hi == null || hi.DistributionKw <= 0 ? 1f : (float)(hi.ItKw / hi.DistributionKw);
                if (src != null) Add(src.Value, a, ratio, down ? bad : power);
                if (row.Count > 1) Add(a, b, ratio, down ? bad : power);
            }
            using (Prof.Go("ov.powerPlates"))
            foreach (var o in racks.Where(o => o.Status == ObjStatus.Live))
                plates.Add((new Transform3D(Basis.Identity.Scaled(new Vector3(0.9f, 0.05f, 0.9f)), Top(s, o, 2.14f)), r.Down.Contains(o.Id) ? new Color(bad, 0.85f) : new Color(power, 0.7f)));
        }
        else if (_mode == OverlayMode.Cooling)
        {
            var rejects = objs.Where(o => o.Def.RejectKw > 0).ToList();
            var rowsByHall = RowsOf(racks).GroupBy(row => HallOf(row[0])).Where(g => g.Key != null).ToDictionary(g => g.Key, g => g.ToList());
            var crahs = objs.Where(o => o.Kind == ObjKind.Crah).ToList();
            HallInfo Info(Room h) => r.Halls.FirstOrDefault(x => x.Room == h);
            // cold air: every row gets it from the nearest CRAH unit in its hall
            foreach (var (hall, rows) in rowsByHall)
            {
                var hi = Info(hall);
                var ratio = hi == null ? 0 : (float)Math.Min(1.5, hi.CoolRatio);
                var col = hi != null && hi.CoolRatio > 1 ? bad : cool;
                foreach (var row in rows)
                {
                    var mid = (Top(s, row[0], 0.3f) + Top(s, row[^1], 0.3f)) / 2;
                    var crah = Nearest(crahs.Where(c => HallOf(c) == hall), mid, x => Top(s, x, 2.3f));
                    if (crah != null) Add(Top(s, crah, 2.3f), mid, ratio, col);
                }
            }
            // warm water: every CRAH unit sends its heat to the nearest chiller or cooling tower
            foreach (var crah in crahs)
            {
                var p = Top(s, crah, 2.3f);
                var rj = Nearest(rejects, p, x => Top(s, x, 2f));
                if (rj != null) Add(p, Top(s, rj, 2f), (float)Math.Min(1.5, r.CoolRatio), r.RejectKw < r.HeatKw ? bad : new Color(Brand.Fiber.Lerp(cool, 0.35f), 0.85f));
            }
            foreach (var o in racks.Where(o => o.Status == ObjStatus.Live))
            {
                var hall = HallOf(o);
                var t = hall?.Temp ?? 20;
                var col = r.Down.Contains(o.Id) && hall?.Hot == true ? bad : t < 25 ? cool : t < 29 ? Brand.Power : bad;
                plates.Add((new Transform3D(Basis.Identity.Scaled(new Vector3(0.9f, 0.05f, 0.9f)), Top(s, o, 2.14f)), new Color(col, 0.75f)));
            }
        }

        else if (_mode == OverlayMode.Network)
        {
            var n = s.Net;
            var fiber = Brand.Fiber;
            var idle = new Color(Brand.Fiber, 0.45f);
            var upRatio = (float)Math.Min(1.5, n.Link(NetLink.Upstream).Ratio);
            var upColor = n.Served < 0.999 ? bad : fiber;
            var mmr = s.Rooms.Where(x => x.Type == RoomType.MeetMe && x.Stage == Stage.Done).ToList();
            bool InMmr(PlacedObject o) => mmr.Any(m => m.Floor == o.Floor && m.Contains(o.X, o.Z));
            var odfs = objs.Where(o => o.Kind == ObjKind.Odf && InMmr(o)).ToList();
            var cores = objs.Where(o => o.Kind == ObjKind.CoreRouter && InMmr(o)).ToList();
            var spines = objs.Where(o => Catalog.IsHallSwitch(o.Kind)).ToList();
            var dists = objs.Where(o => o.Kind == ObjKind.DistSwitch && InMmr(o)).ToList();
            // your own main ducts: straight legs with 90° corners, handholes at the ends and corners
            foreach (var di in n.Ducts)
            {
                var used = di.Used > 0;
                var col = used ? (di.Used >= di.Duct.Ways ? Brand.Warning : upColor) : idle;
                var pts = di.Duct.Corner().Select(p => new Vector3(p.x + 0.5f, 0.3f, p.z + 0.5f)).ToList();
                for (var i = 1; i < pts.Count; i++) Add(pts[i - 1], pts[i], used ? upRatio : 0, col, used);
                foreach (var h in di.Duct.Handholes())
                    plates.Add((new Transform3D(Basis.Identity.Scaled(new Vector3(0.8f, 0.05f, 0.8f)), new Vector3(h.x + 0.5f, 0.3f, h.z + 0.5f)), new Color(used ? fiber : idle, 0.9f)));
                // into the building: from the duct end along the wall to the nearest ODF, up and along the tray
                if (di.ToMmr && di.Mmr != null)
                {
                    var end = pts.OrderBy(p => DistToRect(p, di.Mmr)).First();
                    var wall = OnRect(end, di.Mmr);
                    Add(end, wall, used ? upRatio : 0, col, used);
                    var odf = Nearest(odfs.Where(o => di.Mmr.Contains(o.X, o.Z)), wall, x => Top(s, x, 2.3f));
                    if (odf != null) Ortho(wall, Top(s, odf, 2.3f), used ? upRatio : 0, col, used);
                }
            }
            // cable entries on the plot border: the carriers' cables come in here and drop into the duct
            foreach (var e in n.Entries)
            {
                var p = Top(s, e.Entry, 0.3f);
                var used = e.Used > 0;
                var col = e.Entry.Broken || !e.Connected ? bad : used ? fiber : idle;
                plates.Add((new Transform3D(Basis.Identity.Scaled(new Vector3(1.1f, 0.08f, 1.1f)), p), new Color(col, 0.95f)));
                // the carrier side: a short straight line off the plot, across the border
                var outward = e.Side switch { 0 => new Vector3(0, 0, -1), 1 => new Vector3(1, 0, 0), 2 => new Vector3(0, 0, 1), _ => new Vector3(-1, 0, 0) };
                Add(p + outward * 6, p, used ? upRatio : 0, used ? upColor : idle, used);
                var dc = n.Ducts.Where(d => d.Duct.Cells().Any(c => System.Math.Abs(c.x - e.Entry.X) + System.Math.Abs(c.z - e.Entry.Z) <= 1)).Select(d => d.Duct.Cells().OrderBy(c => System.Math.Abs(c.x - e.Entry.X) + System.Math.Abs(c.z - e.Entry.Z)).First()).ToList();
                if (dc.Count > 0) Add(p, new Vector3(dc[0].x + 0.5f, 0.3f, dc[0].z + 0.5f), used ? upRatio : 0, used ? upColor : idle, used);
            }
            // dark fiber to peers leaves straight off the plot from the first entry in use
            var firstEntry = n.Entries.FirstOrDefault(e => e.Used > 0);
            if (firstEntry != null)
            {
                var a = Top(s, firstEntry.Entry, 0.3f);
                var along = firstEntry.Side is 0 or 2 ? new Vector3(1, 0, 0) : new Vector3(0, 0, 1);
                var outward = firstEntry.Side switch { 0 => new Vector3(0, 0, -1), 1 => new Vector3(1, 0, 0), 2 => new Vector3(0, 0, 1), _ => new Vector3(-1, 0, 0) };
                var i = 0;
                foreach (var (rival, gbps) in n.PeerFlows)
                {
                    var off = a + along * (1.2f * ++i);
                    Ortho(a, off + outward * 18, (float)Math.Min(1.5, gbps / 10), fiber);
                }
            }
            foreach (var c in cores)
            {
                var p = Top(s, c, 2.3f);
                var odf = Nearest(odfs, p, x => Top(s, x, 2.3f));
                if (odf != null) Ortho(Top(s, odf, 2.3f), p, upRatio, upColor);
            }
            var coreRatio = (float)Math.Min(1.5, n.Link(NetLink.Core).Ratio);
            // the tree: distribution switches on the core, hall switches on their distribution switch (or straight on the core)
            foreach (var d in dists)
            {
                var p = Top(s, d, 2.3f);
                var c = Nearest(cores, p, x => Top(s, x, 2.3f));
                if (c != null) Ortho(Top(s, c, 2.3f), p, coreRatio, n.Link(NetLink.Core).Ratio > 1 ? bad : fiber);
            }
            foreach (var sp in spines)
            {
                var p = Top(s, sp, 2.4f);
                n.Uplink.TryGetValue(sp.Id, out var up);
                var ds = up > 0 ? dists.FirstOrDefault(x => x.Id == up) : null;
                var c = ds ?? Nearest(cores, p, x => Top(s, x, 2.3f));
                if (c != null) Ortho(Top(s, c, 2.3f), p, coreRatio, up < 0 || n.Link(NetLink.Core).Ratio > 1 ? bad : fiber);
            }
            // hosting traffic now against the day's peak: the stream to the hosting halls runs faster as it heads for the peak
            var hostNow = s.Hosting.Started ? s.HostingGbpsAt(s.Hours) : 0;
            var hostPeak = 0.0;
            if (hostNow > 0) for (var hr = 0; hr < 24; hr++) hostPeak = Math.Max(hostPeak, s.HostingGbpsAt(Math.Floor(s.Hours / 24) * 24 + hr + 0.5));
            var hostRatio = hostPeak > 0 ? (float)Math.Clamp(0.3 + hostNow / hostPeak, 0.3, 1.5) : 0.3f;
            var hostHalls = new HashSet<Room>();
            foreach (var row in RowsOf(racks))
            {
                var hall = HallOf(row[0]);
                var a = Top(s, row[0], 2.35f); var b = Top(s, row[^1], 2.35f);
                var off = row.Any(o => n.Offline.Contains(o.Id));
                var sp = hall == null ? null : Nearest(spines.Where(x => HallOf(x) == hall), (a + b) / 2, x => Top(s, x, 2.4f));
                var host = GameState.IsHostingHall(hall) && s.Hosting.Started;
                var col = off ? bad : host ? HostFlow : fiber;
                if (host) hostHalls.Add(hall);
                if (sp != null) Ortho(Top(s, sp, 2.4f), a, host ? hostRatio : upRatio, col, true, host);
                if (row.Count > 1) Add(a, b, host ? hostRatio : upRatio, col, true, host);
            }
            // a wide orange trunk from the core routers to every hosting hall: the hosting company's traffic out to the internet
            foreach (var hall in hostHalls)
            {
                var mid = new Vector3(hall.X + hall.W / 2f, 0, hall.Z + hall.D / 2f);
                var hs = spines.Where(x => HallOf(x) == hall).ToList();
                var to = hs.Count > 0 ? Top(s, Nearest(hs, mid, x => Top(s, x, 2.4f)), 3.1f) : new Vector3(mid.X, WorldView.ObjectY(s, racks.First(r => HallOf(r) == hall)) + 3.1f, mid.Z);
                var core = Nearest(cores, to, x => Top(s, x, 2.3f));
                if (core != null) Ortho(Top(s, core, 3.1f), to, hostRatio, HostFlow, true, true);
            }
            foreach (var o in racks.Where(o => o.Status == ObjStatus.Live))
            {
                var col = n.Offline.Contains(o.Id) ? new Color(bad, 0.85f) : r.Down.Contains(o.Id) ? new Color(Brand.InkDim, 0.6f)
                    : hostHalls.Contains(HallOf(o)) ? new Color(HostFlow, 0.85f) : new Color(fiber, 0.7f);
                plates.Add((new Transform3D(Basis.Identity.Scaled(new Vector3(0.9f, 0.05f, 0.9f)), Top(s, o, 2.14f)), col));
            }
        }

        var pMesh = Prof.Go("ov.mesh");
        foreach (var seg in _segs) lines.Add((LineXf(seg.A, seg.B, seg.Wide ? 0.22f : seg.Color.A < 0.6f ? 0.05f : 0.08f), new Color(seg.Color, seg.Color.A * (seg.Wide ? 0.9f : 0.55f))));
        Instances(0, lines);
        Instances(1, plates);
        pMesh.Dispose();
        using var pDots = Prof.Go("ov.dots");
        var count = _segs.Sum(x => x.Dots);
        if (count > 0)
        {
            _dots = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new SphereMesh { Radius = 0.14f, Height = 0.28f, RadialSegments = 8, Rings = 4 }, InstanceCount = count };
            var xf = new List<Transform3D>(count); var cols = new List<Color>(count);
            foreach (var seg in _segs)
                for (var k = 0; k < seg.Dots; k++) { cols.Add(seg.Wide ? WideDot : seg.Color.A < 0.6f ? new Color(seg.Color, 0.8f) : seg.Color.Lightened(0.25f)); xf.Add(new Transform3D(Basis.Identity, seg.A)); }
            // keep our own copy of the buffer: reading MultiMesh.Buffer back waits for the renderer (tens of milliseconds)
            _dotBuf = new float[count * 16];
            for (var i = 0; i < count; i++)
            {
                var o = i * 16; var p = xf[i].Origin; var c = cols[i];
                _dotBuf[o] = 1; _dotBuf[o + 3] = p.X; _dotBuf[o + 5] = 1; _dotBuf[o + 7] = p.Y; _dotBuf[o + 10] = 1; _dotBuf[o + 11] = p.Z;
                _dotBuf[o + 12] = c.R; _dotBuf[o + 13] = c.G; _dotBuf[o + 14] = c.B; _dotBuf[o + 15] = c.A;
            }
            _dots.Buffer = _dotBuf;
            _root.AddChild(new MultiMeshInstance3D { Multimesh = _dots, MaterialOverride = Mat(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    /// <summary>The line and plate instances of the last rebuild with a hash of what they showed: the 3 s refresh of an
    /// unchanged picture keeps them instead of sending tens of thousands of instances to the renderer again.</summary>
    readonly (MultiMeshInstance3D mi, int hash)[] _kept = new (MultiMeshInstance3D, int)[2];
    static readonly BoxMesh UnitBox = new() { Size = Vector3.One };

    void Instances(int slot, List<(Transform3D xf, Color c)> list)
    {
        // the instance buffer straight from the list (transform rows, then the colour), hashed as bytes
        var buf = new float[list.Count * 16];
        var k = 0;
        foreach (var (t, c) in list)
        {
            buf[k++] = t.Basis.X.X; buf[k++] = t.Basis.Y.X; buf[k++] = t.Basis.Z.X; buf[k++] = t.Origin.X;
            buf[k++] = t.Basis.X.Y; buf[k++] = t.Basis.Y.Y; buf[k++] = t.Basis.Z.Y; buf[k++] = t.Origin.Y;
            buf[k++] = t.Basis.X.Z; buf[k++] = t.Basis.Y.Z; buf[k++] = t.Basis.Z.Z; buf[k++] = t.Origin.Z;
            buf[k++] = c.R; buf[k++] = c.G; buf[k++] = c.B; buf[k++] = c.A;
        }
        var h = new HashCode();
        h.Add((int)_mode);
        h.AddBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(buf.AsSpan()));
        var hash = h.ToHashCode();
        var (old, oldHash) = _kept[slot];
        if (old != null && IsInstanceValid(old) && oldHash == hash) return;
        if (old != null && IsInstanceValid(old)) old.QueueFree();
        _kept[slot] = (null, 0);
        if (list.Count == 0) return;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = UnitBox, InstanceCount = list.Count, Buffer = buf };
        var mi = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = Mat(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(mi);
        _kept[slot] = (mi, hash);
    }
}
