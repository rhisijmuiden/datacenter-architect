using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;
using static DatacenterArchitect.World.Models;

namespace DatacenterArchitect.World;

/// <summary>
/// Indoor look for the first-person walk: real ceilings (a dark exposed slab with beams, sprinkler pipes and smoke
/// detectors over data halls; a suspended tile ceiling elsewhere), lit ceiling fixtures, exit signs over the doors,
/// and a small pool of real lights that follows the walker from fixture to fixture. Only the nearest fixtures carry a
/// light, so a hall of any size costs the same; the pool size follows Options › Graphics › Lighting quality.
/// </summary>
public partial class WorldView
{
    /// <summary>Ceiling fixtures of the open floor (world position under the diffuser, floor id), filled by RoomLights.</summary>
    readonly List<(Vector3 at, int floor, bool hall)> _fixtures = new();
    readonly List<OmniLight3D> _pool = new();
    double _poolTimer;
    /// <summary>The player is walking in first person (sharper sun shadows near the walker, reflections on).</summary>
    public bool Walking;
    /// <summary>Lighting quality from Options (0 standard, 1 high, 2 ultra).</summary>
    int _lighting = 1;

    /// <summary>Real lights per lighting quality, and how many of the nearest cast shadows per shadow quality.</summary>
    static readonly int[] PoolSize = { 10, 18, 28 };
    static readonly int[] PoolShadows = { 0, 0, 0, 3 };

    /// <summary>Ceilings for the open floor in first person: tiles over the whole floor, a dark slab with services over each data hall.</summary>
    void InteriorCeiling(Node3D root, Building b, int f)
    {
        var y = Base(f);
        var top = y + FloorH - 0.12f;
        var c = Box(root, new Vector3(b.X + b.W / 2f, top + 0.06f, b.Z + b.D / 2f), new Vector3(b.W, 0.12f, b.D), new Color("#dfe3e6"), 0.95f);
        c.MaterialOverride = HallLook.TileCeiling;
        var beams = new List<Transform3D>(); var pipes = new List<Transform3D>(); var heads = new List<Transform3D>(); var detectors = new List<Transform3D>();
        foreach (var r in _state.Rooms.Where(r => r.BuildingId == b.Id && r.Floor == f && r.Type == RoomType.DataHall && r.Stage == Stage.Done))
        {
            // the exposed slab: one strip per run of cells, just under the tile ceiling
            foreach (var (mid, size) in Runs(r))
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new QuadMesh { Size = new Vector2(size.X, size.Z), Orientation = PlaneMesh.OrientationEnum.Y },
                    Position = new Vector3(mid.X, top - 0.01f, mid.Z), MaterialOverride = HallLook.HallCeiling,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
            // concrete beams across the hall every 6 m
            for (var x = r.X + 3; x < r.X + r.W; x += 6)
                foreach (var (z0, z1) in Spans(Enumerable.Range(r.Z, r.D).Where(z => r.Contains(x, z))))
                    beams.Add(new Transform3D(Basis.Identity.Scaled(new Vector3(1, 1, z1 - z0 + 1)), new Vector3(x, top - 0.25f, (z0 + z1 + 1) / 2f)));
            // red sprinkler mains along the hall between the light rows, a head every 3 m; smoke detectors on the slab
            for (var z = r.Z + 2; z < r.Z + r.D - 1; z += 3)
                foreach (var (x0, x1) in Spans(Enumerable.Range(r.X, r.W).Where(x => r.Contains(x, z))))
                {
                    pipes.Add(new Transform3D(Basis.Identity.Rotated(Vector3.Forward, Mathf.Pi / 2).Scaled(new Vector3(x1 - x0 + 1, 1, 1)), new Vector3((x0 + x1 + 1) / 2f, top - 0.22f, z + 0.5f)));
                    for (var x = x0 + 1; x <= x1; x += 3)
                    {
                        heads.Add(new Transform3D(Basis.Identity, new Vector3(x + 0.5f, top - 0.3f, z + 0.5f)));
                        if ((x - r.X) % 6 == 1) detectors.Add(new Transform3D(Basis.Identity, new Vector3(x + 0.5f, top - 0.03f, z - 0.5f)));
                    }
                }
        }
        Multi(root, new BoxMesh { Size = new Vector3(0.35f, 0.5f, 1f) }, beams, new Color("#30353b"), false);
        Multi(root, new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.035f, Height = 1f, RadialSegments = 8 }, pipes, new Color("#b8302a"), false);
        Multi(root, new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.012f, Height = 0.12f, RadialSegments = 6 }, heads, new Color("#c9a24a"), false);
        Multi(root, new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.06f, Height = 0.05f, RadialSegments = 12 }, detectors, new Color("#eef0f1"), false);
    }

    /// <summary>Green exit signs over both sides of every door on the open floor.</summary>
    void ExitSigns(Node3D root, IEnumerable<Door> doors, float y, float wallH)
    {
        if (wallH < 2.7f) return;
        var text = Loc.T("sign_exit");
        foreach (var d in doors)
        {
            var dw = Catalog.Doors[d.Type].Width;
            if (dw > 2) continue; // no sign over roll-up and wide loading doors
            Vector3 p, n;
            if (d.Dir == 0) { p = new Vector3(d.X, y, d.Z + dw / 2f); n = new Vector3(1, 0, 0); }
            else { p = new Vector3(d.X + dw / 2f, y, d.Z); n = new Vector3(0, 0, 1); }
            foreach (var s in new[] { 1, -1 })
            {
                var face = n * s;
                var yaw = Mathf.RadToDeg(Mathf.Atan2(face.X, face.Z));
                var sign = new Node3D { Position = p + face * 0.16f + Vector3.Up * 2.5f, RotationDegrees = new Vector3(0, yaw, 0) };
                root.AddChild(sign);
                sign.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.15f, 0.05f) }, MaterialOverride = HallLook.ExitGlow, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
                sign.AddChild(new Label3D
                {
                    Text = text, Font = _font, FontSize = 48, PixelSize = Math.Min(0.0022f, 0.36f / Math.Max(1, _font.GetStringSize(text, HorizontalAlignment.Left, -1, 48).X)),
                    OutlineSize = 0, Modulate = new Color(1, 1, 1), Position = new Vector3(0, 0, 0.027f), DoubleSided = false, Shaded = false,
                });
            }
        }
    }

    /// <summary>A room's floor as strips (centre, size), one per run of cells in a row.</summary>
    static IEnumerable<(Vector3 mid, Vector3 size)> Runs(Room r)
    {
        if (r.Cells.Count == 0) { yield return (new Vector3(r.X + r.W / 2f, 0, r.Z + r.D / 2f), new Vector3(r.W, 0, r.D)); yield break; }
        foreach (var row in r.CellList().GroupBy(c => c.z))
            foreach (var (x0, x1) in Spans(row.Select(c => c.x)))
                yield return (new Vector3((x0 + x1 + 1) / 2f, 0, row.Key + 0.5f), new Vector3(x1 - x0 + 1, 0, 1));
    }

    /// <summary>Runs of consecutive whole numbers (first, last).</summary>
    static IEnumerable<(int a, int b)> Spans(IEnumerable<int> values)
    {
        var v = values.OrderBy(x => x).ToList();
        if (v.Count == 0) yield break;
        var start = v[0]; var prev = start;
        for (var i = 1; i <= v.Count; i++)
        {
            if (i < v.Count && v[i] == prev + 1) { prev = v[i]; continue; }
            yield return (start, prev);
            if (i < v.Count) { start = v[i]; prev = start; }
        }
    }

    /// <summary>Move the light pool to the fixtures nearest the walker (a few times a second) and hide it outdoors.</summary>
    void IndoorLights(double delta)
    {
        var on = Indoor && _fullWalls;
        if (!on)
        {
            foreach (var l in _pool) if (l.Visible) l.Visible = false;
            return;
        }
        _poolTimer -= delta;
        if (_poolTimer > 0) return;
        _poolTimer = 0.2;
        var size = PoolSize[Math.Clamp(_lighting, 0, 2)];
        var shadows = AppSettings.Instance.Shadows ? PoolShadows[Math.Clamp(_shadowQ, 0, 3)] : 0;
        while (_pool.Count < size)
        {
            var l = new OmniLight3D
            {
                OmniRange = 7.5f, OmniAttenuation = 1.4f, LightEnergy = 1.5f, LightColor = new Color("#f1f5ff"), LightSpecular = 0.6f,
                DistanceFadeEnabled = true, DistanceFadeBegin = 16, DistanceFadeLength = 6, ShadowBlur = 1.5f, Visible = false,
            };
            AddChild(l);
            _pool.Add(l);
        }
        var me = WeatherCenter;
        var near = _fixtures.Where(f => f.floor == _viewFloor).OrderBy(f => (f.at - me).LengthSquared()).Take(size).ToList();
        for (var i = 0; i < _pool.Count; i++)
        {
            var l = _pool[i];
            if (i >= near.Count || i >= size) { l.Visible = false; continue; }
            var (at, _, hall) = near[i];
            l.Position = at + Vector3.Down * 0.12f;
            // halls: cool 5000 K LED strips; offices and corridors: warmer panels
            l.LightColor = hall ? new Color("#eef4ff") : new Color("#ffe8cf");
            l.LightEnergy = hall ? 1.35f : 1.2f;
            l.ShadowEnabled = i < shadows;
            l.Visible = true;
        }
    }

    /// <summary>Sun shadow reach per shadow quality, for the overview and for walking.</summary>
    static readonly float[] ShadowReach = { 100, 140, 170, 240 }, WalkShadowReach = { 50, 60, 70, 90 };
    int _shadowQ = 2, _detail = 1;
    bool _reflections = true, _volumetric;

    /// <summary>Options › Graphics: shadow quality, reflections, volumetric haze and detail.</summary>
    void GraphicsQuality(AppSettings s)
    {
        _shadowQ = Math.Clamp(s.ShadowQuality, 0, 3);
        _detail = Math.Clamp(s.Detail, 0, 2);
        Lamps.Beams = _detail > 0;
        _reflections = s.Reflections;
        _volumetric = s.VolumetricFog;
        _eyeAdapt = s.EyeAdaptation;
        HdQuality(_detail, s.Lighting, s.ShadowQuality);
        WindowLook.SetQuality(_detail);
        RenderingServer.DirectionalShadowAtlasSetSize(_shadowQ switch { 0 => 2048, 1 => 4096, _ => 8192 }, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(_shadowQ switch
        {
            0 => RenderingServer.ShadowQuality.Hard, 1 => RenderingServer.ShadowQuality.SoftLow, 2 => RenderingServer.ShadowQuality.SoftMedium, _ => RenderingServer.ShadowQuality.SoftUltra,
        });
        RenderingServer.PositionalSoftShadowFilterSetQuality(_shadowQ >= 3 ? RenderingServer.ShadowQuality.SoftHigh : RenderingServer.ShadowQuality.SoftLow);
        if (Sun != null)
        {
            Sun.DirectionalShadowMode = _shadowQ == 0 ? DirectionalLight3D.ShadowMode.Parallel2Splits : DirectionalLight3D.ShadowMode.Parallel4Splits;
            Sun.DirectionalShadowMaxDistance = Walking ? WalkShadowReach[_shadowQ] : ShadowReach[_shadowQ];
        }
        // ambient occlusion and bounce light quality, and the server detail range inside racks
        var q = _detail switch { 0 => RenderingServer.EnvironmentSsaoQuality.Low, 1 => RenderingServer.EnvironmentSsaoQuality.Medium, _ => RenderingServer.EnvironmentSsaoQuality.Ultra };
        RenderingServer.EnvironmentSetSsaoQuality(q, _detail < 2, 0.5f, 2, 50, 300);
        RenderingServer.EnvironmentSetSsilQuality((RenderingServer.EnvironmentSsilQuality)(int)q, _detail < 2, 0.5f, 4, 50, 300);
        if (RackRenderer.SetDetail(_detail) && _racks != null) { _racks.Clear(); _objRev = -1; }
        SetPlantDetail(_detail);
        GrassFieldLevel(_detail);
        CablingQuality();
        PowerQuality();
        if (IsInsideTree())
        {
            var vp = GetViewport();
            vp.MeshLodThreshold = _detail switch { 0 => 2f, 1 => 1f, _ => 0.5f };
            vp.AnisotropicFilteringLevel = _detail switch { 0 => Viewport.AnisotropicFiltering.Anisotropy2X, 1 => Viewport.AnisotropicFiltering.Anisotropy4X, _ => Viewport.AnisotropicFiltering.Anisotropy16X };
            vp.PositionalShadowAtlasSize = _shadowQ >= 3 ? 8192 : 4096;
        }
        _poolTimer = 0;
    }

    bool _eyeAdapt = true;

    /// <summary>The camera exposure that adapts in first person: from daylight into a hall the view is briefly dark, then the
    /// eye opens up; walking out it is bright for a moment. Kept within a narrow band so the look never jumps.</summary>
    readonly CameraAttributesPractical _eye = new()
    {
        AutoExposureEnabled = false, AutoExposureScale = 0.4f, AutoExposureSpeed = 1.2f,
        AutoExposureMinSensitivity = 200, AutoExposureMaxSensitivity = 480,
    };

    /// <summary>The HD layer of the quality settings: volumetric haze resolution, global illumination rays and resolution,
    /// reflection roughness, smoother glow, sharper sky reflections and lamp shadow softness.</summary>
    void HdQuality(int detail, int lighting, int shadowQ)
    {
        // volumetric haze: a finer froxel grid on Ultra so light shafts get crisp edges instead of blocky steps
        RenderingServer.EnvironmentSetVolumetricFogVolumeSize(detail switch { 0 => 48, 1 => 64, _ => 128 }, detail switch { 0 => 48, 1 => 64, _ => 128 });
        RenderingServer.EnvironmentSetVolumetricFogFilterActive(detail >= 1);
        // global illumination (Lighting Ultra): more rays and full resolution on Ultra detail
        RenderingServer.EnvironmentSetSdfgiRayCount(detail >= 2 ? RenderingServer.EnvironmentSdfgiRayCount.Count64 : RenderingServer.EnvironmentSdfgiRayCount.Count32);
        RenderingServer.EnvironmentSetSdfgiFramesToConverge(detail >= 2 ? RenderingServer.EnvironmentSdfgiFramesToConverge.In20Frames : RenderingServer.EnvironmentSdfgiFramesToConverge.In15Frames);
        RenderingServer.GISetUseHalfResolution(detail < 2);
        // glossy floors and wet streets: blurred reflections follow the surface roughness
        RenderingServer.EnvironmentSetSsrRoughnessQuality(detail switch
        {
            0 => RenderingServer.EnvironmentSsrRoughnessQuality.Disabled, 1 => RenderingServer.EnvironmentSsrRoughnessQuality.Low, _ => RenderingServer.EnvironmentSsrRoughnessQuality.High,
        });
        RenderingServer.EnvironmentGlowSetUseBicubicUpscale(detail >= 1);
        // the sky reflected in glass and metal: a sharper map on Ultra
        if (_env?.Environment?.Sky is { } sky) sky.RadianceSize = detail >= 2 ? Sky.RadianceSizeEnum.Size512 : Sky.RadianceSizeEnum.Size256;
        if (_env != null) _env.CameraAttributes = _eye;
    }

    /// <summary>Indoor/outdoor switches that follow the walker: reflections, fixture glow, sharper shadows, haze.</summary>
    void WalkLook(Godot.Environment env)
    {
        _lighting = AppSettings.Instance.Lighting;
        HallLook.Diffuser.EmissionEnergyMultiplier = Indoor ? 5.5f : 1.4f;
        HallLook.ExitGlow.EmissionEnergyMultiplier = Indoor ? 2.2f : 1.2f;
        if (env == null) return;
        // screen-space reflections: glossy hall floors and wet streets; in the overview only on Ultra detail
        env.SsrEnabled = _reflections && (Walking || _detail >= 2);
        env.SsrMaxSteps = _detail >= 2 ? 96 : 48;
        env.SsrFadeIn = 0.2f;
        env.SsrFadeOut = 2f;
        env.SsrDepthTolerance = 0.3f;
        // volumetric haze: lamp glow in the halls, soft sun shafts outside; very thin in the overview so the site stays clear
        env.VolumetricFogEnabled = _volumetric && AppSettings.Instance.Fog;
        env.VolumetricFogDensity = Indoor ? 0.006f : Walking ? 0.0025f : 0.0009f;
        env.VolumetricFogAlbedo = Indoor ? new Color("#e6eef8") : new Color("#f1ece2");
        env.VolumetricFogLength = Indoor ? 40 : Walking ? 90 : 160;
        env.VolumetricFogAnisotropy = 0.55f;
        env.VolumetricFogAmbientInject = 0.15f;
        if (Sun != null) Sun.DirectionalShadowMaxDistance = Walking ? WalkShadowReach[_shadowQ] : ShadowReach[_shadowQ];
        _eye.AutoExposureEnabled = _eyeAdapt && Walking;
    }
}
