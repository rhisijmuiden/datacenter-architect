using System;
using System.Collections.Generic;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Road vehicles from the own models (tools/models/blender/cars.py and vehicles.py): staff cars, EVs and the
/// delivery van, each with four separate wheels that spin with the distance driven and (front pair) steer into bends.
/// Lamps use one shared shader (<see cref="Lamps"/>); each vehicle drives its own head, tail, brake, indicator and
/// reversing lights through instance parameters, so a whole car park still shares a handful of materials.
/// </summary>
public static class Vehicles
{
    /// <summary>A car model: tyre radius, half width of the body, rear and front axle (z) and its wheel style.</summary>
    public sealed record Spec(string Model, float Radius, float HalfWidth, float RearAxle, float FrontAxle, string Wheel);

    public static readonly Dictionary<string, Spec> Cars = new()
    {
        ["car_hatch"] = new("car_hatch", 0.32f, 0.895f, -1.345f, 1.275f, "car_wheel"),
        ["car_sedan"] = new("car_sedan", 0.33f, 0.92f, -1.365f, 1.495f, "car_wheel_dark"),
        ["car_estate"] = new("car_estate", 0.33f, 0.915f, -1.43f, 1.4f, "car_wheel"),
        ["car_suv"] = new("car_suv", 0.37f, 0.94f, -1.36f, 1.39f, "car_wheel_dark"),
        ["car_ev"] = new("car_ev", 0.34f, 0.925f, -1.5f, 1.38f, "car_wheel_aero"),
        ["car_ev_suv"] = new("car_ev_suv", 0.36f, 0.93f, -1.33f, 1.44f, "car_wheel_aero"),
        ["van_delivery"] = new("van_delivery", 0.35f, 0.99f, -1.36f, 1.6f, "van_wheel"),
    };

    /// <summary>What commuters drive: mostly compacts and estates (it is the Netherlands), some saloons, SUVs and a van.</summary>
    public static readonly string[] Petrol = { "car_hatch", "car_estate", "car_sedan", "car_hatch", "car_suv", "car_estate", "van_delivery", "car_sedan", "car_hatch", "car_suv" };
    public static readonly string[] Electric = { "car_ev", "car_ev_suv", "car_ev", "car_ev_suv", "car_hatch" };

    /// <summary>Paint colours as they are spread over real car parks: white, black, greys and silver lead, a few colours.</summary>
    static readonly (Color c, float metal)[] Paints =
    {
        (new Color("#e9ebec"), 0.0f), (new Color("#111316"), 0.3f), (new Color("#5d6166"), 0.6f), (new Color("#a7abaf"), 0.75f),
        (new Color("#eef0f1"), 0.1f), (new Color("#1b2a44"), 0.55f), (new Color("#2b2e31"), 0.5f), (new Color("#8c1c1c"), 0.45f),
        (new Color("#c9ccce"), 0.7f), (new Color("#24392c"), 0.5f), (new Color("#0e0f11"), 0.0f), (new Color("#6f7d8c"), 0.55f),
        (new Color("#b8a48a"), 0.5f), (new Color("#2f5d8a"), 0.5f),
    };

    static readonly Dictionary<int, StandardMaterial3D> PaintCache = new();

    /// <summary>Clear-coated car paint: a sharp gloss layer over the (metallic or solid) colour.</summary>
    public static StandardMaterial3D Paint(Color c, float metal)
    {
        var key = c.ToRgba32().GetHashCode() ^ (int)(metal * 100);
        if (PaintCache.TryGetValue(key, out var m)) return m;
        m = new StandardMaterial3D
        {
            AlbedoColor = c, Metallic = metal, Roughness = metal > 0.2f ? 0.38f : 0.3f, MetallicSpecular = 0.6f,
            ClearcoatEnabled = true, Clearcoat = 1f, ClearcoatRoughness = 0.06f,
        };
        PaintCache[key] = m;
        return m;
    }

    public static readonly StandardMaterial3D Glass = new()
    {
        AlbedoColor = new Color("#0b0f13"), Metallic = 0.35f, Roughness = 0.04f, MetallicSpecular = 0.9f,
        ClearcoatEnabled = true, Clearcoat = 1f, ClearcoatRoughness = 0.02f,
    };

    public static readonly StandardMaterial3D Chrome = new() { AlbedoColor = new Color("#d9dbde"), Metallic = 1f, Roughness = 0.07f };

    /// <summary>Materials of a vehicle model: lamps to the lamp shader, glass and chrome shared, the rest as the own models.</summary>
    public static Material Remap(string name, Material m) => name switch
    {
        "car_glass" => Glass,
        "chrome" => Chrome,
        "vlamp" => Lamps.Material,
        _ => Models.MadeMat(name, m),
    };

    /// <summary>A remap that paints 'body' in the given paint; cached so the merged meshes are shared per model and colour.</summary>
    static Func<string, Material, Material> Painted(int paint)
    {
        var p = Paints[paint];
        var mat = Paint(p.c, p.metal);
        return (n, m) => n == "body" ? mat : Remap(n, m);
    }

    static readonly Dictionary<(string model, int paint), ArrayMesh> Bodies = new();

    static ArrayMesh Body(string model, int paint)
    {
        if (Bodies.TryGetValue((model, paint), out var mesh)) return mesh;
        var src = Assets.Mesh("made/" + model + ".glb");
        if (src == null) return null;
        mesh = (ArrayMesh)src.Duplicate();
        var remap = Painted(paint);
        for (var i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            var m = src.SurfaceGetMaterial(i);
            mesh.SurfaceSetMaterial(i, remap(m?.ResourceName ?? "", m));
        }
        Bodies[(model, paint)] = mesh;
        return mesh;
    }

    /// <summary>The model and paint a commuter drives, the same every day.</summary>
    public static (string model, int paint) For(int empId, bool electric)
    {
        var h = (uint)(empId * 2654435761u);
        var list = electric ? Electric : Petrol;
        var model = list[(h >> 3) % (uint)list.Length];
        var paint = (int)((uint)(empId * 2246822519u) >> 5) % Paints.Length;
        return (model, paint);
    }

    /// <summary>A commuter's car: the painted body and four wheels on a <see cref="VehicleRig"/>.</summary>
    public static VehicleRig Car(int empId, bool electric)
    {
        // round Z1: the auditor drives a grey saloon
        if (Sim.Simulation.IsGuest(empId)) return Car("car_sedan", 2);
        var (model, paint) = For(empId, electric);
        return Car(model, paint);
    }

    public static VehicleRig Car(string model, int paint) => Build(model, Body(model, paint));

    static readonly Dictionary<(string model, Color paint), ArrayMesh> Branded = new();

    /// <summary>A vehicle in a brand's own colour (hosting phase D: the hosting company's vans).</summary>
    public static VehicleRig Car(string model, Color paint)
    {
        if (!Branded.TryGetValue((model, paint), out var mesh))
        {
            var src = Assets.Mesh("made/" + model + ".glb");
            if (src != null)
            {
                mesh = (ArrayMesh)src.Duplicate();
                var mat = Paint(paint, 0.25f);
                for (var i = 0; i < mesh.GetSurfaceCount(); i++)
                {
                    var m = src.SurfaceGetMaterial(i);
                    var n = m?.ResourceName ?? "";
                    mesh.SurfaceSetMaterial(i, n == "body" ? mat : Remap(n, m));
                }
            }
            Branded[(model, paint)] = mesh;
        }
        return Build(model, mesh);
    }

    static VehicleRig Build(string model, ArrayMesh body)
    {
        var spec = Cars[model];
        var rig = new VehicleRig { Name = "Car" };
        if (body != null)
        {
            var mi = new MeshInstance3D { Mesh = body, Name = "Body" };
            rig.AddChild(mi);
            rig.Lit.Add(mi);
        }
        var x = spec.HalfWidth - 0.12f;
        rig.Wheelbase = spec.FrontAxle - spec.RearAxle;
        foreach (var z in new[] { spec.RearAxle, spec.FrontAxle })
            foreach (var side in new[] { 1, -1 })
                rig.AddWheel(rig, spec.Wheel, new Vector3(side * x, spec.Radius, z), spec.Radius, side < 0, z == spec.FrontAxle);
        rig.HeadlightAt = new Vector3(0, spec.Radius + 0.35f, spec.FrontAxle + 0.75f);
        return rig;
    }

    /// <summary>Lorry wheels: steered front axle, twin tyres on the drive axle (the tractor's axles at z 2.45 and 0).</summary>
    public static void TruckWheels(VehicleRig rig)
    {
        rig.Wheelbase = 2.45f;
        foreach (var side in new[] { 1, -1 })
        {
            rig.AddWheel(rig, "truck_wheel", new Vector3(side * 1.04f, 0.5f, 2.45f), 0.5f, side < 0, true);
            rig.AddWheel(rig, "truck_wheel", new Vector3(side * 1.04f, 0.5f, 0), 0.5f, side < 0, false);
            rig.AddWheel(rig, "truck_wheel", new Vector3(side * 0.66f, 0.5f, 0), 0.5f, side > 0, false);
        }
        rig.HeadlightAt = new Vector3(0, 0.8f, 3.5f);
    }

    /// <summary>Wheels of the semi-trailer (three axles, see vehicles.py TRAILER_AXLES), spun with the trailer's own travel.</summary>
    public static void TrailerWheels(VehicleRig rig, Node3D trailer)
    {
        foreach (var z in new[] { -6.5f, -7.3f, -8.1f })
            foreach (var side in new[] { 1, -1 })
                rig.AddWheel(trailer, "truck_wheel", new Vector3(side * 0.94f, 0.48f, z), 0.48f, side < 0, false, trailerWheel: true);
    }
}

/// <summary>
/// A vehicle's moving parts: wheels spin with the distance driven (backwards too), the front pair steers to match how
/// fast the vehicle turns, and the lamps follow what it does (braking when slowing or standing, reversing light,
/// indicators before a bend, headlights at night or in fog). Driven once a frame by the world view.
/// </summary>
public partial class VehicleRig : Node3D
{
    readonly List<(Node3D steer, Node3D spin, float r, bool front, bool trailer)> _wheels = new();
    public readonly List<GeometryInstance3D> Lit = new();
    public float Wheelbase = 2.7f;
    public Vector3 HeadlightAt;
    Vector3 _last;
    float _lastYaw, _steer, _trailerYaw;
    bool _started;
    float _speed, _brakeHold;
    SpotLight3D _beam;
    (float brake, float left, float right, float reverse, float engine) _lamps = (-1, -1, -1, -1, -1);

    static readonly Dictionary<string, ArrayMesh> WheelMeshes = new();

    static ArrayMesh WheelMesh(string model)
    {
        if (WheelMeshes.TryGetValue(model, out var m)) return m;
        m = Assets.Mesh("made/" + model + ".glb", Vehicles.Remap);
        WheelMeshes[model] = m;
        return m;
    }

    /// <summary>A wheel at <paramref name="hub"/> (radius r) on <paramref name="parent"/>; the model faces +x, so left wheels turn round.</summary>
    public void AddWheel(Node3D parent, string model, Vector3 hub, float r, bool left, bool steers, bool trailerWheel = false)
    {
        var mesh = WheelMesh(model);
        if (mesh == null) return;
        var steer = new Node3D { Position = hub, Name = "Wheel" };
        var spin = new Node3D();
        steer.AddChild(spin);
        spin.AddChild(new MeshInstance3D { Mesh = mesh, Scale = Vector3.One * r, RotationDegrees = new Vector3(0, left ? 180 : 0, 0) });
        parent.AddChild(steer);
        _wheels.Add((steer, spin, r, steers, trailerWheel));
    }

    /// <summary>
    /// Advance wheels and lamps. <paramref name="engine"/>: the vehicle is on the road (lights may be on);
    /// <paramref name="reversing"/>: driving backwards on purpose; <paramref name="indicate"/>: -1 right, 1 left, 0 none;
    /// <paramref name="night"/>: 0..1 how dark (or foggy) it is.
    /// </summary>
    public void Drive(double delta, bool engine, bool reversing, int indicate, float night, Node3D trailer = null)
    {
        var dt = (float)Math.Max(delta, 1e-4);
        var pos = GlobalPosition;
        var yaw = GlobalRotation.Y;
        if (!_started) { _last = pos; _lastYaw = yaw; _started = true; if (trailer != null) _trailerYaw = trailer.GlobalRotation.Y; }
        var fwd = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw));
        var step = pos - _last;
        var moved = step.Length() > 3 ? 0 : step.Dot(fwd);       // a jump (teleport, new route) does not spin the wheels
        var dyaw = Mathf.Wrap(yaw - _lastYaw, -Mathf.Pi, Mathf.Pi);
        var speed = moved / dt;
        var slowing = Mathf.Abs(speed) < Mathf.Abs(_speed) - 0.4f * dt * 60 * 0.05f;
        _speed = Mathf.Lerp(_speed, speed, Mathf.Min(1, dt * 6));
        _last = pos; _lastYaw = yaw;
        // steering angle from the turn rate (bicycle model), held while standing
        if (Mathf.Abs(moved) > 1e-3f)
        {
            var want = Mathf.Clamp(Mathf.Atan(Wheelbase * dyaw / moved), -0.6f, 0.6f);
            _steer = Mathf.Lerp(_steer, want, Mathf.Min(1, dt * 5));
        }
        // trailer wheels roll with the trailer's own path (it cuts the corner)
        var trailerMoved = moved;
        if (trailer != null) { _trailerYaw = trailer.GlobalRotation.Y; }
        foreach (var (steer, spin, r, front, tw) in _wheels)
        {
            var d = tw ? trailerMoved : moved;
            spin.Rotation = new Vector3(Mathf.Wrap(spin.Rotation.X + d / r, -Mathf.Pi, Mathf.Pi), 0, 0);
            if (front) steer.Rotation = new Vector3(0, _steer, 0);
        }
        // lamps
        var still = Mathf.Abs(_speed) < 0.15f;
        _brakeHold = slowing || (still && engine) ? 0.35f : Mathf.Max(0, _brakeHold - dt);
        var lamps = (brake: engine && _brakeHold > 0 ? 1f : 0f, left: engine && indicate > 0 ? 1f : 0f, right: engine && indicate < 0 ? 1f : 0f,
            reverse: engine && reversing ? 1f : 0f, engine: engine ? 1f : 0f);
        if (lamps != _lamps)
        {
            _lamps = lamps;
            foreach (var g in Lit)
            {
                g.SetInstanceShaderParameter("brake", lamps.brake);
                g.SetInstanceShaderParameter("ind_l", lamps.left);
                g.SetInstanceShaderParameter("ind_r", lamps.right);
                g.SetInstanceShaderParameter("reverse", lamps.reverse);
                g.SetInstanceShaderParameter("engine", lamps.engine);
            }
        }
        // a real light beam ahead when it is dark
        var beam = engine && night > 0.35f && Lamps.Beams;
        if (beam && _beam == null)
        {
            _beam = new SpotLight3D
            {
                Position = HeadlightAt, RotationDegrees = new Vector3(-8, 180, 0), SpotRange = 22, SpotAngle = 32, SpotAttenuation = 0.8f,
                LightColor = new Color("#fff2d9"), LightEnergy = 3.2f, ShadowEnabled = false, DistanceFadeEnabled = true, DistanceFadeBegin = 60, DistanceFadeLength = 20,
            };
            AddChild(_beam);
        }
        if (_beam != null) _beam.Visible = beam;
    }

    /// <summary>Lamps off (a parked car): nothing to animate, so no per-frame work after this.</summary>
    public void Park()
    {
        foreach (var g in Lit)
            foreach (var p in new[] { "brake", "ind_l", "ind_r", "reverse", "engine" })
                g.SetInstanceShaderParameter(p, 0f);
        if (_beam != null) _beam.Visible = false;
    }
}

/// <summary>
/// The lamp shader of all vehicles: one material for every lamp of every car and lorry. The models write the lamp kind
/// into the UVs (tools/models/blender/kit.py merge_materials: headlight, DRL, tail, brake, indicator left/right,
/// reversing, marker); what is lit comes from the instance parameters each <see cref="VehicleRig"/> sets on its body,
/// and <see cref="Night"/> from the sky.
/// </summary>
public static class Lamps
{
    /// <summary>Spotlight beams of driving vehicles at night (off on the lowest detail).</summary>
    public static bool Beams = true;

    const string Code = @"
shader_type spatial;
render_mode cull_back;
uniform float night;
instance uniform float engine = 0.0;
instance uniform float brake = 0.0;
instance uniform float ind_l = 0.0;
instance uniform float ind_r = 0.0;
instance uniform float reverse = 0.0;
// per kind: headlight, drl, tail, brake, indicator l, indicator r, reverse, marker
const vec3 LENS[8] = vec3[8](vec3(0.62, 0.66, 0.7), vec3(0.74, 0.78, 0.84), vec3(0.2, 0.012, 0.015), vec3(0.24, 0.015, 0.02),
    vec3(0.36, 0.14, 0.01), vec3(0.36, 0.14, 0.01), vec3(0.62, 0.64, 0.66), vec3(0.36, 0.16, 0.012));
const vec3 GLOW[8] = vec3[8](vec3(1.0, 0.93, 0.8), vec3(0.88, 0.93, 1.0), vec3(1.0, 0.06, 0.04), vec3(1.0, 0.06, 0.04),
    vec3(1.0, 0.45, 0.04), vec3(1.0, 0.45, 0.04), vec3(1.0, 1.0, 1.0), vec3(1.0, 0.5, 0.08));
const float ENERGY[8] = float[8](6.0, 5.0, 3.0, 6.0, 6.0, 6.0, 4.0, 3.0);
void fragment() {
    int kind = clamp(int(UV.x * 8.0), 0, 7);
    float blink = step(0.45, fract(TIME * 1.4));
    float on = 0.0;
    if (kind == 0) on = engine * night;                              // dipped beam at night / in fog
    else if (kind == 1) on = engine * (0.55 + 0.45 * (1.0 - night));  // daytime running lights
    else if (kind == 2) on = engine * (0.25 + 0.5 * night);           // tail lights
    else if (kind == 3) on = max(brake, engine * night * 0.35);       // brake lights
    else if (kind == 4) on = ind_l * blink;
    else if (kind == 5) on = ind_r * blink;
    else if (kind == 6) on = reverse;
    else on = engine * (0.3 + 0.7 * night);                           // marker lamps
    on = clamp(on, 0.0, 1.0);
    ALBEDO = mix(LENS[kind], GLOW[kind], on * 0.6);
    ROUGHNESS = 0.08;
    METALLIC = 0.1;
    SPECULAR = 0.8;
    EMISSION = GLOW[kind] * on * ENERGY[kind];
}";

    static ShaderMaterial _mat;

    public static ShaderMaterial Material => _mat ??= new ShaderMaterial { Shader = new Shader { Code = Code } };

    /// <summary>How dark it is for the headlights (0 day, 1 night or thick fog); set by the sky every frame.</summary>
    public static float Night
    {
        set
        {
            if (Mathf.Abs(value - _night) < 0.01f) return;
            _night = value;
            Material.SetShaderParameter("night", value);
        }
        get => Mathf.Max(0, _night);
    }
    static float _night = -1;
}
