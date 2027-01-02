using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Kept device nodes drawn in batches. A big hall has hundreds of CRAHs, PDUs and cabinets, each a model with ten or more
/// material surfaces, so each one costs that many draw calls (and as many again per shadow cascade). Plain kept devices
/// are therefore drawn as one MultiMesh per mesh and material per 32 m chunk; their own nodes stay in the tree (the batched meshes hidden),
/// so the kept-node bookkeeping (<see cref="ObjNodeSig"/>) is unchanged. A chunk is only rebuilt when the set of nodes
/// in it changed.
/// <para>Only meshes that look the same when instanced are batched (see <see cref="BatchPartsOf"/>): no per-surface
/// overrides, no visibility ranges (a chunk would switch its level of detail as a whole), nothing see-through (sorting)
/// and no shader that reads the node position (LED and screen seeds).</para>
/// </summary>
public partial class WorldView
{
    const int BatchChunk = 32;

    /// <summary>A part of a batchable node: the mesh, its material override, shadow setting and its transform in the kept root.</summary>
    readonly record struct BatchPart(Mesh Mesh, Material Override, GeometryInstance3D.ShadowCastingSetting Shadow, Transform3D Xf);

    sealed class BatchChunkNode { public int Sig; public Node3D Node; }

    readonly Dictionary<(int cx, int cz, int y), BatchChunkNode> _batches = new();
    /// <summary>Per kept node (by instance id): its parts, or null when it cannot be batched. Kept nodes never change after they are made.</summary>
    readonly Dictionary<ulong, List<BatchPart>> _batchParts = new();
    static readonly Dictionary<ulong, bool> _shaderOk = new();

    void BatchKept(Node3D root)
    {
        var chunks = new Dictionary<(int, int, int), List<(ulong id, List<BatchPart> parts)>>();
        var alive = new HashSet<ulong>();
        var inv = root.GlobalTransform.AffineInverse();
        foreach (var (_, (_, node)) in _objNodes)
        {
            if (!IsInstanceValid(node) || !node.IsInsideTree()) continue;
            var id = node.GetInstanceId();
            alive.Add(id);
            if (!_batchParts.TryGetValue(id, out var parts)) _batchParts[id] = parts = BatchPartsOf(node, inv);
            if (parts == null) continue;
            var p = node.Position;
            var key = ((int)Mathf.Floor(p.X / BatchChunk), (int)Mathf.Floor(p.Z / BatchChunk), (int)Mathf.Floor(p.Y));
            if (!chunks.TryGetValue(key, out var list)) chunks[key] = list = new();
            list.Add((id, parts));
        }
        foreach (var id in _batchParts.Keys.Where(k => !alive.Contains(k)).ToList()) _batchParts.Remove(id);
        foreach (var key in _batches.Keys.Where(k => !chunks.ContainsKey(k)).ToList())
        {
            if (IsInstanceValid(_batches[key].Node)) _batches[key].Node.QueueFree();
            _batches.Remove(key);
        }
        foreach (var (key, list) in chunks)
        {
            var h = new HashCode();
            foreach (var (id, _) in list) h.Add(id);
            var sig = h.ToHashCode();
            if (_batches.TryGetValue(key, out var b) && b.Sig == sig && IsInstanceValid(b.Node) && b.Node.GetParent() == root) continue;
            if (b != null && IsInstanceValid(b.Node)) b.Node.QueueFree();
            var n = new Node3D { Name = "Batch" };
            root.AddChild(n);
            foreach (var g in list.SelectMany(x => x.parts).GroupBy(x => (x.Mesh, x.Override, x.Shadow)))
            {
                var xf = g.Select(x => x.Xf).ToList();
                var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = g.Key.Mesh, InstanceCount = xf.Count };
                Assets.Fill(mm, xf);
                var mi = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = g.Key.Override, CastShadow = g.Key.Shadow };
                n.AddChild(mi);
                // a many-material device casts its shadow through a single-surface proxy (World/Assets.cs ShadowProxy)
                Assets.ProxyShadow(mi);
            }
            _batches[key] = new BatchChunkNode { Sig = sig, Node = n };
        }
    }

    /// <summary>Forgets the batches (their root, the kept objects node, was replaced).</summary>
    void DropBatches()
    {
        foreach (var b in _batches.Values) if (IsInstanceValid(b.Node)) b.Node.QueueFree();
        _batches.Clear();
        _batchParts.Clear();
    }

    /// <summary>
    /// The mesh parts of a kept device node that can be drawn instanced, or null when there are none. Spinning fans,
    /// lights, labels, particles and anything in a group or with a script stay as they are. A mesh with some surfaces that
    /// cannot be instanced (LEDs and screens seed their pattern from the node position) is split: the plain surfaces go
    /// into the batch and the node keeps a mesh of only the others. Batched mesh nodes are hidden, not removed.
    /// </summary>
    static List<BatchPart> BatchPartsOf(Node3D node, Transform3D inv)
    {
        var parts = new List<BatchPart>();
        void Walk(Node n)
        {
            if (n.GetGroups().Count > 0 || n.GetScript().VariantType != Variant.Type.Nil) return;
            if (n.Name.ToString().StartsWith("Fan")) return;
            if (n is MeshInstance3D mi)
            {
                if (mi.GetChildCount() > 0 || mi.Mesh == null || mi.Skin != null || !mi.Visible) return;
                if (mi.VisibilityRangeBegin != 0 || mi.VisibilityRangeEnd != 0 || mi.MaterialOverlay != null || mi.Transparency != 0) return;
                if (mi.ExtraCullMargin != 0 || mi.LodBias != 1 || mi.Layers != 1 || mi.GIMode != GeometryInstance3D.GIModeEnum.Static) return;
                for (var i = 0; i < mi.GetSurfaceOverrideMaterialCount(); i++) if (mi.GetSurfaceOverrideMaterial(i) != null) return;
                var xf = inv * mi.GlobalTransform;
                if (mi.MaterialOverride != null)
                {
                    if (!Plain(mi.MaterialOverride)) return;
                    parts.Add(new BatchPart(mi.Mesh, mi.MaterialOverride, mi.CastShadow, xf));
                    mi.Visible = false;
                    return;
                }
                var (plain, rest) = SplitPlain(mi.Mesh);
                if (plain == null) return;
                parts.Add(new BatchPart(plain, null, mi.CastShadow, xf));
                if (rest == null) mi.Visible = false;
                else
                {
                    // what stays on the node are LEDs and screens: too small to cast a sun shadow worth a draw call
                    mi.Mesh = rest;
                    mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                }
                return;
            }
            if (n is not Node3D n3 || (n3.GetType() != typeof(Node3D) && n3 != node) || !n3.Visible) return;
            foreach (var c in n3.GetChildren()) Walk(c);
        }
        if (node.GetType() != typeof(Node3D) && node is not MeshInstance3D) return null;
        Walk(node);
        return parts.Count > 0 ? parts : null;
    }

    /// <summary>Per mesh: a mesh of its plain surfaces (or the mesh itself when all are plain, null when none are) and a mesh of the rest.</summary>
    static readonly Dictionary<ulong, (Mesh plain, Mesh rest)> _splits = new();

    static (Mesh plain, Mesh rest) SplitPlain(Mesh mesh)
    {
        var id = mesh.GetInstanceId();
        if (_splits.TryGetValue(id, out var cached)) return cached;
        var n = mesh.GetSurfaceCount();
        var ok = new bool[n];
        var count = 0;
        for (var i = 0; i < n; i++) if (ok[i] = Plain(mesh.SurfaceGetMaterial(i))) count++;
        (Mesh, Mesh) r;
        if (count == 0) r = (null, null);
        else if (count == n) r = (mesh, null);
        else if (mesh is not ArrayMesh am) r = (null, null);
        else r = (Subset(am, ok, true), Subset(am, ok, false));
        _splits[id] = r;
        return r;
    }

    static ArrayMesh Subset(ArrayMesh src, bool[] ok, bool want)
    {
        var m = new ArrayMesh();
        for (var i = 0; i < ok.Length; i++)
        {
            if (ok[i] != want) continue;
            m.AddSurfaceFromArrays(src.SurfaceGetPrimitiveType(i), src.SurfaceGetArrays(i), src.SurfaceGetBlendShapeArrays(i), Assets.Lods(src, i));
            m.SurfaceSetMaterial(m.GetSurfaceCount() - 1, src.SurfaceGetMaterial(i));
        }
        m.CustomAabb = src.CustomAabb;
        return m;
    }

    /// <summary>A material that draws the same per instance: opaque, and no shader that reads the node's own position.</summary>
    static bool Plain(Material m)
    {
        for (var depth = 0; m != null && depth < 4; depth++, m = m.NextPass)
        {
            switch (m)
            {
                case BaseMaterial3D bm:
                    if (bm.Transparency != BaseMaterial3D.TransparencyEnum.Disabled) return false;
                    break;
                case ShaderMaterial sm:
                    if (sm.Shader == null) break;
                    var id = sm.Shader.GetInstanceId();
                    if (!_shaderOk.TryGetValue(id, out var ok))
                    {
                        var code = sm.Shader.Code;
                        ok = _shaderOk[id] = !code.Contains("NODE_POSITION") && !code.Contains("INSTANCE_ID") && !code.Contains("ALPHA") && !code.Contains("instance uniform");
                    }
                    if (!ok) return false;
                    break;
            }
        }
        return true;
    }
}
