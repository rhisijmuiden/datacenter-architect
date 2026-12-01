using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Power rooms in HD (transformer, switchgear, UPS and battery rooms, usually in the basement). The equipment models
/// come from tools/models/blender/power.py with a detailed and a plain version each: the detailed one is drawn up to
/// <see cref="PowerNear"/> metres (per Options › Graphics › Detail), the plain one beyond (visibility ranges, no C#
/// per frame). Batteries in a UPS room are lithium-ion cabinets, in a battery room open VRLA racks. The rooms get
/// heavy cable ladders (busduct in transformer rooms) over each row of equipment at <see cref="LadderY"/>, running
/// on to the walls, insulating rubber mats in front of switchboards and UPSs, and, in first person, signs, a CO2
/// extinguisher, an eyewash station, an emergency power-off button and a single-line diagram beside the doors.
/// Looks only.
/// </summary>
public partial class WorldView
{
    /// <summary>Distance up to which the detailed power equipment is drawn, per detail level (low, normal, ultra).</summary>
    static readonly float[] PowerNear = { 16f, 28f, 48f };
    /// <summary>Height of the cable ladders and busduct over the floor (LADDER_Z in power.py).</summary>
    const float LadderY = 2.78f;
    readonly List<(GeometryInstance3D gi, bool near)> _powerLod = new();

    static StandardMaterial3D _powerFloor;
    /// <summary>Floor of the power rooms: sealed (epoxy-coated) grey concrete with a soft sheen.</summary>
    static StandardMaterial3D PowerFloor => _powerFloor ??= Textured(new StandardMaterial3D { AlbedoColor = new Color("#a3a8a6"), Roughness = 0.42f }, "concrete_floor_02", 3f, 30, 0.35f);

    static readonly RoomType[] PowerRoomTypes = { RoomType.Transformer, RoomType.Switchgear, RoomType.UpsRoom, RoomType.Battery };
    public static bool IsPowerRoom(RoomType t) => Array.IndexOf(PowerRoomTypes, t) >= 0;
    static bool IsPowerKit(ObjKind k) => k is ObjKind.Transformer or ObjKind.Switchgear or ObjKind.Ups or ObjKind.Battery;

    /// <summary>The model file of a power object: lithium-ion cabinets next to a UPS, open VRLA racks in battery rooms.</summary>
    string PowerFile(PlacedObject o) => o.Kind switch
    {
        ObjKind.Transformer => "transformer",
        ObjKind.Switchgear => "switchgear",
        ObjKind.Ups => "ups",
        ObjKind.Battery => _state.RoomAt(o.X, o.Z, o.Floor)?.Type == RoomType.UpsRoom ? "battery_li" : "battery",
        _ => null,
    };

    /// <summary>A power object with its near and far model, or null for other kinds (or when the models are missing).</summary>
    Node3D PowerKit(PlacedObject o)
    {
        if (!IsPowerKit(o.Kind)) return null;
        var file = PowerFile(o);
        var near = Assets.Mesh("made/" + file + ".glb", Models.MadeMat);
        if (near == null) return null;
        var n = new Node3D();
        var mi = new MeshInstance3D { Mesh = near };
        n.AddChild(mi);
        _powerLod.Add((mi, true));
        if (Assets.Mesh("made/" + file + "_far.glb", Models.MadeMat) is { } far)
        {
            var fi = new MeshInstance3D { Mesh = far };
            n.AddChild(fi);
            _powerLod.Add((fi, false));
            PowerLod(fi, false);
            PowerLod(mi, true);
        }
        return n;
    }

    void PowerLod(GeometryInstance3D gi, bool near)
    {
        var r = PowerNear[Math.Clamp(_detail, 0, 2)];
        gi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled;
        if (near) { gi.VisibilityRangeBegin = 0; gi.VisibilityRangeEnd = r; }
        else { gi.VisibilityRangeBegin = r; gi.VisibilityRangeEnd = 0; }
    }

    /// <summary>Applies a new detail level to the power equipment already in the world.</summary>
    void PowerQuality()
    {
        _powerLod.RemoveAll(p => !IsInstanceValid(p.gi));
        foreach (var (gi, near) in _powerLod) PowerLod(gi, near);
    }

    /// <summary>Ladders, mats and wall furniture of the finished power rooms on the floor in view.</summary>
    void PowerRooms()
    {
        _powerLod.RemoveAll(p => !IsInstanceValid(p.gi));
        var segs = new Dictionary<string, List<Transform3D>>();
        void Add(string model, Transform3D xf)
        {
            if (!segs.TryGetValue(model, out var l)) segs[model] = l = new();
            l.Add(xf);
        }
        var doors = _state.Doors.ToList();
        var doorEdges = new HashSet<(int, int, int)>(doors.SelectMany(d => d.Edges()));
        foreach (var r in _state.Rooms.Where(r => IsPowerRoom(r.Type) && r.Stage == Stage.Done && r.Floor == _viewFloor))
        {
            var b = _state.BuildingOf(r);
            if (b == null || b.Stage != Stage.Done || !Open(b)) continue;
            var y = Base(r.Floor);
            var kit = _state.Objects.Where(o => o.Floor == r.Floor && IsPowerKit(o.Kind) && r.Contains(o.X, o.Z) && o.Status >= ObjStatus.Placed && !_state.IsPlanned(o)).ToList();
            var busduct = r.Type == RoomType.Transformer;
            // one run per row of equipment, along the equipment's long side, carried on to the room's walls
            var rows = new Dictionary<(bool alongX, int line), (float perp, int min, int max)>();
            foreach (var o in kit)
            {
                var (w, d) = GameState.Footprint(o);
                var basis = Basis.Identity.Rotated(Vector3.Up, -Mathf.Pi / 2 * o.Rot);
                var centre = new Vector3(o.X + w / 2f, 0, o.Z + d / 2f) + basis * new Vector3(0, 0, o.Kind == ObjKind.Transformer ? -0.47f : 0);
                var alongX = o.Rot % 2 == 0;
                var perp = alongX ? centre.Z : centre.X;
                var key = (alongX, (int)Math.Floor(perp));
                var (a0, a1) = alongX ? (o.X, o.X + w - 1) : (o.Z, o.Z + d - 1);
                rows[key] = rows.TryGetValue(key, out var e) ? (e.perp, Math.Min(e.min, a0), Math.Max(e.max, a1)) : (perp, a0, a1);
                // rubber mats on the free cells in front of switchboards and UPSs
                if (o.Kind is ObjKind.Switchgear or ObjKind.Ups)
                {
                    var (fx, fz) = FrontOffset(o.Rot);
                    for (var i = 0; i < w; i++)
                        for (var k = 0; k < d; k++)
                        {
                            var (cx, cz) = (o.X + i + fx, o.Z + k + fz);
                            if (!r.Contains(cx, cz) || _state.ObjectAt(cx, cz, r.Floor) != null) continue;
                            Add("power_mat", new Transform3D(basis, new Vector3(cx + 0.5f, y + 0.022f, cz + 0.5f)));
                        }
                }
            }
            foreach (var ((alongX, line), (perp, min, max)) in rows)
            {
                bool In(int a) => alongX ? r.Contains(a, line) : r.Contains(line, a);
                int lo = min, hi = max;
                while (lo - 1 >= min - 60 && In(lo - 1)) lo--;
                while (hi + 1 <= max + 60 && In(hi + 1)) hi++;
                var basis = alongX ? Basis.Identity : Basis.Identity.Rotated(Vector3.Up, Mathf.Pi / 2);
                for (var a = lo; a <= hi; a++)
                {
                    var p = alongX ? new Vector3(a + 0.5f, y, perp) : new Vector3(perp, y, a + 0.5f);
                    var xf = new Transform3D(basis, p);
                    if (busduct) { Add("busduct", xf); continue; }
                    Add("power_ladder", xf);
                    if ((a - lo) % 2 == 1 || a == lo) Add("power_hanger", xf);
                }
            }
            if (_fullWalls && _detail > 0) PowerWalls(r, y, doors, doorEdges);
        }
        foreach (var (model, list) in segs)
        {
            var mesh = Assets.Mesh("made/" + model + ".glb", Models.MadeMat);
            var mi = Assets.Many(_objects, mesh, list, null, model != "power_mat" && model != "power_hanger");
            if (mi == null) continue;
            if (model == "busduct" && Assets.Mesh("made/busduct_far.glb", Models.MadeMat) is { } farMesh && Assets.Many(_objects, farMesh, list, null, false) is { } far)
            {
                _powerLod.Add((mi, true)); PowerLod(mi, true);
                _powerLod.Add((far, false)); PowerLod(far, false);
            }
        }
    }

    /// <summary>Wall furniture beside the doors of a power room (first person only): what each room type carries.</summary>
    static string[] WallKit(RoomType t) => t switch
    {
        RoomType.Switchgear => new[] { "power_signs", "extinguisher", "sld_board" },
        RoomType.UpsRoom => new[] { "power_signs", "epo_station", "extinguisher" },
        RoomType.Battery => new[] { "power_signs", "eyewash", "extinguisher" },
        _ => new[] { "power_signs", "extinguisher" },
    };

    static float WallWidth(string model) => model switch { "sld_board" => 1.3f, "epo_station" => 0.3f, _ => 0.4f };

    void PowerWalls(Room r, float y, List<Door> doors, HashSet<(int, int, int)> doorEdges)
    {
        var placed = false;
        foreach (var d in doors.Where(d => d.Floor == r.Floor))
        {
            var dw = Catalog.Doors[d.Type].Width;
            // which side of the door's wall line is this room, and the wall's normal into the room
            bool inside; Vector3 n;
            if (d.Dir == 0) { inside = r.Contains(d.X, d.Z); if (!inside && !r.Contains(d.X - 1, d.Z)) continue; n = inside ? Vector3.Right : Vector3.Left; }
            else { inside = r.Contains(d.X, d.Z); if (!inside && !r.Contains(d.X, d.Z - 1)) continue; n = inside ? Vector3.Back : Vector3.Forward; }
            var along = d.Dir == 0 ? Vector3.Back : Vector3.Right;
            var start = new Vector3(d.X, y, d.Z);
            // a cell next to the wall on a side (+1 = into the room, -1 = outside) at a position along the wall
            (int, int) Cell(float t, int side)
            {
                var p = start + along * t + n * (0.5f * side);
                return ((int)Math.Floor(p.X), (int)Math.Floor(p.Z));
            }
            bool WallAt(float t) => !doorEdges.Contains(d.Dir == 0 ? (d.X, (int)Math.Floor(d.Z + t), 0) : ((int)Math.Floor(d.X + t), d.Z, 1));
            bool Free(float t0, float t1)
            {
                for (var t = t0 + 0.05f; t < t1; t += 0.25f)
                {
                    var (cx, cz) = Cell(t, 1);
                    if (!r.Contains(cx, cz) || _state.ObjectAt(cx, cz, r.Floor) != null || !WallAt(t)) return false;
                }
                return true;
            }
            var basis = new Basis(Vector3.Up.Cross(n), Vector3.Up, n);
            // outside: name plate and high-voltage sign beside the door, on the corridor side
            var (ox, oz) = Cell(-0.35f, -1);
            if (!r.Contains(ox, oz) && WallAt(-0.35f) && Assets.Place(_objects, "made/power_signs_out.glb", start + along * -0.35f - n * 0.08f, 1, 0, Models.MadeMat) is { } so)
                so.Basis = new Basis(Vector3.Up.Cross(-n), Vector3.Up, -n);
            if (placed) continue;   // the inside kit only once per room, at its first door
            placed = true;
            // inside: the room's kit along the wall, first on the far side of the door, then on the near side
            var kit = WallKit(r.Type);
            float right = dw + 0.25f, left = -0.25f;
            foreach (var model in kit)
            {
                var wd = WallWidth(model);
                float t;
                if (Free(right, right + wd)) { t = right + wd / 2; right += wd + 0.15f; }
                else if (Free(left - wd, left)) { t = left - wd / 2; left -= wd + 0.15f; }
                else continue;
                if (Assets.Place(_objects, "made/" + model + ".glb", start + along * t + n * 0.08f, 1, 0, Models.MadeMat) is { } mi) mi.Basis = basis;
            }
        }
    }
}
