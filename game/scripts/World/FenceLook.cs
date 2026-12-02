using System.Collections.Generic;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Wire infill of fences and gates: the models carry one flat sheet (palette names chainlink and weldmesh in
/// tools/models/blender), and this shader draws the wires on it in the sheet's own coordinates, so a 1 m panel stays a
/// handful of triangles however fine the mesh. Close by every wire is crisp (twisted diamonds of chain link, the
/// 76 x 12.7 mm cells of 358 anti-climb weld mesh); further away the wires blend into the see-through grey haze a real
/// fence becomes, through hashed alpha, so it never shimmers into a solid wall. Shadows use the same pattern.
/// </summary>
public static class FenceLook
{
    const string Code = @"
shader_type spatial;
render_mode cull_disabled;
uniform vec4 wire_col : source_color;
uniform float metallic = 0.6;
uniform float rough = 0.45;
uniform vec2 cell = vec2(0.05, 0.05);   // wire spacing along the panel and up
uniform vec2 wire = vec2(0.0035, 0.0035); // wire thickness (vertical wires, horizontal wires)
uniform bool diamond = true;
global uniform float wx_snow;
global uniform float wx_wet;
varying vec2 p;
void vertex() { p = VERTEX.xy; }
float lines(float x, float spacing, float w) {
    float d = abs(fract(x / spacing + 0.5) - 0.5) * spacing;
    float fw = max(fwidth(x), 1e-5);
    // crisp wire up close; once a pixel spans several wires, their average cover (hashed alpha keeps it see-through)
    float near = 1.0 - smoothstep(w * 0.5 - fw * 0.5, w * 0.5 + fw * 0.5, d);
    return mix(min(1.0, w / spacing * 1.6), near, smoothstep(spacing * 0.5, spacing * 0.2, fw));
}
void fragment() {
    vec2 q = p;
    if (diamond) q = vec2(p.x + p.y, p.y - p.x) * 0.7071;
    float a = max(lines(q.x, cell.x, wire.x), lines(q.y, cell.y, wire.y));
    // chain link: the wires kink where they cross, a little brighter on the bends
    vec3 c = wire_col.rgb * (diamond ? 0.9 + 0.2 * step(0.5, fract(q.x / cell.x + q.y / cell.y)) : 1.0);
    // snow sticks on the wires a little, rain darkens them
    c = mix(c * (1.0 - wx_wet * 0.25), vec3(0.92, 0.94, 0.97), wx_snow * 0.35);
    ALBEDO = c;
    METALLIC = metallic;
    ROUGHNESS = mix(rough, rough * 0.6, wx_wet);
    ALPHA = clamp(a, 0.0, 1.0);
    ALPHA_HASH_SCALE = 1.0;
}";

    static Shader _shader;
    static readonly Dictionary<(string, Color), ShaderMaterial> Cache = new();

    /// <summary>The wire shader for the model material <paramref name="name"/> (chainlink or weldmesh) in the colour of <paramref name="m"/>.</summary>
    public static Material For(string name, Material m)
    {
        var col = m is BaseMaterial3D b ? b.AlbedoColor : new Color("#a8adad");
        if (Cache.TryGetValue((name, col), out var s)) return s;
        s = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
        s.SetShaderParameter("wire_col", col);
        if (name == "chainlink")
        {
            // 50 mm diamonds of 3.5 mm galvanised wire
            s.SetShaderParameter("cell", new Vector2(0.05f, 0.05f));
            s.SetShaderParameter("wire", new Vector2(0.0035f, 0.0035f));
            s.SetShaderParameter("diamond", true);
            s.SetShaderParameter("metallic", 0.7f);
        }
        else
        {
            // 358 mesh: vertical wires every 12.7 mm, horizontal every 76.2 mm, 4 mm wire, powder coated
            s.SetShaderParameter("cell", new Vector2(0.0127f, 0.0762f));
            s.SetShaderParameter("wire", new Vector2(0.004f, 0.004f));
            s.SetShaderParameter("diamond", false);
            s.SetShaderParameter("metallic", 0.1f);
            s.SetShaderParameter("rough", 0.55f);
        }
        return Cache[(name, col)] = s;
    }
}
