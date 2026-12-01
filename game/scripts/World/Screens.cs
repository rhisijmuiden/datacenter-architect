using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Live-looking screen content for the security video wall, the NOC wall and SOC desks, drawn entirely in a shader
/// (no textures, no C# per frame). The Blender models (tools/models/blender/control.py) give every screen a 0..1 UV
/// square shifted by its screen number along U, so <c>floor(UV.x)</c> is a per-screen seed and <c>fract(UV.x)</c>
/// the position on it. Kinds: CCTV camera feeds, dashboards with graphs and tiles, a network map with pulsing links,
/// and an event log with alarms.
/// </summary>
public static class Screens
{
    static ShaderMaterial _cctv, _dash, _map, _log;
    static Shader _shader;

    public static ShaderMaterial Cctv => _cctv ??= Make(0);
    public static ShaderMaterial Dash => _dash ??= Make(1);
    public static ShaderMaterial Map => _map ??= Make(2);
    public static ShaderMaterial Log => _log ??= Make(3);

    /// <summary>Material for a palette name of the Blender kit, or null when the name is not a screen.</summary>
    public static Material For(string name) => name switch
    {
        "screen_cctv" => Cctv,
        "screen_dash" => Dash,
        "screen_map" => Map,
        "screen_log" => Log,
        _ => null,
    };

    static ShaderMaterial Make(int kind)
    {
        var m = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
        m.SetShaderParameter("kind", kind);
        return m;
    }

    const string Code = @"
shader_type spatial;
render_mode cull_back;
uniform int kind = 0;

float h1(float n) { return fract(sin(n * 12.9898) * 43758.5453); }
float h2(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float box(vec2 p, vec2 a, vec2 b) { return step(a.x, p.x) * step(p.x, b.x) * step(a.y, p.y) * step(p.y, b.y); }
float line(float d, float w) { return 1.0 - smoothstep(0.0, w, abs(d)); }

// a CCTV camera feed: a scene of floor, walls, racks or a fence with people walking through, grain, timestamp and REC
vec3 cctv(vec2 uv, float id, float t) {
    float cam = id * 7.0 + floor((t + id * 3.1) / 9.0);          // the feed cycles to another camera now and then
    float hz = 0.35 + h1(cam) * 0.25;                              // horizon
    vec3 c = mix(vec3(0.20, 0.22, 0.22), vec3(0.42, 0.44, 0.43), smoothstep(0.0, hz, uv.y));
    c = mix(c, vec3(0.55, 0.57, 0.56), step(hz, uv.y));
    // perspective floor lines
    float fl = fract((uv.x - 0.5) / max(0.05, (hz - uv.y)) * 0.6);
    c *= 1.0 - 0.15 * line(fl - 0.5, 0.04) * step(uv.y, hz);
    // racks, doors or a fence along the far wall
    for (int i = 0; i < 5; i++) {
        float fi = float(i);
        float x0 = h1(cam + fi * 3.3);
        float w = 0.05 + h1(cam + fi * 5.1) * 0.12;
        float top = hz + 0.15 + h1(cam + fi * 2.7) * 0.35;
        c = mix(c, vec3(0.13, 0.14, 0.15), box(uv, vec2(x0, hz - 0.02), vec2(x0 + w, top)));
        c += 0.05 * box(uv, vec2(x0 + 0.01, top - 0.05), vec2(x0 + w - 0.01, top - 0.045));
    }
    // people walking through the scene
    for (int i = 0; i < 2; i++) {
        float fi = float(i);
        float sp = 0.03 + h1(cam + fi) * 0.05;
        float px = fract(h1(cam * 1.3 + fi) + t * sp * (h1(fi + cam) > 0.5 ? 1.0 : -1.0)) * 1.2 - 0.1;
        float py = hz - 0.15 - fi * 0.12;
        float s = 0.12 + fi * 0.05;
        float body = box(uv, vec2(px - s * 0.18, py), vec2(px + s * 0.18, py + s));
        float head = 1.0 - step(s * 0.13, length((uv - vec2(px, py + s * 1.15)) * vec2(1.0, 1.0)));
        c = mix(c, vec3(0.08), max(body, head) * step(h1(cam + fi * 9.0), 0.75));
    }
    // grain, scan lines, vignette, tint
    c += (h2(uv * 300.0 + fract(t * 13.0)) - 0.5) * 0.07;
    c *= 0.92 + 0.08 * sin(uv.y * 400.0);
    c *= 1.0 - 0.35 * pow(length(uv - 0.5) * 1.2, 2.0);
    c *= mix(vec3(0.95, 1.0, 0.97), vec3(1.0), h1(cam));
    // timestamp, camera name and the blinking REC dot
    c = mix(c, vec3(0.95), box(uv, vec2(0.04, 0.9), vec2(0.4, 0.94)) * step(0.5, h2(floor(uv * vec2(60.0, 1.0)))));
    c = mix(c, vec3(0.9), box(uv, vec2(0.04, 0.05), vec2(0.22, 0.09)) * step(0.4, h2(floor(uv * vec2(50.0, 1.0)) + 3.0)));
    float rec = (1.0 - step(0.025, length((uv - vec2(0.93, 0.92)) * vec2(1.0, 1.8)))) * step(0.5, fract(t * 0.8));
    c = mix(c, vec3(1.0, 0.15, 0.1), rec);
    return c;
}

// a dashboard: KPI tiles, two scrolling graphs and a bar chart; one tile flashes red now and then
vec3 dash(vec2 uv, float id, float t) {
    vec3 bg = vec3(0.04, 0.07, 0.11);
    vec3 c = bg;
    vec2 g = fract(uv * vec2(16.0, 9.0));
    c += 0.03 * (line(g.x, 0.04) + line(g.y, 0.05));
    // title bar
    c = mix(c, vec3(0.08, 0.13, 0.2), step(0.9, uv.y));
    c = mix(c, vec3(0.75, 0.82, 0.9), box(uv, vec2(0.03, 0.93), vec2(0.25, 0.96)));
    // four KPI tiles
    for (int i = 0; i < 4; i++) {
        float fi = float(i);
        vec2 a = vec2(0.03 + fi * 0.24, 0.66), b = a + vec2(0.21, 0.2);
        float alert = step(0.86, h1(id * 4.0 + fi + floor(t * 0.4))) * step(0.5, fract(t * 1.5));
        vec3 tc = mix(vec3(0.1, 0.17, 0.25), vec3(0.75, 0.12, 0.1), alert);
        c = mix(c, tc, box(uv, a, b));
        vec3 kc = fi == 0.0 ? vec3(0.37, 0.83, 0.6) : fi == 1.0 ? vec3(1.0, 0.7, 0.24) : fi == 2.0 ? vec3(0.33, 0.82, 0.95) : vec3(1.0, 0.48, 0.18);
        c = mix(c, kc, box(uv, a + vec2(0.02, 0.07), a + vec2(0.06 + 0.1 * h1(id + fi + floor(t * 0.5)), 0.13)));
        c = mix(c, vec3(0.6, 0.66, 0.72), box(uv, a + vec2(0.02, 0.03), a + vec2(0.14, 0.045)));
    }
    // two line graphs that scroll to the left
    for (int k = 0; k < 2; k++) {
        float fk = float(k);
        vec2 a = vec2(0.03 + fk * 0.49, 0.08), b = a + vec2(0.45, 0.5);
        c = mix(c, vec3(0.06, 0.1, 0.15), box(uv, a, b));
        float x = (uv.x - a.x) / (b.x - a.x);
        float s = x * 9.0 + t * 0.6 + id * 2.0 + fk * 5.0;
        float v = 0.5 + 0.22 * sin(s) + 0.12 * sin(s * 2.7 + id) + 0.06 * (h1(floor(s * 4.0)) - 0.5);
        float y = (uv.y - a.y) / (b.y - a.y);
        vec3 lc = k == 0 ? vec3(0.33, 0.82, 0.95) : vec3(1.0, 0.7, 0.24);
        c += lc * line(y - v, 0.025) * box(uv, a, b);
        c += lc * 0.18 * step(y, v) * box(uv, a, b);
    }
    return c;
}

// network map: a dark map with sites, links between them that pulse, and a legend
vec3 map(vec2 uv, float id, float t) {
    vec3 c = vec3(0.03, 0.06, 0.09);
    // land masses as soft noise blobs
    vec2 q = uv * vec2(6.0, 3.5) + id;
    float land = h2(floor(q)) * 0.6 + h2(floor(q * 2.0)) * 0.4;
    c = mix(c, vec3(0.07, 0.12, 0.16), step(0.55, land));
    c += 0.04 * line(fract(uv.x * 12.0) - 0.5, 0.01) + 0.04 * line(fract(uv.y * 7.0) - 0.5, 0.01);
    for (int i = 0; i < 7; i++) {
        float fi = float(i);
        vec2 p = vec2(0.08 + h1(id + fi * 1.7) * 0.84, 0.1 + h1(id * 2.0 + fi * 3.1) * 0.8);
        vec2 n = vec2(0.08 + h1(id + (fi + 1.0) * 1.7) * 0.84, 0.1 + h1(id * 2.0 + (fi + 1.0) * 3.1) * 0.8);
        // link from this site to the next: a line with a pulse running along it
        vec2 d = n - p;
        float tt = clamp(dot(uv - p, d) / dot(d, d), 0.0, 1.0);
        float dist = length(uv - (p + d * tt));
        vec3 lc = mod(fi, 2.0) < 1.0 ? vec3(1.0, 0.48, 0.18) : vec3(0.33, 0.82, 0.95);
        float down = step(0.9, h1(fi + id + floor(t * 0.2)));
        lc = mix(lc, vec3(1.0, 0.2, 0.15) * step(0.5, fract(t * 2.0)), down);
        c += lc * line(dist, 0.004) * 0.8;
        c += lc * line(dist, 0.012) * line(fract(tt - t * 0.4) - 0.5, 0.06) * 1.5;
        float r = length(uv - p);
        c = mix(c, vec3(0.9, 0.95, 1.0), 1.0 - step(0.012, r));
        c += lc * 0.5 * line(r - 0.02 - 0.02 * fract(t + fi * 0.3), 0.004);
    }
    c = mix(c, vec3(0.1, 0.15, 0.2), box(uv, vec2(0.02, 0.03), vec2(0.2, 0.2)));
    return c;
}

// event log: lines of text that scroll up, a severity colour per line, and a threat gauge
vec3 logv(vec2 uv, float id, float t) {
    vec3 c = vec3(0.03, 0.04, 0.06);
    float rows = 22.0;
    float row = floor(uv.y * rows + t * 1.2 + id * 10.0);
    float fy = fract(uv.y * rows + t * 1.2 + id * 10.0);
    float len = 0.25 + 0.55 * h1(row);
    float sev = h1(row * 3.7);
    vec3 tc = sev > 0.93 ? vec3(1.0, 0.3, 0.25) : sev > 0.8 ? vec3(1.0, 0.7, 0.24) : vec3(0.6, 0.72, 0.8);
    float txt = step(0.25, fy) * step(fy, 0.75) * step(0.35, h2(vec2(floor(uv.x * 90.0), row)));
    c += tc * txt * box(uv, vec2(0.16, 0.0), vec2(0.16 + len * 0.6, 0.88)) * 0.8;
    c += vec3(0.4, 0.5, 0.55) * txt * box(uv, vec2(0.03, 0.0), vec2(0.13, 0.88)) * 0.6;   // timestamps
    // header and a threat gauge at the top right
    c = mix(c, vec3(0.09, 0.12, 0.18), step(0.88, uv.y));
    float g = 0.3 + 0.5 * h1(floor(t * 0.3) + id);
    c = mix(c, mix(vec3(0.37, 0.83, 0.6), vec3(1.0, 0.25, 0.2), g), box(uv, vec2(0.7, 0.91), vec2(0.7 + 0.27 * g, 0.96)));
    c = mix(c, vec3(0.8, 0.85, 0.9), box(uv, vec2(0.03, 0.92), vec2(0.3, 0.95)));
    return c;
}

void fragment() {
    float id = floor(UV.x);
    vec2 uv = vec2(fract(UV.x), 1.0 - UV.y);
    float t = TIME + dot(NODE_POSITION_WORLD, vec3(1.3, 0.7, 2.1));
    vec3 c = kind == 0 ? cctv(uv, id, t) : kind == 1 ? dash(uv, id, t) : kind == 2 ? map(uv, id, t) : logv(uv, id, t);
    ALBEDO = c * 0.15;
    ROUGHNESS = 0.18;
    METALLIC = 0.0;
    SPECULAR = 0.6;
    EMISSION = c * 1.6;
}
";
}
