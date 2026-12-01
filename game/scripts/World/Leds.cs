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
    static ShaderMaterial _port, _amber, _status;
    static Shader _shader;

    /// <summary>Data port activity: green, flickers on and off at random like traffic.</summary>
    public static ShaderMaterial Port => _port ??= Make(Brand.Ok, 11f, 0.42f, 0f);

    /// <summary>Data port activity on a link that is busy or negotiating: amber, flickers.</summary>
    public static ShaderMaterial PortAmber => _amber ??= Make(new Color("#ffb23e"), 7f, 0.5f, 0f);

    /// <summary>Status LED: steady green with a slow, soft heartbeat.</summary>
    public static ShaderMaterial Status => _status ??= Make(Brand.Ok, 0.6f, 0.0f, 1f);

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
