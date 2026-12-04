using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Multi-site M4 in the world. What stands there for good: lightning rods on the parapet with copper down conductors,
/// flood-barrier frames beside the outer doors, the gas cylinders and the VESDA unit in a protected hall. What you see
/// while a disaster runs: muddy water rising over the site and draining again (sandbags or barrier boards at the doors,
/// a dewatering pump at every building that took water), a lightning bolt with a flash and sparks, smoke out of the roof
/// of a burning hall (a short white puff when the gas held it), the gas mist inside, fire engines with blue lights on the
/// road and the staff gathered at the assembly point. Everything is a handful of nodes built when the incident starts.
/// </summary>
public partial class WorldView
{
    Node3D _incident;
    int _incidentId = -1;
    long _incidentSig;
    ShaderMaterial _floodMat;
    MeshInstance3D _floodWater;
    readonly List<OmniLight3D> _blues = new();
    readonly List<(PersonFigure p, float phase)> _evacuees = new();
    Node3D _bolt;
    OmniLight3D _boltLight;
    GpuParticles3D _sparks;
    float _boltClock = -1;
    Vector3 _strike;
    int _fireBuilding;
    static readonly StandardMaterial3D AluMat = Models.Mat(new Color("#c3c8cc"), 0.35f, 0.8f);
    static readonly StandardMaterial3D CopperMat = Models.Mat(new Color("#b8734a"), 0.4f, 0.9f);

    // ---------------- what stands there for good ----------------

    /// <summary>Rods, barrier frames and the hall's gas bank; called from RebuildObjects.</summary>
    void ResilienceKit()
    {
        if (Underground) return;
        foreach (var b in _state.Buildings.Where(b => b.Stage == Stage.Done))
        {
            if (b.LightningRods && !Open(b)) Rods(b);
            if (b.FloodGuard && (!Open(b) || _viewFloor == 0))
                foreach (var d in _state.OuterDoorsOf(b)) BarrierFrame(b, d);
        }
        foreach (var r in _state.Rooms.Where(r => r.Type == RoomType.DataHall && r.GasSuppression && r.Stage == Stage.Done && r.Floor == _viewFloor))
            if (_state.Buildings.FirstOrDefault(b => b.Id == r.BuildingId) is { } b && Open(b)) GasBank(r);
    }

    void Rods(Building b)
    {
        var top = Base(b.Floors - 1) + FloorH + 0.6f;
        var x0 = b.X + 0.15f; var z0 = b.Z + 0.15f; var x1 = b.X + b.W - 0.15f; var z1 = b.Z + b.D - 0.15f;
        var spots = new List<Vector3>();
        void Side(Vector3 a, Vector3 c)
        {
            var n = Math.Max(1, (int)Math.Round(a.DistanceTo(c) / 6));
            for (var i = 0; i < n; i++) spots.Add(a.Lerp(c, i / (float)n));
        }
        var p = new[] { new Vector3(x0, top, z0), new Vector3(x1, top, z0), new Vector3(x1, top, z1), new Vector3(x0, top, z1) };
        for (var i = 0; i < 4; i++) Side(p[i], p[(i + 1) % 4]);
        if (Assets.Has("made/lightning_rod.glb"))
            foreach (var s in spots) Assets.Place(_objects, "made/lightning_rod.glb", s, 1, 0, Models.MadeMat);
        // the down conductors: a copper strip down each corner, clipped to the facade
        foreach (var c in p)
        {
            var bar = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.03f, top, 0.03f) }, MaterialOverride = CopperMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            var out_ = new Vector3(c.X < b.X + b.W / 2f ? -0.17f : 0.17f, 0, 0);
            bar.Position = new Vector3(c.X, top / 2, c.Z) + out_;
            _objects.AddChild(bar);
            var pit = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.3f, 0.04f, 0.3f) }, MaterialOverride = Models.Mat(new Color("#55595c"), 0.6f, 0.5f) };
            pit.Position = new Vector3(c.X, 0.02f, c.Z) + out_ * 2.2f;
            _objects.AddChild(pit);
        }
    }

    /// <summary>The door's centre on the ground, its width and the outward direction.</summary>
    static (Vector3 at, float w, Vector3 n) DoorOut(Building b, Door d)
    {
        var w = Catalog.Doors[d.Type].Width;
        if (d.Dir == 0)
        {
            var sx = b.Contains(d.X - 1, d.Z) ? 1 : -1;
            return (new Vector3(d.X, 0, d.Z + w / 2f), w, new Vector3(sx, 0, 0));
        }
        var sz = b.Contains(d.X, d.Z - 1) ? 1 : -1;
        return (new Vector3(d.X + w / 2f, 0, d.Z), w, new Vector3(0, 0, sz));
    }

    void BarrierFrame(Building b, Door d)
    {
        var (at, w, n) = DoorOut(b, d);
        var along = new Vector3(n.Z, 0, n.X);
        foreach (var s in new[] { -1, 1 })
        {
            var post = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.09f, 0.95f, 0.09f) }, MaterialOverride = AluMat };
            post.Position = at + along * (s * (w / 2f + 0.06f)) + n * 0.1f + Vector3.Up * 0.475f;
            _objects.AddChild(post);
        }
        var sill = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(Math.Abs(along.X) * (w + 0.2f) + Math.Abs(n.X) * 0.14f, 0.04f, Math.Abs(along.Z) * (w + 0.2f) + Math.Abs(n.Z) * 0.14f) }, MaterialOverride = AluMat };
        sill.Position = at + n * 0.1f + Vector3.Up * 0.02f;
        _objects.AddChild(sill);
    }

    void GasBank(Room r)
    {
        // against the wall on the low-z side of the hall, in the first free stretch
        for (var z = r.Z; z < r.Z + r.D; z++)
            for (var x = r.X; x < r.X + r.W - 2; x++)
            {
                if (!r.Contains(x, z) || !r.Contains(x + 1, z) || !r.Contains(x + 2, z) || r.Contains(x, z - 1)) continue;
                if (_state.ObjectAt(x, z, r.Floor) != null || _state.ObjectAt(x + 1, z, r.Floor) != null || _state.ObjectAt(x + 2, z, r.Floor) != null) continue;
                var y = Base(r.Floor);
                if (Assets.Has("made/gas_bank.glb")) Assets.Place(_objects, "made/gas_bank.glb", new Vector3(x + 1.5f, y, z + 0.32f), 1, 0, Models.MadeMat);
                if (Assets.Has("made/vesda.glb")) Assets.Place(_objects, "made/vesda.glb", new Vector3(x + 2.85f, y, z + 0.08f), 1, 0, Models.MadeMat);
                return;
            }
    }

    // ---------------- the incident that runs now ----------------

    /// <summary>Called every frame after the sky: builds the incident's nodes when it changes and animates them.</summary>
    void SyncDisasters(double delta)
    {
        var d = _state.ActiveDisaster;
        if (d is { Kind: DisasterKind.Drill }) d = null;
        var sig = d == null ? 0 : d.Id * 1000L + _viewFloor * 10 + (_roofs ? 1 : 0) + (Underground ? 2 : 0) + _state.LayoutRevision * 100000L;
        if ((d?.Id ?? -1) != _incidentId || sig != _incidentSig)
        {
            var fresh = (d?.Id ?? -1) != _incidentId;
            _incidentId = d?.Id ?? -1;
            _incidentSig = sig;
            BuildIncident(d, fresh);
        }
        AnimateIncident(d, (float)delta);
    }

    void ClearIncident()
    {
        _incident?.QueueFree();
        _incident = null;
        _floodWater = null;
        _blues.Clear();
        _evacuees.Clear();
        _fireBuilding = 0;
    }

    void BuildIncident(Disaster d, bool fresh)
    {
        ClearIncident();
        if (d == null) return;
        _incident = new Node3D { Name = "Incident" };
        AddChild(_incident);
        switch (d.Kind)
        {
            case DisasterKind.Flood: BuildFlood(d); break;
            case DisasterKind.Lightning:
                // a strike is over in a moment of game time: show the bolt on real seconds, once, when it is fresh
                if (fresh && _state.Hours - d.StartHour < 2) StartBolt(d);
                break;
            case DisasterKind.HallFire: BuildFire(d); break;
        }
    }

    // ---- flood ----

    const string FloodCode = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled;
float fh(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float fn(vec2 p) {
    vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(fh(i), fh(i + vec2(1, 0)), f.x), mix(fh(i + vec2(0, 1)), fh(i + vec2(1, 1)), f.x), f.y);
}
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    vec2 q = wp.xz;
    float t = TIME;
    // drifting ripples and a slow current of silt
    float r1 = fn(q * 1.7 + vec2(t * 0.35, t * 0.2));
    float r2 = fn(q * 3.9 - vec2(t * 0.5, -t * 0.3));
    float silt = fn(q * 0.08 + vec2(t * 0.01, 0.0)) * 0.6 + fn(q * 0.3) * 0.4;
    ALBEDO = mix(vec3(0.2, 0.17, 0.12), vec3(0.34, 0.29, 0.2), silt);
    METALLIC = 0.15;
    ALPHA = mix(0.8, 0.93, silt);
    ROUGHNESS = 0.06 + 0.1 * r2;
    SPECULAR = 0.6;
    vec3 n = normalize(vec3((r1 - 0.5) * 0.3, 1.0, (r2 - 0.5) * 0.3));
    NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
}
";

    void BuildFlood(Disaster d)
    {
        if (Underground) return;
        var s = _state.PlotSize;
        _floodMat ??= new ShaderMaterial { Shader = new Shader { Code = FloodCode } };
        _floodWater = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(s + 70, s + 70), SubdivideWidth = 1, SubdivideDepth = 1 },
            MaterialOverride = _floodMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = new Vector3(s / 2f, 0, s / 2f),
        };
        _incident.AddChild(_floodWater);
        foreach (var b in _state.Buildings.Where(b => b.Stage == Stage.Done))
        {
            var wet = d.Wet.Contains(b.Id);
            var first = true;
            foreach (var door in _state.OuterDoorsOf(b))
            {
                var (at, w, n) = DoorOut(b, door);
                var yaw = Mathf.RadToDeg(Mathf.Atan2(n.X, n.Z));
                if (b.FloodGuard)
                {
                    // the barrier boards slid into the frames
                    var along = new Vector3(n.Z, 0, n.X);
                    for (var k = 0; k < 4; k++)
                    {
                        var board = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(Math.Abs(along.X) * (w + 0.1f) + Math.Abs(n.X) * 0.05f, 0.19f, Math.Abs(along.Z) * (w + 0.1f) + Math.Abs(n.Z) * 0.05f) }, MaterialOverride = AluMat };
                        board.Position = at + n * 0.1f + Vector3.Up * (0.1f + k * 0.2f);
                        _incident.AddChild(board);
                    }
                }
                else if (Assets.Has("made/sandbags.glb"))
                {
                    // the crew stacks sandbags in front of every door, a row per 1.6 m of door
                    var along = new Vector3(n.Z, 0, n.X).Abs();
                    var runs = Math.Max(1, (int)Math.Ceiling(w / 1.5f));
                    for (var k = 0; k < runs; k++)
                    {
                        var off = (k - (runs - 1) / 2f) * 1.55f;
                        Assets.Place(_incident, "made/sandbags.glb", at + n * 0.55f + along * off, 1, yaw + 90, Models.MadeMat);
                    }
                }
                if (wet && first && Assets.Has("made/flood_pump.glb"))
                {
                    // a dewatering pump on a trailer beside the door, its hose running in
                    var along = new Vector3(n.Z, 0, n.X);
                    var pos = at + n * 3.2f + along * (w / 2f + 1.6f);
                    Assets.Place(_incident, "made/flood_pump.glb", pos, 1, yaw, Models.MadeMat);
                    var hose = Stick(pos - n * 1.05f + Vector3.Up * 0.08f, at - n * 0.6f + Vector3.Up * 0.08f, 0.05f, Models.Mat(new Color("#e6e1d6"), 0.7f));
                    _incident.AddChild(hose);
                    first = false;
                }
            }
            // water inside a building that took it, seen with the roof off
            if (wet && Open(b) && (_viewFloor == 0 || _viewFloor == GameState.BasementFloor && b.Basement))
            {
                var inside = new MeshInstance3D
                {
                    Mesh = new PlaneMesh { Size = new Vector2(b.W - 0.3f, b.D - 0.3f) },
                    MaterialOverride = Models.Mat(new Color(0.3f, 0.26f, 0.18f, 0.78f), 0.1f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = new Vector3(b.X + b.W / 2f, Base(_viewFloor) + 0.07f, b.Z + b.D / 2f),
                };
                ((StandardMaterial3D)inside.MaterialOverride).Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                _incident.AddChild(inside);
            }
        }
    }

    /// <summary>Flood level as a share of the peak: it rises in the first hours, stays, then drains.</summary>
    public static float FloodShare(double start, double end, double now)
    {
        var len = Math.Max(0.1, end - start);
        var t = (now - start) / len;
        if (t <= 0 || t >= 1) return 0;
        if (t < 0.15) return (float)(t / 0.15);
        if (t < 0.6) return 1;
        return (float)(1 - (t - 0.6) / 0.4);
    }

    // ---- lightning ----

    void StartBolt(Disaster d)
    {
        var tall = _state.Buildings.FirstOrDefault(b => b.Id == d.Building);
        var h = tall != null ? Base(tall.Floors - 1) + FloorH + 0.6f + (tall.LightningRods ? 1.3f : 0) : (float)d.Height;
        _strike = new Vector3(d.X + 0.5f, h, d.Z + 0.5f);
        _boltClock = 0;
        _bolt?.QueueFree();
        _bolt = Bolt(_strike, new Random(d.Id * 31 + 7));
        _bolt.Visible = false;
        AddChild(_bolt);
        _boltLight?.QueueFree();
        _boltLight = new OmniLight3D { Position = _strike + Vector3.Up * 6, LightColor = new Color("#d8e4ff"), OmniRange = 60, LightEnergy = 0, ShadowEnabled = false };
        AddChild(_boltLight);
        _sparks?.QueueFree();
        _sparks = null;
        if (!d.Mitigated)
        {
            // the overvoltage shows as a shower of sparks at the struck corner
            var ramp = new Gradient();
            ramp.SetColor(0, new Color(1, 0.95f, 0.7f, 1));
            ramp.SetColor(1, new Color(1, 0.45f, 0.1f, 0));
            _sparks = new GpuParticles3D
            {
                Amount = 60, Lifetime = 1.1, OneShot = true, Explosiveness = 0.9f, Emitting = false,
                Position = _strike,
                ProcessMaterial = new ParticleProcessMaterial
                {
                    Direction = Vector3.Up, Spread = 80, InitialVelocityMin = 3, InitialVelocityMax = 7,
                    Gravity = new Vector3(0, -9.8f, 0), ScaleMin = 0.6f, ScaleMax = 1.2f,
                    ColorRamp = new GradientTexture1D { Gradient = ramp },
                },
                DrawPass1 = new SphereMesh { Radius = 0.035f, Height = 0.07f, RadialSegments = 6, Rings = 3, Material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, EmissionEnabled = true, Emission = new Color(1, 0.6f, 0.2f), EmissionEnergyMultiplier = 4 } },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_sparks);
        }
    }

    static StandardMaterial3D _boltMat;

    /// <summary>A thin round rod from a to b (hoses, bolt segments).</summary>
    static MeshInstance3D Stick(Vector3 a, Vector3 b, float r, Material mat)
    {
        var m = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = 1, RadialSegments = 6, Rings = 1 }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        var dir = b - a;
        var up = dir.Normalized();
        var side = Mathf.Abs(up.Dot(Vector3.Right)) > 0.9f ? Vector3.Forward : Vector3.Right;
        var x = side.Cross(up).Normalized();
        var z = x.Cross(up).Normalized();
        m.Basis = new Basis(x, up * dir.Length(), z);
        m.Position = (a + b) / 2;
        return m;
    }

    /// <summary>A forked bolt from the cloud base down to the strike point, as thin glowing segments.</summary>
    static Node3D Bolt(Vector3 to, Random rng)
    {
        _boltMat ??= new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color("#eef3ff"), EmissionEnabled = true, Emission = new Color("#c8d8ff"), EmissionEnergyMultiplier = 9 };
        var root = new Node3D { Name = "Bolt" };
        void Seg(Vector3 a, Vector3 b, float r) => root.AddChild(Stick(a, b, r, _boltMat));
        void Path(Vector3 from, Vector3 end, int steps, float jag, float r, int depth)
        {
            var p = from;
            for (var i = 1; i <= steps; i++)
            {
                var t = i / (float)steps;
                var q = from.Lerp(end, t);
                if (i < steps) q += new Vector3((float)(rng.NextDouble() - 0.5) * jag, (float)(rng.NextDouble() - 0.5) * jag * 0.4f, (float)(rng.NextDouble() - 0.5) * jag);
                Seg(p, q, r);
                if (depth > 0 && i < steps - 2 && rng.NextDouble() < 0.28)
                {
                    var off = new Vector3((float)(rng.NextDouble() - 0.5) * 30, -(float)(8 + rng.NextDouble() * 14), (float)(rng.NextDouble() - 0.5) * 30);
                    Path(q, q + off, 5, jag * 0.6f, r * 0.55f, depth - 1);
                }
                p = q;
            }
        }
        var top = to + new Vector3((float)(rng.NextDouble() - 0.5) * 30, 95, (float)(rng.NextDouble() - 0.5) * 30);
        Path(top, to, 22, 7, 0.09f, 2);
        return root;
    }

    bool _boltHold;

    /// <summary>Screenshots: keep the bolt of the next strike lit.</summary>
    public void BoltDemo() => _boltHold = true;

    void AnimateBolt(float dt)
    {
        if (_boltClock < 0 || _bolt == null) return;
        _boltClock = _boltHold ? 0.14f : _boltClock + dt;
        // the leader and two return strokes in a third of a second, then the afterglow fades
        var t = _boltClock;
        var on = t < 0.07f || t is > 0.12f and < 0.17f || t is > 0.26f and < 0.31f;
        _bolt.Visible = on;
        if (on && !Flashed && !_boltHold) { _flash = 1; Flashed = true; }
        if (_boltHold) _flash = 0.5f;
        if (_boltLight != null) _boltLight.LightEnergy = on ? 14 : Mathf.Max(0, _boltLight.LightEnergy - dt * 40);
        if (t > 0.05f && _sparks != null && !_sparks.Emitting) _sparks.Emitting = true;
        if (t > 2.5f)
        {
            _boltClock = -1;
            _bolt.QueueFree(); _bolt = null;
            _boltLight?.QueueFree(); _boltLight = null;
            _sparks?.QueueFree(); _sparks = null;
        }
    }

    // ---- fire ----

    void BuildFire(Disaster d)
    {
        var hall = _state.Rooms.FirstOrDefault(r => r.Id == d.Hall);
        var b = _state.Buildings.FirstOrDefault(x => x.Id == d.Building);
        if (hall == null || b == null) return;
        _fireBuilding = b.Id;
        var s = _state.PlotSize;
        var centre = new Vector3(hall.X + hall.W / 2f, 0, hall.Z + hall.D / 2f);
        var gas = d.Mitigated;
        if (!Underground)
        {
            // smoke out of the roof vents: thick and dark when it burns, a short pale puff of vented gas when it held
            var roof = Open(b) ? Base(_viewFloor) + FloorH : Base(b.Floors - 1) + FloorH + 0.6f;
            var plume = FireSmoke(gas);
            plume.Position = new Vector3(centre.X, roof, centre.Z);
            _incident.AddChild(plume);
            if (!gas)
            {
                var glow = new OmniLight3D { Position = new Vector3(centre.X, Base(hall.Floor) + 1.2f, centre.Z), LightColor = new Color("#ff7a2a"), OmniRange = 14, LightEnergy = 3, ShadowEnabled = false, Name = "FireGlow" };
                _incident.AddChild(glow);
            }
        }
        if (hall.GasSuppression && Open(b) && hall.Floor == _viewFloor)
        {
            var mist = GasMist(hall.W, hall.D);
            mist.Position = new Vector3(centre.X, Base(hall.Floor) + 0.2f, centre.Z);
            _incident.AddChild(mist);
        }
        if (Underground) return;
        // fire engines on the public road in front of the building, blue lights flashing
        if (Assets.Has("made/fire_engine.glb"))
        {
            var n = gas ? 1 : 2;
            for (var i = 0; i < n; i++)
            {
                var x = Mathf.Clamp(b.X + b.W / 2f + (i - (n - 1) / 2f) * 10.5f, 6, s - 6);
                var truck = new Node3D { Position = new Vector3(x, 0, s + 2.3f), RotationDegrees = new Vector3(0, 90, 0) };
                _incident.AddChild(truck);
                Assets.Place(truck, "made/fire_engine.glb", Vector3.Zero, 1, 0, Models.MadeMat);
                foreach (var z in new[] { 3.9f, -4.2f })
                {
                    var l = new OmniLight3D { Position = new Vector3(0, 3.1f, z), LightColor = new Color("#3b6bff"), OmniRange = 16, LightEnergy = 0, ShadowEnabled = false };
                    truck.AddChild(l);
                    _blues.Add(l);
                }
            }
        }
        Evacuation(b, d.Id);
    }

    static GpuParticles3D FireSmoke(bool gas)
    {
        var ramp = new Gradient();
        if (gas)
        {
            ramp.SetColor(0, new Color(0.85f, 0.88f, 0.9f, 0));
            ramp.SetColor(1, new Color(0.9f, 0.92f, 0.94f, 0));
            ramp.AddPoint(0.1f, new Color(0.82f, 0.85f, 0.88f, 0.35f));
        }
        else
        {
            ramp.SetColor(0, new Color(0.05f, 0.05f, 0.05f, 0));
            ramp.SetColor(1, new Color(0.35f, 0.34f, 0.33f, 0));
            ramp.AddPoint(0.06f, new Color(0.06f, 0.055f, 0.05f, 0.95f));
            ramp.AddPoint(0.5f, new Color(0.16f, 0.15f, 0.14f, 0.7f));
        }
        var scale = new Curve();
        scale.AddPoint(new Vector2(0, 0.3f));
        scale.AddPoint(new Vector2(1, 1f));
        return new GpuParticles3D
        {
            Amount = gas ? 24 : 70,
            Lifetime = gas ? 5 : 11,
            Preprocess = 6,
            Randomness = 0.5f,
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = gas ? 1 : 2.2f,
                Direction = Vector3.Up, Spread = 12,
                InitialVelocityMin = gas ? 1.5f : 2.5f, InitialVelocityMax = gas ? 2.5f : 4.5f,
                Gravity = new Vector3(1.2f, 0.6f, 0.4f),
                DampingMin = 0.4f, DampingMax = 0.8f,
                ScaleMin = gas ? 2.5f : 3.5f, ScaleMax = gas ? 4 : 7,
                ScaleCurve = new CurveTexture { Curve = scale },
                ColorRamp = new GradientTexture1D { Gradient = ramp },
                AngleMin = 0, AngleMax = 360, AngularVelocityMin = -12, AngularVelocityMax = 12,
                TurbulenceEnabled = true, TurbulenceNoiseStrength = 1.2f, TurbulenceNoiseScale = 4,
                TurbulenceInfluenceMin = 0.03f, TurbulenceInfluenceMax = 0.09f,
            },
            DrawPass1 = SmokePuff(true),
            VisibilityAabb = new Aabb(new Vector3(-40, -5, -40), new Vector3(80, 90, 80)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            LocalCoords = false,
            Name = "FireSmoke",
        };
    }

    /// <summary>The inert gas filling the hall: a pale haze hugging the raised floor.</summary>
    static GpuParticles3D GasMist(int w, int d)
    {
        var ramp = new Gradient();
        ramp.SetColor(0, new Color(0.86f, 0.92f, 1f, 0));
        ramp.SetColor(1, new Color(0.86f, 0.92f, 1f, 0));
        ramp.AddPoint(0.3f, new Color(0.86f, 0.92f, 1f, 0.22f));
        ramp.AddPoint(0.7f, new Color(0.86f, 0.92f, 1f, 0.16f));
        return new GpuParticles3D
        {
            Amount = Math.Clamp(w * d / 4, 30, 160),
            Lifetime = 6,
            Preprocess = 6,
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(w / 2f - 0.5f, 0.3f, d / 2f - 0.5f),
                Direction = Vector3.Up, Spread = 90, InitialVelocityMin = 0.05f, InitialVelocityMax = 0.25f,
                Gravity = Vector3.Zero, ScaleMin = 1.5f, ScaleMax = 2.6f,
                ColorRamp = new GradientTexture1D { Gradient = ramp },
                AngleMin = 0, AngleMax = 360,
            },
            DrawPass1 = SmokePuff(true),
            VisibilityAabb = new Aabb(new Vector3(-w, -2, -d), new Vector3(2 * w, 6, 2 * d)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Name = "GasMist",
        };
    }

    /// <summary>The assembly point near the road with the evacuated staff standing round the sign.</summary>
    void Evacuation(Building b, int seed)
    {
        var s = _state.PlotSize;
        bool Free(int x, int z) => _state.InPlot(x, z) && _state.BuildingAt(x, z) == null && _state.ObjectAt(x, z) == null;
        var cx = Math.Clamp(b.X + b.W / 2, 3, s - 4);
        (int x, int z)? spot = null;
        for (var r = 0; r < s && spot == null; r++)
            foreach (var x in new[] { cx + r, cx - r })
                for (var z = s - 3; z > s - 14 && spot == null; z--)
                    if (Enumerable.Range(-2, 5).All(dx => Enumerable.Range(-1, 3).All(dz => Free(x + dx, z + dz)))) spot = (x, z);
        if (spot is not { } p) return;
        var at = new Vector3(p.x + 0.5f, 0, p.z + 0.5f);
        if (Assets.Has("made/assembly_sign.glb"))
        {
            var face = Mathf.RadToDeg(Mathf.Atan2(b.X + b.W / 2f - at.X, b.Z + b.D / 2f - at.Z));
            Assets.Place(_incident, "made/assembly_sign.glb", at + new Vector3(0, 0, 1.2f), 1, face, Models.MadeMat);
            var yaw = Mathf.DegToRad(face);
            _incident.AddChild(new Label3D
            {
                Text = Loc.T("sign_assembly"), FontSize = 22, PixelSize = 0.004f, Modulate = Colors.White, OutlineSize = 0,
                Position = at + new Vector3(0, 1.66f, 1.2f) + new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw)) * 0.055f,
                Rotation = new Vector3(0, yaw, 0), DoubleSided = false,
            });
        }
        var rng = new Random(seed);
        var roles = new[] { StaffRole.Support, StaffRole.Electrical, StaffRole.Cooling, StaffRole.Noc, StaffRole.Receptionist, StaffRole.Cleaner, StaffRole.NetworkEng, StaffRole.Guard, StaffRole.Helpdesk, StaffRole.Logistics };
        var n = Math.Min(roles.Length, 6 + (_sim?.Agents.Count(a => b.Contains((int)a.X, (int)a.Z)) ?? 2));
        var look = new Vector3(b.X + b.W / 2f, 0, b.Z + b.D / 2f);
        for (var i = 0; i < n; i++)
        {
            var fig = People.Create(Role.Staff, 9000 + seed * 13 + i, roles[i]);
            var ang = i * 2.4f + (float)rng.NextDouble() * 0.6f;
            var rad = 0.9f + (i % 3) * 0.55f;
            fig.Position = at + new Vector3(Mathf.Cos(ang) * rad, 0, Mathf.Sin(ang) * rad * 0.7f);
            var to = look + new Vector3((float)rng.NextDouble() * 4 - 2, 0, 0) - fig.Position;
            fig.Rotation = new Vector3(0, Mathf.Atan2(to.X, to.Z), 0);
            _incident.AddChild(fig);
            _evacuees.Add((fig, (float)rng.NextDouble() * 10));
        }
    }

    /// <summary>Staff inside the burning building are out at the assembly point, so hide them indoors.</summary>
    bool Evacuated(Agent a) => _fireBuilding != 0 && a.Role is Role.Staff or Role.Visitor or Role.Guest
        && _state.BuildingAt((int)Math.Floor(a.X), (int)Math.Floor(a.Z)) is { } b && b.Id == _fireBuilding;

    void AnimateIncident(Disaster d, float dt)
    {
        AnimateBolt(dt);
        if (_incident == null || d == null) return;
        if (_floodWater != null)
        {
            var share = FloodShare(d.StartHour, d.EndHour, _state.Hours);
            _floodWater.Visible = share > 0.01f;
            _floodWater.Position = new Vector3(_floodWater.Position.X, (float)d.Depth * share + 0.01f, _floodWater.Position.Z);
        }
        if (_blues.Count > 0)
        {
            var t = Time.GetTicksMsec() / 1000.0;
            for (var i = 0; i < _blues.Count; i++)
            {
                var ph = (t * 1.4 + i * 0.5) % 1.0;
                _blues[i].LightEnergy = ph < 0.08 || ph is > 0.16 and < 0.24 ? 5 : 0;
            }
        }
        var glow = _incident.GetNodeOrNull<OmniLight3D>("FireGlow");
        if (glow != null) glow.LightEnergy = 2.4f + 1.2f * Mathf.Sin(Time.GetTicksMsec() / 90f) * Mathf.Sin(Time.GetTicksMsec() / 37f);
        foreach (var (p, _) in _evacuees) p.Animate(dt, new Motion { Pose = PersonPose.Idle, Detail = p.GlobalPosition.DistanceTo(_camPos) < 30 });
    }
}
