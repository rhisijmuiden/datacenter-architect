using System;
using System.Collections.Generic;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Loads the CC0 3D models in res://assets/models (see CREDITS.md there) and hands them out as one merged mesh per
/// model: every mesh node of a .glb (or a whole .obj) is baked into a single ArrayMesh with one surface per material.
/// One mesh per model keeps draw calls low and lets the same mesh feed MultiMesh instancing for forests, grass and
/// parked cars. Meshes are cached, so a model is only read and merged once.
/// </summary>
public static class Assets
{
    const string Root = "res://assets/models/";
    static readonly Dictionary<string, ArrayMesh> Meshes = new();

    public static bool Has(string path) => ResourceLoader.Exists(Root + path);

    /// <summary>The model as one mesh, or null when the file is missing. <paramref name="remap"/> may swap materials by their name.</summary>
    public static ArrayMesh Mesh(string path, Func<string, Material, Material> remap = null)
    {
        var key = remap == null ? path : path + "#" + remap.Method.Name;
        if (Meshes.TryGetValue(key, out var cached)) return cached;
        ArrayMesh result = null;
        if (Has(path))
        {
            var res = ResourceLoader.Load(Root + path);
            var parts = new List<(Mesh mesh, Transform3D xf, Material[] mats)>();
            if (res is Mesh direct) parts.Add((direct, Transform3D.Identity, null));
            else if (res is PackedScene ps)
            {
                var inst = ps.Instantiate<Node>();
                Collect(inst, Transform3D.Identity, parts);
                inst.Free();
            }
            result = One(parts, remap);
        }
        else GD.PushWarning($"model missing: {path}");
        if (result != null && string.IsNullOrEmpty(result.ResourceName)) result.ResourceName = path;
        Meshes[key] = result;
        return result;
    }

    /// <summary>The parts as one mesh. A model of a single mesh (all our own ones) keeps the lighter versions for a distance
    /// that Godot made on import; several meshes are merged, which loses them.</summary>
    static ArrayMesh One(List<(Mesh mesh, Transform3D xf, Material[] mats)> parts, Func<string, Material, Material> remap)
    {
        if (parts.Count != 1 || parts[0].mesh is not ArrayMesh am) return Merge(parts, remap);
        var (_, xf, mats) = parts[0];
        return Remapped(xf.IsEqualApprox(Transform3D.Identity) ? am : Moved(am, xf), mats, remap);
    }

    /// <summary>The lighter versions of a surface by the edge length (metres) they are off at most; empty when it has none.</summary>
    public static Godot.Collections.Dictionary Lods(ArrayMesh m, int surface)
    {
        var result = new Godot.Collections.Dictionary();
        var data = RenderingServer.MeshGetSurface(m.GetRid(), surface);
        if (!data.TryGetValue("lods", out var list) || list.VariantType != Variant.Type.Array) return result;
        // the index buffer is 16 bits wide up to 65536 vertices
        var wide = m.SurfaceGetArrayLen(surface) > 65536;
        foreach (var l in list.AsGodotArray<Godot.Collections.Dictionary>())
        {
            var bytes = l["index_data"].AsByteArray();
            var idx = new int[bytes.Length / (wide ? 4 : 2)];
            for (var i = 0; i < idx.Length; i++) idx[i] = wide ? BitConverter.ToInt32(bytes, i * 4) : BitConverter.ToUInt16(bytes, i * 2);
            if (idx.Length >= 3) result[l["edge_length"]] = idx;
        }
        return result;
    }

    /// <summary>A mesh with its transform baked in, lighter versions included (Blender exports a model around its first part).</summary>
    static ArrayMesh Moved(ArrayMesh src, Transform3D xf)
    {
        var m = new ArrayMesh { ResourceName = src.ResourceName };
        var turn = xf.Basis.Inverse().Transposed();
        for (var s = 0; s < src.GetSurfaceCount(); s++)
        {
            var a = src.SurfaceGetArrays(s);
            var v = a[(int)Godot.Mesh.ArrayType.Vertex].AsVector3Array();
            for (var i = 0; i < v.Length; i++) v[i] = xf * v[i];
            a[(int)Godot.Mesh.ArrayType.Vertex] = v;
            if (a[(int)Godot.Mesh.ArrayType.Normal].VariantType != Variant.Type.Nil)
            {
                var n = a[(int)Godot.Mesh.ArrayType.Normal].AsVector3Array();
                for (var i = 0; i < n.Length; i++) n[i] = (turn * n[i]).Normalized();
                a[(int)Godot.Mesh.ArrayType.Normal] = n;
            }
            if (a[(int)Godot.Mesh.ArrayType.Tangent].VariantType != Variant.Type.Nil)
            {
                var t = a[(int)Godot.Mesh.ArrayType.Tangent].AsFloat32Array();
                for (var i = 0; i + 3 < t.Length; i += 4)
                {
                    var d = (xf.Basis * new Vector3(t[i], t[i + 1], t[i + 2])).Normalized();
                    (t[i], t[i + 1], t[i + 2]) = (d.X, d.Y, d.Z);
                }
                a[(int)Godot.Mesh.ArrayType.Tangent] = t;
            }
            m.AddSurfaceFromArrays(src.SurfaceGetPrimitiveType(s), a, null, Lods(src, s));
            m.SurfaceSetMaterial(s, src.SurfaceGetMaterial(s));
        }
        return m;
    }

    static ArrayMesh Remapped(ArrayMesh src, Material[] mats, Func<string, Material, Material> remap)
    {
        var m = (ArrayMesh)src.Duplicate();
        for (var i = 0; i < m.GetSurfaceCount(); i++)
        {
            var mat = mats?[i] ?? m.SurfaceGetMaterial(i);
            if (mat != null && remap != null) m.SurfaceSetMaterial(i, remap(mat.ResourceName ?? "", mat));
        }
        return m;
    }

    static void Collect(Node n, Transform3D parent, List<(Mesh, Transform3D, Material[])> parts)
    {
        var xf = n is Node3D n3 ? parent * n3.Transform : parent;
        if (n is MeshInstance3D mi && mi.Mesh != null && mi.Visible)
        {
            var mats = new Material[mi.Mesh.GetSurfaceCount()];
            for (var i = 0; i < mats.Length; i++) mats[i] = mi.GetSurfaceOverrideMaterial(i) ?? mi.MaterialOverride ?? mi.Mesh.SurfaceGetMaterial(i);
            parts.Add((mi.Mesh, xf, mats));
        }
        foreach (var c in n.GetChildren()) Collect(c, xf, parts);
    }

    static ArrayMesh Merge(List<(Mesh mesh, Transform3D xf, Material[] mats)> parts, Func<string, Material, Material> remap)
    {
        // group surfaces by material so a model with many nodes still ends up with a few surfaces
        var groups = new Dictionary<Material, SurfaceTool>();
        var order = new List<Material>();
        var none = new StandardMaterial3D();
        foreach (var (mesh, xf, mats) in parts)
            for (var i = 0; i < mesh.GetSurfaceCount(); i++)
            {
                if (mesh is ArrayMesh am && am.SurfaceGetPrimitiveType(i) != Godot.Mesh.PrimitiveType.Triangles) continue;
                var mat = mats?[i] ?? mesh.SurfaceGetMaterial(i) ?? none;
                if (!groups.TryGetValue(mat, out var st))
                {
                    st = new SurfaceTool();
                    st.Begin(Godot.Mesh.PrimitiveType.Triangles);
                    groups[mat] = st; order.Add(mat);
                }
                st.AppendFrom(mesh, i, xf);
            }
        if (order.Count == 0) return null;
        var result = new ArrayMesh();
        foreach (var mat in order)
        {
            var st = groups[mat];
            st.Index();
            st.Commit(result);
            var name = mat.ResourceName ?? "";
            result.SurfaceSetMaterial(result.GetSurfaceCount() - 1, remap?.Invoke(name, mat) ?? mat);
        }
        return result;
    }

    static readonly Dictionary<string, (ArrayMesh body, List<(ArrayMesh mesh, Transform3D xf)> fans)> Mounts = new();

    /// <summary>
    /// Adds a model with moving parts to <paramref name="n"/>: the static body as one mesh, and every node named Fan*
    /// as its own child node "Fan" pivoting at its hub, so the world view can spin it.
    /// </summary>
    public static bool Mount(Node3D n, string path, Func<string, Material, Material> remap)
    {
        if (!Mounts.TryGetValue(path, out var m))
        {
            if (!Has(path)) { Mounts[path] = m = (null, null); }
            else
            {
                var inst = GD.Load<PackedScene>(Root + path).Instantiate<Node>();
                var body = new List<(Mesh, Transform3D, Material[])>();
                var fans = new List<(Mesh, Transform3D, Material[])>();
                void Walk(Node node, Transform3D parent, bool fan)
                {
                    var xf = node is Node3D n3 ? parent * n3.Transform : parent;
                    fan |= node.Name.ToString().StartsWith("Fan");
                    if (node is MeshInstance3D mi && mi.Mesh != null)
                    {
                        var mats = new Material[mi.Mesh.GetSurfaceCount()];
                        for (var i = 0; i < mats.Length; i++) mats[i] = mi.GetSurfaceOverrideMaterial(i) ?? mi.Mesh.SurfaceGetMaterial(i);
                        (fan ? fans : body).Add((mi.Mesh, xf, mats));
                    }
                    foreach (var c in node.GetChildren()) Walk(c, xf, fan);
                }
                Walk(inst, Transform3D.Identity, false);
                inst.Free();
                var fanMeshes = new List<(ArrayMesh, Transform3D)>();
                foreach (var f in fans)
                {
                    // the rotor mesh around its own hub; the node goes where the hub is
                    var local = Merge(new List<(Mesh, Transform3D, Material[])> { (f.Item1, Transform3D.Identity, f.Item3) }, remap);
                    if (local != null) fanMeshes.Add((local, f.Item2));
                }
                Mounts[path] = m = (One(body, remap), fanMeshes);
            }
        }
        if (m.body == null) return false;
        n.AddChild(new MeshInstance3D { Mesh = m.body });
        foreach (var (mesh, xf) in m.fans)
        {
            var pivot = new Node3D { Name = "Fan", Transform = xf };
            pivot.AddChild(new MeshInstance3D { Mesh = mesh });
            n.AddChild(pivot);
        }
        return true;
    }

    /// <summary>A node showing the model, standing on the ground at its local origin.</summary>
    public static MeshInstance3D Place(Node3D parent, string path, Vector3 pos, float scale = 1, float yawDeg = 0, Func<string, Material, Material> remap = null)
    {
        var mesh = Mesh(path, remap);
        if (mesh == null) return null;
        var mi = new MeshInstance3D { Mesh = mesh, Position = pos, Scale = Vector3.One * scale, RotationDegrees = new Vector3(0, yawDeg, 0) };
        parent.AddChild(mi);
        return mi;
    }

    /// <summary>Places a model at a fixed scale with its footprint centred on <paramref name="pos"/> and its base on pos.Y.</summary>
    public static MeshInstance3D Centered(Node3D parent, string path, Vector3 pos, float scale, float yawDeg = 0, Func<string, Material, Material> remap = null)
    {
        var mesh = Mesh(path, remap);
        if (mesh == null) return null;
        var box = mesh.GetAabb();
        var c = box.GetCenter();
        var mi = new MeshInstance3D { Mesh = mesh, Scale = Vector3.One * scale, RotationDegrees = new Vector3(0, yawDeg, 0) };
        mi.Position = pos - mi.Basis * new Vector3(c.X, box.Position.Y, c.Z);
        parent.AddChild(mi);
        return mi;
    }

    /// <summary>Height of the top of a model at the given scale.</summary>
    public static float Top(string path, float scale) => Mesh(path) is { } m ? m.GetAabb().End.Y * scale : 0;

    /// <summary>One MultiMesh drawing many copies of a model; per-instance colours tint the foliage shader.</summary>
    /// <summary>
    /// Writes all instance transforms (and colours, custom data) of a MultiMesh in one engine call. Setting them one by one
    /// costs an engine call per instance, which adds up to many milliseconds for big halls. The buffer layout per
    /// instance is the transform as three rows of four floats, then the colour, then the custom data.
    /// </summary>
    public static void Fill(MultiMesh mm, IReadOnlyList<Transform3D> xf, IReadOnlyList<Color> colors = null, IReadOnlyList<Color> custom = null)
    {
        var stride = 12 + (colors != null ? 4 : 0) + (custom != null ? 4 : 0);
        var buf = new float[xf.Count * stride];
        var k = 0;
        for (var i = 0; i < xf.Count; i++)
        {
            var t = xf[i];
            buf[k++] = t.Basis.X.X; buf[k++] = t.Basis.Y.X; buf[k++] = t.Basis.Z.X; buf[k++] = t.Origin.X;
            buf[k++] = t.Basis.X.Y; buf[k++] = t.Basis.Y.Y; buf[k++] = t.Basis.Z.Y; buf[k++] = t.Origin.Y;
            buf[k++] = t.Basis.X.Z; buf[k++] = t.Basis.Y.Z; buf[k++] = t.Basis.Z.Z; buf[k++] = t.Origin.Z;
            if (colors != null) { var c = colors[i]; buf[k++] = c.R; buf[k++] = c.G; buf[k++] = c.B; buf[k++] = c.A; }
            if (custom != null) { var c = custom[i]; buf[k++] = c.R; buf[k++] = c.G; buf[k++] = c.B; buf[k++] = c.A; }
        }
        mm.Buffer = buf;
    }

    static readonly Dictionary<ulong, ArrayMesh> Proxies = new();
    static readonly Dictionary<ulong, bool> ProxyShaderOk = new(), ProxyStill = new();

    /// <summary>
    /// A single-surface copy of <paramref name="mesh"/> for drawing its sun shadow (positions and normals only), or null
    /// when the mesh has one surface already or a surface whose material bends vertices or cuts holes (wind, alpha).
    /// The shadow pass draws every surface of every caster once per cascade, so a 12-material model cost 48 draw calls
    /// per chunk; its proxy costs 4.
    /// </summary>
    public static ArrayMesh ShadowProxy(Mesh mesh, bool allowWind = false)
    {
        if (mesh is not ArrayMesh am || am.GetSurfaceCount() < 2) return null;
        var id = am.GetInstanceId() * 2 + (allowWind ? 1ul : 0ul);
        if (Proxies.TryGetValue(id, out var cached)) return cached;
        ArrayMesh result = null;
        var n = am.GetSurfaceCount();
        var ok = true;
        for (var i = 0; i < n && ok; i++) ok = am.SurfaceGetPrimitiveType(i) == Godot.Mesh.PrimitiveType.Triangles && SolidCaster(am.SurfaceGetMaterial(i), allowWind);
        if (ok)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var idx = new List<int>();
            var starts = new List<(int b, int[] full, Godot.Collections.Dictionary lods)>();
            for (var i = 0; i < n; i++)
            {
                var a = am.SurfaceGetArrays(i);
                var v = a[(int)Godot.Mesh.ArrayType.Vertex].AsVector3Array();
                var nn = a[(int)Godot.Mesh.ArrayType.Normal].VariantType == Variant.Type.Nil ? null : a[(int)Godot.Mesh.ArrayType.Normal].AsVector3Array();
                var ix = a[(int)Godot.Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? null : a[(int)Godot.Mesh.ArrayType.Index].AsInt32Array();
                var b = verts.Count;
                verts.AddRange(v);
                for (var k = 0; k < v.Length; k++) norms.Add(nn != null && k < nn.Length ? nn[k] : Vector3.Up);
                if (ix == null) { ix = new int[v.Length]; for (var k = 0; k < ix.Length; k++) ix[k] = k; }
                foreach (var k in ix) idx.Add(b + k);
                starts.Add((b, ix, Lods(am, i)));
            }
            // the shadow gets lighter with the distance too: at every step each surface takes its lightest version that is fine enough
            var lods = new Godot.Collections.Dictionary();
            var steps = new SortedSet<float>();
            foreach (var st in starts) foreach (var k in st.lods.Keys) steps.Add(k.AsSingle());
            foreach (var step in steps)
            {
                var light = new List<int>();
                foreach (var (b, full, own) in starts)
                {
                    var best = full;
                    var at = -1f;
                    foreach (var (k, ids) in own) if (k.AsSingle() <= step && k.AsSingle() > at) { at = k.AsSingle(); best = ids.AsInt32Array(); }
                    foreach (var k in best) light.Add(b + k);
                }
                lods[step] = light.ToArray();
            }
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Godot.Mesh.ArrayType.Max);
            arrays[(int)Godot.Mesh.ArrayType.Vertex] = verts.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.Normal] = norms.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.Index] = idx.ToArray();
            result = new ArrayMesh();
            result.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays, null, lods);
            result.SurfaceSetMaterial(0, ProxyMat);
            result.CustomAabb = am.GetAabb();
            result.ResourceName = (am.ResourceName ?? "") + "#shadow";
        }
        Proxies[id] = result;
        return result;
    }

    static readonly StandardMaterial3D ProxyMat = new();
    /// <summary>Off (DCA_NO_PROXY set): every model casts its own shadow, for comparing timings.</summary>
    public static bool ProxiesOn = string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("DCA_NO_PROXY"));

    /// <summary>A surface that casts the same shadow drawn with a plain material: opaque, no alpha cut-out, no vertex shader.</summary>
    static bool SolidCaster(Material m, bool allowWind)
    {
        switch (m)
        {
            case null: return true;
            case BaseMaterial3D b:
                return b.Transparency == BaseMaterial3D.TransparencyEnum.Disabled && !b.Grow && b.BillboardMode == BaseMaterial3D.BillboardModeEnum.Disabled
                       && !b.HeightmapEnabled && b.NextPass == null && !b.UsePointSize;
            case ShaderMaterial sm when sm.Shader != null:
                var id = sm.Shader.GetInstanceId();
                if (!ProxyShaderOk.TryGetValue(id, out var ok))
                {
                    var code = sm.Shader.Code;
                    ok = ProxyShaderOk[id] = !code.Contains("ALPHA") && !code.Contains("discard") && !code.Contains("POSITION") && !code.Contains("cull_disabled");
                    // bit 2: the shader leaves the vertices where they are (no wind)
                    ProxyStill[id] = !System.Text.RegularExpressions.Regex.IsMatch(code, @"\bVERTEX(\.[xyzw]+)?\s*[-+*/]?=(?!=)");
                }
                return ok && (allowWind || ProxyStill[id]);
            default: return false;
        }
    }

    /// <summary>Gives <paramref name="mi"/> a shadows-only twin with the single-surface proxy of its mesh (see <see cref="ShadowProxy"/>)
    /// and stops it casting itself. Visibility ranges are copied, so call it after setting them (or <see cref="ProxyRange"/>).
    /// <paramref name="allowWind"/>: the shadow may stand still while the model sways (far trees).</summary>
    public static MultiMeshInstance3D ProxyShadow(MultiMeshInstance3D mi, bool allowWind = false)
    {
        if (!ProxiesOn || mi?.Multimesh == null || mi.CastShadow != GeometryInstance3D.ShadowCastingSetting.On || mi.MaterialOverride != null) return null;
        var proxy = ShadowProxy(mi.Multimesh.Mesh, allowWind);
        if (proxy == null) return null;
        var src = mi.Multimesh;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = proxy, InstanceCount = src.InstanceCount };
        var buf = src.Buffer;
        var stride = 12 + (src.UseColors ? 4 : 0) + (src.UseCustomData ? 4 : 0);
        if (stride == 12) mm.Buffer = buf;
        else
        {
            var b = new float[src.InstanceCount * 12];
            for (var i = 0; i < src.InstanceCount; i++) Array.Copy(buf, i * stride, b, i * 12, 12);
            mm.Buffer = b;
        }
        var twin = new MultiMeshInstance3D
        {
            Name = "ShadowProxy", Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly,
            VisibilityRangeBegin = mi.VisibilityRangeBegin, VisibilityRangeEnd = mi.VisibilityRangeEnd,
            VisibilityRangeBeginMargin = mi.VisibilityRangeBeginMargin, VisibilityRangeEndMargin = mi.VisibilityRangeEndMargin,
            VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled,
        };
        mi.AddChild(twin);
        mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return twin;
    }

    /// <summary>Copies the visibility range of <paramref name="mi"/> onto its shadow proxy, if it has one.</summary>
    public static void ProxyRange(MultiMeshInstance3D mi)
    {
        if (mi?.GetNodeOrNull<MultiMeshInstance3D>("ShadowProxy") is not { } p) return;
        p.VisibilityRangeBegin = mi.VisibilityRangeBegin; p.VisibilityRangeEnd = mi.VisibilityRangeEnd;
        p.VisibilityRangeBeginMargin = mi.VisibilityRangeBeginMargin; p.VisibilityRangeEndMargin = mi.VisibilityRangeEndMargin;
    }

    public static MultiMeshInstance3D Many(Node3D parent, Mesh mesh, IReadOnlyList<Transform3D> xf, IReadOnlyList<Color> colors = null, bool shadow = true, float visibleTo = 0)
    {
        if (mesh == null || xf.Count == 0) return null;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = colors != null, Mesh = mesh, InstanceCount = xf.Count };
        Fill(mm, xf, colors);
        var mi = new MultiMeshInstance3D { Multimesh = mm, CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
        if (visibleTo > 0) { mi.VisibilityRangeEnd = visibleTo; mi.VisibilityRangeEndMargin = visibleTo * 0.1f; mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self; }
        parent.AddChild(mi);
        if (shadow) ProxyShadow(mi);
        return mi;
    }
}

/// <summary>
/// Materials for plants: leaves, needles, grass and bark sway in the wind in the vertex shader (more the higher a
/// vertex sits), so whole forests move without any per-frame C# work. Per-instance colours from a MultiMesh vary the
/// shade of each tree. The seasons recolour <see cref="Leaf"/>, <see cref="Leaf2"/>, <see cref="Needle"/> and <see cref="Grass"/>.
/// </summary>
public static class Foliage
{
    const string Code = @"
shader_type spatial;
render_mode cull_disabled;
uniform vec4 albedo : source_color = vec4(0.37, 0.6, 0.27, 1.0);
uniform float sway = 0.05;
uniform float flutter = 0.012;
uniform float wind = 1.0;
uniform float roughness = 0.88;
uniform float translucency = 0.25;
uniform float deciduous = 0.0;
global uniform float wx_bare;
varying float v_shade;
varying vec3 v_wp;
void vertex() {
    vec3 pos = MODEL_MATRIX[3].xyz;
    float h = max(VERTEX.y, 0.0);
    float t = TIME * 1.3 + pos.x * 0.21 + pos.z * 0.17;
    float gust = 0.65 + 0.35 * sin(TIME * 0.37 + pos.x * 0.013 + pos.z * 0.011);
    vec2 bend = vec2(sin(t), 0.6 * cos(t * 0.83 + 1.7)) * sway * wind * gust * h * h;
    VERTEX.xz += bend;
    VERTEX += NORMAL * sin(TIME * 7.0 + VERTEX.y * 9.0 + pos.x * 3.1) * flutter * wind * h;
    v_shade = fract(sin(dot(pos.xz, vec2(12.9898, 78.233))) * 43758.5453);
    v_wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}
void fragment() {
    vec3 c = albedo.rgb * COLOR.rgb * mix(0.86, 1.12, v_shade);
    // winter: deciduous crowns thin out to a haze of grey-brown twigs
    float bare = deciduous * wx_bare;
    if (bare > 0.0) {
        vec3 cell = floor(v_wp * 7.0);
        if (fract(sin(dot(cell, vec3(12.9898, 78.233, 37.719))) * 43758.5453) < bare * 0.78) discard;
        c = mix(c, vec3(0.3, 0.26, 0.23) * mix(0.85, 1.1, v_shade), bare);
    }
    // a little light from below the crown so leaves do not go black in shadow
    ALBEDO = c;
    ROUGHNESS = roughness;
    SPECULAR = 0.25;
    BACKLIGHT = c * translucency;
}";
    static Shader _shader;
    static Shader Shader => _shader ??= new Shader { Code = Code };
    static readonly List<ShaderMaterial> All = new();

    static ShaderMaterial Make(Color c, float sway, float flutter, float rough = 0.88f)
    {
        var m = new ShaderMaterial { Shader = Shader };
        m.SetShaderParameter("albedo", c);
        m.SetShaderParameter("sway", sway);
        m.SetShaderParameter("flutter", flutter);
        m.SetShaderParameter("roughness", rough);
        All.Add(m);
        return m;
    }

    public static readonly Color LeafSummer = new("#5c9a3c"), Leaf2Summer = new("#7cb34a"), NeedleSummer = new("#3f7a45"), GrassSummer = new("#6aa443");
    public static readonly ShaderMaterial Leaf = Deciduous(Make(LeafSummer, 0.006f, 0.01f));
    public static readonly ShaderMaterial Leaf2 = Deciduous(Make(Leaf2Summer, 0.006f, 0.01f));

    /// <summary>Leaves that fall in winter (global wx_bare from the sky); needles and bushes stay.</summary>
    static ShaderMaterial Deciduous(ShaderMaterial m) { m.SetShaderParameter("deciduous", 1f); return m; }
    public static readonly ShaderMaterial Needle = Make(NeedleSummer, 0.004f, 0.004f);
    public static readonly ShaderMaterial Bark = Make(new Color("#7b5a3f"), 0.003f, 0f, 0.95f);
    public static readonly ShaderMaterial BirchBark = Make(new Color("#e9e4da"), 0.003f, 0f, 0.9f);
    public static readonly ShaderMaterial Grass = Make(GrassSummer, 0.35f, 0.01f);
    public static readonly ShaderMaterial Bush = Make(new Color("#4f8a37"), 0.02f, 0.01f);
    public static readonly ShaderMaterial FlowerRed = Make(new Color("#e2493b"), 0.3f, 0.01f);
    public static readonly ShaderMaterial FlowerYellow = Make(new Color("#f2c53d"), 0.3f, 0.01f);
    public static readonly ShaderMaterial FlowerPurple = Make(new Color("#9a6ad6"), 0.3f, 0.01f);
    public static readonly ShaderMaterial FlowerWhite = Make(new Color("#f4f1e8"), 0.3f, 0.01f);

    // ---------------- HD leaf cards ----------------
    // Quads with a spray of leaves from the leaf atlas (tools/textures/foliage_atlas.py), cut out with alpha scissor. The
    // models bend the card normals away from the crown centre, so the light falls on the crown as one soft volume; back
    // faces keep that normal (no flip), so a card seen from behind is lit the same as from the front.
    const string CardCode = @"
shader_type spatial;
render_mode cull_disabled;
uniform vec4 albedo : source_color = vec4(0.37, 0.6, 0.27, 1.0);
uniform sampler2D leaves : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform float sway = 0.05;
uniform float flutter = 0.012;
uniform float wind = 1.0;
uniform float roughness = 0.82;
uniform float translucency = 0.45;
uniform float cutoff = 0.42;
uniform float deciduous = 0.0;
global uniform float wx_bare;
varying float v_shade;
varying vec3 v_local;
void vertex() {
    vec3 pos = MODEL_MATRIX[3].xyz;
    float h = max(VERTEX.y, 0.0);
    float t = TIME * 1.3 + pos.x * 0.21 + pos.z * 0.17;
    float gust = 0.65 + 0.35 * sin(TIME * 0.37 + pos.x * 0.013 + pos.z * 0.011);
    vec2 bend = vec2(sin(t), 0.6 * cos(t * 0.83 + 1.7)) * sway * wind * gust * h * h;
    VERTEX.xz += bend;
    // each card trembles on its own: phase from its position in the crown
    float ph = dot(VERTEX, vec3(3.1, 1.7, 2.3));
    VERTEX += vec3(sin(TIME * 4.3 + ph), sin(TIME * 5.1 + ph * 1.3) * 0.6, cos(TIME * 3.7 + ph)) * flutter * wind * gust * (0.4 + h * 0.08);
    v_local = VERTEX;
    v_shade = fract(sin(dot(pos.xz, vec2(12.9898, 78.233))) * 43758.5453);
}
void fragment() {
    vec4 tex = texture(leaves, UV);
    if (!FRONT_FACING) NORMAL = -NORMAL;
    vec3 c = albedo.rgb * COLOR.rgb * tex.rgb * 1.22 * mix(0.88, 1.1, v_shade);
    // winter: most sprays drop off, what is left thins to twigs (only the leaf cores pass the higher cut-off)
    float bare = deciduous * wx_bare;
    float cut = cutoff;
    if (bare > 0.0) {
        vec3 cl = floor(v_local * 2.2);
        if (fract(sin(dot(cl, vec3(12.9898, 78.233, 37.719))) * 43758.5453) < bare * 0.7) discard;
        cut = mix(cutoff, 0.86, bare);
        c = mix(c, vec3(0.28, 0.24, 0.21) * mix(0.85, 1.1, v_shade), bare);
    }
    ALBEDO = c;
    ALPHA = tex.a;
    ALPHA_SCISSOR_THRESHOLD = cut;
    ALPHA_ANTIALIASING_EDGE = 0.3;
    ROUGHNESS = roughness;
    SPECULAR = 0.3;
    BACKLIGHT = c * translucency;
}";
    static Shader _cardShader;
    static Texture2D _atlas;
    static readonly Dictionary<ShaderMaterial, ShaderMaterial> Cards = new();

    /// <summary>The leaf-card twin of a foliage material; it follows the season colour of <paramref name="of"/>.</summary>
    static ShaderMaterial Card(ShaderMaterial of)
    {
        if (Cards.TryGetValue(of, out var m)) return m;
        _cardShader ??= new Shader { Code = CardCode };
        _atlas ??= ResourceLoader.Exists("res://assets/textures/foliage/leaf_atlas.png") ? GD.Load<Texture2D>("res://assets/textures/foliage/leaf_atlas.png") : null;
        m = new ShaderMaterial { Shader = _cardShader };
        m.SetShaderParameter("albedo", of.GetShaderParameter("albedo"));
        m.SetShaderParameter("leaves", _atlas);
        m.SetShaderParameter("sway", of.GetShaderParameter("sway"));
        m.SetShaderParameter("flutter", of == Bush ? 0.02f : 0.035f);
        m.SetShaderParameter("deciduous", of.GetShaderParameter("deciduous"));
        return Cards[of] = m;
    }

    public static void SetColor(ShaderMaterial m, Color c)
    {
        m.SetShaderParameter("albedo", c);
        if (Cards.TryGetValue(m, out var card)) card.SetShaderParameter("albedo", c);
    }

    /// <summary>Wind strength for all plants (the weather sets it: calm 0.6, storm 2.2).</summary>
    public static void SetWind(float w)
    {
        foreach (var m in All) m.SetShaderParameter("wind", w);
        foreach (var m in Cards.Values) m.SetShaderParameter("wind", w);
    }

    /// <summary>Materials of the game's own plant models (tools/models/blender/plants.py) by name.</summary>
    public static Material ByName(string name, Material m) => name switch
    {
        "leaves" => Leaf, "leaves2" => Leaf2, "needles" => Needle, "bark" => Bark, "bark_birch" => BirchBark,
        "bush" => Bush, "grass" => Grass, "petal_red" => FlowerRed, "petal_yellow" => FlowerYellow,
        "petal_purple" => FlowerPurple, "petal_white" => FlowerWhite,
        "cards_leaves" => Card(Leaf), "cards_leaves2" => Card(Leaf2), "cards_needles" => Card(Needle), "cards_bush" => Card(Bush), _ => m,
    };
}
