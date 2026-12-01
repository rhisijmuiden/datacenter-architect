using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Materials that make a data hall read like the real thing (playtest batch 2): black rack doors with a fine
/// perforation the servers glow through, a light raised floor of 600 mm tiles, and perforated floor grates in
/// the cold aisle. All are shaders on shared materials, so thousands of racks stay one draw per chunk.
/// </summary>
public static class HallLook
{
    static ShaderMaterial _door, _floor, _grate, _hallCeiling, _tileCeiling, _dcWall, _officeWall;

    /// <summary>Exposed data hall ceiling seen from below: dark painted precast slabs with joints every 1.2 m.</summary>
    public static ShaderMaterial HallCeiling => _hallCeiling ??= new ShaderMaterial { Shader = new Shader { Code = HallCeilingCode } };

    /// <summary>Suspended ceiling of 600 mm mineral tiles in a light T-bar grid (offices, corridors, technical rooms).</summary>
    public static ShaderMaterial TileCeiling => _tileCeiling ??= new ShaderMaterial { Shader = new Shader { Code = TileCeilingCode } };

    /// <summary>Inside walls of a datacenter: painted blockwork, a darker band at the bottom and a black skirting (world space, per floor).</summary>
    public static ShaderMaterial DcWall => _dcWall ??= WallPaint(new Color("#c9ccc8"), new Color("#5d6873"), 1.1f, 1);

    /// <summary>Inside walls of an office: smooth warm plaster with a white skirting.</summary>
    public static ShaderMaterial OfficeWall => _officeWall ??= WallPaint(new Color("#e4ddd2"), new Color("#e4ddd2"), 0f, 0);

    static ShaderMaterial WallPaint(Color upper, Color lower, float band, int blocks)
    {
        var m = new ShaderMaterial { Shader = _wallShader ??= new Shader { Code = WallCode } };
        m.SetShaderParameter("upper", upper);
        m.SetShaderParameter("lower", lower);
        m.SetShaderParameter("band", band);
        m.SetShaderParameter("blocks", (float)blocks);
        m.SetShaderParameter("floor_h", WorldView.FloorH);
        m.SetShaderParameter("slab", WorldView.Slab);
        return m;
    }
    static Shader _wallShader;

    /// <summary>The lit diffuser of a ceiling light (bright enough to bloom); its strength follows indoor/outdoor view.</summary>
    public static readonly StandardMaterial3D Diffuser = new()
    {
        AlbedoColor = new Color("#f4f8ff"), EmissionEnabled = true, Emission = new Color("#eef4ff"), EmissionEnergyMultiplier = 1.2f, Roughness = 0.4f,
    };

    /// <summary>The green glow of an emergency exit sign.</summary>
    public static readonly StandardMaterial3D ExitGlow = new()
    {
        AlbedoColor = new Color("#1f9d55"), EmissionEnabled = true, Emission = new Color("#2bd46f"), EmissionEnergyMultiplier = 1.6f, Roughness = 0.3f,
    };

    static ShaderMaterial _woodDoor;
    /// <summary>Oak veneer for office doors: fine vertical grain with a little waviness and sheen (object space, no UVs).</summary>
    public static ShaderMaterial WoodDoor => _woodDoor ??= new ShaderMaterial { Shader = new Shader { Code = """
shader_type spatial;
uniform vec3 base : source_color = vec3(0.54, 0.42, 0.31);
varying vec3 lp;
void vertex() { lp = VERTEX; }
float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float n(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(h(i), h(i + vec2(1.0, 0.0)), f.x), mix(h(i + vec2(0.0, 1.0)), h(i + vec2(1.0, 1.0)), f.x), f.y); }
void fragment() {
    float wave = n(lp.xy * vec2(2.5, 0.7)) * 3.0;
    float grain = n(vec2(lp.x * 70.0 + wave, lp.y * 1.2));
    float fine = n(vec2(lp.x * 260.0 + wave * 2.0, lp.y * 0.6));
    ALBEDO = base * (0.84 + 0.2 * grain + 0.07 * fine);
    ROUGHNESS = 0.48 - 0.1 * grain;
    SPECULAR = 0.45;
}
""" } };

    /// <summary>Perforated rack door: a solid frame, a mesh of round holes you can see the servers through, a lock strip.</summary>
    public static ShaderMaterial Door => _door ??= new ShaderMaterial { Shader = new Shader { Code = DoorCode } };

    /// <summary>Raised floor: light tiles of 0.6 m with dark seams and a little tone variation per tile (world space).</summary>
    public static ShaderMaterial Floor => _floor ??= new ShaderMaterial { Shader = new Shader { Code = FloorCode } };

    /// <summary>Perforated floor grate for the cold aisle: square holes in a grey plate.</summary>
    public static ShaderMaterial Grate => _grate ??= new ShaderMaterial { Shader = new Shader { Code = GrateCode } };

    const string DoorCode = @"
shader_type spatial;
render_mode blend_mix, cull_back, depth_draw_opaque;
void fragment() {
    vec2 uv = UV;
    // frame: 4.5% at the sides, 2.5% top and bottom
    float frame = step(uv.x, 0.045) + step(0.955, uv.x) + step(uv.y, 0.025) + step(0.975, uv.y);
    // a solid strip on the right with the lock
    float strip = step(0.86, uv.x) * step(uv.x, 0.955) * step(0.42, uv.y) * step(uv.y, 0.58);
    // round holes on a staggered grid (about 5 mm pitch at this size)
    vec2 g = vec2(uv.x * 92.0, uv.y * 200.0);
    g.x += mod(floor(g.y), 2.0) * 0.5;
    float d = length(fract(g) - 0.5);
    float hole = 1.0 - smoothstep(0.4, 0.46, d);
    float solid = clamp(frame + strip, 0.0, 1.0);
    vec3 metal = vec3(0.075, 0.08, 0.09);
    ALBEDO = metal;
    ROUGHNESS = 0.55;
    METALLIC = 0.35;
    // far away the holes average out to a see-through grey
    float far = smoothstep(14.0, 40.0, length(VERTEX));
    float open = mix(hole * 0.92, 0.58, far);
    ALPHA = mix(1.0 - open, 1.0, solid);
}
";

    const string FloorCode = @"
shader_type spatial;
render_mode cull_back;
varying vec3 wpos;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
    vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    vec2 t = wpos.xz / 0.6;
    vec2 f = fract(t);
    vec2 id = floor(t);
    // bevelled tile edges: a dark gap, a lit edge on one side and a shaded edge on the other
    float ex = min(f.x, 1.0 - f.x), ez = min(f.y, 1.0 - f.y);
    float e = min(ex, ez);
    float gap = 1.0 - smoothstep(0.004, 0.012, e);
    float bevel = 1.0 - smoothstep(0.012, 0.035, e);
    // anti-static vinyl: a fine speckle and a slightly different shade per tile, a few tiles a bit worn
    float speck = hash(floor(wpos.xz * 260.0));
    float tone = (hash(id) - 0.5) * 0.06;
    float scuff = smoothstep(0.55, 0.9, noise(wpos.xz * 1.7)) * 0.05;
    vec3 tile = vec3(0.5, 0.515, 0.53) + tone - scuff + (speck - 0.5) * 0.035;
    vec3 col = mix(tile, tile * 0.82, bevel * 0.6);
    col = mix(col, vec3(0.16, 0.17, 0.19), gap);
    ALBEDO = col;
    // a soft satin sheen that breaks up per tile, so reflections of the lights are not a mirror
    ROUGHNESS = mix(0.24, 0.42, hash(id + 3.1) * 0.6 + scuff * 6.0) + gap * 0.5;
    SPECULAR = 0.55;
    // the bevel tilts the normal towards the tile centre
    vec2 dir = vec2(f.x < 0.5 ? -1.0 : 1.0, f.y < 0.5 ? -1.0 : 1.0);
    vec2 tilt = vec2(ex < ez ? dir.x : 0.0, ez <= ex ? dir.y : 0.0) * bevel * 0.35;
    vec3 n = normalize(vec3(tilt.x, 1.0, tilt.y));
    NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
}
";

    const string GrateCode = @"
shader_type spatial;
render_mode cull_back;
void fragment() {
    vec2 g = fract(UV * vec2(14.0, 14.0));
    float hole = step(0.18, g.x) * step(g.x, 0.82) * step(0.18, g.y) * step(g.y, 0.82);
    float edge = step(UV.x, 0.04) + step(0.96, UV.x) + step(UV.y, 0.04) + step(0.96, UV.y);
    hole *= 1.0 - clamp(edge, 0.0, 1.0);
    ALBEDO = mix(vec3(0.66, 0.7, 0.74), vec3(0.16, 0.19, 0.22), hole);
    ROUGHNESS = 0.45;
    METALLIC = 0.4;
}
";

    const string HallCeilingCode = @"
shader_type spatial;
render_mode cull_disabled;
varying vec3 wpos;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    float j = fract(wpos.x / 1.2);
    float joint = 1.0 - smoothstep(0.0, 0.015, min(j, 1.0 - j));
    float slab = hash(vec2(floor(wpos.x / 1.2), 7.0));
    float mottle = hash(floor(wpos.xz * 9.0)) * 0.02;
    vec3 c = vec3(0.055, 0.06, 0.068) + (slab - 0.5) * 0.012 + mottle * 0.5;
    ALBEDO = mix(c, vec3(0.08, 0.085, 0.09), joint);
    ROUGHNESS = 0.92;
}
";

    const string TileCeilingCode = @"
shader_type spatial;
render_mode cull_disabled;
varying vec3 wpos;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    vec2 f = fract(wpos.xz / 0.6);
    float e = min(min(f.x, 1.0 - f.x), min(f.y, 1.0 - f.y));
    float bar = 1.0 - smoothstep(0.012, 0.022, e);
    // mineral fibre: fine pits
    float pit = step(0.93, hash(floor(wpos.xz * 180.0)));
    vec3 tile = vec3(0.9, 0.9, 0.88) - pit * 0.08 + (hash(floor(wpos.xz / 0.6)) - 0.5) * 0.02;
    ALBEDO = mix(tile, vec3(0.78, 0.8, 0.82), bar);
    ROUGHNESS = mix(0.95, 0.4, bar);
    METALLIC = bar * 0.4;
}
";

    const string WallCode = @"
shader_type spatial;
render_mode cull_back;
uniform vec3 upper : source_color;
uniform vec3 lower : source_color;
uniform float band;
uniform float blocks;
uniform float floor_h;
uniform float slab;
varying vec3 wpos;
varying vec3 wnrm;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz); }
void fragment() {
    float h = mod(wpos.y - slab, floor_h);
    // along the wall: x or z depending on which way the face looks
    float u = abs(wnrm.x) > 0.5 ? wpos.z : wpos.x;
    vec3 c = h < band ? lower : upper;
    // a thin line where the two paints meet
    c *= 1.0 - (1.0 - smoothstep(0.0, 0.012, abs(h - band))) * 0.25 * step(0.01, band);
    if (blocks > 0.5) {
        // painted concrete blocks of 440 x 215 mm, every other course shifted half a block
        float row = floor(h / 0.215);
        float bu = u / 0.44 + mod(row, 2.0) * 0.5;
        float jx = min(fract(bu), 1.0 - fract(bu)) * 0.44;
        float jy = min(fract(h / 0.215), 1.0 - fract(h / 0.215)) * 0.215;
        float joint = 1.0 - smoothstep(0.003, 0.008, min(jx, jy));
        c *= 1.0 - joint * 0.12;
        c *= 1.0 + (hash(vec2(floor(bu), row)) - 0.5) * 0.035;
    }
    // a little grime low on the wall and a rubber skirting
    c *= 1.0 - (1.0 - smoothstep(0.0, 0.6, h)) * 0.06;
    float skirt = step(h, 0.1);
    vec3 skirtCol = blocks > 0.5 ? vec3(0.07, 0.075, 0.08) : vec3(0.93, 0.93, 0.92);
    ALBEDO = mix(c, skirtCol, skirt);
    ROUGHNESS = mix(0.85, 0.5, skirt);
}
";
}
