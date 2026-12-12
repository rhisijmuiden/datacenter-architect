using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// What is mounted in a rack: a deterministic mix of servers, storage, blade chassis and switches of
/// different heights (1U to 7U), picked from the rack's id so a rack always looks the same.
/// The front of every unit is drawn by one shader (bays, vents, ports and blinking LEDs), so a whole hall
/// of servers is a handful of instanced quads and the LEDs blink on the GPU without any per-frame work.
/// </summary>
public static class ServerFill
{
    /// <summary>What a unit is. The numbers are the shader's model ids, so new kinds go at the end.</summary>
    public enum Model { Server1U, Server2U, Gpu3U, Storage4U, Blade7U, Switch1U, Blank, Bezel2U, Gpu8U, Jbod4U, Patch1U, CableMgr1U, Ups2U, Kvm1U, Node2U, Game2U }

    public static int Units(Model m, int blank = 1) => m switch
    {
        Model.Server1U or Model.Switch1U or Model.Patch1U or Model.CableMgr1U or Model.Kvm1U => 1,
        Model.Server2U or Model.Bezel2U or Model.Ups2U or Model.Node2U or Model.Game2U => 2,
        Model.Gpu3U => 3,
        Model.Storage4U or Model.Jbod4U => 4,
        Model.Blade7U => 7,
        Model.Gpu8U => 8,
        _ => blank,
    };

    /// <summary>One unit in a rack: its lowest U (0 = bottom), height in U, model and faceplate colour.</summary>
    public readonly record struct Unit(int U, int Height, Model Model, Color Color);

    public const int RackUnits = 42;
    /// <summary>Height of one U in the world, and where U0 starts above the rack's base. Faceplates sit 5 cm behind the
    /// door so patch cords and the finger cable managers fit in front of them; the backs of the servers are at RearZ.</summary>
    public const float UHeight = 0.0445f, Bottom = 0.11f, Width = 0.84f, FrontZ = 0.445f, RearZ = -0.36f;

    static readonly Color[] Vendors =
    {
        new("#2b3138"), // graphite
        new("#a7b0ba"), // silver
        new("#1b1f25"), // black
        new("#2a3b57"), // navy
        new("#d5dade"), // white
    };

    /// <summary>The units in a rack, bottom to top. Racks are themed (compute, storage, blades, GPU/AI) and partly empty;
    /// on top one or two switches with a patch panel and a cable manager, some racks have a UPS at the bottom or a KVM drawer.</summary>
    public static List<Unit> For(int rackId)
    {
        var rng = new Random(rackId * 7919 + 17);
        var list = new List<Unit>();
        var vendor = Vendors[rng.Next(Vendors.Length)];
        var second = Vendors[rng.Next(Vendors.Length)];
        Color Pick() => rng.Next(4) == 0 ? second : vendor;
        // top of rack: one or two switches, a patch panel or a blank, and a cable manager under them
        var top = RackUnits;
        var switches = rng.Next(3) == 0 ? 2 : 1;
        for (var i = 0; i < switches; i++) { top--; list.Add(new Unit(top, 1, Model.Switch1U, i == 0 ? Vendors[2] : Vendors[0])); }
        top--; list.Add(new Unit(top, 1, Model.CableMgr1U, Vendors[2]));
        if (rng.Next(2) == 0) { top--; list.Add(new Unit(top, 1, Model.Patch1U, Vendors[2])); }
        // theme of the rest of the rack
        var theme = rng.Next(10);
        (Model m, int w)[] mix = theme switch
        {
            < 4 => new[] { (Model.Server1U, 5), (Model.Server2U, 3), (Model.Bezel2U, 2), (Model.Storage4U, 1) },   // compute
            < 6 => new[] { (Model.Storage4U, 3), (Model.Jbod4U, 2), (Model.Server2U, 2), (Model.Server1U, 1) },     // storage
            < 8 => new[] { (Model.Blade7U, 3), (Model.Server2U, 1), (Model.Bezel2U, 1), (Model.Server1U, 1) },      // blades
            _ => new[] { (Model.Gpu8U, 3), (Model.Gpu3U, 2), (Model.Server2U, 1), (Model.Server1U, 1) },            // GPU / AI
        };
        var total = 0; foreach (var (_, w) in mix) total += w;
        // fill from the bottom up (heavy kit low), leaving the occasional gap and a free block near the top
        var fill = 0.55 + rng.NextDouble() * 0.4;
        var limit = (int)(top * fill);
        var u = 0;
        if (rng.Next(4) == 0) { list.Add(new Unit(0, 2, Model.Ups2U, Vendors[2])); u = 2; }
        var kvmAt = rng.Next(6) == 0 ? limit / 2 : -1;
        while (u < limit)
        {
            if (kvmAt >= 0 && u >= kvmAt) { list.Add(new Unit(u, 1, Model.Kvm1U, Vendors[2])); u++; kvmAt = -1; continue; }
            if (rng.Next(9) == 0) { u += 1 + rng.Next(2); continue; }
            var r = rng.Next(total); var m = mix[0].m;
            foreach (var (mm, w) in mix) { if (r < w) { m = mm; break; } r -= w; }
            var h = Units(m);
            if (u + h > top) break;
            // servers of the same kind usually come in a run of identical boxes
            var run = m is Model.Blade7U or Model.Storage4U or Model.Jbod4U or Model.Gpu8U ? 1 : 1 + rng.Next(4);
            var c = Pick();
            for (var i = 0; i < run && u + h <= limit; i++) { list.Add(new Unit(u, h, m, c)); u += h; }
            if (rng.Next(6) == 0 && u < limit) { list.Add(new Unit(u, 1, Model.Blank, Vendors[2])); u++; }
        }
        return list;
    }

    /// <summary>
    /// Hosting phase C: what a rack of the own hosting company holds, by its kind (0 node, 1 dedicated, 2 storage, 3 game).
    /// Node racks are 16 identical hypervisors, dedicated racks a wall of 1U servers in mixed brands, storage racks
    /// controllers with disk shelves, gameserver racks the violet-lit game nodes. Two switches on top, nearly full.
    /// </summary>
    public static List<Unit> ForHost(int rackId, int role)
    {
        var rng = new Random(rackId * 6271 + 29 + role);
        var list = new List<Unit>();
        var top = RackUnits;
        top--; list.Add(new Unit(top, 1, Model.Switch1U, Vendors[2]));
        top--; list.Add(new Unit(top, 1, Model.Switch1U, Vendors[0]));
        top--; list.Add(new Unit(top, 1, Model.CableMgr1U, Vendors[2]));
        top--; list.Add(new Unit(top, 1, Model.Patch1U, Vendors[2]));
        var u = 0;
        var brand = Vendors[2];
        void Add(Model m, Color c) { var h = Units(m); if (u + h <= top) { list.Add(new Unit(u, h, m, c)); u += h; } }
        switch (role)
        {
            case 0:
                // hypervisor nodes: one model, one colour, a blank every few to keep the airflow honest
                for (var i = 0; i < 16 && u + 2 <= top; i++) { Add(Model.Node2U, brand); if (i % 4 == 3 && u < top) { list.Add(new Unit(u, 1, Model.Blank, Vendors[2])); u++; } }
                break;
            case 1:
            {
                // dedicated servers: runs of the same box in whatever the customer ordered, now and then a 2U
                var fill = top - 2 - rng.Next(4);
                while (u < fill)
                {
                    var c = Vendors[rng.Next(Vendors.Length)];
                    var m = rng.Next(6) == 0 ? Model.Server2U : Model.Server1U;
                    var run = 2 + rng.Next(5);
                    for (var i = 0; i < run && u + Units(m) <= fill; i++) Add(m, c);
                }
                break;
            }
            case 2:
                // storage: a controller pair, then disk shelves
                while (u + 4 <= top - 2)
                {
                    Add(Model.Server2U, Vendors[1]);
                    Add(Model.Storage4U, Vendors[1]);
                    for (var i = 0; i < 2 && u + 4 <= top - 2; i++) Add(Model.Jbod4U, Vendors[2]);
                }
                break;
            case 3:
                for (var i = 0; i < 15 && u + 2 <= top; i++) Add(Model.Game2U, Vendors[2]);
                break;
            default:
            {
                // phase E: GPU racks (role 4 + design): four 8U GPU servers behind a rear door, or 3U liquid-cooled
                // GPU trays with a 1U switch tray after every three in the denser designs
                var tier = role - 4;
                if (tier <= 0) for (var i = 0; i < 4; i++) { Add(Model.Gpu8U, Vendors[0]); if (u < top) { list.Add(new Unit(u, 1, Model.Blank, Vendors[2])); u++; } }
                else
                {
                    var n = tier == 1 ? 6 : 9;
                    for (var i = 0; i < n; i++) { Add(Model.Gpu3U, Vendors[0]); if (i % 3 == 2) Add(Model.Switch1U, Vendors[2]); }
                }
                break;
            }
        }
        return list;
    }

    /// <summary>The cords model behind (or, for a switch, in front of) a unit, or null when it has none.</summary>
    public static string Cords(Unit unit, int rackId) => unit.Model switch
    {
        Model.Switch1U => "switch_patch",
        Model.Blade7U => "blade_cords",
        Model.Node2U or Model.Game2U => ((rackId + unit.U) & 1) == 0 ? "server_cords_b" : "server_cords_a",
        Model.Blank or Model.CableMgr1U or Model.Patch1U or Model.Kvm1U => null,
        Model.Gpu3U or Model.Gpu8U => "server_cords_b",
        _ => ((rackId + unit.U) & 3) == 0 ? "server_cords_b" : "server_cords_a",
    };

    /// <summary>The back of a unit in rack space: the same plate turned round, at the rear of the servers.</summary>
    public static Transform3D Rear(Unit unit) =>
        new(Basis.Identity.Rotated(Vector3.Up, Mathf.Pi).Scaled(new Vector3(Width, unit.Height * UHeight - 0.003f, 1)),
            new Vector3(0, Bottom + (unit.U + unit.Height / 2f) * UHeight, RearZ));

    /// <summary>Where a unit's cords model goes in rack space (its origin is the bottom of the unit).</summary>
    public static Transform3D CordsAt(Unit unit) => new(Basis.Identity, new Vector3(0, Bottom + unit.U * UHeight, 0));

    /// <summary>Faceplate transform in rack space (rack base at y = 0, front facing +z).</summary>
    public static Transform3D Plate(Unit unit) =>
        new(Basis.Identity.Scaled(new Vector3(Width, unit.Height * UHeight - 0.003f, 1)),
            new Vector3(0, Bottom + (unit.U + unit.Height / 2f) * UHeight, FrontZ));

    static ShaderMaterial _mat, _rear, _rail, _label;

    /// <summary>The shared faceplate material. Blinking can be switched off (the Options menu) with <see cref="SetBlinking"/>.</summary>
    /// <summary>Bench switch (--plain-servers): server fronts and backs use a plain shader. The full one crashes the
    /// cloud's Vulkan software driver (lavapipe) under Godot 4.7; draw call counts stay the same.</summary>
    public static bool PlainShaders;
    const string PlainCode = "shader_type spatial;\nrender_mode cull_back;\nvarying flat vec4 v_custom;\nvoid vertex() { v_custom = INSTANCE_CUSTOM; }\nvoid fragment() { ALBEDO = COLOR.rgb; EMISSION = COLOR.rgb * step(0.5, v_custom.w) * 0.2; }\n";
    static string Pick(string code) => PlainShaders ? PlainCode : code;
    public static ShaderMaterial Material => _mat ??= new ShaderMaterial { Shader = new Shader { Code = Pick(Common + FrontCode) } };

    /// <summary>The backs of the units: power supplies, fans, network ports with their link LEDs, PCIe brackets.</summary>
    public static ShaderMaterial RearMaterial => _rear ??= new ShaderMaterial { Shader = new Shader { Code = Pick(Common + RearCode) } };

    /// <summary>The 19-inch mounting rails (palette name rack_rail): square cage-nut holes, three per U, and U marks.</summary>
    public static ShaderMaterial RailMaterial => _rail ??= new ShaderMaterial { Shader = new Shader { Code = RailCode } };

    /// <summary>The printed rack label on the doors; the four characters come from the instance custom data (see <see cref="LabelChars"/>).</summary>
    public static ShaderMaterial LabelMaterial => _label ??= new ShaderMaterial { Shader = new Shader { Code = LabelCode } };

    /// <summary>Hosting traffic now against its peak (0..1): the light bars of the hosting racks pulse faster at the peak.</summary>
    public static void SetHostRate(float rate) => Material.SetShaderParameter("host_rate", Mathf.Clamp(rate, 0f, 1f));

    public static void SetBlinking(bool on)
    {
        Material.SetShaderParameter("blink", on ? 1f : 0f);
        RearMaterial.SetShaderParameter("blink", on ? 1f : 0f);
    }

    /// <summary>Per-instance custom data: model, height in U, a random seed and whether the rack is live.</summary>
    /// <summary>Per-plate shader data: model, height in U, a stable random value, and lit (0 = off, 1 + server generation when live).</summary>
    public static Color Custom(Unit unit, int rackId, bool live, int gen = 0) =>
        new((float)unit.Model, unit.Height, (rackId * 0.6180339f + unit.U * 0.137f) % 1f, live ? 1 + Math.Clamp(gen, 0, 5) : 0);

    /// <summary>Round Z2: the bezel colour shifts with the server generation (old beige-grey kit, dark Gen 4, light Gen 5).</summary>
    public static Color GenTint(Color c, int gen) => gen switch
    {
        1 => c.Lerp(new Color("#8c8472"), 0.35f),
        2 => c.Lerp(new Color("#7d7b74"), 0.2f),
        4 => c.Lerp(new Color("#1d232b"), 0.35f),
        5 => c.Lerp(new Color("#d5dade"), 0.4f),
        _ => c,
    };

    const string Glyphs = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-";

    /// <summary>The rack's label as four glyph indices, like "C-07": the row letter and the place in the row. A row runs
    /// along X for racks facing north or south and along Z for racks facing east or west.</summary>
    public static Color LabelChars(int x, int z, int rot)
    {
        var (row, pos) = rot % 2 == 0 ? (z, x) : (x, z);
        row = ((row % 26) + 26) % 26; pos = ((pos % 100) + 100) % 100;
        return new Color(10 + row, 36, pos / 10, pos % 10);
    }

    /// <summary>The label as text (for tests).</summary>
    public static string LabelText(Color c) => new(new[] { Glyphs[(int)c.R], Glyphs[(int)c.G], Glyphs[(int)c.B], Glyphs[(int)c.A] });

    /// <summary>A small model of the rack's contents for single racks (build menu pictures, carried racks).</summary>
    public static MultiMeshInstance3D Instance(int rackId, bool live)
    {
        var units = For(rackId);
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = PlateMesh, InstanceCount = units.Count };
        Assets.Fill(mm, units.Select(Plate).ToList(), units.Select(u => u.Color).ToList(), units.Select(u => Custom(u, rackId, live)).ToList());
        return new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = Material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    static QuadMesh _plate;
    public static QuadMesh PlateMesh => _plate ??= new QuadMesh { Size = Vector2.One };

    // Positions on a plate are in centimetres: x across the 84 cm wide plate (left to right as seen), y up from the bottom.
    // h is the relief in cm (+ out, - in); bump() turns it into a lit normal close by, so bays, handles and vents have depth.
    const string Common = @"
shader_type spatial;
render_mode cull_back;

uniform float blink = 1.0;
// hosting phase C: 0 quiet .. 1 traffic peak; the hosting nodes' light bars pulse faster with it
uniform float host_rate = 0.0;

varying flat vec4 v_custom;

void vertex() {
    v_custom = INSTANCE_CUSTOM;
}

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

// round Z2: status LEDs take the colour of the server generation (w = 1 + generation when lit; 0 or 3 = the usual green)
vec3 gen_led() {
    float g = v_custom.w - 1.0;
    if (g > 4.5) return vec3(0.72, 0.55, 1.0);
    if (g > 3.5) return vec3(0.25, 0.8, 1.0);
    if (g > 1.5 || g < 0.5) return vec3(0.25, 1.0, 0.4);
    return vec3(0.95, 0.9, 0.2);
}

float rect(vec2 p, vec2 lo, vec2 hi, vec2 aa) {
    vec2 a = smoothstep(lo - aa, lo + aa, p) * (1.0 - smoothstep(hi - aa, hi + aa, p));
    return a.x * a.y;
}

float disc(vec2 p, vec2 c, float r, vec2 aa) { return 1.0 - smoothstep(r - aa.x, r + aa.x, length(p - c)); }

// state of one LED: 1 = on. rate in blinks per second; steady LEDs pass rate 0.
float led_on(vec2 id, float rate, float duty) {
    if (rate <= 0.0 || blink < 0.5) return 1.0;
    float h = hash(id + v_custom.z * 91.7);
    float r = rate * mix(0.6, 1.6, hash(id.yx + 3.1 + v_custom.z));
    // most activity LEDs flicker, some sit idle for a while
    float idle = step(0.8, fract(TIME * 0.11 + h * 5.0));
    return max(idle * step(0.5, h), step(duty, fract(TIME * r + h)));
}

// a round LED: adds its colour to emission when on, a dim lens when off
void led(vec2 p, vec2 c, float radius, vec3 color, float on, vec2 aa, inout vec3 albedo, inout vec3 emit) {
    float r = max(radius, aa.x * 1.2);
    float m = 1.0 - smoothstep(r - aa.x, r + aa.x, length(p - c));
    float energy = (radius * radius) / (r * r);
    albedo = mix(albedo, color * 0.25, m);
    emit += color * m * on * energy * 2.6;
}

// a rack screw with a cross slot
void screw(vec2 p, vec2 c, vec2 aa, inout vec3 col, inout float h) {
    float m = disc(p, c, 0.45, aa);
    vec2 d = abs(p - c);
    float slot = m * max(1.0 - smoothstep(0.06, 0.12, d.x), 1.0 - smoothstep(0.06, 0.12, d.y));
    col = mix(col, vec3(0.42, 0.44, 0.46), m);
    col *= 1.0 - 0.6 * slot;
    h += m * (0.25 - 0.4 * slot);
}

// a small white asset tag with a barcode
void tag(vec2 p, vec2 lo, vec2 hi, vec2 aa, inout vec3 col, inout float rough) {
    float m = rect(p, lo, hi, aa);
    float bars = step(0.45, hash(vec2(floor((p.x - lo.x) * 6.0), v_custom.z * 13.0)));
    float code = rect(p, lo + vec2(0.4, (hi.y - lo.y) * 0.3), hi - vec2(0.4, 0.15), aa) * bars;
    col = mix(col, mix(vec3(0.86, 0.87, 0.85), vec3(0.05), code), m);
    rough = mix(rough, 0.8, m);
}

// a round fan grille: frame ring, concentric wires and spokes over a dark opening, the hub in the middle
void fan(vec2 p, vec2 c, float r, vec2 aa, inout vec3 col, inout float h) {
    vec2 d = p - c;
    float l = length(d);
    float hole = 1.0 - smoothstep(r - aa.x, r + aa.x, l);
    float ring = smoothstep(r - 0.5 - aa.x, r - 0.5 + aa.x, l) * hole;
    float wires = smoothstep(0.78, 0.9, abs(fract(l / 0.9) - 0.5) * 2.0);
    float spokes = 1.0 - smoothstep(0.05, 0.12, abs(sin(atan(d.y, d.x) * 2.0)) * l * 0.5);
    float hub = disc(p, c, r * 0.28, aa);
    col = mix(col, vec3(0.03), hole);
    col = mix(col, vec3(0.16), hole * max(max(wires, spokes), hub));
    col = mix(col, vec3(0.2), ring);
    h += hole * (-0.6 + 0.5 * max(max(wires, spokes), hub)) + ring * 0.4;
}

// turns the relief into a bumped normal (surface gradient bump mapping); fades out where it is too small to see
// derivatives are taken in uniform control flow (no early return before dFdx, which is undefined behaviour on GPUs)
void bump(float h_cm, inout vec3 normal, vec3 vertex) {
    float k = 1.0 - smoothstep(3.0, 12.0, length(vertex));
    float hm = h_cm * 0.01 * max(k, 0.0);
    vec3 dpdx = dFdx(vertex), dpdy = dFdy(vertex);
    float dhx = dFdx(hm), dhy = dFdy(hm);
    vec3 r1 = cross(dpdy, normal), r2 = cross(normal, dpdx);
    float det = dot(dpdx, r1);
    vec3 grad = sign(det) * (dhx * r1 + dhy * r2);
    vec3 bumped = normalize(abs(det) * normal - grad);
    normal = k > 0.0 ? bumped : normal;
}
";

    const string FrontCode = @"
void fragment() {
    int model = int(v_custom.x + 0.5);
    float units = v_custom.y;
    float lit = v_custom.w > 0.5 ? 1.0 : 0.0;
    float H = units * 4.45;
    vec2 p = vec2(UV.x * 84.0, (1.0 - UV.y) * H);
    vec2 aa = max(fwidth(p) * 0.7, vec2(0.02));
    vec3 base = COLOR.rgb;
    vec3 col = base;
    vec3 emit = vec3(0.0);
    float h = 0.0;
    float rough = 0.55, metal = 0.35;
    vec3 green = gen_led();
    vec3 blue = vec3(0.3, 0.6, 1.0);
    vec3 amber = vec3(1.0, 0.62, 0.12);

    // rack ears with screws, and a darker seam around each unit
    float inner = rect(p, vec2(0.25), vec2(83.75, H - 0.25), aa);
    col *= mix(0.4, 1.0, inner);
    h -= 0.3 * (1.0 - inner);
    float ears = 1.0 - rect(p, vec2(2.6, -1.0), vec2(81.4, H + 1.0), aa);
    col = mix(col, base * 1.25 + 0.04, ears * inner);
    h += 0.15 * ears;
    if (model != 6 && model != 11) {
        float sy = units < 1.5 ? H * 0.5 : H - 1.6;
        screw(p, vec2(1.3, sy), aa, col, h);
        screw(p, vec2(82.7, sy), aa, col, h);
        if (units > 1.5) { screw(p, vec2(1.3, 1.6), aa, col, h); screw(p, vec2(82.7, 1.6), aa, col, h); }
    }
    // pull handles on the ears of the bigger boxes
    if (units > 1.5 && model != 6 && model != 12) {
        for (float s = 0.0; s < 2.0; s += 1.0) {
            float x0 = s < 0.5 ? 0.35 : 81.65;
            float hd = rect(p, vec2(x0, H * 0.22), vec2(x0 + 2.0, H * 0.78), aa);
            float gap = rect(p, vec2(x0 + 0.5, H * 0.28), vec2(x0 + 1.5, H * 0.72), aa);
            col = mix(col, vec3(0.12), hd);
            col = mix(col, vec3(0.03), gap);
            h += hd * 0.7 - gap * 0.9;
        }
    }

    if (model == 0 || model == 1 || model == 3) {
        // drive bays: 1U has ten small bays, 2U twelve big ones in three rows, 4U storage 24 in four rows
        float cols = model == 0 ? 10.0 : (model == 1 ? 4.0 : 6.0);
        float rows = model == 0 ? 1.0 : (model == 1 ? 3.0 : 4.0);
        vec2 lo = vec2(4.0, 0.5), hi = vec2(model == 0 ? 52.0 : 62.0, H - 0.5);
        vec2 cell = (hi - lo) / vec2(cols, rows);
        vec2 q = (p - lo) / cell;
        vec2 id = floor(q);
        if (id.x >= 0.0 && id.y >= 0.0 && id.x < cols && id.y < rows) {
            vec2 f = (q - id) * cell;
            float bay = rect(f, vec2(0.25), cell - 0.25, aa);
            col = mix(col, vec3(0.08, 0.09, 0.1), bay);
            h -= 0.35 * bay;
            // drive caddy: a mesh front, the latch and its release button
            float mesh = rect(f, vec2(0.6, 0.5), vec2(cell.x * 0.45, cell.y - 0.5), aa) * step(0.5, fract(f.x * 2.2));
            col = mix(col, vec3(0.04), mesh * bay * 0.6);
            float handle = rect(f, vec2(cell.x * 0.5, cell.y * 0.3), vec2(cell.x - 1.8, cell.y * 0.68), aa);
            col = mix(col, base * 0.75 + 0.05, handle * bay);
            h += 0.5 * handle * bay;
            float empty = step(0.93, hash(id + v_custom.z * 17.0));
            col = mix(col, vec3(0.02), empty * bay);
            led(f, vec2(cell.x - 1.0, cell.y * 0.5), 0.32, green, lit * (1.0 - empty) * led_on(id, 4.0, 0.55), aa, col, emit);
        }
        // asset tag and vents to the right of the bays
        tag(p, vec2(hi.x + 1.5, 0.6), vec2(hi.x + 9.0, min(H - 0.6, 2.0)), aa, col, rough);
        float vents = rect(p, vec2(hi.x + 10.0, 0.8), vec2(76.0, H - 0.8), aa);
        float slots = smoothstep(0.35, 0.45, abs(fract(p.x * 0.55) - 0.5));
        col = mix(col, col * 0.3, vents * slots);
        h -= 0.25 * vents * slots;
        led(p, vec2(79.0, H - 1.4), 0.38, green, lit, aa, col, emit);
        led(p, vec2(79.0, max(H - 3.0, 1.2)), 0.32, hash(vec2(v_custom.z, 4.0)) < 0.06 ? blue : amber, lit * step(0.93, hash(vec2(v_custom.z, 9.0))) * led_on(vec2(9.0), 0.7, 0.5), aa, col, emit);
    } else if (model == 2) {
        // GPU server: honeycomb grille over the whole front
        vec2 g = p * vec2(0.9, 1.04);
        vec2 r2 = vec2(1.0, 1.732);
        vec2 a = mod(g, r2) - r2 * 0.5;
        vec2 b = mod(g - r2 * 0.5, r2) - r2 * 0.5;
        float d = min(length(a), length(b));
        float grille = rect(p, vec2(4.0, 1.0), vec2(72.0, H - 1.0), aa);
        float holes = grille * (1.0 - smoothstep(0.32, 0.42, d));
        col = mix(col, col * 0.2, holes);
        h -= 0.4 * holes;
        led(p, vec2(77.0, H - 2.0), 0.4, green, lit, aa, col, emit);
        led(p, vec2(77.0, H - 4.0), 0.4, green, lit * led_on(vec2(2.0, 5.0), 2.0, 0.4), aa, col, emit);
        tag(p, vec2(74.0, 1.0), vec2(80.0, 2.6), aa, col, rough);
    } else if (model == 4) {
        // blade chassis: 14 vertical blades with two LEDs each, power supplies along the bottom
        float cols = 14.0;
        vec2 lo = vec2(4.0, 5.0), hi = vec2(80.0, H - 1.0);
        vec2 cell = (hi - lo) / vec2(cols, 1.0);
        vec2 q = (p - lo) / cell;
        vec2 id = floor(q);
        if (id.x >= 0.0 && id.x < cols && id.y == 0.0) {
            vec2 f = (q - id) * cell;
            float blade = rect(f, vec2(0.2, 0.2), cell - 0.2, aa);
            col = mix(col, base * 0.6, blade);
            h += 0.2 * blade - 0.4 * (1.0 - blade);
            float grip = rect(f, vec2(cell.x * 0.3, 1.0), vec2(cell.x * 0.7, cell.y * 0.55), aa);
            col = mix(col, vec3(0.07), grip * blade);
            h -= 0.3 * grip * blade;
            float vent = rect(f, vec2(cell.x * 0.2, cell.y * 0.6), vec2(cell.x * 0.8, cell.y - 3.2), aa) * step(0.5, fract(f.y * 1.4));
            col = mix(col, vec3(0.04), vent * blade);
            led(f, vec2(cell.x * 0.5, cell.y - 1.2), 0.38, green, lit, aa, col, emit);
            led(f, vec2(cell.x * 0.5, cell.y - 2.4), 0.32, green, lit * led_on(id, 3.0, 0.5), aa, col, emit);
        }
        float psu = rect(p, vec2(4.0, 0.6), vec2(80.0, 4.4), aa);
        float psus = smoothstep(0.42, 0.48, abs(fract((p.x - 4.0) / 12.66) - 0.5));
        col = mix(col, vec3(0.12), psu * (1.0 - psus));
        h -= 0.3 * psu * psus;
        for (float i = 0.0; i < 6.0; i += 1.0) led(p, vec2(14.0 + i * 12.66, 2.5), 0.3, green, lit, aa, col, emit);
    } else if (model == 5) {
        // switch: 48 ports in two rows with a link LED each, SFP uplinks and a console port on the right
        vec2 lo = vec2(6.0, 0.35), hi = vec2(60.0, H - 0.35);
        vec2 cell = (hi - lo) / vec2(24.0, 2.0);
        vec2 q = (p - lo) / cell;
        vec2 id = floor(q);
        if (id.x >= 0.0 && id.y >= 0.0 && id.x < 24.0 && id.y < 2.0) {
            vec2 f = (q - id) * cell;
            float port = rect(f, vec2(0.3, 0.25), vec2(cell.x - 0.3, cell.y - 0.55), aa);
            col = mix(col, vec3(0.02), port);
            h -= 0.5 * port;
            float used = step(0.25, hash(id + floor(v_custom.z * 50.0)));
            led(f, vec2(cell.x * 0.5, cell.y - 0.28), 0.2, green, lit * used * led_on(id, 9.0, 0.35), aa, col, emit);
        }
        float sfp = rect(p, vec2(63.0, 0.6), vec2(74.0, H - 0.6), aa);
        float cages = smoothstep(0.4, 0.46, abs(fract((p.x - 63.0) / 2.75) - 0.5));
        col = mix(col, vec3(0.05), sfp * (1.0 - cages));
        h -= 0.5 * sfp * (1.0 - cages);
        float console = rect(p, vec2(75.5, 1.4), vec2(77.0, 3.0), aa);
        col = mix(col, vec3(0.08, 0.2, 0.45), console);
        led(p, vec2(79.0, H * 0.5), 0.35, green, lit, aa, col, emit);
    } else if (model == 7 || model == 14 || model == 15) {
        // 2U server behind a curved bezel: fine horizontal slots, a metal accent, a status light bar and a lock.
        // Hosting phase C: the hosting company's hypervisor nodes (14) carry a cyan bar and a cyan band along the bottom,
        // its gameservers (15) a violet bar with a soft violet glow under the bezel; both pulse faster when traffic peaks.
        if (model == 14) blue = vec3(0.25, 0.85, 1.0);
        if (model == 15) blue = vec3(0.72, 0.42, 1.0);
        float bz = rect(p, vec2(3.4, 0.4), vec2(80.6, H - 0.4), aa);
        float x01 = clamp((p.x - 3.4) / 77.2, 0.0, 1.0);
        h += bz * (0.4 + 0.6 * sin(3.14159 * x01));
        col = mix(col, base * 0.8, bz);
        float slots = rect(p, vec2(6.0, 1.0), vec2(69.0, H - 1.0), aa) * smoothstep(0.28, 0.36, abs(fract(p.y / 0.62) - 0.5));
        col = mix(col, vec3(0.025), slots);
        h -= 0.35 * slots;
        float accent = rect(p, vec2(70.5, 0.4), vec2(72.5, H - 0.4), aa);
        col = mix(col, vec3(0.72, 0.74, 0.76), accent);
        rough = mix(rough, 0.3, accent); metal = mix(metal, 0.9, accent);
        float bar = rect(p, vec2(75.6, 1.2), vec2(76.4, H - 1.2), aa);
        float pulse = blink > 0.5 ? 0.65 + 0.35 * sin(TIME * (model == 7 ? 1.3 : 1.3 + 4.0 * host_rate) + v_custom.z * 6.283) : 1.0;
        if (model != 7) {
            float band = rect(p, vec2(6.0, 0.45), vec2(69.0, 0.85), aa);
            col = mix(col, blue * 0.3, band);
            emit += blue * band * lit * (model == 15 ? 1.4 : 0.9) * pulse;
        }
        col = mix(col, blue * 0.3, bar);
        emit += blue * bar * lit * pulse * 1.6;
        float lock = disc(p, vec2(78.8, H * 0.5), 0.55, aa);
        col = mix(col, vec3(0.5), lock);
        col *= 1.0 - 0.7 * lock * rect(p, vec2(78.7, H * 0.5 - 0.35), vec2(78.9, H * 0.5 + 0.35), aa);
        h += 0.2 * lock;
    } else if (model == 8) {
        // 8U AI server: a wall of big fans over eight GPUs, NVMe bays and controls below
        float top = H * 0.3;
        vec2 lo = vec2(4.5, top + 0.6), hi = vec2(79.5, H - 0.8);
        vec2 cell = (hi - lo) / vec2(4.0, 2.0);
        vec2 q = (p - lo) / cell;
        vec2 id = floor(q);
        float panel = rect(p, lo - 0.3, hi + 0.3, aa);
        col = mix(col, base * 0.7, panel);
        if (id.x >= 0.0 && id.y >= 0.0 && id.x < 4.0 && id.y < 2.0) {
            vec2 c = lo + (id + 0.5) * cell;
            fan(p, c, min(cell.x, cell.y) * 0.45, aa, col, h);
            float corner = 0.0;
            for (float k = 0.0; k < 4.0; k += 1.0) {
                vec2 o = vec2(k < 2.0 ? -1.0 : 1.0, mod(k, 2.0) < 1.0 ? -1.0 : 1.0) * (cell * 0.5 - 0.8);
                corner += disc(p, c + o, 0.3, aa);
            }
            col = mix(col, vec3(0.5), corner);
        }
        // NVMe bays and a strip with the power button and management port
        vec2 blo = vec2(4.5, 1.0), bhi = vec2(62.0, top - 0.6);
        vec2 bcell = (bhi - blo) / vec2(8.0, 1.0);
        vec2 bq = (p - blo) / bcell;
        vec2 bid = floor(bq);
        if (bid.x >= 0.0 && bid.x < 8.0 && bid.y == 0.0) {
            vec2 f = (bq - bid) * bcell;
            float bay = rect(f, vec2(0.3), bcell - 0.3, aa);
            col = mix(col, vec3(0.07), bay);
            h -= 0.4 * bay;
            float latch = rect(f, vec2(bcell.x * 0.25, 0.8), vec2(bcell.x * 0.75, 2.0), aa);
            col = mix(col, base * 0.9, latch * bay);
            led(f, vec2(bcell.x * 0.5, bcell.y - 1.0), 0.32, green, lit * led_on(bid, 5.0, 0.5), aa, col, emit);
        }
        tag(p, vec2(64.0, 1.0), vec2(72.0, 3.0), aa, col, rough);
        float btn = disc(p, vec2(76.0, top - 2.5), 0.8, aa);
        col = mix(col, vec3(0.1), btn);
        h += 0.3 * btn;
        led(p, vec2(76.0, top - 2.5), 0.35, green, lit, aa, col, emit);
        led(p, vec2(79.0, top - 2.5), 0.3, blue, lit * step(0.9, hash(vec2(v_custom.z, 2.0))), aa, col, emit);
        float rj = rect(p, vec2(74.0, 1.0), vec2(78.0, 3.6), aa);
        col = mix(col, vec3(0.02), rj);
        h -= 0.4 * rj;
    } else if (model == 9) {
        // 4U JBOD: twelve 3.5 inch bays with blue activity lights, a status panel with a small display
        vec2 lo = vec2(4.0, 0.6), hi = vec2(70.0, H - 0.6);
        vec2 cell = (hi - lo) / vec2(4.0, 3.0);
        vec2 q = (p - lo) / cell;
        vec2 id = floor(q);
        if (id.x >= 0.0 && id.y >= 0.0 && id.x < 4.0 && id.y < 3.0) {
            vec2 f = (q - id) * cell;
            float bay = rect(f, vec2(0.3), cell - 0.3, aa);
            col = mix(col, vec3(0.1, 0.105, 0.11), bay);
            h -= 0.4 * bay;
            float grille = rect(f, vec2(1.0, 0.8), vec2(cell.x * 0.62, cell.y - 0.8), aa) * smoothstep(0.3, 0.4, abs(fract(f.x * 1.6) - 0.5));
            col = mix(col, vec3(0.03), grille * bay);
            float latch = rect(f, vec2(cell.x * 0.68, cell.y * 0.25), vec2(cell.x - 1.2, cell.y * 0.75), aa);
            col = mix(col, base * 0.85 + 0.06, latch * bay);
            h += 0.6 * latch * bay;
            led(f, vec2(cell.x - 0.7, cell.y * 0.5 + 1.0), 0.3, blue, lit * led_on(id, 3.0, 0.6), aa, col, emit);
            led(f, vec2(cell.x - 0.7, cell.y * 0.5 - 1.0), 0.3, green, lit, aa, col, emit);
        }
        float lcd = rect(p, vec2(72.0, H - 6.0), vec2(80.0, H - 2.5), aa);
        col = mix(col, vec3(0.02, 0.05, 0.08), lcd);
        float chars = step(0.5, hash(floor(vec2(p.x * 1.5, p.y * 2.0)) + floor(TIME * 0.5 * blink))) * step(0.3, fract(p.y * 2.0));
        emit += vec3(0.3, 0.75, 1.0) * lcd * lit * (0.25 + 0.6 * chars);
        led(p, vec2(74.0, 2.0), 0.4, green, lit, aa, col, emit);
        led(p, vec2(77.0, 2.0), 0.4, amber, lit * step(0.95, hash(vec2(v_custom.z, 7.0))), aa, col, emit);
    } else if (model == 10) {
        // patch panel: a white label strip over 24 keystone ports
        float label = rect(p, vec2(5.0, H - 1.45), vec2(79.0, H - 0.35), aa);
        col = mix(col, vec3(0.85, 0.86, 0.84), label);
        float ticks = label * step(0.85, fract((p.x - 5.0) / 3.083)) * 0.6;
        col = mix(col, vec3(0.1), ticks);
        vec2 lo = vec2(5.0, 0.4), hi = vec2(79.0, H - 1.7);
        vec2 cell = (hi - lo) / vec2(24.0, 1.0);
        vec2 q = (p - lo) / cell;
        vec2 id = floor(q);
        if (id.x >= 0.0 && id.x < 24.0 && id.y == 0.0) {
            vec2 f = (q - id) * cell;
            float jack = rect(f, vec2(0.45, 0.1), cell - vec2(0.45, 0.1), aa);
            float tint = hash(id + 5.0);
            vec3 kc = tint < 0.7 ? vec3(0.04) : (tint < 0.85 ? vec3(0.1, 0.25, 0.6) : vec3(0.7, 0.6, 0.1));
            col = mix(col, kc, jack);
            float hole = rect(f, vec2(0.75, 0.35), cell - vec2(0.75, 0.5), aa);
            col = mix(col, vec3(0.01), hole);
            h -= 0.2 * jack + 0.4 * hole;
        }
    } else if (model == 11) {
        // horizontal cable manager: plastic fingers with patch cords running through the slots between them
        col = base * 0.8;
        vec2 lo = vec2(4.0, 0.3), hi = vec2(80.0, H - 0.3);
        float c = (p.x - lo.x) / 7.6;
        float fx = fract(c) * 7.6;
        float inside = rect(p, lo, hi, aa);
        float finger = inside * rect(vec2(fx, p.y), vec2(2.8, 0.3), vec2(4.8, H - 0.3), aa);
        float slot = inside * (1.0 - finger);
        float band = floor(p.y / 0.42);
        float cr = hash(vec2(band, floor(c)));
        vec3 cord = cr < 0.6 ? vec3(0.1, 0.3, 0.75) : (cr < 0.8 ? vec3(0.55) : vec3(0.85, 0.7, 0.1));
        float strand = smoothstep(0.05, 0.25, abs(fract(p.y / 0.42) - 0.5) * 2.0) * step(0.35, hash(vec2(band, 3.0)));
        col = mix(col, mix(vec3(0.015), cord * 0.7, strand), slot);
        col = mix(col, vec3(0.06), finger);
        h += finger * 1.0 - slot * (0.5 - 0.3 * strand);
    } else if (model == 12) {
        // rack UPS: a backlit display, four buttons, status lights and a perforated grille
        float lcd = rect(p, vec2(5.0, 2.0), vec2(22.0, H - 1.6), aa);
        col = mix(col, vec3(0.02, 0.04, 0.07), lcd);
        h -= 0.2 * lcd;
        float rows = step(0.35, fract(p.y / 1.1)) * step(0.4, hash(floor(vec2(p.x * 1.2, p.y / 1.1)) + floor(TIME * 0.3 * blink)));
        emit += vec3(0.35, 0.72, 1.0) * lcd * lit * (0.2 + 0.7 * rows * rect(p, vec2(6.0, 2.6), vec2(21.0, H - 2.2), aa));
        for (float i = 0.0; i < 4.0; i += 1.0) {
            float b = disc(p, vec2(25.5 + i * 2.6, 3.0), 0.8, aa);
            col = mix(col, vec3(0.12), b);
            h += 0.4 * b;
        }
        led(p, vec2(26.0, H - 2.0), 0.4, green, lit, aa, col, emit);
        led(p, vec2(29.0, H - 2.0), 0.4, amber, 0.0, aa, col, emit);
        led(p, vec2(32.0, H - 2.0), 0.4, vec3(1.0, 0.25, 0.2), 0.0, aa, col, emit);
        vec2 g = (p - vec2(40.0, 1.0)) / 0.9;
        float perf = rect(p, vec2(40.0, 1.0), vec2(80.0, H - 1.0), aa) * disc(fract(g), vec2(0.5), 0.3, aa / 0.9);
        col = mix(col, vec3(0.02), perf);
        h -= 0.3 * perf;
        tag(p, vec2(34.5, 1.0), vec2(38.5, 2.6), aa, col, rough);
    } else if (model == 13) {
        // KVM console drawer: a long pull handle, a release catch and a power light
        float hd = rect(p, vec2(20.0, 0.8), vec2(64.0, H - 0.8), aa);
        col = mix(col, vec3(0.5, 0.52, 0.55), hd);
        rough = mix(rough, 0.3, hd); metal = mix(metal, 0.9, hd);
        h += 0.9 * hd;
        float lip = rect(p, vec2(21.0, 0.8), vec2(63.0, 1.4), aa);
        col *= 1.0 - 0.5 * lip;
        float catchp = rect(p, vec2(8.0, 1.2), vec2(12.0, H - 1.2), aa);
        col = mix(col, vec3(0.08), catchp);
        h -= 0.3 * catchp;
        led(p, vec2(79.0, H * 0.5), 0.35, green, lit, aa, col, emit);
    } else {
        // blank panel: two pressed ribs
        float rib = smoothstep(0.42, 0.5, abs(fract(p.y / max(H, 0.01) * 2.0) - 0.5)) * rect(p, vec2(3.0, -1.0), vec2(81.0, H + 1.0), aa);
        col *= 1.0 - 0.15 * rib;
        h += 0.3 * rib;
    }

    ALBEDO = col;
    ROUGHNESS = rough;
    METALLIC = metal;
    EMISSION = emit;
    vec3 n = NORMAL;
    bump(h, n, VERTEX);
    NORMAL = n;
}
";

    const string RearCode = @"
// a hot-plug power supply: fan grille, handle, the socket the cord goes into and a status LED
void psu(vec2 p, vec2 lo, vec2 hi, float lit, vec2 aa, inout vec3 col, inout vec3 emit, inout float h) {
    float m = rect(p, lo, hi, aa);
    col = mix(col, vec3(0.12, 0.125, 0.13), m);
    h += 0.2 * m - 0.3 * (1.0 - rect(p, lo + 0.2, hi - 0.2, aa)) * m;
    float r = min((hi.y - lo.y) * 0.4, 2.2);
    fan(p, vec2(lo.x + r + 0.6, (lo.y + hi.y) * 0.5), r, aa, col, h);
    vec2 sc = vec2((lo.x + hi.x) * 0.5 + 1.0, (lo.y + hi.y) * 0.5);
    float sock = rect(p, sc - vec2(1.1, 0.7), sc + vec2(1.1, 0.7), aa);
    col = mix(col, vec3(0.02), sock);
    h -= 0.3 * sock;
    float handle = rect(p, vec2(hi.x - 1.2, lo.y + 0.4), vec2(hi.x - 0.4, hi.y - 0.4), aa);
    col = mix(col, vec3(0.25), handle);
    h += 0.6 * handle;
    led(p, vec2(hi.x - 2.0, hi.y - 0.7), 0.3, vec3(0.25, 1.0, 0.4), lit, aa, col, emit);
}

void rj45(vec2 p, vec2 c, vec2 id, float lit, vec2 aa, inout vec3 col, inout vec3 emit, inout float h) {
    float port = rect(p, c - vec2(0.8, 0.65), c + vec2(0.8, 0.65), aa);
    col = mix(col, vec3(0.015), port);
    h -= 0.5 * port;
    led(p, c + vec2(-0.55, 0.45), 0.16, vec3(0.25, 1.0, 0.4), lit * led_on(id, 8.0, 0.4), aa, col, emit);
    led(p, c + vec2(0.55, 0.45), 0.16, vec3(1.0, 0.62, 0.12), lit, aa, col, emit);
}

void fragment() {
    int model = int(v_custom.x + 0.5);
    float units = v_custom.y;
    float lit = v_custom.w > 0.5 ? 1.0 : 0.0;
    float H = units * 4.45;
    vec2 p = vec2(UV.x * 84.0, (1.0 - UV.y) * H);
    vec2 aa = max(fwidth(p) * 0.7, vec2(0.02));
    vec3 col = mix(COLOR.rgb, vec3(0.16, 0.17, 0.18), 0.6);
    vec3 emit = vec3(0.0);
    float h = 0.0;
    float inner = rect(p, vec2(2.6, 0.2), vec2(81.4, H - 0.2), aa);
    col *= mix(0.15, 1.0, inner);
    h -= 0.5 * (1.0 - inner);
    // a chassis vent pattern everywhere that is not a part
    float perf = disc(fract(p / 0.7), vec2(0.5), 0.22, aa / 0.7) * inner;

    if (model == 0 || model == 1 || model == 3 || model == 7 || model == 9 || model == 13 || model == 14 || model == 15) {
        float ph = min(H - 0.6, 4.0);
        psu(p, vec2(3.0, 0.3), vec2(15.0, 0.3 + ph), lit, aa, col, emit, h);
        psu(p, vec2(69.0, 0.3), vec2(81.0, 0.3 + ph), lit, aa, col, emit, h);
        // on-board ports: VGA, two USB, four network ports and the management port
        float vga = rect(p, vec2(21.5, 1.2), vec2(26.0, 2.8), aa);
        col = mix(col, vec3(0.1, 0.15, 0.4), vga);
        for (float i = 0.0; i < 2.0; i += 1.0) col = mix(col, vec3(0.02), rect(p, vec2(28.0 + i * 2.2, 1.4), vec2(29.6 + i * 2.2, 2.2), aa));
        for (float i = 0.0; i < 4.0; i += 1.0) rj45(p, vec2(37.2 + i * 2.6, 1.6), vec2(i, 1.0), lit, aa, col, emit, h);
        rj45(p, vec2(50.0, 1.6), vec2(9.0), lit, aa, col, emit, h);
        led(p, vec2(54.0, 1.8), 0.3, vec3(0.3, 0.6, 1.0), lit * step(0.92, hash(vec2(v_custom.z, 2.0))), aa, col, emit);
        // PCIe brackets above in the bigger boxes, some with a network card
        if (units > 1.5) {
            vec2 lo = vec2(17.0, 3.6), hi = vec2(67.0, H - 0.6);
            float c = floor((p.x - lo.x) / 5.0);
            float fx = (p.x - lo.x) - c * 5.0;
            float slot = rect(p, lo, hi, aa) * rect(vec2(fx, p.y), vec2(0.3, lo.y), vec2(4.7, hi.y), aa);
            col = mix(col, vec3(0.2), slot);
            h += 0.15 * slot;
            float card = step(0.6, hash(vec2(c, v_custom.z * 7.0)));
            float sfp = slot * card * rect(vec2(fx, p.y), vec2(1.2, lo.y + 0.5), vec2(3.8, lo.y + 2.0), aa);
            col = mix(col, vec3(0.04), sfp);
            h -= 0.5 * sfp;
        }
        perf *= 1.0 - rect(p, vec2(2.5, 0.0), vec2(16.0, H), aa) - rect(p, vec2(68.0, 0.0), vec2(82.0, H), aa);
    } else if (model == 5) {
        // switch: two power supplies, four fan modules, console and management ports
        psu(p, vec2(3.0, 0.3), vec2(15.0, H - 0.3), lit, aa, col, emit, h);
        psu(p, vec2(69.0, 0.3), vec2(81.0, H - 0.3), lit, aa, col, emit, h);
        for (float i = 0.0; i < 4.0; i += 1.0) fan(p, vec2(24.0 + i * 9.0, H * 0.5), 1.7, aa, col, h);
        rj45(p, vec2(60.0, H * 0.5), vec2(3.0), lit, aa, col, emit, h);
        float con = rect(p, vec2(63.0, 1.2), vec2(65.6, 3.0), aa);
        col = mix(col, vec3(0.08, 0.2, 0.45), con);
        perf = 0.0;
    } else if (model == 4) {
        // blade chassis: six power supplies along the bottom, a wall of fans, two I/O modules with uplinks
        for (float i = 0.0; i < 6.0; i += 1.0) {
            float cx = i < 3.0 ? 10.0 + i * 10.0 : 54.0 + (i - 3.0) * 10.0;
            psu(p, vec2(cx - 4.6, 1.0), vec2(cx + 4.6, 7.0), lit, aa, col, emit, h);
        }
        for (float i = 0.0; i < 5.0; i += 1.0)
            for (float j = 0.0; j < 2.0; j += 1.0) {
                float cx = i < 2.5 ? 8.0 + i * 11.0 : 54.0 + (i - 3.0) * 11.0;
                if (i == 2.0) continue;
                fan(p, vec2(cx + (i < 2.5 ? 0.0 : 3.0), 13.0 + j * 9.0), 4.0, aa, col, h);
            }
        for (float k = 0.0; k < 2.0; k += 1.0) {
            float x0 = 35.0 + k * 7.5;
            float io = rect(p, vec2(x0, 9.0), vec2(x0 + 6.5, H - 2.0), aa);
            col = mix(col, vec3(0.1), io);
            h += 0.2 * io;
            for (float i = 0.0; i < 4.0; i += 1.0) rj45(p, vec2(x0 + 3.25, 14.0 + i * 3.5), vec2(k, i), lit, aa, col, emit, h);
        }
        perf *= 0.3;
    } else if (model == 2 || model == 8) {
        // GPU servers: a fan wall and power supplies
        float rows = model == 8 ? 2.0 : 1.0;
        float top = model == 8 ? H * 0.3 : 0.0;
        for (float j = 0.0; j < 2.0; j += 1.0) {
            if (j >= rows) break;
            float cy = top + (H - top) * (j + 0.5) / rows;
            for (float i = 0.0; i < 5.0; i += 1.0) fan(p, vec2(20.0 + i * 11.0, cy), min((H - top) / rows * 0.42, 4.8), aa, col, h);
        }
        if (model == 8) {
            for (float i = 0.0; i < 4.0; i += 1.0) psu(p, vec2(3.0 + i * 20.0, 0.6), vec2(18.0 + i * 20.0, top - 0.6), lit, aa, col, emit, h);
        } else {
            psu(p, vec2(3.0, 0.3), vec2(13.0, H - 0.3), lit, aa, col, emit, h);
            psu(p, vec2(71.0, 0.3), vec2(81.0, H - 0.3), lit, aa, col, emit, h);
        }
        perf *= 0.4;
    } else if (model == 12) {
        // UPS: a row of outlets, the battery pack connector and a fan
        for (float i = 0.0; i < 8.0; i += 1.0) {
            float o = rect(p, vec2(30.0 + i * 5.5, 2.2), vec2(33.6 + i * 5.5, 5.2), aa);
            col = mix(col, vec3(0.03), o);
            h -= 0.4 * o;
        }
        float bat = rect(p, vec2(6.0, 2.0), vec2(14.0, 6.0), aa);
        col = mix(col, vec3(0.45, 0.1, 0.08), bat);
        fan(p, vec2(21.0, H * 0.5), 3.2, aa, col, h);
        perf = 0.0;
    } else {
        perf = 0.0;
        col *= 0.6;
    }
    col = mix(col, vec3(0.02), perf * 0.8);
    h -= 0.2 * perf;
    ALBEDO = col;
    ROUGHNESS = 0.6;
    METALLIC = 0.3;
    EMISSION = emit;
    vec3 n = NORMAL;
    bump(h, n, VERTEX);
    NORMAL = n;
}
";

    const string RailCode = @"
shader_type spatial;
render_mode cull_back;
varying vec3 lp;
void vertex() { lp = VERTEX; }
void fragment() {
    vec2 aa = max(fwidth(lp.xy) * 0.7, vec2(0.0003));
    float u = (lp.y - 0.11) / 0.0445;
    float f = fract(u);
    float x = abs(abs(lp.x) - 0.405);
    // three square cage-nut holes per U
    float d = min(min(abs(f - 0.1667), abs(f - 0.5)), abs(f - 0.8333)) * 0.0445;
    float hole = (1.0 - smoothstep(0.0045 - aa.y, 0.0045 + aa.y, d)) * (1.0 - smoothstep(0.0048 - aa.x, 0.0048 + aa.x, x));
    // a printed tick at every U on the outer edge
    float tick = (1.0 - smoothstep(0.0, 0.0012 + aa.y, abs(f) * 0.0445)) * smoothstep(0.009, 0.01, x) * (1.0 - smoothstep(0.013, 0.014, x));
    vec3 c = vec3(0.11, 0.115, 0.12);
    c = mix(c, vec3(0.75), tick);
    c = mix(c, vec3(0.005), hole);
    ALBEDO = c;
    METALLIC = 0.6 * (1.0 - hole);
    ROUGHNESS = 0.45;
}
";

    const string LabelCode = @"
shader_type spatial;
render_mode cull_back;
varying flat vec4 v_chars;
void vertex() { v_chars = INSTANCE_CUSTOM; }
const int GLYPH[37] = int[](31599, 11415, 29671, 29647, 23497, 31183, 31215, 29257, 31727, 31695, 11245, 27566, 14627, 27502,
    31143, 31140, 14699, 23533, 29847, 4714, 23469, 18727, 24557, 27501, 11114, 27556, 11123, 27565, 14478, 29842, 23407,
    23402, 23549, 23213, 23186, 29351, 448);
void fragment() {
    // a white printed label in a black holder; four characters in a 3 x 5 dot font
    vec2 uv = vec2(UV.x, UV.y);
    float holder = step(uv.x, 0.04) + step(0.96, uv.x) + step(uv.y, 0.1) + step(0.9, uv.y);
    vec2 t = (uv - vec2(0.12, 0.2)) / vec2(0.76, 0.6);
    float ink = 0.0;
    if (t.x >= 0.0 && t.x < 1.0 && t.y >= 0.0 && t.y < 1.0) {
        float cx = t.x * 15.0;
        int ch = int(cx / 4.0);
        float gx = cx - float(ch) * 4.0;
        if (gx < 3.0) {
            int col = int(gx);
            int row = int(t.y * 5.0);
            int g = GLYPH[clamp(int(v_chars[ch] + 0.5), 0, 36)];
            ink = float((g >> ((4 - row) * 3 + (2 - col))) & 1);
        }
    }
    vec3 c = mix(vec3(0.9, 0.91, 0.88), vec3(0.04), ink);
    c = mix(c, vec3(0.03), clamp(holder, 0.0, 1.0));
    ALBEDO = c;
    ROUGHNESS = 0.7;
}
";
}
