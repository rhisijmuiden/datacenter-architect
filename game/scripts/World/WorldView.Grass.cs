using System;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// HD grass: a field of real grass blades around the point the camera looks at (or the walker's feet). One MultiMesh of
/// blade clumps on a regular grid follows the camera in whole grid steps; the shader gives every clump its own jitter,
/// turn, height and shade from its world position, so the field does not swim when it moves. A mask texture (one texel per
/// metre) says where grass grows: paving, roads, buildings and placed equipment stay clear. Blades thin out towards the
/// edge of the field, so it blends into the photo-textured ground. Wind waves roll across it. Its size and density follow
/// Options › Graphics › Detail; the "grass" switch turns it off with the tufts.
/// </summary>
public partial class WorldView
{
    const string GrassCode = @"
shader_type spatial;
render_mode cull_disabled;
uniform vec4 albedo : source_color = vec4(0.42, 0.64, 0.27, 1.0);
uniform vec4 dry : source_color = vec4(0.66, 0.66, 0.36, 1.0);
uniform sampler2D mask : filter_linear, repeat_disable;
uniform vec4 mask_rect = vec4(0.0, 0.0, 1.0, 1.0); // x, z, width, depth in metres
uniform vec3 centre = vec3(0.0);
uniform float radius = 30.0;
uniform float spacing = 0.5;
uniform float wind = 1.0;
uniform float snow = 0.0;
uniform float zoom = 1.0; // 1 near, 0 when the camera is too far away to see blades
varying float v_h;
varying float v_shade;
varying float v_dry;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
void vertex() {
    vec3 origin = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
    vec2 cell = floor(origin.xz / spacing + 0.5);
    float h1 = hash(cell), h2 = hash(cell + 17.3), h3 = hash(cell + 41.9);
    vec2 jitter = (vec2(h1, h2) - 0.5) * spacing * 0.9;
    vec2 world = origin.xz + jitter;
    vec2 muv = (world - mask_rect.xy) / mask_rect.zw;
    float grow = (muv.x < 0.0 || muv.y < 0.0 || muv.x > 1.0 || muv.y > 1.0) ? 1.0 : texture(mask, muv).r;
    float d = length(world - centre.xz) / radius;
    // thin out towards the rim, and where the mask fades out (edges of paths and paving)
    float keep = step(h3 * 0.85 + 0.15 * h1, (1.0 - smoothstep(0.55, 1.0, d)) * smoothstep(0.25, 0.75, grow));
    float a = h1 * 6.2831;
    float s = (0.7 + 0.6 * h2) * keep * (1.0 - snow * 0.7) * zoom;
    vec3 v = VERTEX * vec3(1.0, s, 1.0) * mix(1.0, 0.85, h3);
    v.xz = mat2(vec2(cos(a), sin(a)), vec2(-sin(a), cos(a))) * v.xz;
    v.xz *= keep;
    v_h = UV.y;
    // wind: slow waves rolling across the field plus a quick shiver
    float wave = sin(TIME * 1.7 + world.x * 0.23 + world.y * 0.11) + 0.5 * sin(TIME * 2.9 + world.x * 0.07 - world.y * 0.31);
    float shiver = sin(TIME * 7.0 + h2 * 20.0) * 0.15;
    vec2 bend = vec2(0.8, 0.45) * (wave * 0.55 + 0.35 + shiver) * wind * 0.14;
    v.xz += bend * v_h * v_h * (0.4 + s);
    v.y -= length(bend) * v_h * v_h * 0.25 * s;
    v.xz += jitter;
    VERTEX = v;
    v_shade = h2;
    v_dry = smoothstep(0.62, 0.95, h3 * 0.7 + 0.3 * hash(floor(world / 6.0)));
}
void fragment() {
    vec3 base = mix(albedo.rgb, dry.rgb, v_dry * 0.35);
    vec3 c = base * mix(0.72, 1.1, v_h) * mix(0.92, 1.06, v_shade);
    c = mix(c, vec3(0.93, 0.95, 0.98), snow * 0.8);
    ALBEDO = c;
    ROUGHNESS = 0.85;
    SPECULAR = 0.25;
    BACKLIGHT = c * 0.35;
    AO = mix(0.6, 1.0, v_h);
    AO_LIGHT_AFFECT = 0.4;
}";

    /// <summary>Field radius in metres and clump spacing per detail level (0 = off, tufts only).</summary>
    static readonly (float radius, float spacing)[] GrassLevels = { (0, 1), (34, 0.42f), (56, 0.36f) };
    MultiMeshInstance3D _grassField;
    ShaderMaterial _grassFieldMat;
    ImageTexture _grassMask;
    int _grassLevel = -1, _grassMaskRev = -1, _grassMaskObj = -1;

    static ArrayMesh GrassClump()
    {
        // 9 tapered blades of 3 segments each; UV.y runs from the root (0) to the tip (1)
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var rng = new Random(99);
        for (var b = 0; b < 9; b++)
        {
            var a = (float)(rng.NextDouble() * Math.Tau);
            var r = (float)rng.NextDouble() * 0.14f;
            var root = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
            var lean = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (0.05f + (float)rng.NextDouble() * 0.12f);
            var h = 0.11f + (float)rng.NextDouble() * 0.14f;
            var w = 0.016f + (float)rng.NextDouble() * 0.01f;
            var face = a + 1.2f + (float)rng.NextDouble();
            var side = new Vector3(-Mathf.Sin(face), 0, Mathf.Cos(face)) * w;
            var n = new Vector3(Mathf.Cos(face), 0.6f, Mathf.Sin(face)).Normalized();
            Vector3 P(float t) => root + lean * t * t + new Vector3(0, h * t, 0);
            float[] ts = { 0, 0.4f, 0.75f, 1 };
            for (var i = 0; i < 3; i++)
            {
                float t0 = ts[i], t1 = ts[i + 1];
                var w0 = 1 - t0 * 0.85f; var w1 = 1 - t1 * 0.85f;
                var a0 = P(t0) - side * w0; var b0 = P(t0) + side * w0;
                var a1 = P(t1) - side * w1; var b1 = P(t1) + side * w1;
                void V(Vector3 p, float t) { st.SetNormal(n); st.SetUV(new Vector2(0, t)); st.AddVertex(p); }
                if (i == 2) { V(a0, t0); V(b0, t0); V(P(1), 1); continue; }
                V(a0, t0); V(b0, t0); V(b1, t1);
                V(a0, t0); V(b1, t1); V(a1, t1);
            }
        }
        return st.Commit();
    }

    /// <summary>Builds or rebuilds the blade field for a detail level.</summary>
    void GrassFieldLevel(int level)
    {
        level = Math.Clamp(level, 0, GrassLevels.Length - 1);
        if (level == _grassLevel && (level == 0 || IsInstanceValid(_grassField))) return;
        _grassLevel = level;
        if (IsInstanceValid(_grassField)) _grassField.QueueFree();
        _grassField = null;
        var (radius, spacing) = GrassLevels[level];
        if (radius <= 0) return;
        _grassFieldMat ??= new ShaderMaterial { Shader = new Shader { Code = GrassCode } };
        _grassFieldMat.SetShaderParameter("radius", radius);
        _grassFieldMat.SetShaderParameter("spacing", spacing);
        var n = (int)(radius * 2 / spacing);
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = GrassClump(), InstanceCount = 0 };
        var xf = new System.Collections.Generic.List<Vector3>();
        for (var z = 0; z < n; z++)
            for (var x = 0; x < n; x++)
            {
                var p = new Vector3((x - n / 2) * spacing, 0, (z - n / 2) * spacing);
                if (p.X * p.X + p.Z * p.Z <= radius * radius) xf.Add(p);
            }
        mm.InstanceCount = xf.Count;
        for (var i = 0; i < xf.Count; i++) mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, xf[i]));
        mm.CustomAabb = new Aabb(new Vector3(-radius - 1, -0.5f, -radius - 1), new Vector3(radius * 2 + 2, 2, radius * 2 + 2));
        _grassField = new MultiMeshInstance3D
        {
            Name = "GrassField", Multimesh = mm, MaterialOverride = _grassFieldMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 2,
        };
        AddChild(_grassField);
        _grassMaskRev = -1;
    }

    /// <summary>Where grass grows: open grass on the plot, and the land around it except the roads and the farmland.</summary>
    bool[] _grassBlocked;

    void GrassMask()
    {
        if (_state == null || _grassFieldMat == null) return;
        if (_grassMaskRev == _state.LayoutRevision && _grassMaskObj == _state.Revision) return;
        var layout = _grassMaskRev != _state.LayoutRevision;
        _grassMaskRev = _state.LayoutRevision; _grassMaskObj = _state.Revision;
        var s = _state.PlotSize;
        const int m = 96;
        var w = s + 2 * m;
        var blocked = new bool[s * s];
        foreach (var b in _state.Buildings)
            for (var z = Math.Max(0, b.Z); z < Math.Min(s, b.Z + b.D); z++)
                for (var x = Math.Max(0, b.X); x < Math.Min(s, b.X + b.W); x++)
                    blocked[z * s + x] = true;
        foreach (var o in _state.Objects)
            if (o.Floor == 0)
            {
                // single-cell devices (thousands of racks) without the cell enumerator
                var (fw, fd) = GameState.Footprint(o);
                if (fw == 1 && fd == 1) { if (_state.InPlot(o.X, o.Z)) blocked[o.Z * s + o.X] = true; continue; }
                foreach (var (x, z) in GameState.Cells(o))
                    if (_state.InPlot(x, z)) blocked[z * s + x] = true;
            }
        // most state changes (a rack placed, a deal signed) leave the open grass as it was: keep the texture
        if (!layout && _grassBlocked != null && _grassBlocked.AsSpan().SequenceEqual(blocked)) return;
        _grassBlocked = blocked;
        // filled as plain bytes (one SetPixel call per texel was hundreds of thousands of engine calls on a big plot)
        var data = new byte[w * w];
        for (var iz = 0; iz < w; iz++)
            for (var ix = 0; ix < w; ix++)
            {
                int x = ix - m, z = iz - m;
                bool g;
                if (x >= 0 && z >= 0 && x < s && z < s)
                    g = !blocked[z * s + x] && _state.SurfaceAt(x, z) == Surface.Grass && !_state.InStation(x, z);
                else
                    g = !(z >= s && z < s + 9) && !(x >= -13 && x < -5 && z < s + 9) && z < s + 44;
                if (g) data[iz * w + ix] = 255;
            }
        var img = Image.CreateFromData(w, w, false, Image.Format.L8, data);
        if (_grassMask == null || _grassMask.GetWidth() != w) _grassMask = ImageTexture.CreateFromImage(img);
        else _grassMask.Update(img);
        _grassFieldMat.SetShaderParameter("mask", _grassMask);
        // texel centres: texel ix covers x = ix - m .. ix - m + 1
        _grassFieldMat.SetShaderParameter("mask_rect", new Vector4(-m, -m, w, w));
    }

    /// <summary>Per frame: the field follows the camera in whole grid steps and hides when it would not be seen.</summary>
    void UpdateGrassField(float cloudWind, float snow, Color grassColour)
    {
        if (_grassField == null || !IsInstanceValid(_grassField)) return;
        var (radius, spacing) = GrassLevels[_grassLevel];
        // blades shrink away as the camera pulls back, so zooming out never pops
        var zoom = 1 - Mathf.SmoothStep(radius * 0.75f, radius * 1.5f, WeatherRadius);
        var on = GrassOn && !Underground && !Indoor && zoom > 0.01f;
        _grassField.Visible = on;
        if (!on) return;
        GrassMask();
        var c = WeatherCenter;
        // the far side of the view matters less: shift the field a little towards the camera
        var snap = spacing * 4;
        var p = new Vector3(Mathf.Round(c.X / snap) * snap, 0.005f, Mathf.Round(c.Z / snap) * snap);
        _grassField.Position = p;
        _grassFieldMat.SetShaderParameter("centre", new Vector3(c.X, 0, c.Z));
        _grassFieldMat.SetShaderParameter("wind", cloudWind);
        _grassFieldMat.SetShaderParameter("snow", snow);
        _grassFieldMat.SetShaderParameter("zoom", zoom);
        _grassFieldMat.SetShaderParameter("albedo", grassColour);
    }
}
