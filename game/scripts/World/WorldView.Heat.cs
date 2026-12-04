using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Round Z2 in the world: the buyer of the waste heat next to the plot (a greenhouse complex that glows pink at
/// night, a district heating station with its chimney or a swimming pool) in a clearing east of the plot, the heat
/// pipes from every heat exchanger to it (red out, blue back), the yellow e-waste container that fills up and is
/// collected by a hook-lift lorry, pallets of old servers in the refurbish room and the grower's crate of tomatoes
/// on the canteen counter in tomato-soup week. Looks only.
/// </summary>
public partial class WorldView
{
    /// <summary>The clearing for the heat buyer east of the plot (x, z, width, depth), kept free of forest.</summary>
    static Rect2 BuyerArea(int s) => new(s + 6, s - 48, 66, 47);

    /// <summary>Where the buyer's pipes come in: the middle of the clearing's west side.</summary>
    static Vector3 BuyerInlet(int s) => new(s + 16, 0, s - 24);

    Node3D _lifeRoot;
    string _lifeSig = "";
    double _lifeTimer;
    Node3D _armNode, _lorryNode;
    Transform3D _lorryAt;
    static ShaderMaterial _glassHouse;
    readonly Dictionary<int, Node3D> _binNodes = new();

    /// <summary>The buyer's buildings in the clearing; called from Surroundings once the state is known.</summary>
    void HeatBuyerComplex(Node3D root, int s)
    {
        if (_state == null) return;
        var a = BuyerArea(s);
        // a gravel yard and a drive down to the public road
        var yard = Plane(root, new Vector3(a.Position.X + a.Size.X / 2, -0.012f, a.Position.Y + a.Size.Y / 2), new Vector2(a.Size.X - 6, a.Size.Y - 6), new Color("#a9a395"));
        yard.MaterialOverride = SurfaceMat(new Color("#a9a395"));
        Plane(root, new Vector3(s + 52, -0.011f, s - 1.5f), new Vector2(6, 7), Brand.Asphalt).MaterialOverride = SurfaceMat(Brand.Asphalt);
        var cx = a.Position.X + a.Size.X / 2 + 2;
        var cz = a.Position.Y + a.Size.Y / 2;
        switch (_state.HeatBuyer)
        {
            case HeatBuyerKind.Greenhouse:
                // two Venlo blocks side by side, the boiler house with its buffer tank between them and the road
                Assets.Place(root, "made/greenhouse.glb", new Vector3(cx - 12.5f, 0, cz - 3), 1, 0, Models.MadeMat);
                Assets.Place(root, "made/greenhouse.glb", new Vector3(cx + 12.5f, 0, cz - 3), 1, 0, Models.MadeMat);
                break;
            case HeatBuyerKind.District:
                Assets.Place(root, "made/heat_station.glb", new Vector3(cx - 4, 0, cz + 4), 1, 0, Models.MadeMat);
                break;
            default:
                Assets.Place(root, "made/pool_hall.glb", new Vector3(cx, 0, cz + 2), 1, 0, Models.MadeMat);
                break;
        }
        // the name board at the drive
        var board = new Node3D { Position = new Vector3(s + 47.5f, 0, s - 2.5f) };
        board.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.12f, 2.2f, 0.12f) }, Position = new Vector3(-1.4f, 1.1f, 0), MaterialOverride = Models.Mat(new Color("#4b5056"), 0.6f) });
        board.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.12f, 2.2f, 0.12f) }, Position = new Vector3(1.4f, 1.1f, 0), MaterialOverride = Models.Mat(new Color("#4b5056"), 0.6f) });
        board.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.2f, 0.9f, 0.08f) }, Position = new Vector3(0, 1.75f, 0), MaterialOverride = Models.Mat(new Color("#1d2a24"), 0.7f) });
        board.AddChild(new Label3D
        {
            Text = _state.HeatBuyerName, Font = _font, FontSize = 64, PixelSize = 0.0042f, OutlineSize = 0, Modulate = new Color("#eef2ea"),
            Position = new Vector3(0, 1.8f, 0.045f), Shaded = true, DoubleSided = false, Width = 700, AutowrapMode = TextServer.AutowrapMode.WordSmart,
        });
        root.AddChild(board);
    }

    /// <summary>The glass of the greenhouses: clear by day, the pink glow of the grow lights at night (more in winter).</summary>
    public static ShaderMaterial GreenhouseGlass => _glassHouse ??= new ShaderMaterial
    {
        Shader = new Shader
        {
            Code = """
shader_type spatial;
render_mode blend_mix, cull_disabled, depth_draw_opaque;
global uniform float wx_night;
global uniform float wx_bare;
void fragment() {
    float glow = wx_night * (0.55 + 0.45 * wx_bare);
    float fres = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
    ALBEDO = mix(vec3(0.74, 0.84, 0.86), vec3(0.95, 0.55, 0.85), glow);
    ROUGHNESS = 0.06;
    METALLIC = 0.0;
    SPECULAR = 0.7;
    ALPHA = mix(0.28 + 0.4 * fres, 0.78, glow);
    EMISSION = vec3(1.0, 0.32, 0.72) * glow * 2.4;
}
""",
        },
    };

    /// <summary>Heat pipes from the buyer side (-X end) of every heat exchanger to the buyer's clearing; called from RebuildObjects.</summary>
    void HeatPipes()
    {
        if (Underground || _state == null) return;
        var units = _state.Exchangers.Where(o => o.Floor == 0).ToList();
        if (units.Count == 0) return;
        _coolPipe ??= new CylinderMesh { TopRadius = PipeR, BottomRadius = PipeR, Height = 1, RadialSegments = 14, Rings = 1, Material = PipeMat() };
        _pipeJoint ??= new SphereMesh { Radius = PipeR, Height = PipeR * 2, RadialSegments = 14, Rings = 7, Material = _coolPipe.Material };
        var s = _state.PlotSize;
        var inlet = BuyerInlet(s);
        var pipes = new List<Transform3D>(); var joints = new List<Transform3D>();
        var sleepers = new List<Transform3D>(); var supply = new List<Transform3D>(); var ret = new List<Transform3D>();
        var lane = 0;
        foreach (var u in units.OrderBy(u => u.Z))
        {
            var (w, d) = GameState.Footprint(u);
            var basis = Basis.Identity.Rotated(Vector3.Up, -Mathf.Pi / 2 * u.Rot);
            var centre = new Vector3(u.X + w / 2f, 0, u.Z + d / 2f);
            var outward = (basis * Vector3.Left).Normalized();
            var exit = centre + basis * new Vector3(-1.68f, 0, 0);
            var a = exit + outward * 0.6f;
            // out of the exchanger, along the plot to the buyer's height, east across the edge and into the clearing
            var z = inlet.Z + lane * 0.9f;
            lane++;
            var line = new List<Vector3> { exit, a, new(a.X, 0, z), new(inlet.X, 0, z) };
            for (var i = line.Count - 1; i > 0; i--)
                if ((line[i] - line[i - 1]).Length() < 0.05f) line.RemoveAt(i);
            if (line.Count < 2) continue;
            for (var side = -1; side <= 1; side += 2)
            {
                var pts = Offset(line, side * PipeHalf).Select(p => p + Vector3.Up * PipeY).ToList();
                for (var i = 0; i + 1 < pts.Count; i++) PipeRun(pipes, pts[i], pts[i + 1], u, true);
                for (var i = 1; i < pts.Count; i++) if (Open(pts[i], u)) joints.Add(new Transform3D(Basis.Identity, pts[i]));
            }
            var walked = 0f;
            for (var i = 0; i + 1 < line.Count; i++)
            {
                var v = line[i + 1] - line[i]; var len = v.Length(); var dir = v / len;
                var rb = new Basis(dir, Vector3.Up, dir.Cross(Vector3.Up));
                for (var t = 0.6f; t < len - 0.2f; t += 0.5f)
                {
                    var p = line[i] + dir * t; var at = walked + t;
                    if (!Open(p, u)) continue;
                    if (Mathf.PosMod(at, 3f) < 0.5f) sleepers.Add(new Transform3D(rb, p));
                    // the red band on the pipe to the buyer, blue on the way back (the same bands as the cooling pipes)
                    if (_detail > 0 && Mathf.PosMod(at + 2f, 4f) < 0.5f) { ret.Add(new Transform3D(rb, p)); supply.Add(new Transform3D(rb, p)); }
                }
                walked += len;
            }
        }
        var root = new Node3D { Name = "HeatPipes" };
        _objects.AddChild(root);
        var far = new[] { 90f, 160f, 260f }[Math.Clamp(_detail, 0, 2)];
        Assets.Many(root, _coolPipe, pipes, null, true, far * 1.5f);
        Assets.Many(root, _pipeJoint, joints, null, false, far);
        Assets.Many(root, Assets.Mesh("made/pipe_support.glb", Models.MadeMat), sleepers, null, true, far);
        Assets.Many(root, Assets.Mesh("made/pipe_band_supply.glb", Models.MadeMat), supply, null, false, far * 0.6f);
        Assets.Many(root, Assets.Mesh("made/pipe_band_return.glb", Models.MadeMat), ret, null, false, far * 0.6f);
    }

    /// <summary>Every frame (cheap): the e-waste fill and its collection, pallets in the refurbish rooms, the tomato crate.</summary>
    void SyncLifecycle(double delta)
    {
        if (_state == null) return;
        _lifeRoot ??= AddRoot("Lifecycle");
        AnimatePickup();
        _lifeTimer -= delta;
        if (_lifeTimer > 0) return;
        _lifeTimer = 0.4;
        var bins = Underground ? new List<PlacedObject>() : _state.Objects.Where(o => o.Kind == ObjKind.EwasteBin && o.Status == ObjStatus.Live && !_state.IsPlanned(o)).ToList();
        var pick = _state.PickupShare;
        var fill = Math.Clamp(_state.EwasteKg / GameState.EwasteBinKg, 0, 1);
        var refurb = _state.Rooms.Where(r => r.Type == RoomType.Refurbish && r.Stage == Stage.Done && FloorShown(r.Floor)).ToList();
        var canteen = _state.TomatoWeek ? _state.Rooms.FirstOrDefault(r => r.Type == RoomType.Canteen && r.Stage == Stage.Done && FloorShown(r.Floor)) : null;
        var pallets = Math.Clamp((_state.OldServers + 11) / 12, 0, 8);
        var sig = string.Join(",", bins.Select(b => $"{b.Id}:{b.X}:{b.Z}:{b.Rot}")) + $"|{(int)(fill * 20)}|{pick >= 0}|{pallets}|"
                  + string.Join(",", refurb.Select(r => r.Id + ":" + r.Area)) + "|" + (canteen?.Id ?? 0) + "|" + _viewFloor + "|" + _state.Objects.Count;
        if (sig == _lifeSig) return;
        _lifeSig = sig;
        foreach (var c in _lifeRoot.GetChildren()) c.QueueFree();
        _armNode = _lorryNode = null;
        foreach (var b in bins) EwasteBin(b, fill, pick >= 0);
        var left = pallets;
        foreach (var r in refurb)
            left -= ServerPallets(r, left);
        if (canteen != null) TomatoCrate(canteen);
    }

    /// <summary>The scrap in one container, and the hook-lift lorry while it is being collected.</summary>
    void EwasteBin(PlacedObject b, double fill, bool pickup)
    {
        var (w, d) = GameState.Footprint(b);
        var basis = Basis.Identity.Rotated(Vector3.Up, -Mathf.Pi / 2 * b.Rot);
        var centre = new Vector3(b.X + w / 2f, Base(b.Floor), b.Z + d / 2f);
        if (fill > 0.01 && !pickup)
        {
            var heap = new Node3D { Position = centre + Vector3.Up * 0.25f, Basis = basis.Scaled(new Vector3(1, (float)Math.Max(0.08, fill * 1.3), 1)) };
            Assets.Place(heap, "made/ewaste_fill.glb", Vector3.Zero, 1, 0, Models.MadeMat);
            _lifeRoot.AddChild(heap);
        }
        if (!pickup || _lorryNode != null || !Assets.Has("made/hooklift.glb")) return;
        // the lorry backs up to the hook end (+X) of the container, cab pointing away from it
        var lorryBasis = basis * Basis.Identity.Rotated(Vector3.Up, Mathf.Pi / 2);
        _lorryAt = new Transform3D(lorryBasis, centre + basis * new Vector3(1.5f + 4.3f, 0, 0));
        _lorryNode = new Node3D { Transform = _lorryAt };
        Assets.Place(_lorryNode, "made/hooklift.glb", Vector3.Zero, 1, 0, Models.MadeMat);
        _armNode = new Node3D { Position = new Vector3(0, 1.1f, -3.9f) };
        Assets.Place(_armNode, "made/hooklift_arm.glb", Vector3.Zero, 1, 0, Models.MadeMat);
        _lorryNode.AddChild(_armNode);
        _lifeRoot.AddChild(_lorryNode);
        // the bin on the ground is hidden while the full one rides on the arm (the yard keeps its empty spot)
        HideObject(b, true);
        AnimatePickup();
    }

    /// <summary>The collection in steps: arrive, pull the full container up on the arm, drive off.</summary>
    void AnimatePickup()
    {
        if (_lorryNode == null || !GodotObject.IsInstanceValid(_lorryNode)) return;
        var t = (float)Math.Clamp(_state.PickupShare, 0, 1);
        var drive = t < 0.15f ? (0.15f - t) / 0.15f * 9f : t > 0.85f ? (t - 0.85f) / 0.15f * 12f : 0;
        _lorryNode.Transform = _lorryAt.Translated(_lorryAt.Basis * new Vector3(0, 0, drive));
        // the arm lifts the cab end of the container up and back down onto the frame
        var lift = t < 0.25f ? 0 : t < 0.45f ? (t - 0.25f) / 0.2f : t < 0.6f ? 1 - (t - 0.45f) / 0.15f : 0;
        _armNode.Rotation = new Vector3(-0.42f * Mathf.Sin(lift * Mathf.Pi / 2), 0, 0);
        _armNode.Visible = t >= 0.25f;
        if (_state.Objects.FirstOrDefault(o => o.Kind == ObjKind.EwasteBin && o.Status == ObjStatus.Live) is { } bin) HideObject(bin, t >= 0.25f && t < 0.97f);
    }

    /// <summary>Show or hide an object's node in the world (the e-waste container while it rides on the lorry).</summary>
    void HideObject(PlacedObject o, bool hide)
    {
        if (_binNodes.TryGetValue(o.Id, out var n) && GodotObject.IsInstanceValid(n)) n.Visible = !hide;
    }

    /// <summary>Pallets of old servers waiting for the benches on free floor cells of a refurbish room; returns how many.</summary>
    int ServerPallets(Room r, int count)
    {
        if (count <= 0 || !Assets.Has("made/server_pallet.glb")) return 0;
        var doors = _state.DoorsOf(r).ToList();
        var placed = 0;
        var y = Base(r.Floor);
        foreach (var (x, z) in r.CellList().OrderByDescending(c => c.z).ThenBy(c => c.x))
        {
            if (placed >= count) break;
            if (_state.ObjectAt(x, z, r.Floor) != null) continue;
            // keep the walkways in front of doors and benches clear
            if (doors.Any(dr => Math.Abs(dr.X - x) <= 1 && Math.Abs(dr.Z - z) <= 1)) continue;
            if (!r.Contains(x - 1, z) || !r.Contains(x + 1, z) || !r.Contains(x, z + 1) || !r.Contains(x, z - 1)) continue;
            if (_state.ObjectAt(x, z - 1, r.Floor) is { Kind: ObjKind.RefurbBench } || _state.ObjectAt(x, z + 1, r.Floor) is { Kind: ObjKind.RefurbBench }) continue;
            if ((x + z) % 2 != 0) continue;
            Assets.Place(_lifeRoot, "made/server_pallet.glb", new Vector3(x + 0.5f, y, z + 0.5f), 1, ((x * 7 + z) % 3 - 1) * 4, Models.MadeMat);
            placed++;
        }
        return placed;
    }

    /// <summary>The grower's crate of tomatoes on the pantry counter of the canteen (tomato-soup week).</summary>
    void TomatoCrate(Room canteen)
    {
        if (!Assets.Has("made/tomato_crate.glb")) return;
        var y = Base(canteen.Floor);
        var spot = _state.Objects.FirstOrDefault(o => o.Floor == canteen.Floor && o.Kind == ObjKind.Microwave && canteen.Contains(o.X, o.Z))
                   ?? _state.Objects.FirstOrDefault(o => o.Floor == canteen.Floor && o.Kind == ObjKind.Coffee && canteen.Contains(o.X, o.Z));
        if (spot != null)
            Assets.Place(_lifeRoot, "made/tomato_crate.glb", new Vector3(spot.X + 0.5f, y + 0.92f, spot.Z + 0.5f), 1, 8, Models.MadeMat);
        else
        {
            var (x, z) = canteen.CellList().First();
            Assets.Place(_lifeRoot, "made/tomato_crate.glb", new Vector3(x + 0.5f, y, z + 0.5f), 1, 8, Models.MadeMat);
        }
    }
}
