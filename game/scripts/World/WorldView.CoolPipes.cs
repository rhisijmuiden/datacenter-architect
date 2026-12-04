using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Chilled-water pipes from every running cooling unit on the ground (chiller, dry cooler, cooling tower) to the
/// nearest datacenter: two insulated pipes in aluminium cladding on concrete sleepers, supply with blue bands and
/// return with red bands and flow arrows, isolation valves before the building and a wall sleeve where they go in
/// at ceiling height. The pipes leave each unit's +X end (see tools/models/blender/cooling.py) and duck under
/// roads, paths and anything standing in the way. Looks only. How much is drawn follows Options › Graphics › Detail.
/// Also the cold-corridor parts of data halls (<see cref="AislePanels"/>).
/// </summary>
public partial class WorldView
{
    /// <summary>Height of the pipe centre lines, half the distance between them and the pipe radius (cooling.py).</summary>
    const float PipeY = 0.35f, PipeHalf = 0.18f, PipeR = 0.085f, PipeIn = 2.4f;
    static CylinderMesh _coolPipe;
    static SphereMesh _pipeJoint;

    /// <summary>Where the pipes leave a unit: half its model width along +X plus the stub (cooling.py PIPE_OUT).</summary>
    static float PipeExit(ObjKind k) => k switch
    {
        ObjKind.Chiller => 1.45f + 0.18f,
        ObjKind.DryCooler => 0.95f + 0.18f,
        ObjKind.CoolingTower => 0.975f + 0.18f,
        ObjKind.HeatExchanger => 1.68f,
        _ => -1,
    };

    /// <summary>See-through tinted glass for the cold-corridor roof and doors (material aisle_glass of the models).</summary>
    public static readonly StandardMaterial3D AisleGlass = new()
    {
        AlbedoColor = new Color(0.62f, 0.86f, 0.95f, 0.2f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        Roughness = 0.05f, Metallic = 0.1f, MetallicSpecular = 0.8f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    /// <summary>Lay the pipe runs for all running ground-level cooling units (called when the objects are built).</summary>
    void CoolPipes()
    {
        if (Underground || _state == null) return;
        var units = _state.Objects.Where(o => PipeExit(o.Kind) > 0 && o.Status == ObjStatus.Live && o.Floor == 0 && !_state.IsPlanned(o)).ToList();
        if (units.Count == 0) return;
        var halls = _state.Buildings.Where(b => b.Stage == Stage.Done && b.Kind == BuildingKind.Datacenter).ToList();
        if (halls.Count == 0) return;
        _coolPipe ??= new CylinderMesh { TopRadius = PipeR, BottomRadius = PipeR, Height = 1, RadialSegments = 14, Rings = 1, Material = PipeMat() };
        _pipeJoint ??= new SphereMesh { Radius = PipeR, Height = PipeR * 2, RadialSegments = 14, Rings = 7, Material = _coolPipe.Material };

        var pipes = new List<Transform3D>(); var joints = new List<Transform3D>();
        var sleepers = new List<Transform3D>(); var supply = new List<Transform3D>(); var ret = new List<Transform3D>();
        var valves = new List<Transform3D>(); var sleeves = new List<Transform3D>();
        foreach (var u in units)
        {
            var (w, d) = GameState.Footprint(u);
            var basis = Basis.Identity.Rotated(Vector3.Up, -Mathf.Pi / 2 * u.Rot);
            var centre = new Vector3(u.X + w / 2f, 0, u.Z + d / 2f);
            var outward = (basis * Vector3.Right).Normalized();
            var exit = centre + basis * new Vector3(PipeExit(u.Kind), 0, 0);
            var a = exit + outward * 0.5f;
            Vector3 best = default; Building into = null; var bestD = float.MaxValue;
            foreach (var b in halls)
            {
                var p = new Vector3(Math.Clamp(a.X, b.X, b.X + b.W), 0, Math.Clamp(a.Z, b.Z, b.Z + b.D));
                var dd = (p - a).Length();
                if (dd < bestD) { bestD = dd; best = p; into = b; }
            }
            if (into == null || bestD > 80) continue;
            var normal = best.X <= into.X ? Vector3.Left : best.X >= into.X + into.W ? Vector3.Right : best.Z <= into.Z ? Vector3.Forward : Vector3.Back;
            var stop = best + normal * 0.45f;
            // an L whose last leg runs straight at the wall, like the generator cable trenches
            var corner = Math.Abs(normal.X) > 0.5f ? new Vector3(a.X, 0, stop.Z) : new Vector3(stop.X, 0, a.Z);
            var line = new List<Vector3> { exit, a, corner, stop };
            for (var i = line.Count - 1; i > 0; i--)
                if ((line[i] - line[i - 1]).Length() < 0.05f) line.RemoveAt(i);
            if (line.Count < 2) continue;
            var lastDir = (line[^1] - line[^2]).Normalized();
            // both pipes along the ground, then up the wall and in
            for (var side = -1; side <= 1; side += 2)
            {
                var pts = Offset(line, side * PipeHalf).Select(p => p + Vector3.Up * PipeY).ToList();
                var top = pts[^1] + Vector3.Up * (PipeIn - PipeY);
                var wallIn = top - normal * 0.5f;
                for (var i = 0; i + 1 < pts.Count; i++) PipeRun(pipes, pts[i], pts[i + 1], u, true);
                PipeRun(pipes, pts[^1], top, u, false);
                PipeRun(pipes, top, wallIn, u, false);
                for (var i = 1; i < pts.Count; i++) if (Open(pts[i], u)) joints.Add(new Transform3D(Basis.Identity, pts[i]));
                joints.Add(new Transform3D(Basis.Identity, top));
            }
            // sleepers, colour bands and valves along the centre line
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
                    if (_detail > 0 && Mathf.PosMod(at + 2f, 4f) < 0.5f) { supply.Add(new Transform3D(rb, p)); ret.Add(new Transform3D(rb, p)); }
                }
                walked += len;
            }
            var vlen = (line[^1] - line[^2]).Length();
            if (_detail > 0 && vlen > 1.6f)
            {
                var vb = new Basis(lastDir, Vector3.Up, lastDir.Cross(Vector3.Up));
                var vp = line[^1] - lastDir * 1.0f;
                if (Open(vp, u)) valves.Add(new Transform3D(vb, vp));
            }
            var sb = new Basis(-normal, Vector3.Up, (-normal).Cross(Vector3.Up));
            sleeves.Add(new Transform3D(sb, best + Vector3.Up * PipeIn + normal * 0.01f));
        }
        var root = new Node3D { Name = "CoolPipes" };
        _objects.AddChild(root);
        var far = new[] { 90f, 160f, 260f }[Math.Clamp(_detail, 0, 2)];
        Assets.Many(root, _coolPipe, pipes, null, true, far * 1.5f);
        Assets.Many(root, _pipeJoint, joints, null, false, far);
        Assets.Many(root, Assets.Mesh("made/pipe_support.glb", Models.MadeMat), sleepers, null, true, far);
        Assets.Many(root, Assets.Mesh("made/pipe_band_supply.glb", Models.MadeMat), supply, null, false, far * 0.6f);
        Assets.Many(root, Assets.Mesh("made/pipe_band_return.glb", Models.MadeMat), ret, null, false, far * 0.6f);
        Assets.Many(root, Assets.Mesh("made/pipe_valve.glb", Models.MadeMat), valves, null, true, far * 0.6f);
        Assets.Many(root, Assets.Mesh("made/pipe_sleeve.glb", Models.MadeMat), sleeves, null, false, far);
    }

    static StandardMaterial3D PipeMat()
    {
        var m = new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.82f, 0.84f), Metallic = 0.75f, Roughness = 0.38f };
        return Weathering.Apply("insulation", m) as StandardMaterial3D ?? m;
    }

    /// <summary>Is the ground here free for pipes (no building, road, path or other object)? Otherwise they run under it.</summary>
    bool Open(Vector3 p, PlacedObject self)
    {
        int x = (int)Math.Floor(p.X), z = (int)Math.Floor(p.Z);
        // east of the plot only the heat pipes to the buyer run (World/WorldView.Heat.cs), over open ground
        if (!_state.InPlot(x, z)) return x >= _state.PlotSize && z < _state.PlotSize;
        if (_state.BuildingAt(x, z) != null) return false;
        if (_state.SurfaceAt(x, z) is Surface.Asphalt or Surface.Parking or Surface.Footpath or Surface.BikePath) return false;
        var o = _state.ObjectAt(x, z, 0);
        return o == null || o == self;
    }

    /// <summary>One pipe from a to b in pieces of about a metre; on the ground, pieces over blocked cells are left out.</summary>
    void PipeRun(List<Transform3D> list, Vector3 a, Vector3 b, PlacedObject self, bool ground)
    {
        var v = b - a; var len = v.Length();
        if (len < 0.01f) return;
        var dir = v / len;
        var c = Math.Abs(dir.Y) > 0.9f ? Vector3.Right : dir.Cross(Vector3.Up).Normalized();
        var x = dir.Cross(c);
        var n = Math.Max(1, (int)Math.Round(len));
        var step = len / n;
        for (var i = 0; i < n; i++)
        {
            var p = a + dir * (step * (i + 0.5f));
            if (ground && !Open(p, self)) continue;
            list.Add(new Transform3D(new Basis(x, dir * step, c), p));
        }
    }

    /// <summary>A polyline moved sideways by off (to the right of travel for positive off), mitred at square corners.</summary>
    static List<Vector3> Offset(List<Vector3> line, float off)
    {
        var res = new List<Vector3>();
        for (var i = 0; i < line.Count; i++)
        {
            Vector3? nIn = i > 0 ? (line[i] - line[i - 1]).Normalized().Cross(Vector3.Up) : null;
            Vector3? nOut = i + 1 < line.Count ? (line[i + 1] - line[i]).Normalized().Cross(Vector3.Up) : null;
            var n = nIn is { } ni && nOut is { } no ? ni + no - ni * ni.Dot(no) : (nIn ?? nOut).Value;
            res.Add(line[i] + n * off);
        }
        return res;
    }

    /// <summary>Cold-corridor roof panels and sliding end doors as models (glass transforms centred on the panel,
    /// frames centred on the door), with plain boxes as a fallback when the models are missing.</summary>
    void AislePanels(List<Transform3D> glass, List<Transform3D> frames)
    {
        var roof = Assets.Mesh("made/aisle_roof.glb", Models.MadeMat);
        var door = Assets.Mesh("made/aisle_door.glb", Models.MadeMat);
        var range = new[] { 40f, 70f, 120f }[Math.Clamp(_detail, 0, 2)];
        if (roof != null) Assets.Many(_objects, roof, glass, null, false, range * 2);
        else Multi(_objects, new BoxMesh { Size = new Vector3(1f, 0.03f, 1f) }, glass, new Color(Brand.Cooling, 0.28f), false);
        if (door != null) Assets.Many(_objects, door, frames.Select(t => t.Translated(new Vector3(0, -1.08f, 0))).ToList(), null, true, range * 2);
        else Multi(_objects, new BoxMesh { Size = new Vector3(0.96f, 2.1f, 0.04f) }, frames, new Color(Brand.Cooling, 0.3f), false);
    }
}
