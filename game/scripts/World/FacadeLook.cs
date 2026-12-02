using System.Collections.Generic;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Outer walls with a lived-in look: the photo texture (brick, precast concrete, ribbed cladding) projected along the
/// wall, plus what weather does to a real building. Rain streaks run down from every floor line and the roof edge,
/// the bottom half metre is darker from splash-back and soil, a large soft mottle breaks up the repeat, and brick gets
/// a little moss green near the ground. All in world space, so walls of any length need no UVs.
/// </summary>
public static class FacadeLook
{
    static Shader _shader;
    static readonly Dictionary<(string, Color), ShaderMaterial> Cache = new();

    /// <summary>Facade material for a photo texture repeated every <paramref name="metres"/>, tinted to <paramref name="tint"/>.</summary>
    public static ShaderMaterial For(string tex, float metres, Color tint, Texture2D albedo, Texture2D normal, float moss)
    {
        if (Cache.TryGetValue((tex, tint), out var m)) return m;
        m = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
        m.SetShaderParameter("albedo_tex", albedo);
        m.SetShaderParameter("normal_tex", normal);
        m.SetShaderParameter("has_normal", normal != null);
        m.SetShaderParameter("tint", tint);
        m.SetShaderParameter("metres", metres);
        m.SetShaderParameter("moss", moss);
        m.SetShaderParameter("floor_h", WorldView.FloorH);
        m.SetShaderParameter("slab", WorldView.Slab);
        return Cache[(tex, tint)] = m;
    }

    const string Code = @"
shader_type spatial;
render_mode cull_back;
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool has_normal;
uniform vec4 tint : source_color;
uniform float metres;
uniform float moss;
uniform float floor_h;
uniform float slab;
global uniform float wx_wet;
global uniform float wx_snow;
global uniform float wx_frost;
varying vec3 wpos;
varying vec3 wnrm;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
    vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
float fbm(vec2 p) { return noise(p) * 0.55 + noise(p * 2.1) * 0.3 + noise(p * 4.3) * 0.15; }
void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz); }
void fragment() {
    bool side = abs(wnrm.x) > 0.5;
    bool top = abs(wnrm.y) > 0.5;
    float u = side ? wpos.z * sign(wnrm.x) : -wpos.x * sign(wnrm.z);
    vec2 uv = top ? wpos.xz / metres : vec2(u, -wpos.y) / metres;
    vec3 base = texture(albedo_tex, uv).rgb * tint.rgb;
    // large soft mottle so the repeat does not show from afar
    float mott = fbm(vec2(u, wpos.y) * 0.18);
    base *= 0.9 + mott * 0.2;
    // rain streaks: thin vertical runs that start at each floor line (window sills, parapet) and fade downwards
    float h = mod(wpos.y - slab, floor_h);
    float fromTop = (floor_h - h) / floor_h;
    float streak = noise(vec2(u * 7.0, wpos.y * 0.25)) * noise(vec2(u * 2.3, 3.7));
    streak = smoothstep(0.18, 0.55, streak) * smoothstep(1.0, 0.25, fromTop * 1.6);
    // splash-back: darker and a little earthy within half a metre of the ground
    float splash = (1.0 - smoothstep(0.0, 0.7, wpos.y)) * (0.6 + 0.4 * noise(vec2(u * 3.0, 1.3)));
    vec3 col = base * (1.0 - streak * 0.22);
    col = mix(col, col * vec3(0.72, 0.68, 0.62), splash * 0.55);
    // a touch of moss low on brick
    float m = moss * (1.0 - smoothstep(0.0, 1.2, wpos.y)) * smoothstep(0.45, 0.75, fbm(vec2(u, wpos.y) * 1.3));
    col = mix(col, col * vec3(0.62, 0.78, 0.48), m * 0.6);
    if (top) col = base;
    // rain soaks the wall: darker, more so where the streaks run and at the foot; a little gloss
    float soak = wx_wet * clamp(0.55 + streak * 0.6 + splash * 0.4, 0.0, 1.0);
    col *= 1.0 - soak * 0.32;
    // snow on sills, copings and other tops; frost greys the wall a touch on cold mornings
    if (top) col = mix(col, vec3(0.9, 0.93, 0.97), smoothstep(0.0, 0.3, wx_snow * 1.2 - (1.0 - fbm(wpos.xz * 1.7)) * 0.5));
    col = mix(col, vec3(0.82, 0.86, 0.9), wx_frost * 0.12);
    ALBEDO = col;
    ROUGHNESS = clamp(0.86 - streak * 0.08 + splash * 0.06 - soak * 0.38, 0.0, 1.0);
    if (has_normal && !top) {
        // normal maps may be imported as two channels (RG): rebuild the third
        vec2 nxy = (texture(normal_tex, uv).rg * 2.0 - 1.0) * 0.9;
        vec3 tn = vec3(nxy, sqrt(max(0.0, 1.0 - dot(nxy, nxy))));
        // tangent frame of the wall: along u, up
        vec3 t = side ? vec3(0.0, 0.0, sign(wnrm.x)) : vec3(-sign(wnrm.z), 0.0, 0.0);
        vec3 n = normalize(t * tn.x + vec3(0.0, 1.0, 0.0) * tn.y + wnrm * tn.z);
        NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
    }
}
";
}
