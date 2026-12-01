using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;
using static DatacenterArchitect.World.Models;

namespace DatacenterArchitect.World;

/// <summary>
/// Office light: the windows seen from inside (first person) with the day outside, a soft patch of daylight on the
/// floor in front of each and a few real daylight lights near the walker; warm ceiling panels; and, in the overview
/// at night, a warm glow in every furnished room so an office building reads as lived in.
/// </summary>
public partial class WorldView
{
    /// <summary>Points just inside each window on the open floor (first person), for the daylight pool.</summary>
    readonly List<(Vector3 at, int floor)> _innerWindows = new();
    readonly List<OmniLight3D> _dayPool = new();
    double _dayTimer;
    float _daylight = 1;
    int _roomGlows;

    /// <summary>Ceiling panels in offices and corridors: a warmer white than the cool LED strips of the halls.</summary>
    public static readonly StandardMaterial3D OfficeDiffuser = new()
    {
        AlbedoColor = new Color("#fff7ec"), EmissionEnabled = true, Emission = new Color("#fff0dc"), EmissionEnergyMultiplier = 1.5f, Roughness = 0.4f,
    };

    /// <summary>Daylight pool size per lighting quality.</summary>
    static readonly int[] DayPoolSize = { 2, 4, 6 };
    /// <summary>Most rooms that glow at night in the overview, per lighting quality.</summary>
    static readonly int[] GlowCap = { 8, 16, 24 };

    /// <summary>The facade windows cut through on the open floor, seen from inside: frame, sill board, the day outside, light on the floor.</summary>
    void InnerWindows(Node3D root, Building b, int f)
    {
        var spots = WindowSpots(b, f);
        if (spots.Count == 0) return;
        var frames = new List<Transform3D>(); var sills = new List<Transform3D>();
        var frameCol = b.Facade == Facade.Brick ? new Color("#efede7") : Anthracite;
        foreach (var (at, rot, n, w, h) in spots)
        {
            var basis = new Basis(Vector3.Up, Mathf.DegToRad(rot + 180));
            var plane = at - n * 0.29f;
            root.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(w - 0.08f, h - 0.08f) }, Position = plane, Basis = basis,
                MaterialOverride = WindowLook.Outside, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
            // frame bars, a mullion and a transom, like the window outside
            void Bar(Vector3 local, Vector3 size) => frames.Add(new Transform3D(basis * Basis.FromScale(size), plane + basis * local));
            Bar(new Vector3(0, h / 2 - 0.035f, 0.025f), new Vector3(w, 0.07f, 0.06f));
            Bar(new Vector3(0, -h / 2 + 0.035f, 0.025f), new Vector3(w, 0.07f, 0.06f));
            Bar(new Vector3(-w / 2 + 0.035f, 0, 0.025f), new Vector3(0.07f, h, 0.06f));
            Bar(new Vector3(w / 2 - 0.035f, 0, 0.025f), new Vector3(0.07f, h, 0.06f));
            Bar(new Vector3(0, -0.1f, 0.02f), new Vector3(0.05f, h - 0.1f, 0.05f));
            Bar(new Vector3(0, h / 2 - 0.36f, 0.02f), new Vector3(w - 0.1f, 0.05f, 0.05f));
            sills.Add(new Transform3D(basis, plane + basis * new Vector3(0, -h / 2 - 0.02f, 0.1f)));
            // the patch of daylight on the floor in front of the window
            var floorY = Base(f) + 0.035f;
            root.AddChild(new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = new Vector2(w + 0.4f, 2.4f) },
                Position = new Vector3(plane.X, floorY, plane.Z) - n * 1.2f, Basis = basis,
                MaterialOverride = WindowLook.Patch, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
            _innerWindows.Add((plane - n * 0.9f + Vector3.Down * 0.2f, f));
        }
        Multi(root, new BoxMesh { Size = Vector3.One }, frames, frameCol, false);
        Multi(root, new BoxMesh { Size = new Vector3(1, 0.03f, 0.24f) }, sills.Select(t => new Transform3D(t.Basis * Basis.FromScale(new Vector3(spots[0].w + 0.3f, 1, 1)), t.Origin)).ToList(), new Color("#f2f0ea"), false);
    }

    /// <summary>A few real lights just inside the windows nearest the walker, as bright as the day outside.</summary>
    void WindowDaylight(double delta)
    {
        var on = Indoor && _fullWalls && _daylight > 0.05f;
        if (!on)
        {
            foreach (var l in _dayPool) if (l.Visible) l.Visible = false;
            return;
        }
        _dayTimer -= delta;
        if (_dayTimer > 0) return;
        _dayTimer = 0.25;
        var size = DayPoolSize[Math.Clamp(_lighting, 0, 2)];
        while (_dayPool.Count < size)
        {
            var l = new OmniLight3D
            {
                OmniRange = 5.5f, OmniAttenuation = 1.2f, LightColor = new Color("#e4eeff"), LightSpecular = 0f,
                DistanceFadeEnabled = true, DistanceFadeBegin = 14, DistanceFadeLength = 5, Visible = false,
            };
            AddChild(l);
            _dayPool.Add(l);
        }
        var me = WeatherCenter;
        var near = _innerWindows.Where(w => w.floor == _viewFloor).OrderBy(w => (w.at - me).LengthSquared()).Take(size).ToList();
        for (var i = 0; i < _dayPool.Count; i++)
        {
            var l = _dayPool[i];
            if (i >= near.Count || i >= size) { l.Visible = false; continue; }
            l.Position = near[i].at;
            l.LightEnergy = 0.75f * _daylight;
            l.Visible = true;
        }
    }

    /// <summary>Overview at night: a warm light in each furnished room on the open floor (a capped number per view).</summary>
    void RoomGlow(Node3D root, Room r, float y)
    {
        if (!GameState.Furnishable(r.Type) || _roomGlows >= GlowCap[Math.Clamp(AppSettings.Instance.Lighting, 0, 2)]) return;
        _roomGlows++;
        var l = new OmniLight3D
        {
            Position = new Vector3(r.X + r.W / 2f, y + 2.2f, r.Z + r.D / 2f), OmniRange = Mathf.Clamp(Math.Max(r.W, r.D) * 0.75f, 4, 11),
            OmniAttenuation = 1.3f, LightColor = new Color("#ffdcb0"), LightEnergy = 0, ShadowEnabled = false, Visible = false,
        };
        l.AddToGroup(NightLightGroup);
        root.AddChild(l);
    }

    /// <summary>Whether a picture on the wall at <paramref name="p"/> would cover a window of the building (first person).</summary>
    bool OverWindow(Building b, int floor, Vector3 p, float halfWidth)
    {
        foreach (var (at, _, n, w, _) in WindowSpots(b, floor))
        {
            var inner = at - n * 0.29f;
            var along = n.X != 0 ? Mathf.Abs(inner.Z - p.Z) : Mathf.Abs(inner.X - p.X);
            var across = n.X != 0 ? Mathf.Abs(inner.X - p.X) : Mathf.Abs(inner.Z - p.Z);
            if (across < 0.6f && along < w / 2 + halfWidth + 0.15f) return true;
        }
        return false;
    }
}
