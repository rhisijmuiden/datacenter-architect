using System;
using System.Collections.Generic;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Draws every rack with GPU instancing: the hall is cut into chunks of 16 × 16 cells and each chunk holds
/// one MultiMesh for rack bodies, fronts, racks waiting to be fitted and the servers inside them.
/// A chunk is only rebuilt when one of its racks changes, so placing a rack in a hall of thousands
/// costs as much as a hall of a few hundred. Chunks are frustum-culled by the engine, and server
/// faceplates fade out at a distance where their detail is smaller than a pixel.
/// </summary>
public partial class RackRenderer : Node3D
{
    public const int ChunkSize = 16;
    /// <summary>Servers inside racks are hidden beyond this distance; Options › Graphics › Detail sets it.</summary>
    public static float ServerRange = 95f;
    /// <summary>The detailed cabinet (frame, rails, cable managers, PDUs) is drawn up to this distance, a plain box beyond.</summary>
    public static float CabinetRange = 40f;
    /// <summary>Cords behind the servers and patch cords in front of the switches are drawn up to this distance.</summary>
    public static float CordRange = 22f;

    /// <summary>Sets the detail ranges for a detail level (0 low, 1 normal, 2 ultra); true when they changed and the chunks must be rebuilt.</summary>
    public static bool SetDetail(int detail)
    {
        var (server, cabinet, cords) = detail switch { 0 => (70f, 26f, 12f), 1 => (95f, 40f, 22f), _ => (150f, 70f, 40f) };
        var changed = server != ServerRange || cabinet != CabinetRange || cords != CordRange;
        ServerRange = server; CabinetRange = cabinet; CordRange = cords;
        return changed;
    }

    sealed class Chunk
    {
        public long Signature;
        public Node3D Node;
    }

    readonly Dictionary<(int floor, int cx, int cz), Chunk> _chunks = new();
    /// <summary>Doors and waiting racks have no distance limit, so they are drawn per 64 m block instead: four times fewer
    /// draw calls for the whole hall seen from afar, and the same picture.</summary>
    public const int CoarseSize = 64;
    readonly Dictionary<(int floor, int cx, int cz), Chunk> _coarse = new();
    readonly Dictionary<(int floor, int cx, int cz), List<(PlacedObject o, float y)>> _coarseScratch = new();
    readonly Dictionary<(int floor, int cx, int cz), List<(PlacedObject o, float y)>> _scratch = new();

    public int ChunkCount => _chunks.Count;
    public int LastRebuilt { get; private set; }

    static readonly BoxMesh BodyMesh = new() { Size = new Vector3(0.985f, 2.1f, 0.95f) };
    /// <summary>The dark inside of a detailed cabinet, behind the rails: what shows through an empty U.</summary>
    static readonly BoxMesh InsideMesh = new() { Size = new Vector3(0.8f, 1.95f, 0.5f) };
    static readonly BoxMesh GhostMesh = new() { Size = new Vector3(0.95f, 2.1f, 0.92f) };
    /// <summary>Perforated doors front and back (see <see cref="HallLook.Door"/>); the hinges and handles are part of the cabinet model.</summary>
    static readonly QuadMesh DoorMesh = new() { Size = new Vector2(0.94f, 2.02f) };
    static readonly BoxMesh CapMesh = new() { Size = new Vector3(0.99f, 0.03f, 0.955f) };
    static readonly QuadMesh LabelMesh = new() { Size = new Vector2(0.13f, 0.042f) };
    /// <summary>Step 11: the company logo high on each front door (0 = off). Part of the chunk signature.</summary>
    public static int LogoKey;
    /// <summary>Hosting phase C: the kind of a hosting rack (0 node, 1 dedicated, 2 storage, 3 game) or -1 for any other rack,
    /// and the hosting brand's logo for their doors. Set by the world view; part of the chunk signature.</summary>
    public static Func<PlacedObject, int> HostRole;
    public static Material HostLogo;
    public static int HostLogoKey;
    static readonly QuadMesh LogoMesh = new() { Size = new Vector2(0.17f, 0.17f) };
    /// <summary>Round Z3: racks the first-person walker has opened. Their front door (with its handle, label and logo) is left
    /// out of the chunk and drawn swinging by the world view instead. Part of the chunk signature.</summary>
    public static readonly HashSet<int> Opened = new();
    public static readonly QuadMesh Door = DoorMesh;

    /// <summary>Own palette materials of the rack models, with the shader for the mounting rails.</summary>
    internal static Material RackMat(string name, Material m) => name == "rack_rail" ? ServerFill.RailMaterial : Models.MadeMat(name, m);

    public void Clear()
    {
        foreach (var c in _chunks.Values) c.Node.QueueFree();
        _chunks.Clear();
        foreach (var c in _coarse.Values) c.Node.QueueFree();
        _coarse.Clear();
    }

    /// <summary>One rack as its own node (build menu pictures): the detailed cabinet, servers and the front door.</summary>
    public static Node3D Single(int rackId)
    {
        var n = new Node3D();
        if (Assets.Mesh("made/rack_cabinet.glb", RackMat) is { } cab)
        {
            n.AddChild(new MeshInstance3D { Mesh = cab });
            n.AddChild(new MeshInstance3D { Mesh = InsideMesh, Position = new Vector3(0, 1.075f, 0.02f), MaterialOverride = Models.Mat(new Color("#08090b"), 0.9f) });
        }
        else n.AddChild(new MeshInstance3D { Mesh = BodyMesh, Position = new Vector3(0, 1.05f, 0), MaterialOverride = Models.Mat(new Color("#1a1e23"), 0.6f, 0.25f) });
        n.AddChild(ServerFill.Instance(rackId, true));
        n.AddChild(new MeshInstance3D { Mesh = DoorMesh, Position = new Vector3(0, 1.05f, 0.494f), MaterialOverride = HallLook.Door });
        if (Assets.Mesh("made/rack_handle.glb", RackMat) is { } handle) n.AddChild(new MeshInstance3D { Mesh = handle, Position = new Vector3(0.39f, 1.05f, 0.496f) });
        return n;
    }

    /// <summary>Bring the chunks in line with the racks that are visible now; returns how many chunks were rebuilt.</summary>
    public int Update(IEnumerable<(PlacedObject o, float y)> racks)
    {
        foreach (var l in _scratch.Values) l.Clear();
        foreach (var (o, y) in racks)
        {
            var key = (o.Floor, FloorDiv(o.X, ChunkSize), FloorDiv(o.Z, ChunkSize));
            if (!_scratch.TryGetValue(key, out var list)) _scratch[key] = list = new List<(PlacedObject, float)>();
            list.Add((o, y));
        }
        var rebuilt = 0;
        foreach (var (key, list) in _scratch)
        {
            if (list.Count == 0)
            {
                if (_chunks.Remove(key, out var gone)) gone.Node.QueueFree();
                continue;
            }
            var sig = Signature(list);
            if (_chunks.TryGetValue(key, out var chunk) && chunk.Signature == sig) continue;
            chunk?.Node.QueueFree();
            _chunks[key] = new Chunk { Signature = sig, Node = Build(list) };
            AddChild(_chunks[key].Node);
            rebuilt++;
        }
        foreach (var l in _coarseScratch.Values) l.Clear();
        foreach (var (key, list) in _scratch)
            foreach (var r in list)
            {
                var ck = (key.floor, FloorDiv(r.o.X, CoarseSize), FloorDiv(r.o.Z, CoarseSize));
                if (!_coarseScratch.TryGetValue(ck, out var cl)) _coarseScratch[ck] = cl = new List<(PlacedObject, float)>();
                cl.Add(r);
            }
        foreach (var (key, list) in _coarseScratch)
        {
            if (list.Count == 0)
            {
                if (_coarse.Remove(key, out var gone)) gone.Node.QueueFree();
                continue;
            }
            var sig = Signature(list);
            if (_coarse.TryGetValue(key, out var chunk) && chunk.Signature == sig) continue;
            chunk?.Node.QueueFree();
            _coarse[key] = new Chunk { Signature = sig, Node = BuildCoarse(list) };
            AddChild(_coarse[key].Node);
        }
        LastRebuilt = rebuilt;
        return rebuilt;
    }

    static int FloorDiv(int a, int b) => (int)Math.Floor(a / (double)b);

    static long Signature(List<(PlacedObject o, float y)> list)
    {
        var h = new HashCode();
        h.Add(list.Count);
        h.Add(LogoKey); h.Add(CabinetRange); h.Add(CordRange); h.Add(ServerRange);
        foreach (var (o, y) in list) { h.Add(o.Id); h.Add(o.X); h.Add(o.Z); h.Add(o.Rot); h.Add((int)o.Status); h.Add(y); h.Add(HostRole?.Invoke(o) ?? -1); h.Add(o.Gen); h.Add(Opened.Contains(o.Id)); }
        h.Add(HostLogoKey);
        return h.ToHashCode();
    }

    static Node3D Build(List<(PlacedObject o, float y)> list)
    {
        var node = new Node3D();
        var bodies = new List<Transform3D>();
        var logos = new List<Transform3D>(); var hostLogos = new List<Transform3D>();
        var caps = new List<Transform3D>(); var handles = new List<Transform3D>();
        var labels = new List<float>(); var labelCount = 0;
        var plates = new List<float>(); var rears = new List<float>();
        var plateCount = 0;
        var cords = new Dictionary<string, List<Transform3D>>();
        foreach (var (o, y) in list)
        {
            var pos = new Vector3(o.X + 0.5f, y, o.Z + 0.5f);
            var basis = Basis.Identity.Rotated(Vector3.Up, -Mathf.Pi / 2 * o.Rot);
            if (o.Status <= ObjStatus.Delivered) continue;
            var rack = new Transform3D(basis, pos);
            bodies.Add(rack);
            // a few live racks stand with the front door open, as if an engineer just stepped away; the doors themselves are
            // drawn per 64 m block (BuildCoarse), the handles, labels and logos that ride on them here
            var (front, rear, _) = DoorsOf(o, basis, pos);
            // a rack the walker opened: its front door swings in the world view, so leave it out here
            var walkerOpen = Opened.Contains(o.Id);
            if (!walkerOpen) handles.Add(front * new Transform3D(Basis.Identity, new Vector3(0.39f, 0, 0.002f)));
            handles.Add(rear * new Transform3D(Basis.Identity, new Vector3(0.39f, 0, 0.002f)));
            caps.Add(new Transform3D(basis, pos + new Vector3(0, 2.115f, 0)));
            // the rack's printed label high on both doors, and the company logo on the front one
            var chars = ServerFill.LabelChars(o.X, o.Z, o.Rot);
            // both ride on their door, so they swing open with it
            foreach (var door in walkerOpen ? new[] { rear } : new[] { front, rear })
            {
                Append(labels, door * new Transform3D(Basis.Identity, new Vector3(-0.3f, 0.935f, 0.006f)));
                labels.Add(chars.R); labels.Add(chars.G); labels.Add(chars.B); labels.Add(chars.A);
                labelCount++;
            }
            var role = HostRole?.Invoke(o) ?? -1;
            if (walkerOpen) { }
            else if (role >= 0 && HostLogo != null) hostLogos.Add(front * new Transform3D(Basis.Identity, new Vector3(0, 0.85f, 0.011f)));
            else if (LogoKey != 0) logos.Add(front * new Transform3D(Basis.Identity, new Vector3(0, 0.85f, 0.011f)));
            // servers go in once a fitter has installed the rack; their LEDs light up when it is live
            if (o.Status < ObjStatus.Placed) continue;
            var live = o.Status == ObjStatus.Live;
            foreach (var u in role >= 0 ? ServerFill.ForHost(o.Id, role) : ServerFill.For(o.Id))
            {
                var c = ServerFill.Custom(u, o.Id, live, role >= 0 ? 0 : o.Gen);
                var tint = role >= 0 ? u.Color : ServerFill.GenTint(u.Color, o.Gen);
                Append(plates, rack * ServerFill.Plate(u));
                plates.Add(tint.R); plates.Add(tint.G); plates.Add(tint.B); plates.Add(1);
                plates.Add(c.R); plates.Add(c.G); plates.Add(c.B); plates.Add(c.A);
                Append(rears, rack * ServerFill.Rear(u));
                rears.Add(tint.R); rears.Add(tint.G); rears.Add(tint.B); rears.Add(1);
                rears.Add(c.R); rears.Add(c.G); rears.Add(c.B); rears.Add(c.A);
                plateCount++;
                if (ServerFill.Cords(u, o.Id) is { } model)
                {
                    if (!cords.TryGetValue(model, out var at)) cords[model] = at = new List<Transform3D>();
                    at.Add(rack * ServerFill.CordsAt(u));
                }
            }
        }
        // close by: the detailed cabinet with its dark inside; further away a plain box with a lid
        var cabinet = Assets.Mesh("made/rack_cabinet.glb", RackMat);
        var near = cabinet != null ? CabinetRange : 0f;
        if (cabinet != null)
        {
            var inside = new List<Transform3D>(bodies.Count);
            foreach (var t in bodies) inside.Add(t * new Transform3D(Basis.Identity, new Vector3(0, 1.075f, 0.02f)));
            Range(Add(node, cabinet, bodies, null, false), 0, near);
            Range(Add(node, InsideMesh, inside, Models.Mat(new Color("#08090b"), 0.9f), false), 0, near);
        }
        var boxes = new List<Transform3D>(bodies.Count);
        foreach (var t in bodies) boxes.Add(t * new Transform3D(Basis.Identity, new Vector3(0, 1.05f, 0)));
        Range(Add(node, BodyMesh, boxes, Models.Mat(new Color("#1a1e23"), 0.6f, 0.25f), false), near, 0);
        // one plain box per rack casts the sun shadow at every distance: the detailed cabinet has several surfaces, and each
        // was a draw call in all four shadow cascades of every chunk
        if (Add(node, BodyMesh, boxes, ShadowProxyMat, false) is { } proxy) proxy.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        Range(Add(node, CapMesh, caps, Models.Mat(new Color("#15181c"), 0.6f, 0.3f), false), near, 0);
        if (Assets.Mesh("made/rack_handle.glb", RackMat) is { } handle) Range(Add(node, handle, handles, null, false), 0, Math.Max(near, 30f));
        // logos only up close: from the overview a door logo is smaller than a pixel but still a draw call per chunk
        if (logos.Count > 0 && LogoArt.Instance?.Material is { } lm) Range(Add(node, LogoMesh, logos, lm, false), 0, Math.Max(near, 60f));
        if (hostLogos.Count > 0) Range(Add(node, LogoMesh, hostLogos, HostLogo, false), 0, Math.Max(near, 60f));
        if (labelCount > 0)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = LabelMesh, InstanceCount = labelCount, Buffer = labels.ToArray() };
            Range(Mi(node, mm, ServerFill.LabelMaterial, "Labels"), 0, Math.Max(near, 30f));
        }
        if (plateCount > 0)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = ServerFill.PlateMesh, InstanceCount = plateCount, Buffer = plates.ToArray() };
            Range(Mi(node, mm, ServerFill.Material, "Servers"), 0, ServerRange);
            // the backs only close by; a hot aisle further away shows the doors and the dark inside
            var rm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = ServerFill.PlateMesh, InstanceCount = plateCount, Buffer = rears.ToArray() };
            Range(Mi(node, rm, ServerFill.RearMaterial, "Backs"), 0, Math.Max(near, 30f));
        }
        foreach (var (model, xf) in cords)
            if (Assets.Mesh("made/" + model + ".glb", RackMat) is { } mesh)
                Range(Add(node, mesh, xf, null, false), 0, CordRange);
        return node;
    }

    /// <summary>The doors of a 64 m block and the racks in it that still wait to be fitted (see <see cref="CoarseSize"/>).</summary>
    static Node3D BuildCoarse(List<(PlacedObject o, float y)> list)
    {
        var node = new Node3D();
        var ghosts = new List<Transform3D>(); var doors = new List<Transform3D>();
        foreach (var (o, y) in list)
        {
            var pos = new Vector3(o.X + 0.5f, y, o.Z + 0.5f);
            var basis = Basis.Identity.Rotated(Vector3.Up, -Mathf.Pi / 2 * o.Rot);
            if (o.Status <= ObjStatus.Delivered) { ghosts.Add(new Transform3D(basis, pos + new Vector3(0, 1.05f, 0))); continue; }
            var (front, rear, open) = DoorsOf(o, basis, pos);
            if (open is { } swung) doors.Add(swung);
            if (!Opened.Contains(o.Id)) doors.Add(front);
            doors.Add(rear);
        }
        Add(node, GhostMesh, ghosts, Models.Mat(new Color(1, 1, 1, 0.22f), 1f), false);
        Add(node, DoorMesh, doors, HallLook.Door, false);
        return node;
    }

    /// <summary>Where a rack's front and rear doors hang; for a rack that stands open, also the swung front door drawn from behind.</summary>
    static (Transform3D front, Transform3D rear, Transform3D? openBack) DoorsOf(PlacedObject o, Basis basis, Vector3 pos)
    {
        var back = basis.Rotated(Vector3.Up, Mathf.Pi);
        var front = new Transform3D(basis, pos + basis * new Vector3(0, 1.05f, 0.494f));
        Transform3D? open = null;
        if (o.Status == ObjStatus.Live && DoorOpen(o.Id))
        {
            var swing = new Basis(Vector3.Up, -1.75f);
            front = new Transform3D(basis * swing, pos + basis * (new Vector3(-0.47f, 1.05f, 0.494f) + swing * new Vector3(0.47f, 0, 0.012f)));
            open = front * new Transform3D(new Basis(Vector3.Up, Mathf.Pi), new Vector3(0, 0, -0.002f));
        }
        var rear = new Transform3D(back, pos + basis * new Vector3(0, 1.05f, -0.477f));
        return (front, rear, open);
    }

    /// <summary>About one live rack in twenty stands with its front door open.</summary>
    public static bool DoorOpen(int rackId) => (uint)(rackId * 2654435761u) % 20u == 7u;

    static readonly StandardMaterial3D ShadowProxyMat = new() { AlbedoColor = new Color("#1a1e23") };

    static MultiMeshInstance3D Mi(Node3D root, MultiMesh mm, Material mat, string name)
    {
        var mi = new MultiMeshInstance3D { Name = name, Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        root.AddChild(mi);
        return mi;
    }

    /// <summary>Shows an instance only between two camera distances (0 = no limit); no fade, so the switch costs nothing per frame.</summary>
    static void Range(MultiMeshInstance3D mi, float from, float to)
    {
        if (mi == null) return;
        mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled;
        mi.VisibilityRangeBegin = from;
        mi.VisibilityRangeEnd = to;
        if (to > 0) mi.VisibilityRangeEndMargin = 4;
    }

    static MultiMeshInstance3D Add(Node3D root, Mesh mesh, List<Transform3D> xf, Material mat, bool shadow)
    {
        if (xf.Count == 0) return null;
        var buf = new List<float>(xf.Count * 12);
        foreach (var t in xf) Append(buf, t);
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh };
        mm.InstanceCount = xf.Count;
        mm.Buffer = buf.ToArray();
        var mi = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
        root.AddChild(mi);
        return mi;
    }

    /// <summary>MultiMesh buffer layout for a Transform3D: the basis rows with the origin at the end of each.</summary>
    static void Append(List<float> b, Transform3D t)
    {
        b.Add(t.Basis.X.X); b.Add(t.Basis.Y.X); b.Add(t.Basis.Z.X); b.Add(t.Origin.X);
        b.Add(t.Basis.X.Y); b.Add(t.Basis.Y.Y); b.Add(t.Basis.Z.Y); b.Add(t.Origin.Y);
        b.Add(t.Basis.X.Z); b.Add(t.Basis.Y.Z); b.Add(t.Basis.Z.Z); b.Add(t.Origin.Z);
    }
}
