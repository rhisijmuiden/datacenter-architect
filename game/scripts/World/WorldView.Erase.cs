using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// The bulldozer preview (playtest 2026-12-05): everything a drag would take away glows red before you let go: objects as
/// red boxes over their footprint, walls and doors as red panels, rooms as red floor tiles, buildings as a red block,
/// paving as red cells. The drag rectangle itself stays as a thin outline.
/// </summary>
public partial class WorldView
{
    static StandardMaterial3D _eraseMat, _eraseFloor;

    static StandardMaterial3D EraseMat => _eraseMat ??= new StandardMaterial3D
    {
        AlbedoColor = new Color(Brand.Critical, 0.55f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, EmissionEnabled = true, Emission = Brand.Critical, EmissionEnergyMultiplier = 0.6f,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    static StandardMaterial3D EraseFloor => _eraseFloor ??= new StandardMaterial3D
    {
        AlbedoColor = new Color(Brand.Critical, 0.38f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    void AddBoxes(List<(Vector3 pos, Vector3 size)> boxes, Material mat)
    {
        if (boxes.Count == 0) return;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new BoxMesh { Size = Vector3.One }, InstanceCount = boxes.Count };
        for (var i = 0; i < boxes.Count; i++) mm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(boxes[i].size), boxes[i].pos));
        _ghost.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    public void ShowGhostErase(Rect2I r, int floor, EraseWhat what, string text)
    {
        ClearGhost();
        var y = Base(floor);
        var solid = new List<(Vector3, Vector3)>();
        var flat = new List<(Vector3, Vector3)>();
        foreach (var o in what.Objects)
        {
            var (w, d) = GameState.Footprint(o);
            var oy = ObjectY(_state, o);
            var h = o.Kind == ObjKind.Rack ? 2.2f : Catalog.IsShaft(o.Kind) ? 2.6f : 1.4f;
            solid.Add((new Vector3(o.X + w / 2f, oy + h / 2f, o.Z + d / 2f), new Vector3(w + 0.08f, h + 0.08f, d + 0.08f)));
        }
        foreach (var e in what.Walls)
            solid.Add(e.dir == 0 ? (new Vector3(e.x, y + 0.8f, e.z + 0.5f), new Vector3(0.24f, 1.6f, 1.02f)) : (new Vector3(e.x + 0.5f, y + 0.8f, e.z), new Vector3(1.02f, 1.6f, 0.24f)));
        foreach (var dr in what.Doors)
        {
            var w = Catalog.Doors[dr.Type].Width;
            var dy = Base(dr.Floor);
            solid.Add(dr.Dir == 0 ? (new Vector3(dr.X, dy + 1.15f, dr.Z + w / 2f), new Vector3(0.45f, 2.3f, w)) : (new Vector3(dr.X + w / 2f, dy + 1.15f, dr.Z), new Vector3(w, 2.3f, 0.45f)));
        }
        foreach (var b in what.Buildings)
        {
            var h = Base(b.Floors);
            solid.Add((new Vector3(b.X + b.W / 2f, h / 2f, b.Z + b.D / 2f), new Vector3(b.W + 0.1f, h + 0.1f, b.D + 0.1f)));
        }
        foreach (var (x, z) in what.RoomCells) flat.Add((new Vector3(x + 0.5f, y + 0.08f, z + 0.5f), new Vector3(0.96f, 0.02f, 0.96f)));
        foreach (var (x, z) in what.Ground) flat.Add((new Vector3(x + 0.5f, 0.09f, z + 0.5f), new Vector3(0.96f, 0.02f, 0.96f)));
        foreach (var dc in what.Ducts)
            foreach (var (x, z) in dc.Cells()) flat.Add((new Vector3(x + 0.5f, 0.12f, z + 0.5f), new Vector3(0.7f, 0.08f, 0.7f)));
        AddBoxes(solid, EraseMat);
        AddBoxes(flat, EraseFloor);
        // the drag itself: a thin red outline on the floor
        float x0 = r.Position.X, z0 = r.Position.Y, rw = r.Size.X, rd = r.Size.Y, t = 0.08f, ly = y + 0.1f;
        AddBoxes(new List<(Vector3, Vector3)>
        {
            (new Vector3(x0 + rw / 2, ly, z0), new Vector3(rw, 0.03f, t)), (new Vector3(x0 + rw / 2, ly, z0 + rd), new Vector3(rw, 0.03f, t)),
            (new Vector3(x0, ly, z0 + rd / 2), new Vector3(t, 0.03f, rd)), (new Vector3(x0 + rw, ly, z0 + rd / 2), new Vector3(t, 0.03f, rd)),
        }, EraseMat);
        if (text != null)
            _ghost.AddChild(new Label3D
            {
                Text = text, Font = _font, FontSize = 64, PixelSize = 0.014f, OutlineSize = 14, OutlineModulate = new Color("#111D2B"),
                Modulate = Brand.Ink, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
                Position = new Vector3(x0 + rw / 2f, y + 2.6f, z0 + rd / 2f),
            });
    }

    /// <summary>Loose wall ends on the floor in view, marked with a small amber post while the wall tool is out, so a gap
    /// that keeps a room open shows up.</summary>
    public void ShowOpenEnds(IEnumerable<(int x, int z)> ends, int floor)
    {
        var y = Base(floor);
        var list = ends.Select(c => (new Vector3(c.x, y + 0.9f, c.z), new Vector3(0.3f, 1.8f, 0.3f))).ToList();
        AddBoxes(list, _openEndMat ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(Brand.Amber, 0.85f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, EmissionEnabled = true, Emission = Brand.Amber, EmissionEnergyMultiplier = 0.8f,
        });
    }
    static StandardMaterial3D _openEndMat;
}
