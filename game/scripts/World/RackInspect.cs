using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>One line on the server card: label key, value and its colour.</summary>
public readonly record struct CardLine(string Key, string Value, Color Color);

/// <summary>The little card next to the crosshair when the walker points at a server in an open rack.</summary>
public sealed record ServerCard(string Title, string Rack, List<CardLine> Lines, RackFault Fault, bool FaultHere);

/// <summary>
/// Round Z3 (sketch board 11): rack inspection in first person. Pure helpers shared by the world view, the walker's
/// card and the tests: which rack the crosshair is on, which unit in it, what the card says (every number comes from
/// the simulation: tenant, rack power split over the units, hall air, network report, faults) and the heat field the
/// thermal camera paints.
/// </summary>
public static class RackInspect
{
    /// <summary>How far away a rack can be opened from (metres from the eye).</summary>
    public const float Reach = 2.3f;
    /// <summary>The walker closes the rack behind them once they are this far from it.</summary>
    public const float CloseFrom = 3.2f;
    /// <summary>Half size of a rack cabinet in its own space (x across, z front to back) and its height.</summary>
    public const float HalfW = 0.5f, HalfD = 0.48f, Height = 2.13f;
    /// <summary>Cells per metre of the thermal camera's heat field.</summary>
    public const int HeatRes = 4;

    /// <summary>A rack's transform in the world (base on the floor at <paramref name="y"/>, front towards +z of its basis).</summary>
    public static Transform3D Frame(PlacedObject o, float y) =>
        new(Basis.Identity.Rotated(Vector3.Up, -Mathf.Pi / 2 * o.Rot), new Vector3(o.X + 0.5f, y, o.Z + 0.5f));

    /// <summary>Distance along the ray to the rack box (local space of the rack), or -1 when the ray misses it.</summary>
    public static float Hit(Vector3 from, Vector3 dir, out Vector3 at)
    {
        at = default;
        var lo = new Vector3(-HalfW, 0, -HalfD); var hi = new Vector3(HalfW, Height, HalfD);
        float t0 = 0, t1 = 1e9f;
        for (var i = 0; i < 3; i++)
        {
            var o = from[i]; var d = dir[i];
            if (Math.Abs(d) < 1e-7f) { if (o < lo[i] || o > hi[i]) return -1; continue; }
            var a = (lo[i] - o) / d; var b = (hi[i] - o) / d;
            if (a > b) (a, b) = (b, a);
            t0 = Math.Max(t0, a); t1 = Math.Min(t1, b);
            if (t0 > t1) return -1;
        }
        at = from + dir * t0;
        return t0;
    }

    /// <summary>The rack the walker looks at within reach on their floor, with the hit point in rack space.</summary>
    public static (PlacedObject rack, Vector3 local, float dist)? Pick(GameState s, int floor, Func<PlacedObject, float> yOf, Vector3 eye, Vector3 dir, float reach = Reach)
    {
        if (s == null) return null;
        (PlacedObject, Vector3, float)? best = null;
        int cx = (int)Math.Floor(eye.X), cz = (int)Math.Floor(eye.Z), r = (int)Math.Ceiling(reach) + 1;
        foreach (var o in s.Objects)
        {
            if (o.Kind != ObjKind.Rack || o.Floor != floor || o.Status <= ObjStatus.Delivered) continue;
            if (Math.Abs(o.X - cx) > r || Math.Abs(o.Z - cz) > r) continue;
            var f = Frame(o, yOf(o));
            var inv = f.AffineInverse();
            var t = Hit(inv * eye, inv.Basis * dir, out var at);
            if (t < 0 || t > reach) continue;
            if (best == null || t < best.Value.Item3) best = (o, at, t);
        }
        return best;
    }

    /// <summary>What is mounted in a rack, the same mix the renderer draws (hosting racks by their role).</summary>
    public static List<ServerFill.Unit> Units(GameState s, PlacedObject o)
    {
        var role = RackRenderer.HostRole?.Invoke(o) ?? (s?.HostRackOf(o) is { } h ? (h == HostRack.Gpu ? 4 + s.Hosting.Pol(HostPolicy.GpuRack) : (int)h) : -1);
        return role >= 0 ? ServerFill.ForHost(o.Id, role) : ServerFill.For(o.Id);
    }

    /// <summary>The unit at a height in rack space (y from the rack's base), or null for an empty slot.</summary>
    public static ServerFill.Unit? UnitAt(List<ServerFill.Unit> units, float y)
    {
        var u = (int)Math.Floor((y - ServerFill.Bottom) / ServerFill.UHeight);
        if (u < 0 || u >= ServerFill.RackUnits) return null;
        foreach (var x in units) if (u >= x.U && u < x.U + x.Height) return x;
        return null;
    }

    /// <summary>Where the crosshair crosses the faceplates of an open rack (rack space), or null when it is not on them.</summary>
    public static Vector3? OnFront(Transform3D rack, Vector3 eye, Vector3 dir)
    {
        var inv = rack.AffineInverse();
        var p = inv * eye; var d = inv.Basis * dir;
        if (d.Z >= -1e-5f || p.Z < ServerFill.FrontZ) return null;
        var t = (ServerFill.FrontZ - p.Z) / d.Z;
        var at = p + d * t;
        var top = ServerFill.Bottom + ServerFill.RackUnits * ServerFill.UHeight;
        if (Math.Abs(at.X) > ServerFill.Width / 2 || at.Y < ServerFill.Bottom || at.Y > top) return null;
        return at;
    }

    /// <summary>Kit without power: blanks, cable managers and patch panels.</summary>
    public static bool Passive(ServerFill.Model m) => m is ServerFill.Model.Blank or ServerFill.Model.CableMgr1U or ServerFill.Model.Patch1U;

    /// <summary>Kit that holds disks: these are the boxes that can show a failed one.</summary>
    public static bool HasDisks(ServerFill.Model m) => m is ServerFill.Model.Server1U or ServerFill.Model.Server2U or ServerFill.Model.Storage4U
        or ServerFill.Model.Jbod4U or ServerFill.Model.Node2U or ServerFill.Model.Bezel2U;

    /// <summary>How much of the rack's power a unit draws, before sharing out (a 1U server is 1).</summary>
    static double Weight(ServerFill.Model m) => m switch
    {
        ServerFill.Model.Server1U => 1, ServerFill.Model.Server2U or ServerFill.Model.Bezel2U or ServerFill.Model.Node2U => 1.6,
        ServerFill.Model.Game2U => 1.8, ServerFill.Model.Gpu3U => 6, ServerFill.Model.Gpu8U => 12, ServerFill.Model.Blade7U => 8,
        ServerFill.Model.Storage4U => 1.8, ServerFill.Model.Jbod4U => 1.2, ServerFill.Model.Switch1U => 0.5, ServerFill.Model.Kvm1U => 0.1,
        ServerFill.Model.Ups2U => 0.2, _ => 0,
    };

    /// <summary>The rack's power (kW) shared over its units by weight.</summary>
    public static double UnitKw(GameState s, PlacedObject o, List<ServerFill.Unit> units, ServerFill.Unit u)
    {
        var total = units.Sum(x => Weight(x.Model));
        if (total <= 0 || o.Status != ObjStatus.Live) return 0;
        var kw = s.RackKwOf(o);
        return kw * Weight(u.Model) / total;
    }

    /// <summary>The unit that shows the failed or worn disk (the same one every time for a rack).</summary>
    public static int FaultIndex(PlacedObject o, List<ServerFill.Unit> units)
    {
        var withDisks = units.Select((u, i) => (u, i)).Where(x => HasDisks(x.u.Model)).ToList();
        if (withDisks.Count == 0) withDisks = units.Select((u, i) => (u, i)).Where(x => !Passive(x.u.Model)).ToList();
        return withDisks.Count == 0 ? -1 : withDisks[(int)((uint)(o.Id * 2246822519u) % (uint)withDisks.Count)].i;
    }

    /// <summary>The disk bay that failed (1-based), for the card.</summary>
    public static int FaultDisk(PlacedObject o) => 1 + (int)((uint)(o.Id * 3266489917u) % 8u);

    /// <summary>Air into a unit: the hall's air, a little warmer up high (much warmer without containment: hot air comes round the top).</summary>
    public static double Inlet(GameState s, PlacedObject o, ServerFill.Unit u)
    {
        var hall = s.RoomAt(o.X, o.Z, o.Floor);
        var air = hall?.Temp ?? 21;
        var h = (u.U + u.Height / 2.0) / ServerFill.RackUnits;
        var open = hall == null || hall.Containment == Containment.Open;
        return air + (open ? 4.0 * h * h : 0.8 * h);
    }

    /// <summary>Air out of the back of a unit: the inlet plus the rise its power gives the air going through it.</summary>
    public static double Outlet(GameState s, PlacedObject o, List<ServerFill.Unit> units, ServerFill.Unit u)
    {
        var inlet = Inlet(s, o, u);
        if (Passive(u.Model)) return inlet + 0.5;
        var kw = UnitKw(s, o, units, u);
        // about 3 °C per 100 W per U of height of airflow, kept within what fans really do
        var rise = Math.Clamp(kw * 1000 / 100 * 3 / Math.Max(1, u.Height), 4, 22);
        // liquid-cooled GPU trays send most heat into the water
        if (u.Model == ServerFill.Model.Gpu3U && (RackRenderer.HostRole?.Invoke(o) ?? -1) > 4) rise = Math.Min(rise, 7);
        if (o.Broken && units.IndexOf(u) == FaultIndex(o, units)) rise += 6;
        return inlet + rise;
    }

    /// <summary>The name of a unit's kit: the generation's model for servers, a plain name for the rest.</summary>
    public static string ModelName(ServerFill.Model m, int gen) => m switch
    {
        ServerFill.Model.Server1U or ServerFill.Model.Server2U or ServerFill.Model.Bezel2U or ServerFill.Model.Node2U or ServerFill.Model.Game2U
            => $"{ServerGens.Get(gen).Name}{(m == ServerFill.Model.Server1U ? "1" : "2")}",
        _ => Loc.T("insp_model_" + m.ToString().ToLowerInvariant()),
    };

    /// <summary>The ports and the hall switch a unit is patched to ("2× 25G → ES-03A").</summary>
    public static (string text, bool ok) Network(GameState s, PlacedObject o, ServerFill.Unit u)
    {
        if (Passive(u.Model) || u.Model is ServerFill.Model.Ups2U) return ("–", true);
        var ports = u.Model switch
        {
            ServerFill.Model.Gpu8U => "8× 400G",
            ServerFill.Model.Gpu3U => "4× 400G",
            ServerFill.Model.Blade7U => "4× 100G",
            ServerFill.Model.Switch1U => "48× 25G",
            ServerFill.Model.Kvm1U => "1× 1G",
            ServerFill.Model.Storage4U or ServerFill.Model.Jbod4U => "2× 100G",
            _ => "2× 25G",
        };
        var hall = s.RoomAt(o.X, o.Z, o.Floor);
        var net = s.Net;
        var hn = hall == null ? null : net.HallOf(hall);
        var up = hn?.Switches.Where(x => net.Uplink.TryGetValue(x.Id, out var v) && v >= 0).ToList() ?? new List<PlacedObject>();
        if (up.Count == 0 || net.Offline.Contains(o.Id)) return ($"{ports} → {Loc.T("insp_no_uplink")}", false);
        var code = s.HallCode(hall);
        var no = code.Length > 3 ? code[3..] : "01";
        var pick = up[(int)((uint)(o.Id + u.U) % (uint)up.Count)];
        var letter = (char)('A' + Math.Max(0, hn.Switches.IndexOf(pick)) % 26);
        if (u.Model == ServerFill.Model.Switch1U) return ($"{ports} → ES-{no}{letter}", true);
        // a unit on a hall with two switches has its two ports on both (A and B)
        var target = up.Count >= 2 && !ports.StartsWith("1×") ? $"ES-{no}A/B" : $"ES-{no}{letter}";
        return ($"{ports} → {target}", true);
    }

    /// <summary>The card for one unit of an open rack. Every number comes from the simulation.</summary>
    public static ServerCard Card(GameState s, PlacedObject o, ServerFill.Unit u)
    {
        var units = Units(s, o);
        var gen = o.Gen > 0 ? o.Gen : ServerGens.At(s.Date).Gen;
        var title = $"U{u.U + 1} · {ModelName(u.Model, gen)}" + (HasDisks(u.Model) || u.Model is ServerFill.Model.Gpu3U or ServerFill.Model.Gpu8U or ServerFill.Model.Blade7U ? $" · Gen {gen}" : "");
        var hall = s.RoomAt(o.X, o.Z, o.Floor);
        var label = ServerFill.LabelText(ServerFill.LabelChars(o.X, o.Z, o.Rot));
        var rack = (hall?.Type == RoomType.DataHall ? s.HallCode(hall) + " · " : "") + label;
        var lines = new List<CardLine>();
        // tenant
        var deal = s.DealOfRack(o);
        var host = s.HostRackOf(o) != null;
        var who = deal != null ? CompanyPanel.DealName(deal) : host ? s.Head.Hosting.Name : Loc.T("insp_no_customer");
        lines.Add(new CardLine("insp_customer", who, deal != null || host ? Brand.Ink : Brand.InkDim));
        // power over the A and B feed
        var info = hall == null ? null : s.Infra.Halls.FirstOrDefault(h => h.Room == hall);
        var kw = UnitKw(s, o, units, u);
        string power;
        Color pc = Brand.Power;
        if (Passive(u.Model)) { power = "–"; pc = Brand.InkDim; }
        else if (o.Status != ObjStatus.Live || kw <= 0) { power = Loc.T("insp_power_off"); pc = Brand.Critical; }
        else if (info is { AB: true })
        {
            // both supplies share the load, never quite evenly
            var skew = 0.46 + ((uint)(o.Id * 31 + u.U * 7) % 9u) / 100.0;
            power = $"A {N(kw * skew)} · B {N(kw * (1 - skew))} kW";
        }
        else power = $"A {N(kw)} kW · B –";
        lines.Add(new CardLine("insp_power", power, pc));
        // air in and out
        if (!Passive(u.Model))
        {
            var tin = Inlet(s, o, u); var tout = Outlet(s, o, units, u);
            lines.Add(new CardLine("insp_temp", $"{tin:0} / {tout:0} °C", tin > 27 ? Brand.Critical : Brand.Cooling));
        }
        // network
        var (nt, ok) = Network(s, o, u);
        lines.Add(new CardLine("insp_network", nt, ok ? Brand.Fiber : Brand.Warning));
        // status
        var fault = s.FaultOf(o);
        var faultHere = fault != RackFault.None && units.IndexOf(u) == FaultIndex(o, units);
        string status; Color sc;
        if (o.Status != ObjStatus.Live) { status = Loc.T("insp_status_off"); sc = Brand.InkDim; }
        else if (faultHere) (status, sc) = fault switch
        {
            RackFault.Failed => (Loc.T("insp_status_failed", FaultDisk(o)), Brand.Critical),
            RackFault.Reported => (Loc.T("insp_status_reported", FaultDisk(o)), Brand.Warning),
            RackFault.Repairing => (Loc.T("insp_status_repairing", FaultDisk(o)), Brand.Warning),
            _ => (Loc.T("insp_status_predicted", FaultDisk(o)), Brand.Warning),
        };
        else (status, sc) = (Loc.T("insp_status_ok"), Brand.Ok);
        lines.Add(new CardLine("insp_status", status, sc));
        return new ServerCard(title, rack, lines, fault, faultHere);
    }

    static string N(double v) => v.ToString("0.00", Loc.Language == "nl" ? new System.Globalization.CultureInfo("nl-NL") : System.Globalization.CultureInfo.InvariantCulture);

    // ---------------- thermal camera ----------------

    /// <summary>
    /// The heat field the thermal camera paints for one building floor: <see cref="HeatRes"/> cells per metre over the
    /// building (plus a metre round it), in °C. Rack fronts take the inlet air, their backs the outlet air, and the air in
    /// the room mixes between them, so a cold aisle shows blue and a hot aisle red; a rack with a failed disk or a rack
    /// far above the hall's average runs hotter and stands out. Cells outside rooms take <paramref name="outside"/>.
    /// </summary>
    public static float[] HeatField(GameState s, Building b, int floor, double outside, out Rect2I area)
    {
        area = new Rect2I(b.X - 1, b.Z - 1, b.W + 2, b.D + 2);
        int w = area.Size.X * HeatRes, d = area.Size.Y * HeatRes;
        var t = new float[w * d];
        var fixedCell = new bool[w * d];
        // room air
        for (var j = 0; j < d; j++)
            for (var i = 0; i < w; i++)
            {
                int x = area.Position.X + i / HeatRes, z = area.Position.Y + j / HeatRes;
                var room = b.Contains(x, z) ? s.RoomAt(x, z, floor) : null;
                t[j * w + i] = room != null ? (float)room.Temp : b.Contains(x, z) ? 21f : (float)outside;
                if (!b.Contains(x, z)) fixedCell[j * w + i] = true;
            }
        // racks: front = inlet, back = outlet
        var racks = s.Objects.Where(o => o.Kind == ObjKind.Rack && o.Floor == floor && o.Status == ObjStatus.Live && b.Contains(o.X, o.Z)).ToList();
        foreach (var o in racks)
        {
            var units = Units(s, o);
            var active = units.Where(u => !Passive(u.Model)).ToList();
            var mid = new ServerFill.Unit(20, 2, ServerFill.Model.Server2U, default);
            var tin = (float)(active.Count > 0 ? active.Average(u => Inlet(s, o, u)) : Inlet(s, o, mid));
            var tout = (float)(active.Count > 0 ? active.Max(u => Outlet(s, o, units, u)) : tin + 1);
            if (o.Broken) tout += 4;
            for (var sj = 0; sj < HeatRes; sj++)
                for (var si = 0; si < HeatRes; si++)
                {
                    // where this sub-cell sits front to back in the rack: +1 front, -1 back
                    var lx = (si + 0.5f) / HeatRes - 0.5f; var lz = (sj + 0.5f) / HeatRes - 0.5f;
                    var local = new Vector3(lx, 0, lz).Rotated(Vector3.Up, Mathf.Pi / 2 * o.Rot);
                    var k = Mathf.Clamp(local.Z * 2, -1, 1);
                    var i = (o.X - area.Position.X) * HeatRes + si; var j = (o.Z - area.Position.Y) * HeatRes + sj;
                    if (i < 0 || j < 0 || i >= w || j >= d) continue;
                    t[j * w + i] = Mathf.Lerp(tout, tin, (k + 1) / 2);
                    fixedCell[j * w + i] = true;
                }
        }
        // let the air mix: a few relaxation steps over the free cells (walls of the building stay as they are)
        var next = (float[])t.Clone();
        for (var step = 0; step < 24; step++)
        {
            for (var j = 1; j < d - 1; j++)
                for (var i = 1; i < w - 1; i++)
                {
                    var n = j * w + i;
                    if (fixedCell[n]) continue;
                    var avg = (t[n - 1] + t[n + 1] + t[n - w] + t[n + w]) * 0.25f;
                    next[n] = t[n] * 0.35f + avg * 0.65f;
                }
            (t, next) = (next, t);
        }
        return t;
    }

    /// <summary>The thermal camera's colour for a temperature: deep blue (cold) through cyan, green and yellow to red and white.</summary>
    public static Color Palette(float c)
    {
        var k = Mathf.Clamp((c - 16f) / 32f, 0, 1);
        Color[] stops = { new("#120a3a"), new("#1f3fd1"), new("#18b7e6"), new("#3fd98a"), new("#f2e23a"), new("#ff7a1e"), new("#e8231e"), new("#fff2e6") };
        var f = k * (stops.Length - 1);
        var i = Math.Min(stops.Length - 2, (int)f);
        return stops[i].Lerp(stops[i + 1], f - i);
    }
}
