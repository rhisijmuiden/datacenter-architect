using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Water vapour over evaporative cooling: running cooling towers send up a big soft plume, chillers a light wisp.
/// The plume grows and thins as it rises, drifts with a light breeze, is lit by the sun (pink at dusk, grey under
/// clouds) and is thicker on cold, damp days and gone on a hot dry afternoon, like the real thing. One GPU particle
/// emitter per unit; switched off with Options › Effects › Moving parts.
/// </summary>
public partial class WorldView
{
    readonly List<(GpuParticles3D p, float strength)> _plumes = new();
    static ParticleProcessMaterial _plumeTower, _plumeChiller;
    static QuadMesh _puffTower, _puffChiller;
    static StandardMaterial3D _puffMat;

    /// <summary>How much vapour a running unit gives (0 = none).</summary>
    static float VaporOf(ObjKind k) => k switch { ObjKind.CoolingTower => 1f, ObjKind.Chiller => 0.4f, _ => 0f };

    /// <summary>Add a plume on top of a running cooling unit.</summary>
    void AddPlume(Node3D unit, PlacedObject o)
    {
        var strength = VaporOf(o.Kind);
        if (strength <= 0 || o.Status != ObjStatus.Live || !MovingParts || o.Floor == GameState.BasementFloor) return;
        var top = TopOf(unit);
        var tower = o.Kind == ObjKind.CoolingTower;
        var p = new GpuParticles3D
        {
            Amount = tower ? 48 : 16,
            Lifetime = tower ? 9 : 5,
            Preprocess = tower ? 9 : 5,
            ProcessMaterial = tower ? _plumeTower ??= PlumeProcess(true) : _plumeChiller ??= PlumeProcess(false),
            DrawPass1 = tower ? _puffTower ??= Puff(2.6f) : _puffChiller ??= Puff(1.2f),
            Position = new Vector3(0, top - 0.1f, 0),
            VisibilityAabb = new Aabb(new Vector3(-20, -2, -20), new Vector3(40, 40, 40)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            LocalCoords = false,
            AmountRatio = PlumeRatio(strength),
            Randomness = 0.4f,
            Name = "Vapor",
        };
        unit.AddChild(p);
        _plumes.Add((p, strength));
    }

    /// <summary>Highest point of a unit's meshes, in its own space.</summary>
    static float TopOf(Node3D n)
    {
        var top = 1.5f;
        foreach (var mi in n.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            if (mi.Mesh != null)
            {
                var a = mi.Mesh.GetAabb();
                var t = mi.Transform;
                for (var p = mi.GetParent() as Node3D; p != null && p != n; p = p.GetParent() as Node3D) t = p.Transform * t;
                top = Math.Max(top, (t * a.End).Y);
                top = Math.Max(top, (t * a.Position).Y);
            }
        return top;
    }

    static ParticleProcessMaterial PlumeProcess(bool tower)
    {
        var scale = new Curve();
        scale.AddPoint(new Vector2(0, 0.35f));
        scale.AddPoint(new Vector2(0.4f, 0.8f));
        scale.AddPoint(new Vector2(1, 1f));
        var fade = new Gradient();
        fade.SetColor(0, new Color(1, 1, 1, 0));
        fade.SetOffset(0, 0);
        fade.SetColor(1, new Color(1, 1, 1, 0));
        fade.SetOffset(1, 1);
        fade.AddPoint(0.12f, new Color(1, 1, 1, tower ? 0.62f : 0.4f));
        fade.AddPoint(0.55f, new Color(1, 1, 1, tower ? 0.32f : 0.18f));
        return new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = tower ? 0.9f : 0.6f,
            Direction = new Vector3(0.15f, 1, 0.05f),
            Spread = tower ? 10 : 18,
            InitialVelocityMin = tower ? 1.8f : 0.8f,
            InitialVelocityMax = tower ? 2.6f : 1.3f,
            // a light breeze pushes the rising vapour sideways
            Gravity = new Vector3(0.45f, 0.05f, 0.15f),
            DampingMin = 0.15f, DampingMax = 0.3f,
            ScaleMin = tower ? 1.2f : 0.8f, ScaleMax = tower ? 2.2f : 1.3f,
            ScaleCurve = new CurveTexture { Curve = scale },
            ScaleOverVelocityMax = 0,
            ColorRamp = new GradientTexture1D { Gradient = fade },
            AngleMin = 0, AngleMax = 360,
            AngularVelocityMin = -8, AngularVelocityMax = 8,
            TurbulenceEnabled = true,
            TurbulenceNoiseStrength = 0.8f,
            TurbulenceNoiseScale = 4,
            TurbulenceInfluenceMin = 0.03f, TurbulenceInfluenceMax = 0.08f,
        };
    }

    static QuadMesh Puff(float size)
    {
        if (_puffMat == null)
        {
            // a soft round puff: a radial gradient with a lumpy edge, lit like a cloud and faded into the ground
            var g = new Gradient();
            g.SetColor(0, new Color(1, 1, 1, 1));
            g.SetColor(1, new Color(1, 1, 1, 0));
            g.AddPoint(0.45f, new Color(1, 1, 1, 0.65f));
            var tex = new GradientTexture2D { Gradient = g, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f), Width = 64, Height = 64 };
            _puffMat = new StandardMaterial3D
            {
                AlbedoTexture = tex,
                AlbedoColor = new Color("#f4f6f8"),
                VertexColorUseAsAlbedo = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                BillboardKeepScale = true,
                ProximityFadeEnabled = true, ProximityFadeDistance = 1.2f,
                Roughness = 1, SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
                DiffuseMode = BaseMaterial3D.DiffuseModeEnum.LambertWrap,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            };
        }
        return new QuadMesh { Size = new Vector2(size, size), Material = _puffMat };
    }

    /// <summary>More vapour on cold, damp days; hardly any on a hot dry afternoon.</summary>
    float PlumeRatio(float strength)
    {
        var t = (float)Now.TempC;
        var cold = Mathf.Clamp((24 - t) / 22f, 0.15f, 1f);
        return Mathf.Clamp(strength * (0.45f + 0.55f * cold) + _wet * 0.2f, 0.05f, 1f);
    }

    /// <summary>Called with the sky update: follow the weather and drop plumes whose unit is gone.</summary>
    void UpdatePlumes()
    {
        _plumes.RemoveAll(p => !GodotObject.IsInstanceValid(p.p) || !p.p.IsInsideTree());
        foreach (var (p, s) in _plumes)
        {
            p.AmountRatio = PlumeRatio(s);
            p.Emitting = MovingParts;
        }
    }
}
