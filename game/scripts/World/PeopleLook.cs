using System.Collections.Generic;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>What a piece of clothing carries on top of its colour (see <see cref="PeopleLook.Cloth"/>).</summary>
public enum Trim
{
    /// <summary>Plain fabric.</summary>
    None,
    /// <summary>Fluorescent hi-vis vest with two retro-reflective bands and shoulder braces (Band: lower y, upper y, brace x).</summary>
    HiVis,
    /// <summary>Trousers with a work belt and a buckle at the top (Band: belt bottom y, belt top y).</summary>
    Belt,
    /// <summary>Security shirt: "SECURITY" printed across the back and darker shoulder epaulettes (Band: text centre y).</summary>
    Security,
    /// <summary>Kitchen whites: a dark bib apron over the front (Band: apron bottom y, top y) .</summary>
    Apron,
    /// <summary>Chef's check trousers (small black and white houndstooth-like checks).</summary>
    Check,
    /// <summary>Hair: fine strands along the head and a soft sheen.</summary>
    Hair,
}

/// <summary>
/// HD looks of the people (people segment pass, 2026-12-01): fabric with a fine weave, soft folds and a little
/// sheen on the edges; hi-vis vests with reflective bands, work belts, the security print on the guards' backs,
/// aprons and chef's checks; skin with warm light bleeding through at the edges, blush and (for some men)
/// stubble or a beard; hair with strands. All in model space of the skinned mesh (the skinning runs before the
/// vertex shader, so a torso pattern stays put while arms swing), no textures or UVs needed. Materials are shared
/// by colour, so a crowd stays a handful of materials.
/// </summary>
public static class PeopleLook
{
    static Shader _cloth, _skin;
    static readonly Dictionary<(Color, float, Trim, Vector4, Color), ShaderMaterial> Cloths = new();
    static readonly Dictionary<(Color, float, Color), ShaderMaterial> Skins = new();

    /// <summary>A fabric (or hair) material of this colour and trim; <paramref name="band"/> and <paramref name="trimColor"/> per <see cref="Trim"/>.</summary>
    public static ShaderMaterial Cloth(Color c, Trim trim = Trim.None, Vector4 band = default, Color? trimColor = null, float rough = 0.85f)
    {
        var tc = trimColor ?? new Color("#c9cdd2");
        var key = (c, rough, trim, band, tc);
        if (Cloths.TryGetValue(key, out var m)) return m;
        m = new ShaderMaterial { Shader = _cloth ??= new Shader { Code = ClothCode } };
        m.SetShaderParameter("base", c);
        m.SetShaderParameter("rough", rough);
        m.SetShaderParameter("trim", (int)trim);
        m.SetShaderParameter("band", band);
        m.SetShaderParameter("trim_col", tc);
        Cloths[key] = m;
        return m;
    }

    /// <summary>Skin of this tone; <paramref name="beard"/> 0 = clean shaven, 0.4 stubble, 1 full beard in <paramref name="beardColor"/>.</summary>
    public static ShaderMaterial Skin(Color c, float beard, Color beardColor)
    {
        beard = Mathf.Snapped(beard, 0.1f);
        var key = (c, beard, beardColor);
        if (Skins.TryGetValue(key, out var m)) return m;
        m = new ShaderMaterial { Shader = _skin ??= new Shader { Code = SkinCode } };
        m.SetShaderParameter("base", c);
        m.SetShaderParameter("beard", beard);
        m.SetShaderParameter("beard_col", beardColor);
        Skins[key] = m;
        return m;
    }

    const string Noise = """
float h3(vec3 p) { p = fract(p * 0.3183099 + 0.1); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float n3(vec3 x) {
    vec3 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mix(h3(i), h3(i + vec3(1, 0, 0)), f.x), mix(h3(i + vec3(0, 1, 0)), h3(i + vec3(1, 1, 0)), f.x), f.y),
               mix(mix(h3(i + vec3(0, 0, 1)), h3(i + vec3(1, 0, 1)), f.x), mix(h3(i + vec3(0, 1, 1)), h3(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}
""";

    const string ClothCode = """
shader_type spatial;
render_mode cull_back;
uniform vec3 base : source_color = vec3(0.5);
uniform vec3 trim_col : source_color = vec3(0.8);
uniform float rough = 0.85;
uniform int trim = 0;
uniform vec4 band = vec4(0.0);
varying vec3 mp;
varying vec3 mn;
""" + Noise + """
// 3x5 letters of "SECURITY", rows top to bottom, 3 bits a row
const int GLYPH[8] = int[8](31183, 31207, 31015, 23407, 27565, 29847, 29842, 23186);
float glyph(int g, vec2 c) {
    if (c.x < 0.0 || c.x >= 3.0 || c.y < 0.0 || c.y >= 5.0) return 0.0;
    int bit = (4 - int(c.y)) * 3 + (2 - int(c.x));
    return float((GLYPH[g] >> bit) & 1);
}
void vertex() { mp = VERTEX; mn = NORMAL; }
void fragment() {
    vec3 col = base;
    float r = rough, met = 0.0;
    vec3 emit = vec3(0.0);
    // fabric: soft mottling and folds, a fine weave that fades out before it can shimmer
    float fold = n3(mp * vec3(9.0, 4.0, 9.0));
    float fine = clamp(1.0 - length(fwidth(mp)) * 260.0, 0.0, 1.0);
    float weave = (sin(mp.x * 1400.0 + mp.z * 900.0) * sin(mp.y * 1400.0)) * 0.5 + 0.5;
    if (trim == 6) {
        // hair: strands running down the head, darker roots in the gaps
        float strand = n3(vec3(mp.x * 260.0, mp.y * 18.0, mp.z * 260.0));
        col *= 0.78 + 0.34 * strand * fine + 0.12 * (1.0 - fine);
        r = 0.5;
    } else {
        col *= 0.9 + 0.14 * fold + 0.06 * (weave - 0.5) * fine;
    }
    if (trim == 1) {
        // hi-vis: fluorescent base, two silver bands round the body and braces over the shoulders
        float b = min(abs(mp.y - band.x), abs(mp.y - band.y));
        float brace = mp.y > band.y ? abs(abs(mp.x) - band.z) : 1.0;
        float on = 1.0 - smoothstep(0.019, 0.023, min(b, brace));
        emit = base * 0.16 * (1.0 - on);
        col = mix(col, trim_col * (0.92 + 0.08 * weave * fine), on);
        r = mix(r, 0.28, on); met = mix(0.0, 0.45, on);
        emit += trim_col * 0.08 * on;
    } else if (trim == 2) {
        // work belt with a buckle at the front
        float on = step(band.x, mp.y) * step(mp.y, band.y);
        col = mix(col, vec3(0.07, 0.055, 0.045), on);
        r = mix(r, 0.45, on);
        float buckle = on * step(abs(mp.x), 0.022) * step(0.0, mn.z);
        col = mix(col, vec3(0.62, 0.6, 0.55), buckle); met = mix(met, 0.9, buckle); r = mix(r, 0.3, buckle);
    } else if (trim == 3) {
        // SECURITY across the back in reflective print, epaulettes darker
        if (mn.z < -0.35) {
            vec2 c = vec2((0.118 - mp.x) / 0.0074, (band.x + 0.031 - mp.y) / 0.0124);
            int li = int(floor(c.x / 4.0));
            float ink = (li >= 0 && li < 8) ? glyph(li, vec2(mod(c.x, 4.0), c.y)) : 0.0;
            col = mix(col, trim_col, ink); r = mix(r, 0.35, ink); emit += trim_col * 0.05 * ink;
        }
        float ep = step(band.x + 0.17, mp.y) * step(0.1, abs(mp.x)) * step(abs(mp.x), 0.2) * step(0.6, mn.y);
        col = mix(col, col * 0.45, ep);
    } else if (trim == 4) {
        // bib apron over the front, tied at the waist
        float on = step(band.x, mp.y) * step(mp.y, band.y) * smoothstep(-0.1, 0.25, mn.z);
        float bib = step(band.y - 0.25, mp.y) * step(0.11, abs(mp.x));
        on *= 1.0 - bib;
        col = mix(col, trim_col * (0.9 + 0.12 * fold), on);
    } else if (trim == 5) {
        vec2 c = floor(vec2(mp.x + mp.z, mp.y) * 110.0);
        float chk = mod(c.x + c.y, 2.0);
        col = mix(col, col * 0.22, chk * fine + 0.4 * (1.0 - fine));
    }
    // a little sheen on the edges, like cotton and wool catching the light
    float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
    ALBEDO = col + rim * 0.06 * (vec3(1.0) - col);
    ROUGHNESS = r;
    METALLIC = met;
    SPECULAR = 0.35;
    EMISSION = emit;
}
""";

    const string SkinCode = """
shader_type spatial;
render_mode cull_back;
uniform vec3 base : source_color = vec3(0.8, 0.6, 0.5);
uniform vec3 beard_col : source_color = vec3(0.15, 0.1, 0.08);
uniform float beard = 0.0;
varying vec3 mp;
varying vec3 mn;
""" + Noise + """
void vertex() { mp = VERTEX; mn = NORMAL; }
void fragment() {
    vec3 col = base;
    // warm blush on cheeks, nose and ears, slightly paler forehead
    float face = smoothstep(0.08, 0.14, mp.z) * smoothstep(1.52, 1.58, mp.y);
    float cheek = face * (1.0 - smoothstep(0.012, 0.03, abs(mp.y - 1.655))) * smoothstep(0.03, 0.05, abs(mp.x));
    col = mix(col, col * vec3(1.06, 0.86, 0.84), cheek * 0.55);
    col *= 0.96 + 0.08 * n3(mp * 60.0);
    // stubble or a beard on the jaw, chin and upper lip
    if (beard > 0.0) {
        float jaw = smoothstep(1.66, 1.635, mp.y) * smoothstep(1.535, 1.565, mp.y) * smoothstep(-0.02, 0.06, mp.z);
        float lip = (1.0 - smoothstep(0.006, 0.012, abs(mp.y - 1.632))) * smoothstep(0.13, 0.15, mp.z) * step(abs(mp.x), 0.035);
        float m = max(jaw, lip * step(0.5, beard));
        float grain = n3(mp * 900.0);
        float a = m * clamp(beard * 1.6 - 0.2 + (grain - 0.5) * 0.5, 0.0, 1.0) * (beard < 0.5 ? 0.55 : 0.95);
        col = mix(col, beard_col, a);
    }
    ALBEDO = col;
    ROUGHNESS = 0.58;
    SPECULAR = 0.32;
    // light bleeds red through ears and thin skin
    BACKLIGHT = base * vec3(0.55, 0.25, 0.18);
    float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.5);
    EMISSION = base * vec3(0.9, 0.4, 0.3) * rim * 0.06;
}
""";
}
