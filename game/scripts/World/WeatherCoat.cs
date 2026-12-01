using System.Collections.Generic;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Night and weather in HD: what rain, snow and frost do to the surfaces. The sky (<see cref="WorldView"/> UpdateSky)
/// writes a few global shader values once a frame (wx_wet, wx_rain, wx_snow, wx_frost, wx_night, wx_bare) and a small
/// top-down map of the roofs (wx_cover: roof height per metre), so every shader can tell outdoors from indoors without
/// per-material updates. Paving and own-model materials get an overlay pass only while there is weather to show:
/// a damp sheen, puddles with rain rings, snow on what faces up, and hoar frost on cold clear mornings. Also the red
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

    /// <summary>Overlay for paving, roads and kerbs: damp darkening, puddles, snow drifts with ploughed lanes, frost.</summary>
    const string GroundCode = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back;
" + Common + @"
uniform float plough = 0.0;
varying vec3 wp;
varying vec3 wn;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz); }
void fragment() {
    if (open_sky(wp) < 0.5) discard;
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
    if (a < 0.004) discard;
    float sw = white / max(a, 0.001);
    vec3 snowCol = mix(vec3(0.86, 0.9, 0.95), vec3(0.95, 0.97, 1.0), sn);
    vec3 frostCol = vec3(0.82, 0.88, 0.94);
    // puddles pick up the grey sky a little (the overlay gets no screen-space reflections of its own)
    vec3 wetCol = mix(vec3(0.015, 0.017, 0.02), vec3(0.2, 0.23, 0.27) * (1.0 - wx_night), puddle * 0.6);
    ALBEDO = mix(wetCol, mix(frostCol, snowCol, step(frost * 0.55, snow)), sw);
    ROUGHNESS = mix(mix(0.3, 0.03, puddle), mix(0.55, 0.85, snow), sw);
    SPECULAR = mix(0.6, 0.35, sw);
    // frost glitters a little
    if (frost > 0.05) EMISSION = vec3(0.6, 0.7, 0.8) * step(0.985, h21(floor(q * 40.0))) * frost * 0.4;
    ALPHA = a;
}";

    /// <summary>Overlay for own-model paint, steel and concrete and for roofs: wet sheen on everything, snow and frost on what faces up.</summary>
    const string ObjectCode = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back;
" + Common + @"
varying vec3 wp;
varying vec3 wn;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz); }
void fragment() {
    if (open_sky(wp) < 0.5) discard;
    float up = smoothstep(0.55, 0.85, wn.y);
    float n = fbm3(wp.xz * 1.9 + wp.y);
    float snow = up * smoothstep(0.0, 0.3, wx_snow * 1.2 - (1.0 - n) * 0.5);
    float frost = wx_frost * smoothstep(-0.2, 0.7, wn.y) * (0.4 + 0.6 * n);
    float white = max(snow, frost * 0.5);
    // rain runs off the sides: darker and glossier on top, a sheen on the walls
    float wetA = wx_wet * mix(0.16, 0.3, up) * (1.0 - white);
    float a = max(wetA, white);
    if (a < 0.004) discard;
    float sw = white / max(a, 0.001);
    ALBEDO = mix(vec3(0.02), vec3(0.9, 0.93, 0.97), sw);
    ROUGHNESS = mix(0.18, 0.8, sw);
    SPECULAR = mix(0.6, 0.35, sw);
    ALPHA = a;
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

    // materials that get an overlay pass while there is weather to show, with the base look to return to
    static readonly Dictionary<BaseMaterial3D, ShaderMaterial> Coats = new();
    static readonly Dictionary<BaseMaterial3D, (Color albedo, float rough)> Base = new();
    static bool _on;
    static float _damp = -1;

    /// <summary>Paving and road materials (<paramref name="road"/> = asphalt, ploughed in snow).</summary>
    public static void Ground(BaseMaterial3D m, bool road)
    {
        if (m == null || Coats.ContainsKey(m)) return;
        Coats[m] = road ? Road : Paving;
        Base[m] = (m.AlbedoColor, m.Roughness);
        if (_on) m.NextPass = Coats[m];
    }

    /// <summary>Own-model paint, metal and concrete, and the roofs.</summary>
    public static void Outdoor(Material m)
    {
        if (m is not BaseMaterial3D b || Coats.ContainsKey(b)) return;
        Coats[b] = Object;
        if (_on) b.NextPass = Object;
    }

    /// <summary>Per frame from the sky: the global weather values, and the overlay passes on or off.</summary>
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
        // the paving itself gets darker and glossier when wet, so screen-space reflections pick up lamps and sky
        var damp = Mathf.Clamp(wet, 0, 1) * (1 - Mathf.Clamp(snow * 2, 0, 1));
        if (Mathf.Abs(damp - _damp) < 0.01f) return;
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
