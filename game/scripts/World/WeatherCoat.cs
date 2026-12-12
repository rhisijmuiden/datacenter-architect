using System.Collections.Generic;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Night and weather in HD: what rain, snow and frost do to the surfaces. The sky (<see cref="WorldView"/> UpdateSky)
/// writes a few global shader values once a frame (wx_wet, wx_rain, wx_snow, wx_frost, wx_night, wx_bare) and a small
/// top-down map of the roofs (wx_cover: roof height per metre), so every shader can tell outdoors from indoors without
/// per-material updates. Paving, roof and own-model materials are drawn by a folded shader (<see cref="Fold"/>) that
/// paints their base look and the weather in one pass: a damp sheen, puddles with rain rings, snow on what faces up, and
/// hoar frost on cold clear mornings. Materials it cannot copy get the same coat as an overlay pass while it is wet. Also the red
/// obstacle lights on tall things and the splash rings of rain drops on the ground.
/// </summary>
public static class WeatherCoat
{
    const string Common = @"
global uniform float wx_wet;
global uniform float wx_rain;
global uniform float wx_snow;
global uniform float wx_frost;
global uniform float wx_night;
global uniform sampler2D wx_cover : filter_nearest, repeat_disable;
global uniform vec4 wx_cover_rect;
float h21(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float vn(vec2 p) {
    vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(h21(i), h21(i + vec2(1, 0)), f.x), mix(h21(i + vec2(0, 1)), h21(i + vec2(1, 1)), f.x), f.y);
}
float fbm3(vec2 p) { return vn(p) * 0.55 + vn(p * 2.07 + 5.3) * 0.3 + vn(p * 4.3 + 9.1) * 0.15; }
// 1 under the open sky, 0 below a roof (inside a building)
float open_sky(vec3 p) {
    vec2 uv = (p.xz - wx_cover_rect.xy) / wx_cover_rect.zw;
    if (uv.x < 0.0 || uv.y < 0.0 || uv.x > 1.0 || uv.y > 1.0) return 1.0;
    float roof = texture(wx_cover, uv).r * 64.0;
    return roof < 0.05 || p.y > roof - 0.25 ? 1.0 : 0.0;
}
";

    /// <summary>The paving coat: damp darkening, puddles, snow drifts with ploughed lanes (<c>plough</c> = 1 on asphalt), frost.
    /// Returns the coat colour with its cover in alpha; roughness, specular and glitter come out through the parameters.</summary>
    const string GroundCoat = @"
vec4 coat_ground(vec3 wp, vec3 wn, float plough, out float rough, out float spec, out vec3 glint) {
    vec2 q = wp.xz;
    float up = smoothstep(0.4, 0.8, wn.y);
    // puddles gather in the dips: low-frequency noise, the pools grow while it keeps raining
    float pn = fbm3(q * 0.42 + 3.7) * 0.75 + vn(q * 2.3) * 0.25;
    float lvl = 0.72 - 0.1 * wx_wet;
    float puddle = smoothstep(lvl, lvl + 0.035, pn) * smoothstep(0.25, 0.75, wx_wet) * up;
    // a wet film everywhere, a touch drier on the crowns of the paving
    float damp = wx_wet * (0.75 + 0.25 * vn(q * 0.7));
    // snow: drifts first, then a full cover
    float sn = fbm3(q * 0.33 + 17.0);
    float snow = smoothstep(0.0, 0.25, wx_snow * 1.15 - (1.0 - sn) * 0.55) * up;
    // roads are driven and gritted: grey slush in patches instead of a full white cover
    snow *= 1.0 - plough * 0.5 * (0.55 + 0.45 * vn(q * 0.5));
    float frost = wx_frost * (0.45 + 0.55 * vn(q * 3.1)) * up;
    float white = max(snow, frost * 0.55);
    // wet: near-black glossy layer (darkens and reflects); puddle: a mirror
    float wetA = max(damp * 0.32, puddle * 0.7) * (1.0 - white);
    float a = max(wetA, white);
    float sw = white / max(a, 0.001);
    vec3 snowCol = mix(vec3(0.86, 0.9, 0.95), vec3(0.95, 0.97, 1.0), sn);
    vec3 frostCol = vec3(0.82, 0.88, 0.94);
    // puddles pick up the grey sky a little
    vec3 wetCol = mix(vec3(0.015, 0.017, 0.02), vec3(0.2, 0.23, 0.27) * (1.0 - wx_night), puddle * 0.6);
    rough = mix(mix(0.3, 0.03, puddle), mix(0.55, 0.85, snow), sw);
    spec = mix(0.6, 0.35, sw);
    // frost glitters a little
    glint = frost > 0.05 ? vec3(0.6, 0.7, 0.8) * step(0.985, h21(floor(q * 40.0))) * frost * 0.4 : vec3(0.0);
    return vec4(mix(wetCol, mix(frostCol, snowCol, step(frost * 0.55, snow)), sw), a);
}
";

    /// <summary>The coat on own-model paint, steel and concrete and on roofs: wet sheen on everything, snow and frost on what faces up.</summary>
    const string ObjectCoat = @"
vec4 coat_object(vec3 wp, vec3 wn, out float rough, out float spec) {
    float up = smoothstep(0.55, 0.85, wn.y);
    float n = fbm3(wp.xz * 1.9 + wp.y);
    float snow = up * smoothstep(0.0, 0.3, wx_snow * 1.2 - (1.0 - n) * 0.5);
    float frost = wx_frost * smoothstep(-0.2, 0.7, wn.y) * (0.4 + 0.6 * n);
    float white = max(snow, frost * 0.5);
    // rain runs off the sides: darker and glossier on top, a sheen on the walls
    float wetA = wx_wet * mix(0.16, 0.3, up) * (1.0 - white);
    float a = max(wetA, white);
    float sw = white / max(a, 0.001);
    rough = mix(0.18, 0.8, sw);
    spec = mix(0.6, 0.35, sw);
    return vec4(mix(vec3(0.02), vec3(0.9, 0.93, 0.97), sw), a);
}
";

    /// <summary>Overlay pass for paving the folded shader cannot stand in for (see <see cref="Fold"/>).</summary>
    const string GroundCode = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back;
" + Common + GroundCoat + @"
uniform float plough = 0.0;
varying vec3 wp;
varying vec3 wn;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz); }
void fragment() {
    if (open_sky(wp) < 0.5) discard;
    float r, sp; vec3 gl;
    vec4 c = coat_ground(wp, wn, plough, r, sp, gl);
    if (c.a < 0.004) discard;
    ALBEDO = c.rgb; ROUGHNESS = r; SPECULAR = sp; EMISSION = gl;
    ALPHA = c.a;
}";

    /// <summary>Overlay pass for own-model materials the folded shader cannot stand in for.</summary>
    const string ObjectCode = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back;
" + Common + ObjectCoat + @"
varying vec3 wp;
varying vec3 wn;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz); }
void fragment() {
    if (open_sky(wp) < 0.5) discard;
    float r, sp;
    vec4 c = coat_object(wp, wn, r, sp);
    if (c.a < 0.004) discard;
    ALBEDO = c.rgb; ROUGHNESS = r; SPECULAR = sp;
    ALPHA = c.a;
}";

    /// <summary>Rain drops hitting the ground: a ring that opens and fades; the particle shader kills drops under a roof.</summary>
    const string SplashCode = @"
shader_type particles;
global uniform sampler2D wx_cover : filter_nearest, repeat_disable;
global uniform vec4 wx_cover_rect;
uniform float radius = 30.0;
uniform float size = 0.22;
float rnd(inout uint s) { s = s * 747796405u + 2891336453u; uint w = ((s >> ((s >> 28u) + 4u)) ^ s) * 277803737u; return float((w >> 22u) ^ w) / 4294967295.0; }
void start() {
    uint s = NUMBER * 9781u + RANDOM_SEED * 6271u + uint(TIME * 977.0);
    vec3 o = EMISSION_TRANSFORM[3].xyz;
    vec3 p = vec3(o.x + (rnd(s) * 2.0 - 1.0) * radius, 0.025, o.z + (rnd(s) * 2.0 - 1.0) * radius);
    TRANSFORM = mat4(1.0);
    TRANSFORM[3].xyz = p;
    VELOCITY = vec3(0.0);
    vec2 uv = (p.xz - wx_cover_rect.xy) / wx_cover_rect.zw;
    if (uv.x >= 0.0 && uv.y >= 0.0 && uv.x <= 1.0 && uv.y <= 1.0 && texture(wx_cover, uv).r > 0.0005) ACTIVE = false;
    CUSTOM = vec4(0.0, 0.6 + 0.8 * rnd(s), 0.0, 0.0);
}
void process() {
    CUSTOM.x = clamp(CUSTOM.x + DELTA / LIFETIME, 0.0, 1.0);
    float sc = size * CUSTOM.y * (0.25 + CUSTOM.x);
    TRANSFORM[0].xyz = vec3(sc, 0.0, 0.0);
    TRANSFORM[1].xyz = vec3(0.0, 1.0, 0.0);
    TRANSFORM[2].xyz = vec3(0.0, 0.0, sc);
    COLOR = vec4(1.0, 1.0, 1.0, 1.0 - CUSTOM.x);
}";

    const string RingCode = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;
global uniform float wx_night;
void fragment() {
    float r = length(UV - 0.5) * 2.0;
    float ring = smoothstep(0.62, 0.8, r) * smoothstep(1.0, 0.86, r);
    float drop = smoothstep(0.25, 0.0, r) * 0.6;
    float a = max(ring, drop) * COLOR.a;
    if (a < 0.01) discard;
    ALBEDO = mix(vec3(0.78, 0.84, 0.9), vec3(0.2, 0.24, 0.3), wx_night);
    ALPHA = a * 0.55;
}";

    /// <summary>Obstacle light: steady red at dusk and night, flashing once a second, faint by day.</summary>
    const string AviationCode = @"
shader_type spatial;
render_mode unshaded, cull_back;
global uniform float wx_night;
void fragment() {
    float flash = smoothstep(0.0, 0.05, fract(TIME * 0.75)) * smoothstep(0.55, 0.45, fract(TIME * 0.75));
    float e = mix(0.35, 1.0, wx_night) * mix(0.25, 1.0, flash);
    ALBEDO = vec3(1.0, 0.08, 0.05) * (0.4 + 0.6 * e);
    EMISSION = vec3(1.0, 0.06, 0.03) * e * mix(1.5, 9.0, wx_night);
}";

    static Shader _ground, _object;
    public static readonly ShaderMaterial Object = new() { Shader = _object ??= new Shader { Code = ObjectCode } };
    public static readonly ShaderMaterial Paving = Ground(0f), Road = Ground(1f);
    public static readonly ShaderMaterial Aviation = new() { Shader = new Shader { Code = AviationCode } };
    static readonly SphereMesh AviationMesh = new() { Radius = 0.13f, Height = 0.26f, RadialSegments = 10, Rings = 5, Material = Aviation };

    static ShaderMaterial Ground(float plough)
    {
        var m = new ShaderMaterial { Shader = _ground ??= new Shader { Code = GroundCode } };
        m.SetShaderParameter("plough", plough);
        return m;
    }

    // materials the folded shader could not stand in for: they get the overlay pass while there is weather to show
    static readonly Dictionary<BaseMaterial3D, ShaderMaterial> Coats = new();
    static readonly Dictionary<BaseMaterial3D, (Color albedo, float rough)> Base = new();
    // source material -> its folded twin (base look and weather in one pass, so wet and snowy days draw nothing twice)
    static readonly Dictionary<BaseMaterial3D, ShaderMaterial> Folded = new();
    static readonly Dictionary<string, Shader> FoldShaders = new();
    static bool _on;
    static float _damp = -1;

    /// <summary>Off: every material keeps the old overlay pass (for comparing looks and timings).</summary>
    public static bool FoldEnabled = string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("DCA_NO_FOLD"));

    /// <summary>Paving and road materials (<paramref name="road"/> = asphalt, ploughed in snow). Use the material it returns.</summary>
    public static Material Ground(BaseMaterial3D m, bool road)
    {
        if (m == null) return null;
        if (Folded.TryGetValue(m, out var f)) return f;
        if (Coats.ContainsKey(m)) return m;
        if (Fold(m, true, road) is { } folded) return folded;
        Coats[m] = road ? Road : Paving;
        Base[m] = (m.AlbedoColor, m.Roughness);
        if (_on) m.NextPass = Coats[m];
        return m;
    }

    /// <summary>Own-model paint, metal and concrete, and the roofs. Use the material it returns.</summary>
    public static Material Outdoor(Material m)
    {
        if (m is not BaseMaterial3D b) return m;
        if (Folded.TryGetValue(b, out var f)) return f;
        if (Coats.ContainsKey(b)) return b;
        if (Fold(b, false, false) is { } folded) return folded;
        Coats[b] = Object;
        if (_on) b.NextPass = Object;
        return b;
    }

    /// <summary>After code changed the colour or roughness of a source material (seasons on the roofs): pass it on to its folded twin.</summary>
    public static void Sync(BaseMaterial3D m)
    {
        if (m == null || !Folded.TryGetValue(m, out var f)) return;
        f.SetShaderParameter("albedo", m.AlbedoColor);
        f.SetShaderParameter("roughness", m.Roughness);
    }

    /// <summary>
    /// A shader material that draws <paramref name="m"/> as the engine would and adds the weather coat in the same pass,
    /// or null when the material uses a feature the folded shader does not copy (it then keeps the overlay pass).
    /// Covers what the paving, roof and weathered model materials use: colour, roughness, metallic, specular, and
    /// triplanar albedo, normal, roughness and multiply-detail maps.
    /// </summary>
    static ShaderMaterial Fold(BaseMaterial3D m, bool ground, bool road)
    {
        if (!FoldEnabled || m is not StandardMaterial3D) return null;
        if (m.Transparency != BaseMaterial3D.TransparencyEnum.Disabled || m.ShadingMode != BaseMaterial3D.ShadingModeEnum.PerPixel
            || m.CullMode != BaseMaterial3D.CullModeEnum.Back || m.VertexColorUseAsAlbedo || m.EmissionEnabled || m.RimEnabled
            || m.ClearcoatEnabled || m.AnisotropyEnabled || m.AOEnabled || m.HeightmapEnabled || m.SubsurfScatterEnabled
            || m.BacklightEnabled || m.RefractionEnabled || m.MetallicTexture != null || m.NextPass != null
            || m.BillboardMode != BaseMaterial3D.BillboardModeEnum.Disabled || m.Grow || m.UsePointSize || m.FixedSize
            || m.ProximityFadeEnabled || m.DistanceFadeMode != BaseMaterial3D.DistanceFadeModeEnum.Disabled || m.DisableReceiveShadows
            || m.NoDepthTest || m.UseParticleTrails)
            return null;
        var albedo = m.AlbedoTexture != null;
        var normal = m.NormalEnabled && m.NormalTexture != null;
        var rough = m.RoughnessTexture != null;
        var detail = m.DetailEnabled && m.DetailAlbedo != null;
        if ((albedo || normal || rough) && !m.Uv1Triplanar) return null;
        if (m.NormalEnabled && m.NormalTexture == null) return null;
        if (detail && (!m.UV2Triplanar || m.DetailUVLayer != BaseMaterial3D.DetailUV.UV2 || m.DetailBlendMode != BaseMaterial3D.BlendModeEnum.Mul
                       || m.DetailMask != null || m.DetailNormal != null)) return null;
        var uv1 = albedo || normal || rough;
        var key = $"{(ground ? 'g' : 'o')}{(albedo ? 'a' : '-')}{(normal ? 'n' : '-')}{(rough ? 'r' : '-')}{(detail ? 'd' : '-')}"
                  + $"{(uv1 && m.Uv1WorldTriplanar ? 'W' : '-')}{(detail && m.UV2WorldTriplanar ? 'W' : '-')}{(rough ? (int)m.RoughnessTextureChannel : 0)}";
        if (!FoldShaders.TryGetValue(key, out var sh))
            FoldShaders[key] = sh = new Shader { Code = FoldCode(ground, albedo, normal, rough, detail, uv1 && m.Uv1WorldTriplanar, detail && m.UV2WorldTriplanar, m.RoughnessTextureChannel) };
        var f = new ShaderMaterial { Shader = sh, ResourceName = m.ResourceName };
        f.SetShaderParameter("albedo", m.AlbedoColor);
        f.SetShaderParameter("roughness", m.Roughness);
        f.SetShaderParameter("metallic", m.Metallic);
        f.SetShaderParameter("specular", m.MetallicSpecular);
        f.SetShaderParameter("plough", road ? 1f : 0f);
        f.SetShaderParameter("damp_base", ground ? 1f : 0f);
        if (uv1)
        {
            f.SetShaderParameter("uv1_scale", m.Uv1Scale);
            f.SetShaderParameter("uv1_offset", m.Uv1Offset);
            f.SetShaderParameter("uv1_sharpness", m.Uv1TriplanarSharpness);
        }
        if (albedo) f.SetShaderParameter("texture_albedo", m.AlbedoTexture);
        if (normal) { f.SetShaderParameter("texture_normal", m.NormalTexture); f.SetShaderParameter("normal_scale", m.NormalScale); }
        if (rough) f.SetShaderParameter("texture_roughness", m.RoughnessTexture);
        if (detail)
        {
            f.SetShaderParameter("texture_detail", m.DetailAlbedo);
            f.SetShaderParameter("uv2_scale", m.UV2Scale);
            f.SetShaderParameter("uv2_offset", m.UV2Offset);
            f.SetShaderParameter("uv2_sharpness", m.UV2TriplanarSharpness);
        }
        f.RenderPriority = m.RenderPriority;
        Folded[m] = f;
        return f;
    }

    /// <summary>The folded shader: the engine's own triplanar maths for the maps (so the look stays the same), then the coat.</summary>
    static string FoldCode(bool ground, bool albedo, bool normal, bool rough, bool detail, bool world1, bool world2, BaseMaterial3D.TextureChannel channel)
    {
        var uv1 = albedo || normal || rough;
        var c = new System.Text.StringBuilder();
        c.Append("shader_type spatial;\nrender_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;\n");
        c.Append(Common).Append(ground ? GroundCoat : ObjectCoat);
        c.Append(@"
uniform vec4 albedo : source_color = vec4(1.0);
uniform float roughness : hint_range(0.0, 1.0) = 1.0;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;
uniform float specular : hint_range(0.0, 1.0) = 0.5;
uniform float plough = 0.0;
uniform float damp_base = 0.0;
varying vec3 wpos;
varying vec3 wnrm;
");
        if (uv1) c.Append("uniform vec3 uv1_scale = vec3(1.0);\nuniform vec3 uv1_offset = vec3(0.0);\nuniform float uv1_sharpness = 1.0;\nvarying vec3 uv1_pos;\nvarying vec3 uv1_w;\n");
        if (detail) c.Append("uniform vec3 uv2_scale = vec3(1.0);\nuniform vec3 uv2_offset = vec3(0.0);\nuniform float uv2_sharpness = 1.0;\nvarying vec3 uv2_pos;\nvarying vec3 uv2_w;\nuniform sampler2D texture_detail : source_color, filter_linear_mipmap_anisotropic, repeat_enable;\n");
        if (albedo) c.Append("uniform sampler2D texture_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;\n");
        if (normal) c.Append("uniform sampler2D texture_normal : hint_roughness_normal, filter_linear_mipmap_anisotropic, repeat_enable;\nuniform float normal_scale = 1.0;\n");
        if (rough) c.Append("uniform sampler2D texture_roughness : hint_roughness_r, filter_linear_mipmap_anisotropic, repeat_enable;\n");
        c.Append(@"
vec4 tri(sampler2D s, vec3 w, vec3 p) {
    vec4 v = vec4(0.0);
    v += texture(s, p.xy) * w.z;
    v += texture(s, p.xz) * w.y;
    v += texture(s, p.zy * vec2(-1.0, 1.0)) * w.x;
    return v;
}
void vertex() {
    wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
");
        void Tri(string n, bool world)
        {
            if (world) c.Append($"    {n}_w = pow(abs(wnrm), vec3({n}_sharpness));\n    {n}_pos = wpos * {n}_scale + {n}_offset;\n");
            else c.Append($"    {n}_w = pow(abs(NORMAL), vec3({n}_sharpness));\n    {n}_pos = VERTEX * {n}_scale + {n}_offset;\n");
            c.Append($"    {n}_w /= dot({n}_w, vec3(1.0));\n    {n}_pos *= vec3(1.0, -1.0, 1.0);\n");
        }
        if (uv1) Tri("uv1", world1);
        if (detail) Tri("uv2", world2);
        c.Append("}\nvoid fragment() {\n");
        c.Append(albedo ? "    vec3 alb = albedo.rgb * tri(texture_albedo, uv1_w, uv1_pos).rgb;\n" : "    vec3 alb = albedo.rgb;\n");
        if (detail) c.Append("    vec4 dt = tri(texture_detail, uv2_w, uv2_pos);\n    alb = mix(alb, alb * dt.rgb, dt.a);\n");
        var ch = channel switch { BaseMaterial3D.TextureChannel.Green => "g", BaseMaterial3D.TextureChannel.Blue => "b", BaseMaterial3D.TextureChannel.Alpha => "a", _ => "r" };
        c.Append(rough ? $"    float rgh = tri(texture_roughness, uv1_w, uv1_pos).{ch} * roughness;\n" : "    float rgh = roughness;\n");
        c.Append("    float spc = specular;\n    vec3 emi = vec3(0.0);\n");
        if (normal) c.Append("    NORMAL_MAP = tri(texture_normal, uv1_w, uv1_pos).rgb;\n    NORMAL_MAP_DEPTH = normal_scale;\n");
        c.Append(@"    // the weather, only outdoors and only while there is some (one uniform test on dry days)
    if (wx_wet + wx_snow + wx_frost > 0.02 && open_sky(wpos) > 0.5) {
        // wet paving gets darker and glossier itself, so screen-space reflections pick up lamps and sky
        float damp = clamp(wx_wet, 0.0, 1.0) * (1.0 - clamp(wx_snow * 2.0, 0.0, 1.0)) * damp_base;
        alb *= vec3(1.0 - 0.3 * damp, 1.0 - 0.3 * damp, 1.0 - 0.28 * damp);
        rgh = mix(rgh, 0.32, damp);
        float cr, cs;
");
        c.Append(ground
            ? "        vec3 gl;\n        vec4 ct = coat_ground(wpos, wnrm, plough, cr, cs, gl);\n        emi = gl * ct.a;\n"
            : "        vec4 ct = coat_object(wpos, wnrm, cr, cs);\n");
        c.Append(@"        alb = mix(alb, ct.rgb, ct.a);
        rgh = mix(rgh, cr, ct.a);
        spc = mix(spc, cs, ct.a);
    }
    ALBEDO = alb;
    ROUGHNESS = rgh;
    METALLIC = metallic;
    SPECULAR = spc;
    EMISSION = emi;
}
");
        return c.ToString();
    }

    /// <summary>Per frame from the sky: the global weather values, and the overlay passes on or off for unfolded materials.</summary>
    public static void Set(float wet, float rain, float snow, float frost, float night, float bare)
    {
        RenderingServer.GlobalShaderParameterSet("wx_wet", wet);
        RenderingServer.GlobalShaderParameterSet("wx_rain", rain);
        RenderingServer.GlobalShaderParameterSet("wx_snow", snow);
        RenderingServer.GlobalShaderParameterSet("wx_frost", frost);
        RenderingServer.GlobalShaderParameterSet("wx_night", night);
        RenderingServer.GlobalShaderParameterSet("wx_bare", bare);
        var on = wet > 0.02f || snow > 0.02f || frost > 0.02f;
        if (on != _on)
        {
            _on = on;
            foreach (var (m, coat) in Coats) m.NextPass = on ? coat : null;
        }
        // unfolded paving gets darker and glossier when wet (the folded shader does this itself)
        var damp = Mathf.Clamp(wet, 0, 1) * (1 - Mathf.Clamp(snow * 2, 0, 1));
        if (Base.Count == 0 || Mathf.Abs(damp - _damp) < 0.01f) return;
        _damp = damp;
        foreach (var (m, b) in Base)
        {
            m.AlbedoColor = new Color(b.albedo.R * (1 - 0.3f * damp), b.albedo.G * (1 - 0.3f * damp), b.albedo.B * (1 - 0.28f * damp), b.albedo.A);
            m.Roughness = Mathf.Lerp(b.rough, 0.32f, damp);
        }
    }

    /// <summary>The roof map: one texel per metre over the plot, roof height / 64 where a building stands.</summary>
    public static void Cover(Image roofs, Vector4 rect)
    {
        RenderingServer.GlobalShaderParameterSet("wx_cover", ImageTexture.CreateFromImage(roofs));
        RenderingServer.GlobalShaderParameterSet("wx_cover_rect", rect);
    }

    /// <summary>A red obstacle light at <paramref name="pos"/> (cranes, turbines, tall roofs).</summary>
    public static MeshInstance3D AviationLight(Node3D parent, Vector3 pos)
    {
        var m = new MeshInstance3D { Mesh = AviationMesh, Position = pos, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        parent.AddChild(m);
        return m;
    }

    /// <summary>Splash rings where rain hits the ground around the camera; <paramref name="amount"/> per graphics detail.</summary>
    public static GpuParticles3D Splashes(int amount)
    {
        var pm = new ShaderMaterial { Shader = new Shader { Code = SplashCode } };
        var ring = new ShaderMaterial { Shader = new Shader { Code = RingCode } };
        return new GpuParticles3D
        {
            Name = "RainSplashes", Amount = amount, Lifetime = 0.38f, ProcessMaterial = pm, Emitting = false, AmountRatio = 0,
            DrawPass1 = new QuadMesh { Size = Vector2.One, Orientation = PlaneMesh.OrientationEnum.Y, Material = ring },
            VisibilityAabb = new Aabb(new Vector3(-100, -5, -100), new Vector3(200, 10, 200)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, LocalCoords = false,
        };
    }
}
