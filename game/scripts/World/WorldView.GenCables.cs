using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// The thick power cables from every generator to the building: they leave the cable gland box at the back of the
/// container, go into the ground and run in a cable trench (concrete cover slabs with amber "power cable" marker posts)
/// to the nearest wall of a datacenter with a switchgear room, where they enter the building below ground (on to the
/// basement and the switchgear room). Looks only.
/// </summary>
public partial class WorldView
{
    static StandardMaterial3D _trenchMat, _trenchEdgeMat;
    static BoxMesh _slab, _post, _postCap, _entry, _entryPlate;

    /// <summary>Where the cables leave a generator, in its own space (cable box at the back, see infra.py).</summary>
    static readonly Vector3 GenCableExit = new(1.9f, 0, -1.76f);

    /// <summary>Lay the trenches for all live generators (called when the objects are built).</summary>
    void GenCables()
    {
        if (Underground || _state == null) return;
        var gens = _state.Objects.Where(o => o.Kind == ObjKind.Generator && o.Status == ObjStatus.Live && o.Floor == 0 && !_state.IsPlanned(o)).ToList();
        if (gens.Count == 0) return;
        var halls = _state.Buildings.Where(b => b.Stage == Stage.Done && b.Kind == BuildingKind.Datacenter).ToList();
        if (halls.Count == 0) return;
        var withSwitch = halls.Where(b => _state.Rooms.Any(r => r.Type == RoomType.Switchgear && r.Stage == Stage.Done && b.X <= r.X && r.X < b.X + b.W && b.Z <= r.Z && r.Z < b.Z + b.D)).ToList();
        if (withSwitch.Count > 0) halls = withSwitch;
        _trenchMat ??= new StandardMaterial3D { AlbedoColor = new Color("#9a9790"), Roughness = 0.92f };
        _trenchEdgeMat ??= new StandardMaterial3D { AlbedoColor = new Color("#6f6c67"), Roughness = 0.95f };
        _slab ??= new BoxMesh { Size = new Vector3(1f, 0.06f, 0.7f), Material = _trenchMat };
        _post ??= new BoxMesh { Size = new Vector3(0.08f, 0.7f, 0.08f), Material = Models.Mat(new Color("#e9e6df"), 0.6f) };
        _postCap ??= new BoxMesh { Size = new Vector3(0.1f, 0.14f, 0.1f), Material = Models.Mat(Brand.Power, 0.5f) };
        _entry ??= new BoxMesh { Size = new Vector3(1.3f, 0.5f, 0.6f), Material = _trenchEdgeMat };
        _entryPlate ??= new BoxMesh { Size = new Vector3(0.22f, 0.16f, 0.01f), Material = Models.Mat(new Color("#f2b81a"), 0.5f) };

        var slabs = new List<Transform3D>();
        var posts = new List<Transform3D>();
        var root = new Node3D { Name = "GenCables" };
        _objects.AddChild(root);
        foreach (var g in gens)
        {
            var (w, d) = GameState.Footprint(g);
            var basis = Basis.Identity.Rotated(Vector3.Up, -Mathf.Pi / 2 * g.Rot);
            var centre = new Vector3(g.X + w / 2f, 0, g.Z + d / 2f);
            var exit = centre + basis * GenCableExit;
            // one metre straight out of the cable box, away from the container
            var outward = (basis * new Vector3(0, 0, -1)).Normalized();
            var a = exit + outward * 0.6f;
            // nearest wall point of a datacenter (with a switchgear room)
            Vector3 best = default; Building into = null; var bestD = float.MaxValue;
            foreach (var b in halls)
            {
                var p = new Vector3(Math.Clamp(a.X, b.X, b.X + b.W), 0, Math.Clamp(a.Z, b.Z, b.Z + b.D));
                var dd = (p - a).Length();
                if (dd < bestD) { bestD = dd; best = p; into = b; }
            }
            if (into == null || bestD > 80) continue;
            // an L: the last leg runs straight into the wall, so the corner never lies inside the building
            var sideWall = (best.X == into.X || best.X == into.X + into.W) && best.Z > into.Z && best.Z < into.Z + into.D;
            var corner = sideWall ? new Vector3(a.X, 0, best.Z) : new Vector3(best.X, 0, a.Z);
            Run(slabs, posts, a, corner);
            Run(slabs, posts, corner, best);
            // where the cables go into the building: a concrete entry box against the wall with a warning plate
            var normal = best.X <= into.X ? Vector3.Left : best.X >= into.X + into.W ? Vector3.Right : best.Z <= into.Z ? Vector3.Forward : Vector3.Back;
            var entry = new MeshInstance3D { Mesh = _entry, Position = best + normal * 0.3f + Vector3.Up * 0.2f, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
            entry.Basis = Basis.LookingAt(normal, Vector3.Up);
            root.AddChild(entry);
            var plate = new MeshInstance3D { Mesh = _entryPlate, Position = new Vector3(0, 0.05f, -0.305f) };
            entry.AddChild(plate);
        }
        AddMulti(root, _slab, slabs, GeometryInstance3D.ShadowCastingSetting.Off);
        AddMulti(root, _post, posts, GeometryInstance3D.ShadowCastingSetting.On);
        AddMulti(root, _postCap, posts.Select(t => t.Translated(new Vector3(0, 0.36f, 0))).ToList(), GeometryInstance3D.ShadowCastingSetting.Off);
    }

    /// <summary>Cover slabs every metre along one straight run, a marker post every six metres beside it.</summary>
    void Run(List<Transform3D> slabs, List<Transform3D> posts, Vector3 from, Vector3 to)
    {
        var v = to - from;
        var len = v.Length();
        if (len < 0.3f) return;
        var dir = v / len;
        var basis = new Basis(dir, Vector3.Up, dir.Cross(Vector3.Up));
        var n = Math.Max(1, (int)Math.Round(len));
        var step = len / n;
        for (var i = 0; i < n; i++)
        {
            var p = from + dir * (step * (i + 0.5f));
            if (_state.BuildingAt((int)Math.Floor(p.X), (int)Math.Floor(p.Z)) != null) continue;
            slabs.Add(new Transform3D(basis * Basis.FromScale(new Vector3(step * 0.97f, 1, 1)), p + Vector3.Up * 0.02f));
            if (i % 6 == 3) posts.Add(new Transform3D(Basis.Identity, p + new Vector3(-dir.Z, 0, dir.X) * 0.55f + Vector3.Up * 0.35f));
        }
    }

    static void AddMulti(Node3D root, Mesh mesh, List<Transform3D> list, GeometryInstance3D.ShadowCastingSetting shadow)
    {
        if (list.Count == 0) return;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = list.Count };
        for (var i = 0; i < list.Count; i++) mm.SetInstanceTransform(i, list[i]);
        root.AddChild(new MultiMeshInstance3D { Multimesh = mm, CastShadow = shadow });
    }
}
