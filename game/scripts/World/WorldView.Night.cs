using System;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Night and weather in HD, on top of the step 10 sky: paving and equipment that get wet and stay wet for a while after
/// a shower, puddles and splash rings, snow on everything that faces up, hoar frost on cold clear mornings, bare
/// deciduous trees in winter, morning mist, a starry sky with the moon in its phase, lamp light hanging in rain and fog,
/// and street lamps along the public road. Costs per graphics preset: splash count and the lamps' light cones in the
/// haze follow the Detail and Volumetric fog settings.
/// </summary>
public partial class WorldView
{
    /// <summary>Meta key on a night light: its energy relative to the shared lamp energy (spots need more than omnis).</summary>
    public const string LampGain = "lamp_gain";
    static readonly int[] SplashCount = { 900, 2400, 4800 };

    /// <summary>Wet ground, snow, frost and bare trees from the weather; writes the global shader values.</summary>
    void WeatherSurfaces(WeatherNow w, float dt, float hour, DateTime date, float wetT)
    {
        var snap = SnapFrames > 0;
        // the ground gets wet with the first drops and dries slowly after the rain; melting snow leaves it wet too
        var groundT = Mathf.Max(wetT, w.TempC > 1.5 && _snowK > 0.05f ? 0.55f : 0f);
        if (!WeatherFx) groundT = 0;
        _damp = snap ? groundT : Mathf.Lerp(_damp, groundT, Mathf.Min(1, dt * (groundT > _damp ? 0.5f : 0.04f)));
        // hoar frost: cold, clear or misty nights and mornings, gone by late morning or under snow
        var cold = Mathf.Clamp((1.5f - (float)w.TempC) / 4f, 0, 1);
        var clock = hour < 9 ? 1 : hour < 11.5f ? 1 - (hour - 9) / 2.5f : hour > 18 ? Mathf.Clamp((hour - 18) / 3, 0, 1) : 0;
        var sky = w.Kind switch { WeatherKind.Clear => 1f, WeatherKind.Fog => 0.85f, WeatherKind.Cloudy => 0.45f, _ => 0f };
        var frostT = WeatherFx && Seasons ? cold * clock * sky * (1 - Mathf.Clamp(_snowK * 1.5f, 0, 1)) : 0;
        _frost = snap ? frostT : Mathf.Lerp(_frost, frostT, Mathf.Min(1, dt * 0.3f));
        // deciduous trees lose their leaves through November and get them back in April
        var m = date.Month + (date.Day - 1) / 31f;
        var bare = !Seasons ? 0 : m < 3 ? 1 : m < 4.2f ? 1 - (m - 3) / 1.2f : m < 10.6f ? 0 : m < 12 ? (m - 10.6f) / 1.4f : 1;
        if (Mathf.Abs(bare - _bare) > 0.01f) _bare = bare;
        WeatherCoat.Set(Indoor ? 0 : _damp, _wet, _snowK, _frost, 1 - (float)w.Daylight, _bare);
        CoverMap();
    }

    /// <summary>Roof height per metre of the plot, so rain, snow and splashes stay out of the buildings.</summary>
    void CoverMap()
    {
        if (_state == null || _coverRev == _state.LayoutRevision) return;
        _coverRev = _state.LayoutRevision;
        var s = Math.Max(1, _state.PlotSize);
        var img = Image.CreateEmpty(s, s, false, Image.Format.Rf);
        foreach (var b in _state.Buildings)
        {
            var roof = (Base(b.Floors - 1) + FloorH + 0.3f) / 64f;
            for (var z = Math.Max(0, b.Z); z < Math.Min(s, b.Z + b.D); z++)
                for (var x = Math.Max(0, b.X); x < Math.Min(s, b.X + b.W); x++)
                    if (b.Contains(x, z)) img.SetPixel(x, z, new Color(roof, 0, 0));
        }
        WeatherCoat.Cover(img, new Vector4(0, 0, s, s));
    }

    /// <summary>Splash rings where the rain lands, around the camera.</summary>
    void Splashes(float radius)
    {
        var d = Math.Clamp(_detail, 0, 2);
        if (_splash == null || _splashDetail != d)
        {
            _splash?.QueueFree();
            _splash = WeatherCoat.Splashes(SplashCount[d]);
            _splashDetail = d;
            AddChild(_splash);
        }
        var on = _wet > 0.05f && !Indoor && WeatherFx && MovingParts;
        _splash.Emitting = on;
        _splash.AmountRatio = Mathf.Clamp(_wet, 0, 1);
        _splash.GlobalPosition = new Vector3(WeatherCenter.X, 0, WeatherCenter.Z);
        if (_splash.ProcessMaterial is ShaderMaterial pm) pm.SetShaderParameter("radius", Mathf.Min(radius, 45));
    }

    /// <summary>The night sky (stars, moon), morning mist, and lamp light that hangs in rain and fog.</summary>
    void NightAir(Godot.Environment env, float night, float hour, DateTime date)
    {
        // moon: phase from the synodic month, rising in the east in the evening and setting in the west in the morning
        var days = (date - new DateTime(2000, 1, 6, 18, 14, 0)).TotalDays;
        var phase = (float)(days / 29.530588 % 1 + 1) % 1;
        var t = ((hour + 6) % 24) / 12f; // 0 at 18:00, 1 at 06:00
        var az = Mathf.DegToRad(100 + 160 * t);
        var el = Mathf.DegToRad(12 + 26 * Mathf.Sin(Mathf.Pi * Mathf.Clamp(t, 0, 1)));
        var moonDir = new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
        _twinkle += 0.016f;
        _skyMat.SetShaderParameter("night", Indoor ? 0f : Mathf.Clamp(night * 1.25f - 0.15f, 0, 1));
        _skyMat.SetShaderParameter("moon_dir", moonDir);
        _skyMat.SetShaderParameter("moon_phase", phase);
        _skyMat.SetShaderParameter("twinkle", _twinkle);
        // full moon a little brighter, new moon a little darker; nights must stay readable
        _moon.LightEnergy *= 0.88f + 0.3f * (1 - Mathf.Abs(phase * 2 - 1));
        // morning mist in the low parts of spring and autumn mornings after a clear night
        var w = Now;
        var mistT = 0f;
        if (WeatherFx && !Indoor && w.Kind is WeatherKind.Clear or WeatherKind.Cloudy or WeatherKind.Fog && hour > 4.5f && hour < 10.5f)
        {
            var seasonal = w.Season is Season.Autumn or Season.Spring ? 1f : w.Season == Season.Winter ? 0.6f : 0.3f;
            mistT = seasonal * Mathf.Sin(Mathf.Pi * (hour - 4.5f) / 6f) * (w.Kind == WeatherKind.Fog ? 1 : 0.6f);
        }
        _mist = Mathf.Lerp(_mist, mistT, SnapFrames > 0 ? 1 : 0.02f);
        env.FogHeight = 1.2f;
        env.FogHeightDensity = _mist * 0.35f;
        // lamp light hangs in the wet air: thicker volumetric haze at night in rain, snow and fog (High and Ultra presets)
        if (env.VolumetricFogEnabled && !Indoor)
            env.VolumetricFogDensity += night * (_fogK * 0.012f + _wet * 0.004f + _flakes * 0.004f) + _mist * 0.004f;
    }

    /// <summary>Street lamps along the public road and the side road: a post every 26 m with a real light cone.</summary>
    static void StreetLamps(Node3D root, int s)
    {
        if (!Assets.Has("made/lamp_post.glb")) return;
        void Lamp(Vector3 at, float yaw)
        {
            var n = new Node3D { Position = at, RotationDegrees = new Vector3(0, yaw, 0) };
            root.AddChild(n);
            Assets.Place(n, "made/lamp_post.glb", Vector3.Zero, 1, 0, Models.MadeMat);
            n.AddChild(LampCone(new Vector3(0, 4.65f, 0.65f), 15, 62));
        }
        for (var x = -52f; x < s + 60; x += 26) Lamp(new Vector3(x, 0, s + 7.75f), 180);
        for (var z = s - 12f; z > -80; z -= 26) Lamp(new Vector3(-12.9f, 0, z), 90);
    }

    /// <summary>A downward light cone for a lamp head: a warm pool on the ground, on at dusk with the other night lights.</summary>
    public static SpotLight3D LampCone(Vector3 at, float range, float angle, float gain = 3.2f)
    {
        var l = new SpotLight3D
        {
            Position = at, RotationDegrees = new Vector3(-90, 0, 0), SpotRange = range, SpotAngle = angle, SpotAngleAttenuation = 0.85f,
            SpotAttenuation = 0.9f, LightColor = new Color("#ffd29a"), LightEnergy = 0, ShadowEnabled = false, Visible = false, LightVolumetricFogEnergy = 1.4f,
        };
        l.SetMeta(LampGain, gain);
        l.AddToGroup(Models.NightLightGroup);
        return l;
    }
}
