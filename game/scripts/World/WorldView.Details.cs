using System;
using System.Collections.Generic;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Close-up detail of the cooling, power and network equipment and the furniture: screws, gaskets, printed labels, gauges, refrigerant
/// lines, transceivers with pull tabs, cable tags. The parts of a machine are a model of their own
/// (made/&lt;machine&gt;_detail.glb from tools/models/blender/details.py) on top of the machine, drawn only up to
/// <see cref="CloseUp"/> metres from the camera (visibility range, no C# per frame) and without shadows. The machine
/// itself stays in the device batches, so a big hall costs the same as without them. Looks only.
/// </summary>
public partial class WorldView
{
    /// <summary>Distance up to which the small parts are drawn, per detail level (low, normal, ultra).</summary>
    public static readonly float[] CloseUp = { 7f, 12f, 20f };
    readonly List<GeometryInstance3D> _closeUps = new();

    /// <summary>The machines with a detail model, by the name of their own model.</summary>
    public static readonly string[] DetailedModels =
    {
        "crah", "chiller", "dry_cooler", "cooling_tower", "cdu",
        "transformer", "switchgear", "ups", "battery", "battery_li", "pdu",
        "core_router", "spine", "odf", "dwdm",
        "table_meeting", "table_canteen", "cabinet", "coffee", "microwave", "vending", "terminal", "crash_cart", "glass_lodge", "lab_bench",
    };

    /// <summary>Hangs the small parts of a machine on its node (nothing for other kinds or a missing model).</summary>
    void AddCloseUp(Node3D n, PlacedObject o)
    {
        var file = PowerFile(o) ?? FurnitureFile(_state, o) ?? Models.MadeFile(o.Kind);
        if (file == null || Array.IndexOf(DetailedModels, file) < 0) return;
        if (Assets.Mesh("made/" + file + "_detail.glb", Models.MadeMat) is not { } mesh) return;
        var mi = new MeshInstance3D { Name = "CloseUp", Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        CloseUpRange(mi);
        n.AddChild(mi);
        _closeUps.Add(mi);
    }

    void CloseUpRange(GeometryInstance3D gi) => gi.VisibilityRangeEnd = CloseUp[Math.Clamp(_detail, 0, 2)];

    /// <summary>Applies a new detail level to the small parts already in the world.</summary>
    void CloseUpQuality()
    {
        _closeUps.RemoveAll(m => !IsInstanceValid(m));
        foreach (var m in _closeUps) CloseUpRange(m);
    }
}
