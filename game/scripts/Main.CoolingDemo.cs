using System;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect;

/// <summary>Screenshot flag --cooling-demo: a running cooling yard beside the demo datacenter and a cold corridor in its hall.</summary>
public partial class Main
{
    void CoolingDemo()
    {
        var s = _state;
        s.Options.Events = false;
        // clear the tree row along the north fence so the yard can be seen
        s.Objects.RemoveAll(o => o.Kind == ObjKind.Tree && o.Z == 8 && o.X < 30);
        // a yard north of the datacenter: chillers, cooling towers and dry coolers in rows, all running
        var want = new[]
        {
            (ObjKind.Chiller, 11, 9), (ObjKind.Chiller, 15, 9), (ObjKind.Chiller, 19, 9),
            (ObjKind.CoolingTower, 24, 9), (ObjKind.CoolingTower, 27, 9),
            (ObjKind.DryCooler, 11, 12), (ObjKind.DryCooler, 14, 12), (ObjKind.DryCooler, 17, 12), (ObjKind.DryCooler, 20, 12),
        };
        foreach (var (k, x, z) in want)
        {
            PlacedObject placed = null;
            // the demo site may have something on the exact cell: look a few metres around it
            for (var r = 0; r < 6 && placed == null; r++)
                for (var dz = -r; dz <= r && placed == null; dz++)
                    for (var dx = -r; dx <= r && placed == null; dx++)
                        placed = s.AddObject(k, x + dx, z + dz, 0, 0);
            if (placed != null) placed.Status = ObjStatus.Live;
            else GD.Print($"cooling demo: no room for {k} near {x},{z}");
        }
        foreach (var o in s.Objects.Where(o => o.Kind is ObjKind.Crah or ObjKind.Chiller or ObjKind.CoolingTower or ObjKind.DryCooler or ObjKind.Rack))
            o.Status = ObjStatus.Live;
        foreach (var r in s.Rooms.Where(r => r.Type == RoomType.DataHall)) r.Containment = Containment.ColdCorridor;
        s.Touch();
    }
}
