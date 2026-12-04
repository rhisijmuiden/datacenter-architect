using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Round Z1 in the world: glass walls of the viewing galleries onto the halls, the certification plaque with its
/// stars beside the lobby entrance, the auditor's red flags at open findings and the coaches of school trips on the road.
/// </summary>
public partial class WorldView
{
    Node3D _flagsRoot, _coachRoot;
    string _flagSig = "", _coachSig = "";
    readonly List<Node3D> _flagNodes = new();
    float _flagClock;
    double _flagTimer;
    static readonly StandardMaterial3D FlagRing = new()
    {
        AlbedoColor = new Color(0.86f, 0.12f, 0.1f, 0.55f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, EmissionEnabled = false,
    };

    /// <summary>The tier plaque (the gallery glass goes with the walls, via GameState.GlassFront); called from RebuildObjects.</summary>
    void ToursKit()
    {
        if (Underground) return;
        TierPlaque();
    }

    /// <summary>Stars on the facade beside the lobby entrance: three for Tier III, four for Tier IV.</summary>
    void TierPlaque()
    {
        var stars = _state.HasCert(CertKind.TierIV) ? 4 : _state.HasCert(CertKind.TierIII) ? 3 : 0;
        if (stars == 0 || !Assets.Has("made/tier_plaque.glb")) return;
        var lobby = _state.Rooms.FirstOrDefault(r => r.Type == RoomType.Reception && r.Floor == 0 && r.Stage == Stage.Done);
        if (lobby == null || _state.Buildings.FirstOrDefault(b => b.Id == lobby.BuildingId) is not { } b) return;
        if (Open(b) && _viewFloor != 0) return;
        var door = _state.DoorsOf(lobby).FirstOrDefault(_state.IsEntrance);
        if (door == null) return;
        var (at, w, n) = DoorOut(b, door);
        var along = new Vector3(n.Z, 0, n.X);
        var p = at + along * (w / 2f + 0.75f) + n * 0.03f + Vector3.Up * 1.65f;
        var yaw = Mathf.Atan2(n.X, n.Z);
        var plate = new Node3D { Position = p, Rotation = new Vector3(0, yaw, 0) };
        Assets.Place(plate, "made/tier_plaque.glb", Vector3.Zero, 1, 0, Models.MadeMat);
        if (Assets.Has("made/tier_star.glb"))
            for (var i = 0; i < stars; i++)
                Assets.Place(plate, "made/tier_star.glb", new Vector3((i - (stars - 1) / 2f) * 0.12f, 0.07f, 0.02f), 1, 0, Models.MadeMat);
        plate.AddChild(new Label3D
        {
            Text = stars == 4 ? "TIER IV" : "TIER III", Font = _font, FontSize = 40, PixelSize = 0.0022f, OutlineSize = 0,
            Modulate = new Color("#e8e4da"), Position = new Vector3(0, -0.12f, 0.024f), Shaded = true, DoubleSided = false,
        });
        _objects.AddChild(plate);
    }

    /// <summary>Every frame: the red flags at open findings of the latest visits, and the coaches while a school class is here.</summary>
    void SyncTours(double delta)
    {
        if (_state == null) return;
        _flagsRoot ??= AddRoot("AuditFlags");
        _coachRoot ??= AddRoot("Coaches");
        _flagTimer -= delta;
        var flags = _flagTimer > 0 ? null : Underground ? new List<(double x, double z, int f)>() : FlagSpots();
        if (flags != null) _flagTimer = 0.3;
        var sig = flags == null ? _flagSig : string.Join(";", flags.Select(f => $"{f.x:0.0},{f.z:0.0},{f.f}")) + "|" + _viewFloor;
        if (sig != _flagSig)
        {
            _flagSig = sig;
            foreach (var c in _flagsRoot.GetChildren()) c.QueueFree();
            _flagNodes.Clear();
            if (Assets.Has("made/finding_flag.glb"))
                foreach (var (x, z, f) in flags)
                {
                    var n = new Node3D { Position = new Vector3((float)x, Base(f), (float)z) };
                    Assets.Place(n, "made/finding_flag.glb", Vector3.Zero, 1.6f, 0, Models.MadeMat);
                    // a red ring on the floor, so a flag between racks or trays still catches the eye from above
                    n.AddChild(new MeshInstance3D
                    {
                        Mesh = new CylinderMesh { TopRadius = 0.55f, BottomRadius = 0.55f, Height = 0.02f, RadialSegments = 24, Rings = 1 },
                        MaterialOverride = FlagRing, Position = new Vector3(0, 0.02f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    });
                    _flagsRoot.AddChild(n);
                    _flagNodes.Add(n);
                }
        }
        // a gentle wave, each flag on its own phase
        _flagClock += (float)delta;
        for (var i = 0; i < _flagNodes.Count; i++)
            _flagNodes[i].Rotation = new Vector3(0, 0.35f * Mathf.Sin(_flagClock * 1.3f + i * 1.7f), 0);

        if (flags == null) return;
        var coaches = Underground ? 0 : CoachesNow();
        var csig = coaches + "|" + _state.PlotSize;
        if (csig != _coachSig)
        {
            _coachSig = csig;
            foreach (var c in _coachRoot.GetChildren()) c.QueueFree();
            if (Assets.Has("made/coach.glb"))
            {
                var s = _state.PlotSize;
                var gate = _state.Objects.Where(o => Catalog.IsVehicleGate(o.Kind)).OrderByDescending(o => o.Z).FirstOrDefault();
                var x0 = gate != null ? gate.X + 9f : s / 2f;
                for (var i = 0; i < coaches; i++)
                    // parked against the kerb on the eastbound lane, nose east
                    Assets.Place(_coachRoot, "made/coach.glb", new Vector3(x0 + i * 13.5f, 0, s + 5.55f), 1, 90, Models.MadeMat);
            }
        }
    }

    Node3D AddRoot(string name)
    {
        var n = new Node3D { Name = name };
        AddChild(n);
        return n;
    }

    /// <summary>Open findings the inspector has written down (latest visit per certificate), on the floor in view.</summary>
    List<(double x, double z, int f)> FlagSpots()
    {
        var list = new List<(double x, double z, int f)>();
        foreach (var v in _state.Audits.GroupBy(v => v.Cert).Select(g => g.Last()))
            foreach (var f in v.Findings.Where(f => f.Seen && !f.Fixed))
                if (_state.FlagPlace(f) is { } p && FloorShown(p.f) && !list.Any(q => Math.Abs(q.x - p.x) < 0.5 && Math.Abs(q.z - p.z) < 0.5 && q.f == p.f))
                    list.Add(p);
        return list;
    }

    /// <summary>A floor is drawn in view: the floor being looked at, or the ground floor of closed buildings.</summary>
    bool FloorShown(int f) => f == _viewFloor || (f == 0 && _viewFloor == 0);

    /// <summary>Coaches at the gate: one while a school class visits, two in a busy week.</summary>
    int CoachesNow()
    {
        var now = _state.Hours;
        if (!_state.Tours.Any(t => t.Kind == TourKind.School && now >= t.Hour - 0.4 && now <= t.Hour + GameState.TourHours + 0.3)) return 0;
        return _state.ToursThisWeek() >= 3 ? 2 : 1;
    }
}
