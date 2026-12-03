using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Multi-site phase M3 on the campus: beside the cable entry at the plot border stands a tall orange route marker per
/// backbone link with its route on the sign ("AMS-1 → EEM-1"). While an own trench is still being dug, the post wears an
/// amber "in progress" band. The DWDM cabinet itself is an ordinary object in the MMR (made/dwdm.glb).
/// </summary>
public partial class WorldView
{
    Node3D _bbRoot;
    string _bbSig;

    void SyncBackbone()
    {
        if (_state == null) return;
        var links = _state.BackboneLinks.Where(l => l.Joins(_state.CampusId)).OrderBy(l => l.Id).ToList();
        var entry = _state.Objects.Where(o => o.Kind == ObjKind.FiberPit).OrderBy(o => o.Id).FirstOrDefault();
        var sig = string.Join(",", links.Select(l => $"{l.Id}:{l.State}")) + $"|{_state.CampusId}|{entry?.Id}|{_state.PlotSize}|{Loc.Language}|{_state.AllCampuses.Count}";
        if (sig == _bbSig) return;
        _bbSig = sig;
        if (_bbRoot == null) { _bbRoot = new Node3D { Name = "Backbone" }; AddChild(_bbRoot); }
        foreach (var c in _bbRoot.GetChildren()) c.QueueFree();
        if (links.Count == 0 || !Assets.Has("made/backbone_post.glb")) return;

        // beside the cable entry, or in the middle of the road side when there is none yet
        var size = _state.PlotSize;
        var (ex, ez) = entry != null ? (entry.X, entry.Z) : (size / 2, size - 1);
        var side = _state.BorderSide(ex, ez);
        // the posts stand in a row along the border, the signs facing the road like real route markers
        var yaw = side switch { 0 => 180f, 1 => 90f, 2 => 0f, _ => -90f };
        var along = side is 0 or 2 ? new Vector3(1, 0, 0) : new Vector3(0, 0, 1);
        var inward = side switch { 0 => new Vector3(0, 0, 1), 1 => new Vector3(-1, 0, 0), 2 => new Vector3(0, 0, -1), _ => new Vector3(1, 0, 0) };
        var start = new Vector3(ex + 0.5f, 0, ez + 0.5f) + along * 1.6f + inward * 0.3f;
        for (var i = 0; i < links.Count; i++)
        {
            var l = links[i];
            var at = start + along * (1.1f * i);
            var post = Assets.Place(_bbRoot, "made/backbone_post.glb", at, 1, yaw, Models.MadeMat);
            if (post == null) continue;
            var other = _state.AllCampuses.FirstOrDefault(c => c.CampusId == l.Other(_state.CampusId));
            var text = Loc.T("bb_post", _state.CampusCode(_state), _state.CampusCode(other));
            post.AddChild(new Label3D
            {
                Text = text, Font = _font, FontSize = 48, PixelSize = 0.0011f, OutlineSize = 0, Modulate = new Color("#1b2633"), Shaded = true,
                DoubleSided = false, Position = new Vector3(0, 1.115f, 0.082f), HorizontalAlignment = HorizontalAlignment.Center,
            });
            if (!l.Live)
                post.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.058f, BottomRadius = 0.058f, Height = 0.08f },
                    Position = new Vector3(0, 0.95f, 0),
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = Brand.Amber, EmissionEnabled = true, Emission = Brand.Amber, EmissionEnergyMultiplier = 0.4f },
                });
        }
    }
}
