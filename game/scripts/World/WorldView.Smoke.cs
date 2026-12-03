using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Diesel exhaust from running generators. A cold start sends a big black plume out of both stacks (unburnt fuel in
/// cold cylinders); after a few seconds it thins to a light grey haze while the engine warms up and carries the load.
/// Generators start one after the other, a fraction of a second apart, like a real ATS sequence. Each stack has two
/// GPU particle emitters: soot (the black start-up burst) and haze (the steady exhaust). Particle counts follow
/// Options › Graphics › Detail; the smoke is switched off with Options › Effects › Moving parts, like the vapour plumes.
/// The cold-start clock runs on real seconds, so even at top game speed a start is visible as a proper burst.
/// </summary>
public partial class WorldView
{
    sealed class Genset
    {
        public Node3D Unit;
        public readonly List<GpuParticles3D> Soot = new(), Haze = new();
    }

    readonly Dictionary<int, Genset> _gensets = new();
    /// <summary>Real seconds each generator has been running (by object id); kept across rebuilds of the objects.</summary>
    readonly Dictionary<int, float> _genRun = new();
    static ParticleProcessMaterial _sootProcess, _hazeProcess;
    static QuadMesh _sootPuff, _hazePuff;

    /// <summary>A start shows at least this long, even when a test run or a short cut ends sooner at high game speed.</summary>
    public const float MinRunSeconds = 9f;

    /// <summary>Top of the two exhaust stacks of the generator model, in its own space (see tools/models/blender/infra.py).</summary>
    public static readonly Vector3[] GeneratorStacks = { new(1.55f, 5.26f, 0.5f), new(1.55f, 5.26f, -0.5f) };

    /// <summary>Real seconds since this generator started, or -1 when it is not running.</summary>
    public float GeneratorRunSeconds(int id) => _genRun.TryGetValue(id, out var t) ? t : -1;

    /// <summary>Generators running in view (for the engine sound).</summary>
    public IEnumerable<(Vector3 pos, float seconds)> RunningGensets()
    {
        foreach (var (id, g) in _gensets)
            if (_genRun.TryGetValue(id, out var t) && GodotObject.IsInstanceValid(g.Unit) && g.Unit.IsInsideTree())
                yield return (g.Unit.GlobalPosition, t);
    }

    float _smokeFreeze = -1;

    /// <summary>Screenshots: every running generator is held at this many seconds after its start, with the smoke already in the air.</summary>
    public void SmokeDemo(float seconds) => _smokeFreeze = seconds;

    /// <summary>Particles per emitter for the Detail setting.</summary>
    int SmokeAmount(bool soot) => (soot ? new[] { 28, 44, 70 } : new[] { 12, 18, 28 })[Math.Clamp(_detail, 0, 2)];

    /// <summary>Add the exhaust emitters to a generator (called when the objects are built).</summary>
    void AddSmoke(Node3D unit, PlacedObject o)
    {
        if (o.Kind != ObjKind.Generator || o.Status != ObjStatus.Live || o.Floor == GameState.BasementFloor) return;
        var g = new Genset { Unit = unit };
        foreach (var stack in GeneratorStacks)
        {
            g.Soot.Add(Emitter(unit, stack, true));
            g.Haze.Add(Emitter(unit, stack, false));
        }
        _gensets[o.Id] = g;
    }

    GpuParticles3D Emitter(Node3D unit, Vector3 at, bool soot)
    {
        var p = new GpuParticles3D
        {
            Amount = SmokeAmount(soot),
            Lifetime = soot ? 8 : 4.5,
            ProcessMaterial = soot ? _sootProcess ??= SmokeProcess(true) : _hazeProcess ??= SmokeProcess(false),
            DrawPass1 = soot ? _sootPuff ??= SmokePuff(true) : _hazePuff ??= SmokePuff(false),
            Position = at,
            VisibilityAabb = new Aabb(new Vector3(-25, -3, -25), new Vector3(50, 40, 50)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            LocalCoords = false,
            Emitting = false,
            Randomness = 0.5f,
            Preprocess = _smokeFreeze >= 0 ? (soot ? 5 : 3.5) : 0,
            Name = soot ? "Soot" : "Haze",
        };
        unit.AddChild(p);
        return p;
    }

    static ParticleProcessMaterial SmokeProcess(bool soot)
    {
        // puffs leave the stack fast as a jet, slow down within a second, then rise on their heat and drift with the breeze
        var scale = new Curve();
        scale.AddPoint(new Vector2(0, soot ? 0.22f : 0.25f));
        scale.AddPoint(new Vector2(0.25f, soot ? 0.6f : 0.55f));
        scale.AddPoint(new Vector2(1, 1f));
        var ramp = new Gradient();
        if (soot)
        {
            // thick black at the stack, diluting to a brownish grey as it spreads and fades
            ramp.SetColor(0, new Color(0.01f, 0.01f, 0.01f, 0));
            ramp.SetColor(1, new Color(0.22f, 0.21f, 0.2f, 0));
            ramp.AddPoint(0.04f, new Color(0.008f, 0.008f, 0.008f, 1f));
            ramp.AddPoint(0.4f, new Color(0.03f, 0.028f, 0.026f, 0.92f));
            ramp.AddPoint(0.75f, new Color(0.1f, 0.095f, 0.09f, 0.55f));
        }
        else
        {
            // warm exhaust: a faint grey-blue haze
            ramp.SetColor(0, new Color(0.45f, 0.46f, 0.48f, 0));
            ramp.SetColor(1, new Color(0.62f, 0.63f, 0.65f, 0));
            ramp.AddPoint(0.08f, new Color(0.42f, 0.43f, 0.45f, 0.4f));
            ramp.AddPoint(0.5f, new Color(0.55f, 0.56f, 0.58f, 0.18f));
        }
        return new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 0.06f,
            Direction = new Vector3(0, 1, 0),
            Spread = soot ? 9 : 7,
            InitialVelocityMin = soot ? 5.5f : 3.5f,
            InitialVelocityMax = soot ? 8.5f : 5f,
            Gravity = new Vector3(0.9f, 0.55f, 0.3f),
            DampingMin = soot ? 3.2f : 2.6f, DampingMax = soot ? 4.5f : 3.4f,
            ScaleMin = soot ? 1.6f : 0.9f, ScaleMax = soot ? 3.2f : 1.5f,
            ScaleCurve = new CurveTexture { Curve = scale },
            ColorRamp = new GradientTexture1D { Gradient = ramp },
            AngleMin = 0, AngleMax = 360,
            AngularVelocityMin = -20, AngularVelocityMax = 20,
            TurbulenceEnabled = true,
            TurbulenceNoiseStrength = soot ? 1.4f : 0.8f,
            TurbulenceNoiseScale = 3,
            TurbulenceInfluenceMin = 0.04f, TurbulenceInfluenceMax = soot ? 0.12f : 0.07f,
        };
    }

    static ImageTexture _puffTex;

    /// <summary>
    /// A soft, lumpy round puff: a radial falloff whose edge is broken up by a few overlapping blobs, so the smoke
    /// reads as billowing clouds instead of discs. Made once in code.
    /// </summary>
    static ImageTexture PuffTexture()
    {
        if (_puffTex != null) return _puffTex;
        const int n = 64;
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        var rng = new Random(11);
        var blobs = Enumerable.Range(0, 7).Select(_ => (x: 0.5f + (float)(rng.NextDouble() - 0.5) * 0.36f, y: 0.5f + (float)(rng.NextDouble() - 0.5) * 0.36f, r: 0.16f + (float)rng.NextDouble() * 0.12f)).ToList();
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var u = (x + 0.5f) / n; var v = (y + 0.5f) / n;
                var a = 0f;
                foreach (var bl in blobs)
                {
                    var d = Mathf.Sqrt((u - bl.x) * (u - bl.x) + (v - bl.y) * (v - bl.y)) / bl.r;
                    a = Math.Max(a, Mathf.Clamp(1 - d, 0, 1));
                }
                var edge = Mathf.Clamp((0.5f - Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f))) / 0.12f, 0, 1);
                a = Mathf.SmoothStep(0, 1, a * 1.6f) * edge;
                var shade = 0.82f + 0.18f * a; // a little darker at the thin edge, lighter in the body
                img.SetPixel(x, y, new Color(shade, shade, shade, a));
            }
        img.GenerateMipmaps();
        return _puffTex = ImageTexture.CreateFromImage(img);
    }

    static QuadMesh SmokePuff(bool soot)
    {
        // colour and alpha come from the colour ramp; the texture gives the shape
        var mat = new StandardMaterial3D
        {
            AlbedoTexture = PuffTexture(),
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            BillboardKeepScale = true,
            ProximityFadeEnabled = true, ProximityFadeDistance = 0.8f,
            Roughness = 1, SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.LambertWrap,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
        };
        return new QuadMesh { Size = new Vector2(soot ? 2f : 1.3f, soot ? 2f : 1.3f), Material = mat };
    }

    /// <summary>
    /// How thick the black smoke is <paramref name="t"/> real seconds after the start: nothing while the starter cranks,
    /// a full burst for about two seconds, then dying away; colder weather keeps it black for longer.
    /// </summary>
    public static float SootAt(float t, float tempC)
    {
        if (t < 0.4f) return 0;
        var t1 = t - 0.4f;
        if (t1 < 2f) return 1;
        var cold = Mathf.Clamp((20 - tempC) / 25f, 0, 1);
        var tau = 2.5f + 4f * cold;
        return Mathf.Max(0.06f, Mathf.Exp(-(t1 - 2f) / tau));
    }

    /// <summary>Haze after the start: rises as the black burst dies down.</summary>
    public static float HazeAt(float t) => t < 0.4f ? 0 : Mathf.Clamp((t - 0.6f) / 3f, 0.25f, 1f);

    /// <summary>Called every frame: start and stop generators, and shape their smoke.</summary>
    void UpdateSmoke(double delta)
    {
        // no generators in the world: nothing to look up among all the objects this frame
        if (_state == null || (_gensets.Count == 0 && _genRun.Count == 0)) return;
        var dt = (float)Math.Min(delta, 0.1);
        var running = _state.Objects.Where(_state.GeneratorRuns).Select(o => o.Id).ToHashSet();
        // a start shows for a while even when the run is over in a fraction of a second at top speed
        foreach (var id in _genRun.Keys.ToList())
            if (!running.Contains(id) && (_genRun[id] >= MinRunSeconds || _state.Objects.All(o => o.Id != id))) _genRun.Remove(id);
        foreach (var id in running)
        {
            // one after the other: every unit has its own short delay before it fires
            if (!_genRun.ContainsKey(id)) _genRun[id] = -(id % 5) * 0.45f;
        }
        foreach (var id in _genRun.Keys.ToList()) _genRun[id] = _smokeFreeze >= 0 ? _smokeFreeze : _genRun[id] + dt;
        var temp = (float)Now.TempC;
        foreach (var (id, g) in _gensets.ToList())
        {
            if (!GodotObject.IsInstanceValid(g.Unit) || !g.Unit.IsInsideTree()) { _gensets.Remove(id); continue; }
            var on = _genRun.TryGetValue(id, out var t) && t >= 0 && MovingParts;
            var soot = on ? SootAt(t, temp) : 0;
            // the light haze takes over as the black burst dies down (no white puffs inside the black)
            var haze = on ? HazeAt(t) * (1 - 0.85f * soot) : 0;
            foreach (var p in g.Soot) { p.Emitting = soot > 0.02f; if (soot > 0.02f) p.AmountRatio = soot; }
            foreach (var p in g.Haze) { p.Emitting = haze > 0.02f; if (haze > 0.02f) p.AmountRatio = haze; }
        }
    }
}
