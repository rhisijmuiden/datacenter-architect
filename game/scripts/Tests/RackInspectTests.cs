using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect.Tests;

/// <summary>Round Z3: rack inspection in first person (picking the rack and unit under the crosshair, the server card,
/// faults the walker can report, locked cages and the thermal camera's heat field).</summary>
public static partial class TestRunner
{
    static void RackInspectTests()
    {
        var s = Quiet();
        s.Money = 10_000_000;
        var rack = s.Objects.FirstOrDefault(o => o.Kind == ObjKind.Rack && o.Status == ObjStatus.Live && o.Rot == 0);
        Check(rack != null, "the demo site has a live rack facing south");
        if (rack == null) return;
        var y = WorldView.ObjectY(s, rack);
        var f = RackInspect.Frame(rack, y);

        // ---- the crosshair: a rack in front of the walker is picked, one behind or too far is not ----
        var eye = f * new Vector3(0, 1.5f, 1.4f);
        var at = f.Basis * new Vector3(0, -0.2f, -1).Normalized();
        var pick = RackInspect.Pick(s, rack.Floor, o => WorldView.ObjectY(s, o), eye, at);
        Check(pick?.rack == rack, "looking at the rack's front picks it");
        Check(RackInspect.Pick(s, rack.Floor, o => WorldView.ObjectY(s, o), eye, -at) is not { } p2 || p2.rack != rack, "looking away does not pick it");
        Check(RackInspect.Pick(s, rack.Floor, o => WorldView.ObjectY(s, o), f * new Vector3(0, 1.5f, 6f), at) is not { } p3 || p3.rack != rack, "a rack out of reach is not picked");

        // ---- the unit under the crosshair matches what the renderer draws ----
        var units = RackInspect.Units(s, rack);
        Check(units.SequenceEqual(ServerFill.For(rack.Id)), "an ordinary rack holds the renderer's mix");
        var server = units.First(u => !RackInspect.Passive(u.Model));
        var cy = ServerFill.Bottom + (server.U + server.Height / 2f) * ServerFill.UHeight;
        var front = RackInspect.OnFront(f, f * new Vector3(0.1f, cy, 1.2f), f.Basis * new Vector3(0, 0, -1));
        Check(front is { } fp && RackInspect.UnitAt(units, fp.Y) == server, "the crosshair on a faceplate finds that unit");
        Check(RackInspect.OnFront(f, f * new Vector3(0, cy, -1.2f), f.Basis * new Vector3(0, 0, 1)) == null, "from behind there is no faceplate to point at");

        // ---- the card: every line has a translated label, numbers from the simulation ----
        var card = RackInspect.Card(s, rack, server);
        Check(card.Lines.Count == 5 && card.Lines.All(l => Loc.Has(l.Key)), "the card shows customer, power, temperatures, network and status");
        Check(card.Title.StartsWith($"U{server.U + 1} "), $"the card names the unit's height ({card.Title})");
        var sum = units.Sum(u => RackInspect.UnitKw(s, rack, units, u));
        Check(Math.Abs(sum - s.RackKwOf(rack)) < 1e-6, $"the units share the rack's power ({sum:0.00} kW)");
        var deal = s.DealOfRack(rack);
        Check(deal == null || card.Lines[0].Value == UI.CompanyPanel.DealName(deal), "the customer is the contract the rack is rented under");
        foreach (var u in units.Where(u => !RackInspect.Passive(u.Model)))
            Check(RackInspect.Outlet(s, rack, units, u) > RackInspect.Inlet(s, rack, u) + 3, $"air leaves {u.Model} warmer than it comes in");
        foreach (var m in Enum.GetValues<ServerFill.Model>())
            Check(!RackInspect.ModelName(m, 3).StartsWith("insp_"), $"{m} has a name");

        // ---- faults: a failed disk can be reported (the repair system takes over), a worn one swapped ----
        Check(s.FaultOf(rack) is RackFault.None or RackFault.Predicted, "a healthy rack shows no failed disk");
        rack.Wear = 0;
        Check(s.FaultOf(rack) == RackFault.None && s.ReportFault(rack) == "msg_inspect_healthy", "nothing to report on a healthy rack");
        rack.Wear = 80;
        var money = s.Money;
        Check(s.FaultOf(rack) == RackFault.Predicted, "a worn rack warns about a disk");
        Check(s.ReportFault(rack) == "msg_inspect_swapped" && rack.Wear < GameState.DiskWarnWear && s.Money == money - GameState.DiskSwapCost, "swapping the disk costs a spare and takes the wear down");
        s.Break(rack);
        rack.Noticed = false; rack.RepairBy = 0;
        Check(s.FaultOf(rack) == RackFault.Failed, "a broken rack shows a failed disk");
        var idx = RackInspect.FaultIndex(rack, units);
        Check(idx >= 0 && RackInspect.Card(s, rack, units[idx]).FaultHere && !RackInspect.Card(s, rack, units.First(u => units.IndexOf(u) != idx && !RackInspect.Passive(u.Model))).FaultHere,
            "only one unit shows the failed disk");
        Check(s.ReportFault(rack) == "msg_inspect_reported" && rack.Noticed, "reporting it lets the normal repair start");
        Check(s.FaultOf(rack) is RackFault.Reported or RackFault.Repairing && s.ReportFault(rack) == "msg_inspect_already", "a reported fault is not reported twice");

        // ---- locked cages: a badge before the door opens ----
        var hall = s.RoomAt(rack.X, rack.Z, rack.Floor);
        var zone = hall.Zone;
        hall.Zone = HallZone.FullRacks;
        var plain = s.DealOfRack(rack) is not { Product: Product.Cage or Product.Hall } && !s.RackLocked(rack);
        hall.Zone = HallZone.Cage;
        Check(plain && s.RackLocked(rack), "racks in a cage hall are locked, others are not");
        hall.Zone = zone;

        // ---- thermal camera: the back of a running rack is hotter than its front ----
        var b = s.BuildingAt(rack.X, rack.Z);
        var field = RackInspect.HeatField(s, b, rack.Floor, 10, out var area);
        int w = area.Size.X * RackInspect.HeatRes;
        float T(float x, float z) => field[(int)((z - area.Position.Y) * RackInspect.HeatRes) * w + (int)((x - area.Position.X) * RackInspect.HeatRes)];
        // rot 0: the front faces +z
        float frontT = T(rack.X + 0.5f, rack.Z + 0.9f), backT = T(rack.X + 0.5f, rack.Z + 0.1f);
        Check(field.Length == w * area.Size.Y * RackInspect.HeatRes && backT > frontT + 4, $"hot back, cool front ({backT:0} vs {frontT:0} °C)");
        Check(T(area.Position.X + 0.1f, area.Position.Y + 0.1f) == 10, "outside the building it is the outdoor temperature");
        Check(RackInspect.Palette(18).B > RackInspect.Palette(18).R && RackInspect.Palette(40).R > RackInspect.Palette(40).B, "cold reads blue, hot reads red");
        Check(Loc.Has("insp_hint_open") && Loc.Has("insp_thermal") && Loc.Has("ach_look_inside"), "the walker's hints are translated");
    }
}
