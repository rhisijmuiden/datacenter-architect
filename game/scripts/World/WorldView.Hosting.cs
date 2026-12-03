using System;
using System.Collections.Generic;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Hosting phase C in the world: the gong on the support floor swings when someone strikes it (a big contract, another
/// thousand customers), and the light bars of the hosting racks pulse faster as the hosting traffic heads for its peak.
/// The burn-in LEDs run in their own shader (Leds.BurnIn); the rack kinds and the hosting logo on the doors are drawn by
/// the rack renderer (see SyncHostLogo).
/// </summary>
public partial class WorldView
{
    sealed class GongNode
    {
        public Node3D Disc;
        public Vector3 At;
        public int Floor;
        public float Swing;
    }

    readonly List<GongNode> _gongs = new();
    int _gongRings = -1;
    double _hostRateTimer;
    float _gongTime = -1;

    /// <summary>Remember a gong placed by RebuildObjects so it can be swung.</summary>
    void AddGong(Node3D n, PlacedObject o, Vector3 pos)
    {
        if (n.GetNodeOrNull<Node3D>("Disc") is { } disc) _gongs.Add(new GongNode { Disc = disc, At = pos, Floor = o.Floor });
    }

    void HostingLife(double delta)
    {
        if (_state == null) return;
        // traffic against the day's peak, a few times a second
        _hostRateTimer -= delta;
        if (_hostRateTimer <= 0)
        {
            _hostRateTimer = 0.5;
            var rate = 0f;
            if (_state.Hosting.Started)
            {
                var now = _state.HostingGbpsAt(_state.Hours);
                var peak = 0.0;
                for (var h = 0; h < 24; h++) peak = Math.Max(peak, _state.HostingGbpsAt(Math.Floor(_state.Hours / 24) * 24 + h + 0.5));
                rate = peak > 0 ? (float)Math.Clamp((now / peak - 0.4) / 0.6, 0, 1) : 0f;
            }
            ServerFill.SetHostRate(rate);
        }
        // the gong: a new strike in the simulation swings every gong on site and plays the sound once
        var rings = _state.Hosting.GongRings;
        if (_gongRings < 0) _gongRings = rings;
        if (rings != _gongRings)
        {
            _gongRings = rings;
            if (_gongs.Count > 0)
            {
                _gongTime = 0;
                var cam = GetViewport()?.GetCamera3D();
                var near = float.MaxValue;
                foreach (var g in _gongs) if (cam != null) near = Math.Min(near, cam.GlobalPosition.DistanceTo(g.At));
                UiSounds.Instance?.Gong(cam == null ? 0.6f : Mathf.Clamp(1.4f - near / 120f, 0.25f, 1f));
            }
        }
        if (_gongTime < 0) return;
        _gongTime += (float)delta;
        // a damped swing: a hard knock back, then a slow pendulum that dies out in about six seconds
        var a = _gongTime < 6f ? 0.32f * MathF.Exp(-_gongTime * 0.7f) * MathF.Sin(_gongTime * 4.2f + 0.2f) : 0f;
        foreach (var g in _gongs)
            if (IsInstanceValid(g.Disc)) g.Disc.Rotation = new Vector3(a, 0, 0);
        if (_gongTime >= 6f) _gongTime = -1;
    }

    /// <summary>For screenshots: strike the gongs now, mid-swing.</summary>
    public void StrikeGongs(float at)
    {
        _gongTime = at;
        _gongRings = _state.Hosting.GongRings;
    }
}
