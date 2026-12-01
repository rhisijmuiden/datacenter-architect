using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Window glass with a room behind it. The pane reflects the sky like real glass (strongest at a glancing angle),
/// and behind it the shader traces a fake room (interior mapping): floor, ceiling with light panels, side and back
/// walls, a row of desks with screens. Every window picks its own room: wall tint, warm or neutral light, blinds
/// part-way down or open, lit or dark at night. No real geometry or lights, so a facade of any size costs the same.
///
/// Two layouts share one shader: window units placed as instances (the room is centred on each window) and a
/// curtain wall (the whole facade is glass; rooms follow a grid of mullions and floors, with spandrel panels at
/// each slab). <see cref="SetTime"/> moves day, night and how many rooms are still lit from the sky code.
/// </summary>
public static class WindowLook
{
    static Shader _shader;
    static ShaderMaterial _brick, _office, _curtain, _flat;
    static float _day = 1, _lit = 0.7f;
    static int _quality = 1;

    static ShaderMaterial Make(Vector2 room, float sill, bool curtain, Color frame)
    {
        var m = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
        m.SetShaderParameter("room", room);
        m.SetShaderParameter("sill", sill);
        m.SetShaderParameter("curtain", curtain);
        m.SetShaderParameter("floor_h", WorldView.FloorH);
        m.SetShaderParameter("slab", WorldView.Slab);
        m.SetShaderParameter("frame_col", frame);
        Apply(m);
        return m;
    }

    /// <summary>The pane of the white window in brick (1.5 m, centre 1.7 m above the floor, one every 2.5 m).</summary>
    public static ShaderMaterial Brick => _brick ??= Make(new Vector2(2.5f, 5.5f), 1.7f, false, new Color("#ece9e2"));
    /// <summary>The pane of the aluminium office window (1.6 x 1.7 m, one every 2.2 m).</summary>
    public static ShaderMaterial Office => _office ??= Make(new Vector2(2.2f, 6f), 1.7f, false, new Color("#3a4652"));
    /// <summary>A whole facade of glass: 1.5 m bays, spandrel at each slab.</summary>
    public static ShaderMaterial Curtain => _curtain ??= Make(new Vector2(1.5f, 6.5f), 0, true, new Color("#3a4652"));
    /// <summary>Any other glass: a room the size of the window, for primitive fallbacks.</summary>
    public static ShaderMaterial Flat => _flat ??= Make(new Vector2(2f, 5f), 1.7f, false, new Color("#3a4652"));

    static ShaderMaterial _outside, _patch;
    /// <summary>A window seen from inside: the sky, a tree line and the ground outside, bright by day, dark glass at night.</summary>
    public static ShaderMaterial Outside => _outside ??= Time(new ShaderMaterial { Shader = new Shader { Code = OutsideCode } });
    /// <summary>The soft patch of daylight a window throws on the floor in front of it (added light, fades into the room).</summary>
    public static ShaderMaterial Patch => _patch ??= Time(new ShaderMaterial { Shader = new Shader { Code = PatchCode } });

    static ShaderMaterial Time(ShaderMaterial m) { m.SetShaderParameter("day", _day); return m; }

    /// <summary>Daylight 0..1 and the share of rooms still lit (evenings more, deep night fewer).</summary>
    public static void SetTime(float day, float litShare)
    {
        if (Mathf.Abs(day - _day) < 0.004f && Mathf.Abs(litShare - _lit) < 0.004f) return;
        _day = day; _lit = litShare;
        foreach (var m in new[] { _brick, _office, _curtain, _flat }) if (m != null) Apply(m);
        foreach (var m in new[] { _outside, _patch }) m?.SetShaderParameter("day", day);
    }

    /// <summary>Options › Graphics › Detail: 0 = tinted glass with lit panes at night, 1 = rooms behind the glass, 2 = also desks, screens and blind slats.</summary>
    public static void SetQuality(int detail)
    {
        if (detail == _quality) return;
        _quality = detail;
        foreach (var m in new[] { _brick, _office, _curtain, _flat }) if (m != null) Apply(m);
    }

    static void Apply(ShaderMaterial m)
    {
        m.SetShaderParameter("day", _day);
        m.SetShaderParameter("lit_share", _lit);
        m.SetShaderParameter("quality", _quality);
    }

    /// <summary>Share of office rooms with the lights on at an hour of the day (0..24), on a weekday.</summary>
    public static float LitShare(double hour)
    {
        var h = (float)(hour % 24);
        // full in office hours, most still on in the early evening, a few late workers and cleaners after midnight
        if (h >= 7 && h < 18) return 0.9f;
        if (h >= 18 && h < 23) return Mathf.Lerp(0.85f, 0.35f, (h - 18) / 5);
        if (h >= 23 || h < 5) return 0.2f;
        return Mathf.Lerp(0.2f, 0.9f, (h - 5) / 2);
    }

    const string Code = @"
shader_type spatial;
render_mode cull_back;
uniform vec2 room;          // width along the wall, depth into the building
uniform float sill;         // window centre above its floor (instances)
uniform bool curtain;
uniform float floor_h;
uniform float slab;
uniform vec4 frame_col : source_color;
uniform float day;
uniform float lit_share;
uniform int quality;
varying vec3 wpos;
varying vec3 axis_r;
varying vec3 axis_n;
varying vec3 centre;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
void vertex() {
    wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    vec3 n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
    if (curtain) {
        // the wall box: outward normal of this face, along-wall axis to its right
        axis_n = abs(n.x) > 0.5 ? vec3(sign(n.x), 0.0, 0.0) : vec3(0.0, 0.0, sign(n.z));
        axis_r = vec3(-axis_n.z, 0.0, axis_n.x);
        centre = vec3(0.0);
    } else {
        axis_r = normalize(MODEL_MATRIX[0].xyz);
        axis_n = normalize(MODEL_MATRIX[2].xyz);
        centre = MODEL_MATRIX[3].xyz;
    }
}
// ray (o, d) inside the box [lo, hi]: distance to the far side and which face (0 x, 1 y, 2 z)
float far_hit(vec3 o, vec3 d, vec3 lo, vec3 hi, out int face) {
    vec3 inv = 1.0 / d;
    vec3 t = max((lo - o) * inv, (hi - o) * inv);
    float tm = min(t.x, min(t.y, t.z));
    face = tm == t.x ? 0 : (tm == t.y ? 1 : 2);
    return tm;
}
void fragment() {
    vec3 up = vec3(0.0, 1.0, 0.0);
    // the face of the pane that looks out: others (edges, the inner face) are plain frame colour
    float facing = dot(normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz), axis_n);
    vec3 lp;    // position in the room frame: x along the wall, y up from the room floor, z out of the building
    vec2 cell;  // which room
    float top_of_glass;
    float bottom_of_glass;
    float spandrel = 0.0;
    if (curtain) {
        float u = dot(wpos, axis_r);
        float fy = wpos.y - slab;
        float fl = floor(fy / floor_h);
        float cu = floor(u / room.x);
        lp = vec3((u - cu * room.x) - room.x * 0.5, fy - fl * floor_h, 0.0);
        cell = vec2(cu, fl + dot(round(wpos * axis_n), vec3(7.0)));
        bottom_of_glass = 0.12;
        top_of_glass = floor_h - 0.28;
        // spandrel: an opaque band at each slab, dark glass in front of insulation
        spandrel = step(top_of_glass, lp.y) + step(lp.y, bottom_of_glass);
    } else {
        vec3 rel = wpos - centre;
        lp = vec3(dot(rel, axis_r), dot(rel, up) + sill, 0.0);
        cell = vec2(floor(dot(centre, axis_r) * 0.5 + 0.25), floor(centre.y / floor_h) + dot(round(centre * axis_n), vec3(3.0)));
        bottom_of_glass = sill - 0.8;
        top_of_glass = sill + 0.8;
    }
    float h1 = hash(cell), h2 = hash(cell + 17.3), h3 = hash(cell + 41.7), h4 = hash(cell.yx + 5.1);
    vec3 view = normalize(wpos - CAMERA_POSITION_WORLD);
    vec3 d = vec3(dot(view, axis_r), view.y, dot(view, axis_n));
    float ceil_h = floor_h - 0.45;
    bool lit = h2 < lit_share;
    vec3 lamp = mix(vec3(1.0, 0.86, 0.66), vec3(0.95, 0.97, 1.0), step(0.6, h3)); // warm 3000 K or neutral 4000 K
    float night = 1.0 - day;
    // how bright the inside reads from outside: daylight through the windows by day, the lamps at night
    float inside = day * 0.13 + (lit ? night * 0.4 : night * 0.02);
    vec3 col = vec3(0.0);
    float blind = 0.0;
    if (quality == 0) {
        col = (lit ? lamp : vec3(0.3, 0.35, 0.4)) * (0.35 + 0.2 * h1) * inside;
    } else {
        // blinds a little behind the glass: some up, some half, a few nearly closed
        float bl = h4 < 0.6 ? 0.0 : (h4 < 0.88 ? 0.3 + h1 * 0.25 : 0.7);
        float blind_from = top_of_glass - (top_of_glass - bottom_of_glass) * bl;
        float tb = d.z < 0.0 ? 0.06 / -d.z : 1e6;
        vec3 pb = lp + d * tb;
        if (bl > 0.0 && pb.y > blind_from && pb.y < top_of_glass) {
            float slats = quality >= 2 ? 0.75 + 0.25 * smoothstep(0.3, 0.5, fract(pb.y / 0.05)) : 0.9;
            vec3 fabric = mix(vec3(0.86, 0.84, 0.78), vec3(0.62, 0.66, 0.7), step(0.5, h3));
            // lamps glow through the blinds at night, daylight makes them a pale panel
            col = fabric * slats * (day * 0.3 + (lit ? night * 0.3 * lamp : vec3(night * 0.02)));
            blind = 1.0;
        } else {
            vec3 lo = vec3(-room.x * 0.5, 0.0, -room.y);
            vec3 hi = vec3(room.x * 0.5, ceil_h, 0.0);
            int face;
            float t = far_hit(lp, d, lo, hi, face);
            vec3 p = lp + d * t;
            vec3 wall = mix(vec3(0.82, 0.8, 0.76), vec3(0.72, 0.78, 0.8), h1);
            if (face == 1 && d.y > 0.0) {
                // suspended ceiling with light panels in a 1.2 m grid
                vec2 g = abs(fract(vec2(p.x, p.z) / 1.2) - 0.5);
                float panel = step(g.x, 0.25) * step(g.y, 0.25);
                col = vec3(0.6) * (0.5 + 0.5 * (1.0 - smoothstep(0.0, room.y, -p.z)));
                col += panel * (lit ? lamp * (1.0 + night * 2.2) : vec3(0.05));
            } else if (face == 1) {
                // carpet, darker away from the window
                col = mix(vec3(0.28, 0.3, 0.33), vec3(0.36, 0.31, 0.26), step(0.5, h3)) * (0.5 + 0.5 * smoothstep(-room.y, 0.0, p.z));
            } else if (face == 0) {
                col = wall * (0.35 + 0.4 * smoothstep(-room.y, 0.0, p.z));
            } else {
                col = wall * 0.45;
                // a feature wall in a few rooms
                if (h3 < 0.25) col = mix(vec3(0.3, 0.42, 0.36), vec3(0.2, 0.28, 0.38), h1);
            }
            // a row of desks along the back wall with chairs and screens (Ultra: lit screens at night)
            if (quality >= 2 || face == 2) {
                float desk_z = -room.y + 1.6;
                float td = d.z < 0.0 ? (desk_z - lp.z) / d.z : 1e6;
                vec3 q = lp + d * td;
                if (td > 0.0 && td < t && abs(q.x) < room.x * 0.42 && q.y < 0.76 && q.y > 0.0) {
                    col = q.y > 0.7 ? vec3(0.55, 0.45, 0.34) : vec3(0.18, 0.19, 0.21) * (0.7 + 0.3 * step(0.5, fract(q.x * 1.3)));
                    t = td;
                }
                if (td > 0.0 && td < t + 0.01 && abs(fract(q.x / 1.1) - 0.5) < 0.2 && q.y > 0.8 && q.y < 1.12) {
                    col = vec3(0.04, 0.05, 0.06) + (lit ? vec3(0.35, 0.55, 0.8) * (0.3 + night) : vec3(0.0));
                }
            }
            col *= lit ? lamp : vec3(0.75, 0.82, 0.95);
            col *= inside;
        }
    }
    // the glass itself: dark, glossy and tinted; the room shows through, the sky reflects on top (engine reflections)
    float cosv = clamp(-dot(view, axis_n), 0.0, 1.0);
    float fres = pow(1.0 - cosv, 4.0);
    vec3 glass = mix(vec3(0.07, 0.1, 0.13), vec3(0.1, 0.13, 0.14), h1);
    if (curtain && spandrel > 0.0) {
        // spandrel and mullion caps: opaque, like the frame
        ALBEDO = mix(vec3(0.12, 0.15, 0.18), frame_col.rgb, 0.3);
        ROUGHNESS = 0.3;
        METALLIC = 0.4;
        EMISSION = vec3(0.0);
    } else if (facing < 0.5) {
        ALBEDO = frame_col.rgb;
        ROUGHNESS = 0.5;
    } else {
        ALBEDO = glass;
        METALLIC = 0.0;
        SPECULAR = 0.75;
        ROUGHNESS = 0.04 + 0.02 * h2;
        // the sky mirrored in the pane (the engine adds its own reflections on top on higher settings)
        vec3 r = reflect(view, axis_n);
        vec3 sky = mix(vec3(0.55, 0.66, 0.76), vec3(0.3, 0.48, 0.74), smoothstep(0.0, 0.6, r.y));
        sky = r.y > 0.0 ? sky : vec3(0.22, 0.26, 0.24);
        float rw = 0.25 + 0.6 * fres;
        EMISSION = col * (1.0 - rw) + sky * rw * day * 0.55;
    }
}
";

    const string OutsideCode = @"
shader_type spatial;
uniform float day;
varying vec3 wpos;
float hash(float x) { return fract(sin(x * 127.1) * 43758.5453); }
float noise1(float x) { float i = floor(x); float f = fract(x); f = f * f * (3.0 - 2.0 * f); return mix(hash(i), hash(i + 1.0), f); }
void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    vec3 d = normalize(wpos - CAMERA_POSITION_WORLD);
    float az = atan(d.x, d.z);
    // a tree line on the horizon, then grass; the sky above fades from a pale horizon to blue
    float trees = 0.03 + 0.07 * noise1(az * 9.0) + 0.035 * noise1(az * 31.0) + 0.018 * noise1(az * 140.0);
    vec3 skyTop = mix(vec3(0.02, 0.03, 0.06), vec3(0.24, 0.45, 0.8), day);
    vec3 horizon = mix(vec3(0.05, 0.07, 0.11), vec3(0.6, 0.72, 0.84), day);
    vec3 col;
    if (d.y > trees) col = mix(horizon, skyTop, smoothstep(0.0, 0.7, d.y - trees));
    else if (d.y > -0.03) col = mix(vec3(0.07, 0.13, 0.06), vec3(0.13, 0.21, 0.1), noise1(az * 70.0)) * (0.15 + 0.85 * day);
    else col = mix(vec3(0.03, 0.04, 0.03), vec3(0.26, 0.36, 0.18), day);
    ALBEDO = vec3(0.02);
    ROUGHNESS = 0.05;
    SPECULAR = 0.6;
    EMISSION = col * (0.12 + 1.05 * day);
}
";

    const string PatchCode = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;
uniform float day;
void fragment() {
    // brightest against the wall, fading into the room; soft at the sides
    float along = 1.0 - UV.y;
    float side = smoothstep(0.0, 0.18, UV.x) * smoothstep(1.0, 0.82, UV.x);
    float k = pow(clamp(along, 0.0, 1.0), 1.6) * side;
    ALBEDO = vec3(1.0, 0.97, 0.9) * k * 0.4 * day;
}
";
}
