using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// The sky dome with drifting clouds: a gradient sky (top, horizon, ground) like the old procedural sky, a soft sun disc
/// with a warm glow, and two layers of fractal clouds projected on a high plane. Fair-weather cumulus on clear days, a
/// closing grey deck as the weather turns. Clouds are lit from the sun side and fade into the haze at the horizon. The
/// world view sets the colours and cover every frame (<see cref="WorldView"/> UpdateSky); the drift is a uniform, not
/// TIME, so the sky's reflection map only refreshes incrementally.
/// </summary>
public static class SkyLook
{
    const string Code = @"
shader_type sky;
render_mode use_half_res_pass;
uniform vec4 top : source_color = vec4(0.31, 0.56, 0.84, 1.0);
uniform vec4 horizon : source_color = vec4(0.75, 0.86, 0.95, 1.0);
uniform vec4 ground_top : source_color = vec4(0.75, 0.86, 0.95, 1.0);
uniform vec4 ground_bottom : source_color = vec4(0.3, 0.42, 0.24, 1.0);
uniform vec4 cloud_lit : source_color = vec4(1.0, 0.98, 0.94, 1.0);
uniform vec4 cloud_shade : source_color = vec4(0.6, 0.66, 0.74, 1.0);
uniform float cover = 0.3;
uniform float detail = 1.0;
uniform vec2 drift = vec2(0.0);
uniform float sun_glow = 1.0;

float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float vnoise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), u.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), u.x), u.y);
}
float fbm(vec2 p, int oct) {
    float v = 0.0, a = 0.5;
    mat2 r = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
    for (int i = 0; i < 6; i++) { if (i >= oct) break; v += a * vnoise(p); p = r * p * 2.03 + 11.7; a *= 0.5; }
    return v;
}
void sky() {
    vec3 d = EYEDIR;
    float y = d.y;
    vec3 col;
    if (y >= 0.0) col = mix(horizon.rgb, top.rgb, pow(clamp(y, 0.0, 1.0), 0.55));
    else col = mix(ground_top.rgb, ground_bottom.rgb, clamp(pow(-y, 0.4), 0.0, 1.0));
    // sun disc and glow
    vec3 sd = LIGHT0_DIRECTION;
    float sa = dot(d, sd);
    if (LIGHT0_ENABLED) {
        float disc = smoothstep(0.99955, 0.99975, sa);
        float glow = pow(max(sa, 0.0), 180.0) * 0.6 + pow(max(sa, 0.0), 12.0) * 0.12;
        col += LIGHT0_COLOR * (disc * 18.0 * (1.0 - cover * 0.9) + glow * sun_glow) * min(LIGHT0_ENERGY, 1.5) * step(0.0, y + 0.02);
    }
    // clouds on a plane high above
    if (y > 0.0) {
        vec2 uv = d.xz / (y + 0.08) * 1.6 + drift;
        int oct = AT_CUBEMAP_PASS ? 3 : (detail > 0.5 ? 6 : 4);
        float n = fbm(uv, oct);
        float n2 = fbm(uv * 0.35 - drift * 0.4 + 3.1, 3);
        float th = mix(0.66, 0.28, cover);
        float dens = smoothstep(th, th + 0.22, n * 0.75 + n2 * 0.4);
        // light from the sun side: sample a little towards the sun
        vec2 toward = normalize(sd.xz + vec2(0.0001)) * 0.12;
        float n3 = fbm(uv + toward, oct > 3 ? 4 : 3);
        float lit = clamp(0.55 + (n - n3) * 3.0, 0.0, 1.0);
        vec3 cc = mix(cloud_shade.rgb, cloud_lit.rgb, lit * (1.0 - cover * 0.5));
        cc += LIGHT0_COLOR * pow(max(sa, 0.0), 8.0) * 0.25 * (1.0 - dens);
        float fade = smoothstep(0.0, 0.16, y);
        col = mix(col, cc, dens * fade * 0.96);
    }
    COLOR = col;
}";

    static Shader _shader;

    public static ShaderMaterial Make() => new() { Shader = _shader ??= new Shader { Code = Code } };
}
