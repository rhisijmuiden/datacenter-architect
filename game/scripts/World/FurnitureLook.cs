using System.Collections.Generic;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Wood, fabric and leather of the furniture, drawn in a shader by palette name (tools/models/blender/furniture.py):
/// wood_* gets a grain with pores and a satin lacquer, cloth_* and fabric_* a melange weave with a soft sheen at the edge,
/// leather_* a fine pebble. Projected from the model itself, so no texture and no UVs; the pattern fades to the plain
/// colour where it would be finer than a pixel. Every piece is shifted by where it stands, so two desks side by side
/// do not share their grain. Nothing reads the node position, so the pieces still batch (WorldView.Batches).
/// </summary>
public static class FurnitureLook
{
    static readonly Dictionary<Material, ShaderMaterial> Done = new();
    static Shader _shader;

    public static Material For(string name, Material m)
    {
        var kind = name is "wood_light" or "wood_walnut" or "wood_leg" ? 0 : name.StartsWith("cloth_") || name.StartsWith("fabric_") ? 1 : name.StartsWith("leather_") ? 2 : -1;
        if (kind < 0 || m is not StandardMaterial3D src) return null;
        if (Done.TryGetValue(m, out var d)) return d;
        d = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code }, ResourceName = name };
        d.SetShaderParameter("kind", kind);
        d.SetShaderParameter("upright", name == "wood_leg");
        d.SetShaderParameter("base", src.AlbedoColor);
        d.SetShaderParameter("rough", src.Roughness);
        return Done[m] = d;
    }

    const string Code = """
shader_type spatial;
uniform int kind = 0;
uniform bool upright = false;
uniform vec3 base : source_color = vec3(0.5);
uniform float rough = 0.5;
varying vec3 lp;
varying vec3 ln;
varying flat float piece;

void vertex() {
    lp = VERTEX;
    ln = NORMAL;
    vec3 at = MODEL_MATRIX[3].xyz;
    piece = fract(sin(dot(floor(at.xz * 4.0 + 0.5), vec2(12.9898, 78.233))) * 43758.5453) * 40.0;
}

float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float n2(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(h(i), h(i + vec2(1.0, 0.0)), f.x), mix(h(i + vec2(0.0, 1.0)), h(i + vec2(1.0, 1.0)), f.x), f.y);
}

void fragment() {
    vec3 a = abs(ln);
    // the face the point lies on, with the long way of the piece (left to right) first
    vec2 p = a.y > a.x && a.y > a.z ? lp.xz : a.z > a.x ? lp.xy : lp.zy;
    if (upright) p = p.yx;
    float px = max(length(dFdx(p)), length(dFdy(p)));           // metres per pixel
    ROUGHNESS = rough;
    SPECULAR = 0.45;
    if (kind == 0) {
        p += vec2(piece, piece * 0.37);
        float wave = n2(p * vec2(1.6, 5.0)) * 2.2 + n2(p * vec2(4.0, 14.0)) * 0.6;
        float ring = 0.5 + 0.5 * sin((p.y * 42.0 + wave * 3.0) * 2.0);
        float grain = n2(vec2(p.x * 2.5, p.y * 130.0 + wave * 2.0));
        float pore = smoothstep(0.72, 0.95, n2(vec2(p.x * 14.0, p.y * 620.0))) * (1.0 - smoothstep(0.0006, 0.0025, px));
        float k = 1.0 - smoothstep(0.003, 0.02, px);
        vec3 c = base * (1.0 + k * (0.16 * (ring - 0.5) + 0.2 * (grain - 0.5)) + 0.1 * (n2(p * vec2(0.7, 2.0)) - 0.5));
        ALBEDO = c * (1.0 - 0.28 * pore);
        ROUGHNESS = clamp(rough + 0.1 * (0.5 - grain) * k + 0.15 * pore, 0.1, 1.0);
    } else if (kind == 1) {
        float k = 1.0 - smoothstep(0.0004, 0.0018, px);
        vec2 w = p * 320.0;
        float over = step(0.5, fract((floor(w.x) + floor(w.y)) * 0.5));
        float thread = mix(sin(fract(w.x) * 3.1416), sin(fract(w.y) * 3.1416), over);
        float mel = n2(p * 90.0 + piece) * 0.6 + n2(p * 260.0) * 0.4;
        float mk = 1.0 - smoothstep(0.003, 0.012, px);
        ALBEDO = base * (1.0 + mk * 0.35 * (mel - 0.5)) * mix(1.0, 0.72 + 0.4 * thread, k);
        ROUGHNESS = 0.96;
        SPECULAR = 0.2;
        float edge = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
        ALBEDO += base * edge * 0.5;
    } else {
        float k = 1.0 - smoothstep(0.0008, 0.004, px);
        float peb = n2(p * 420.0) * 0.6 + n2(p * 190.0) * 0.4;
        float worn = n2(p * 7.0 + piece);
        ALBEDO = base * (1.0 + 0.5 * (peb - 0.5) * k + 0.35 * (worn - 0.5));
        ROUGHNESS = clamp(rough + 0.25 * (0.5 - peb) * k + 0.15 * (worn - 0.5), 0.15, 1.0);
    }
}
""";
}
