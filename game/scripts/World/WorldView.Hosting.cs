using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;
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
    const float GongScale = 1.35f;
    int _gongRings = -1;
    double _hostRateTimer;
    float _gongTime = -1;

    /// <summary>Remember a gong placed by RebuildObjects so it can be swung.</summary>
    void AddGong(Node3D n, PlacedObject o, Vector3 pos)
    {
        // a proper ceremonial gong: a third bigger than the model, so it reads from the overview camera too
        foreach (var c in n.GetChildren().OfType<Node3D>()) { c.Position *= GongScale; c.Scale *= GongScale; }
        if (n.GetNodeOrNull<Node3D>("Disc") is { } disc) _gongs.Add(new GongNode { Disc = disc, At = pos, Floor = o.Floor });
    }

    /// <summary>A hosting wall on the support floor: a name plate on top and a live ticker line on the cabinet (hosting phase D).</summary>
    sealed class HostWall
    {
        public Label3D Head, Ticker;
    }

    readonly List<HostWall> _hostWalls = new();
    double _hostWallTimer;

    /// <summary>The hosting wall gets the brand's name plate over the screens and the latest ticket scrolling on its base.</summary>
    void AddHostingWall(Node3D n)
    {
        // the screens face +Z; the video wall runs from 0.72 m to about 1.6 m, the cabinet front sits 0.15 m in front of the origin
        var plate = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.9f, 0.26f, 0.05f) }, Position = new Vector3(0, 1.86f, -0.27f), Name = "Plate",
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("#111D2B"), Roughness = 0.5f },
        };
        n.AddChild(plate);
        var head = new Label3D
        {
            Font = _font, FontSize = 64, PixelSize = 0.0029f, OutlineSize = 0, Modulate = Brand.Cooling, Shaded = false, DoubleSided = false,
            Position = new Vector3(0, 1.86f, -0.24f), HorizontalAlignment = HorizontalAlignment.Center, Width = 900, AutowrapMode = TextServer.AutowrapMode.Off,
        };
        var ticker = new Label3D
        {
            Font = _font, FontSize = 48, PixelSize = 0.0026f, OutlineSize = 0, Modulate = Brand.Amber, Shaded = false, DoubleSided = false,
            Position = new Vector3(0, 0.34f, -0.14f), HorizontalAlignment = HorizontalAlignment.Center, Width = 470, AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        n.AddChild(head); n.AddChild(ticker);
        _hostWalls.Add(new HostWall { Head = head, Ticker = ticker });
        _hostWallTimer = 0;
    }

    /// <summary>What the hosting walls show: name, customers, uptime and the newest ticket (funny or plain).</summary>
    void SyncHostWalls(double delta)
    {
        _hostWallTimer -= delta;
        if (_hostWallTimer > 0 || _hostWalls.Count == 0) return;
        _hostWallTimer = 1;
        var h = _state.Hosting;
        var culture = Loc.Language == "nl" ? new System.Globalization.CultureInfo("nl-NL") : new System.Globalization.CultureInfo("en-GB");
        var head = h.Started ? $"{h.Name.ToUpperInvariant()}  ·  {h.TotalCustomers.ToString("N0", culture)}  ·  {(h.Uptime * 100).ToString("0.00", culture)}%  ·  ★ {_state.HostScore.ToString("0.0", culture)}" : "";
        var t = h.Recent.FirstOrDefault();
        var line = t == null ? Loc.T("hs_no_tickets") : HostingPanel.TicketText(t, AppSettings.Instance.FunnyTexts);
        foreach (var w in _hostWalls)
        {
            if (!IsInstanceValid(w.Head)) continue;
            w.Head.Text = head;
            w.Ticker.Text = line;
        }
    }

    // ---------------- vans in the hosting brand's colours ----------------
    sealed class HostVan
    {
        public VehicleRig Rig;
        public float X, Dir;
    }

    readonly List<HostVan> _vans = new();
    double _nextVan = 20;
    string _vanBrand;

    /// <summary>The hosting company's vans drive along the public road to its other locations and customers, in its own colours.</summary>
    void HostVans(double delta)
    {
        var h = _state.Hosting;
        var s = _state.PlotSize;
        var rate = Math.Clamp(GameRate / 0.25, 0, 3);
        var name = h.Started ? h.Name : null;
        if (name != _vanBrand) { foreach (var v in _vans) v.Rig.QueueFree(); _vans.Clear(); _vanBrand = name; }
        if (name == null || h.TotalServers == 0) return;
        // more vans with hosting locations elsewhere; only in working hours, and none while the game is paused
        var hour = _state.Hours % 24;
        _nextVan -= delta * rate;
        if (_nextVan <= 0 && hour is > 7 and < 19 && _vans.Count < 3)
        {
            _nextVan = (_state.HostingSites.Any(x => x.Built) ? 25 : 60) * (0.6 + GD.Randf() * 0.8);
            SpawnVan(name, GD.Randf() < 0.5);
        }
        foreach (var v in _vans.ToList())
        {
            v.X += v.Dir * 11f * (float)(delta * rate);
            v.Rig.Position = new Vector3(v.X, 0, v.Rig.Position.Z);
            v.Rig.Visible = !Underground;
            if (v.Rig.Visible) v.Rig.Drive(delta * rate, true, false, 0, Lamps.Night);
            if (v.X < -260 || v.X > s + 260) { v.Rig.QueueFree(); _vans.Remove(v); }
        }
    }

    void SpawnVan(string name, bool east)
    {
        var logo = CompanyLogo.For(name);
        var paint = new Color(logo.Secondary).Luminance < 0.35f ? new Color(logo.Secondary) : new Color(logo.Primary);
        var rig = Vehicles.Car("van_delivery", paint);
        var s = _state.PlotSize;
        // keep right: eastbound on the south lane, westbound on the north lane
        var dir = east ? 1f : -1f;
        var x = east ? -250f : s + 250f;
        rig.Position = new Vector3(x, 0, s + (east ? 5.5f : 2.5f));
        rig.Rotation = new Vector3(0, east ? Mathf.Pi / 2 : -Mathf.Pi / 2, 0);
        // the brand on both sides: logo and name
        var mat = LogoArt.Instance?.MaterialFor(logo, CompanyLogo.InitialsOf(name));
        foreach (var side in new[] { 1, -1 })
        {
            var sx = side * 1.0f;
            if (mat != null)
                rig.AddChild(new MeshInstance3D
                {
                    Mesh = new QuadMesh { Size = new Vector2(0.8f, 0.8f) }, MaterialOverride = mat, Position = new Vector3(sx, 1.35f, -1.55f),
                    RotationDegrees = new Vector3(0, side * 90, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
            rig.AddChild(new Label3D
            {
                Text = name, Font = _font, FontSize = 72, PixelSize = 0.0046f, OutlineSize = 0, Modulate = new Color(logo.Primary).Lightened(0.15f),
                Position = new Vector3(sx + side * 0.005f, 1.35f, 0.15f), RotationDegrees = new Vector3(0, side * 90, 0), Width = 420,
                HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.Off, Shaded = true, DoubleSided = false,
            });
        }
        _agentsRoot.AddChild(rig);
        _vans.Add(new HostVan { Rig = rig, X = x, Dir = dir });
    }

    /// <summary>For screenshots: put a hosting van on the road at x.</summary>
    public void DemoVan(float x, bool east)
    {
        if (!_state.Hosting.Started) return;
        _vanBrand = _state.Hosting.Name;
        SpawnVan(_vanBrand, east);
        var v = _vans[^1];
        v.X = x; v.Rig.Position = new Vector3(x, 0, v.Rig.Position.Z);
    }

    void HostingLife(double delta)
    {
        if (_state == null) return;
        SyncHostWalls(delta);
        HostVans(delta);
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
