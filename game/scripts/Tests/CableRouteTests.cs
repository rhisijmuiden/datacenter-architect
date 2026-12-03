using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Sim;

namespace DatacenterArchitect.Tests;

/// <summary>Overhead routes: the trays and power runs that end at the rows carry on to the meet-me room and the UPS room.</summary>
public static partial class TestRunner
{
    /// <summary>Whether the links of one system connect a cell to any cell of a set.</summary>
    static bool Joined(Dictionary<(int x, int z), int> links, (int x, int z) from, Func<int, int, bool> goal)
    {
        var seen = new HashSet<(int, int)> { from };
        var q = new Queue<(int x, int z)>(); q.Enqueue(from);
        while (q.Count > 0)
        {
            var (x, z) = q.Dequeue();
            if (goal(x, z)) return true;
            if (!links.TryGetValue((x, z), out var m)) continue;
            foreach (var (bit, dx, dz) in new[] { (1, 1, 0), (2, -1, 0), (4, 0, 1), (8, 0, -1) })
                if ((m & bit) != 0 && seen.Add((x + dx, z + dz))) q.Enqueue((x + dx, z + dz));
        }
        return false;
    }

    static void CableRouteTests()
    {
        var s = Quiet();
        var hall = s.Rooms.First(r => r.Type == RoomType.DataHall);
        var racks = s.Objects.Where(o => o.Kind == ObjKind.Rack && hall.Contains(o.X, o.Z) && o.Status >= ObjStatus.Placed).ToList();
        var rows = CableRoutes.Rows(s, hall, racks);
        Check(racks.Count > 0 && rows.Count > 0 && rows.Sum(r => r.To - r.From + 1 - r.Gaps.Count) == racks.Select(o => (o.X, o.Z)).Distinct().Count(),
            $"every rack belongs to one row run ({racks.Count} racks, {rows.Count} runs)");
        var map = CableRoutes.Plan(s);
        var mmr = s.Rooms.First(r => r.Type == RoomType.MeetMe);
        var ups = s.Rooms.First(r => r.Type == RoomType.UpsRoom);
        var fiber = map.Links.GetValueOrDefault((0, RouteKind.Fiber));
        var power = map.Links.GetValueOrDefault((0, RouteKind.Power));
        Check(fiber != null && fiber.Keys.Any(c => mmr.Contains(c.x, c.z)), "the fibre route reaches the meet-me room");
        Check(power != null && power.Keys.Any(c => ups.Contains(c.x, c.z)), "the power route reaches the UPS room");
        var fEnds = map.Ends.Where(e => e.Kind == RouteKind.Fiber).ToList();
        var pEnds = map.Ends.Where(e => e.Kind == RouteKind.Power).ToList();
        Check(fEnds.Count == rows.Count && pEnds.Count == rows.Count, $"every row run gets a fibre and a power end ({fEnds.Count}/{pEnds.Count} of {rows.Count})");
        Check(fEnds.All(e => Joined(fiber, (e.X, e.Z), mmr.Contains)), "every row's fibre is joined to the meet-me room");
        Check(pEnds.All(e => Joined(power, (e.X, e.Z), ups.Contains)), "every row's power is joined to the UPS room");
        Check(map.Sleeves.Any(v => v.Kind == RouteKind.Fiber) && map.Sleeves.Any(v => v.Kind == RouteKind.Power), "routes pass walls through fire-stop sleeves");
        var rackCells = racks.Select(o => (o.X, o.Z)).ToHashSet();
        Check(fiber.Keys.Count(rackCells.Contains) <= rows.Count, "the trunks keep off the tops of the rack rows");
        Check(map.Risers.Any(r => r.Kind == RouteKind.Power && r.From == CableRoutes.EquipmentTop), "power drops onto the UPS it reaches");
        // a busbar hall feeds its bars from the row ends
        hall.Busbar = true;
        var bus = CableRoutes.Plan(s);
        Check(bus.Ends.Where(e => e.Kind == RouteKind.Power).All(e => e.Busbar), "busbar rows end in feed units");

        // a hall upstairs with the power plant in the basement: the power climbs through a riser
        var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true, NoPowerLimit = true } });
        const int B = GameState.BasementFloor;
        g.AddBuilding(BuildingKind.Datacenter, 4, 4, 24, 16, 1, null, true);
        var h = g.AddRoom(RoomType.DataHall, 4, 4, 16, 12, 0);
        g.AddRoom(RoomType.UpsRoom, 18, 4, 10, 6, B);
        g.AddRoom(RoomType.Corridor, 4, 10, 24, 2, B);
        g.AddDoor(DoorType.Double, 22, 10, 1, B);
        foreach (var x in new[] { 19, 22, 25 }) g.AddObject(ObjKind.Ups, x, 5, 0, B);
        for (var x = 7; x <= 14; x++) { g.AddObject(ObjKind.Rack, x, 7, 0, 0); g.AddObject(ObjKind.Rack, x, 9, 2, 0); }
        var up = CableRoutes.Plan(g);
        Check(up.Risers.Any(r => r.Floor == 0 && r.Kind == RouteKind.Power) && up.Risers.Any(r => r.Floor == B && r.Kind == RouteKind.Power),
            "a riser carries the power from the hall down to the basement");
        var below = up.Links.GetValueOrDefault((B, RouteKind.Power));
        var riser = up.Risers.First(r => r.Floor == B && r.Kind == RouteKind.Power && r.From > 0);
        Check(below != null && Joined(below, (riser.X, riser.Z), (x, z) => g.Objects.Any(o => o.Kind == ObjKind.Ups && o.X == x && o.Z == z)),
            "in the basement the riser is joined to a UPS");
        Check(!up.Links.ContainsKey((0, RouteKind.Fiber)), "without a meet-me room there is no fibre route");
        Check(h.Stage == Stage.Done, "the test hall is finished");
    }
}
