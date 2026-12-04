using DatacenterArchitect.Core;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Blinking LEDs on network gear and tap-off boxes, all in a shader so a hall full of switches costs no C# per frame.
/// The Blender kit (<c>led()</c> in tools/models/blender/kit.py) writes a random phase and speed into each LED's UVs;
/// the shader adds the object's world position so two identical routers never blink in step.
/// </summary>
public static class Leds
{
    static ShaderMaterial _port, _amber, _status, _burnIn, _wave, _beacon;
    static Shader _shader;

    /// <summary>Data port activity: green, flickers on and off at random like traffic.</summary>
    public static ShaderMaterial Port => _port ??= Make(Brand.Ok, 11f, 0.42f, 0f);

    /// <summary>Data port activity on a link that is busy or negotiating: amber, flickers.</summary>
    public static ShaderMaterial PortAmber => _amber ??= Make(new Color("#ffb23e"), 7f, 0.5f, 0f);

    /// <summary>Multi-site M3: the wavelength colour of the backbone (DWDM cabinets, the map's light pulses).</summary>
    public static readonly Color Violet = new("#b873ff");

    /// <summary>A locked wavelength on a DWDM card: violet, a calm slow pulse with now and then a flicker of traffic.</summary>
    public static ShaderMaterial Wave => _wave ??= Make(Violet, 2.2f, 0.18f, 0.6f);

    /// <summary>Status LED: steady green with a slow, soft heartbeat.</summary>
    public static ShaderMaterial Status => _status ??= Make(Brand.Ok, 0.6f, 0.0f, 1f);

    /// <summary>
    /// Hosting phase C: the test LED of a server on a burn-in shelf. A batch is loaded (all dark), every LED goes red, then
    /// they turn green one by one in their slot order (UV.x) as the servers pass; now and then one stays red and blinks: a
    /// dud for the warehouse. Each shelf runs its own cycle (world position).
    /// </summary>
    public static ShaderMaterial BurnIn => _burnIn ??= new ShaderMaterial { Shader = new Shader { Code = BurnInCode } };

    /// <summary>
    /// Multi-site M4: the blue lights of a fire engine: a double flash, left and right half out of step (local x of the
    /// light bar via the world position), bright enough to bloom at night.
    /// </summary>
    public static ShaderMaterial Beacon => _beacon ??= new ShaderMaterial { Shader = new Shader { Code = BeaconCode } };

    const string BeaconCode = @"
shader_type spatial;
render_mode cull_back;

void fragment() {
    vec3 wp = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz - NODE_POSITION_WORLD;
    float side = step(0.0, dot(wp, vec3(1.0, 0.0, 0.37)));
    float t = fract(TIME * 1.4 + side * 0.5);
    float on = step(t, 0.08) + step(0.16, t) * step(t, 0.24);
    vec3 blue = vec3(0.15, 0.4, 1.0);
    ALBEDO = blue * 0.3;
    ROUGHNESS = 0.2;
    EMISSION = blue * mix(0.15, 6.0, on);
}
";

    const string BurnInCode = @"
shader_type spatial;
render_mode cull_back;
uniform float period = 75.0;

float hash(float n) { return fract(sin(n) * 43758.5453123); }

void fragment() {
    float seed = fract(dot(NODE_POSITION_WORLD, vec3(0.137, 0.291, 0.317)));
    float cyc = TIME / period + seed;
    float batch = floor(cyc);
    float t = fract(cyc);
    float loaded = step(0.06, t);
    float pass = step(0.22 + UV.x * 0.68, t);
    float dud = step(0.93, hash(batch * 7.31 + UV.x * 113.0 + seed * 17.0));
    vec3 red = vec3(1.0, 0.2, 0.14);
    vec3 green = vec3(0.37, 0.86, 0.55);
    vec3 c = mix(red, green, pass * (1.0 - dud));
    float on = loaded * (dud > 0.5 && pass > 0.5 ? step(0.5, fract(TIME * 1.6 + UV.y)) : 1.0);
    ALBEDO = c * 0.25;
    ROUGHNESS = 0.3;
    EMISSION = c * mix(0.05, 3.0, on);
}
";

    static ShaderMaterial Make(Color c, float rate, float duty, float steady)
    {
        var m = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
        m.SetShaderParameter("led", c);
        m.SetShaderParameter("rate", rate);
        m.SetShaderParameter("duty", duty);
        m.SetShaderParameter("steady", steady);
        return m;
    }

    const string Code = @"
shader_type spatial;
render_mode cull_back;
uniform vec4 led : source_color = vec4(0.37, 0.83, 0.6, 1.0);
uniform float rate = 10.0;
uniform float duty = 0.4;
uniform float steady = 0.0;

float hash(float n) { return fract(sin(n) * 43758.5453123); }

void fragment() {
    float seed = UV.x * 97.0 + dot(NODE_POSITION_WORLD, vec3(1.37, 2.91, 3.17));
    float speed = rate * (0.6 + UV.y * 0.8);
    float tick = floor(TIME * speed + seed * 13.0);
    // traffic: random on/off per tick; status: almost always on with a slow breathing glow
    float on = step(duty, hash(tick + seed * 7.0));
    float breathe = 0.75 + 0.25 * sin(TIME * rate * 6.2831 + seed * 6.2831);
    float k = mix(on, breathe, steady);
    ALBEDO = led.rgb * 0.25;
    ROUGHNESS = 0.3;
    EMISSION = led.rgb * mix(0.08, 3.2, k);
}
";
}
