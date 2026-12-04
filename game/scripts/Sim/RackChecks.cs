using System;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>What a look inside a rack shows about its health (round Z3, rack inspection in first person).</summary>
public enum RackFault { None, Predicted, Failed, Reported, Repairing }

/// <summary>
/// Round Z3 (sketch board 11): looking inside a rack in first person. Only looking and learning, no management: the walker
/// can report a fault they spot (the repair then runs through the normal repair system) or have a worn disk swapped.
/// </summary>
public partial class GameState
{
    /// <summary>A worn rack shows a disk with a predictive-failure warning from this much wear.</summary>
    public const double DiskWarnWear = 70;
    /// <summary>A spare disk and the engineer's time for a swap before it fails.</summary>
    public const long DiskSwapCost = 450;

    /// <summary>The rack's health as the walker sees it: a failed disk (broken rack), reported or under repair, or a warning.</summary>
    public RackFault FaultOf(PlacedObject o)
    {
        if (o == null || o.Kind != ObjKind.Rack || o.Status != ObjStatus.Live) return RackFault.None;
        if (o.Broken) return !o.Noticed ? RackFault.Failed : o.RepairBy != 0 ? RackFault.Repairing : RackFault.Reported;
        return o.Wear >= DiskWarnWear ? RackFault.Predicted : RackFault.None;
    }

    /// <summary>
    /// R in front of an open rack: a failed disk is reported (the NOC would have seen it later; now the repair starts
    /// straight away through the normal repair system); a disk with a warning is swapped before it fails.
    /// Returns the note key that tells the walker what happened.
    /// </summary>
    public string ReportFault(PlacedObject o)
    {
        switch (FaultOf(o))
        {
            case RackFault.Failed:
                Notice(o);
                Touch(false);
                return "msg_inspect_reported";
            case RackFault.Predicted:
                if (!CanAfford(DiskSwapCost)) return "msg_no_money";
                Pay("cost_maintenance", DiskSwapCost);
                o.Wear = Math.Max(0, o.Wear - 35);
                Touch(false);
                return "msg_inspect_swapped";
            case RackFault.Reported:
            case RackFault.Repairing:
                return "msg_inspect_already";
            default:
                return "msg_inspect_healthy";
        }
    }

    /// <summary>The contract a rack is rented out under, or null (free rack, own hosting rack).</summary>
    public Deal DealOfRack(PlacedObject o) => o == null ? null :
        Deals.FirstOrDefault(d => d.State is DealState.Active or DealState.Building && !d.Mirror && d.RackIds.Contains(o.Id));

    /// <summary>A rack inside a locked customer cage or private hall: the walker badges in before the door opens.</summary>
    public bool RackLocked(PlacedObject o)
    {
        if (o == null) return false;
        if (DealOfRack(o) is { Product: Product.Cage or Product.Hall }) return true;
        var hall = RoomAt(o.X, o.Z, o.Floor);
        return hall is { Type: RoomType.DataHall, Zone: HallZone.Cage or HallZone.PrivateHall };
    }
}
