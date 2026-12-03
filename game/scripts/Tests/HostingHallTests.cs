using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.World;

namespace DatacenterArchitect.Tests;

/// <summary>Hosting phase C: rack kinds in the hosting hall, burn-in, the DDoS scrubber, the support floor with its gong and hosting locations.</summary>
public static partial class TestRunner
{
    static void HostingHallTests()
    {
        var s = HostingGame(20);
        var h = s.Hosting;
        var hall = s.Rooms.First(GameState.IsHostingHall);
        Check(s.HallCode(hall).StartsWith("HH-"), $"a hosting hall is coded HH ({s.HallCode(hall)})");

        // rack kinds: every hosting rack gets one, in proportion to what the servers do
        var roles = s.HostRackRoles();
        Check(roles.Count == s.HostRacks.Count && roles.Count > 0, $"every rack in a hosting hall has a kind ({roles.Count})");
        var nodes = roles.Values.Count(r => r == HostRack.Node);
        Check(nodes >= roles.Values.Count(r => r == HostRack.Game), "VPS nodes outnumber game racks");
        Check(s.HostRackRoles() == roles, "the rack kinds are cached until the layout or the mix changes");
        var other = s.Objects.FirstOrDefault(o => o.Kind == ObjKind.Rack && s.HallOf(o) is { } r && !GameState.IsHostingHall(r));
        Check(other == null || s.HostRackOf(other) == null, "racks in colocation halls have no hosting kind");
        Check(s.ServersByRack().Sum() == h.TotalServers, "the servers per rack kind add up");
        Check(Enum.GetValues<HostProduct>().Where(p => !HostingCatalog.Def(p).NoServers).All(p => (int)HostingCatalog.RackFor(p) < 5), "every server product lives in a rack kind");

        // burn-in: without a burn-in room dead servers reach customers, with one they are caught
        var noBurn = h.DoaField + h.DoaCaught;
        Check(s.BurnInRacks == 0 && noBurn >= 0, "the demo site starts without a burn-in room");
        var wh = s.Buildings.First(b => b.Kind == BuildingKind.Warehouse);
        wh.Stage = Stage.Done;
        var burn = s.AddRoom(RoomType.BurnIn, wh.X, wh.Z, wh.W, wh.D, 0);
        burn.Stage = Stage.Done;
        s.PlaceZoneDoors(burn);
        var placed = s.Refurnish(burn);
        foreach (var o in s.Objects.Where(o => o.Kind == ObjKind.BurnInRack)) o.Status = ObjStatus.Live;
        Check(placed > 0 && s.BurnInRacks >= 2, $"the burn-in room furnishes itself with racks ({s.BurnInRacks})");
        Check(s.BurnInPerDay == s.BurnInRacks * HostingCatalog.BurnInSlots / 2, "a burn-in rack tests 12 servers per 48 hours");
        var field = h.DoaField; var caught = h.DoaCaught;
        h.DoaCarry = 0.99; h.InstalledToday = 0;
        s.OrderServers(40);
        for (var d = 0; d < 10; d++) s.Advance(24);
        Check(h.DoaCaught > caught && h.DoaField == field, $"burn-in catches dead servers before customers do ({h.DoaCaught - caught} caught)");

        // DDoS: the scrubber in the meet-me room
        PlacedObject scrub = null;
        foreach (var (x, z) in new[] { (33, 25), (33, 22), (30, 25), (32, 25), (31, 25) })
            if ((scrub = s.AddObject(ObjKind.DdosScrubber, x, z, 0, 0)) != null) break;
        Check(scrub != null, "a DDoS scrubber fits in the meet-me room");
        if (scrub != null) scrub.Status = ObjStatus.Live;
        Check(s.Scrubbers == 1 && s.ScrubberGbps == HostingCatalog.ScrubberGbps, "the scrubber cleans 100 Gbit/s");
        Check(s.AddObject(ObjKind.DdosScrubber, 12, 20, 0, 0) == null, "a scrubber only goes in the meet-me room");

        // support floor: the lounge becomes one, with desks, a hosting wall and a gong
        var answered = s.TicketsAnswered;
        var lounge = s.Rooms.First(r => r.Type == RoomType.Lounge && r.Floor == 0);
        Check(s.SetRoomType(lounge, RoomType.SupportFloor) == null, "a room can become the support floor");
        var sf = s.Rooms.First(r => r.Type == RoomType.SupportFloor);
        s.Refurnish(sf);
        foreach (var o in s.Objects.Where(o => o.Floor == 0 && sf.Contains(o.X, o.Z))) o.Status = ObjStatus.Live;
        Check(s.HasSupportFloor && s.SupportDesks >= 2 && s.HostingWalls >= 1 && s.Gongs >= 1, $"the support floor furnishes desks, a wall and a gong ({s.SupportDesks}, {s.HostingWalls}, {s.Gongs})");
        Check(s.RoomComplete(sf), "the support floor has everything it needs");
        Check(s.SupportFloorBoost > 1 && s.TicketsAnswered > answered, $"the support floor answers more tickets (x{s.SupportFloorBoost:0.00})");
        Check(s.HostingHallBonus > 0, "burn-in, scrubber and support floor make customers happier");

        // the gong rings on a big contract and on every thousand customers
        var rings = h.GongRings;
        s.RingGong("gong_deal", "Big Shop");
        Check(h.GongRings == rings + 1 && h.GongWhy == "gong_deal" && s.Notes.Any(n => n.key == "msg_host_gong_deal"), "a big contract strikes the gong");
        h.Customers[HostProduct.Web] += HostingCatalog.GongEvery;
        s.Advance(24);
        Check(h.GongRings >= rings + 2 && h.GongWhy == "gong_customers", "another thousand customers strike the gong");

        // hosting locations from the template
        var t = HostingGame(1);
        Check(t.CanBuildHostSite("de", 0) == "msg_needs_country", "a hosting location needs an open country");
        var fresh = Quiet(); Unlock(fresh); fresh.Money = 100_000_000;
        Check(fresh.CanBuildHostSite("nl", 0) == "msg_needs_hosting", "a hosting location needs the hosting company");
        var money = t.Money;
        Check(t.BuildHostSite("nl", 0) == null && t.HostingSites.Count() == 1, "a hosting location can be built at home");
        var site = t.HostingSites.First();
        Check(t.Money == money - t.HostSiteCost("nl", 0) && !site.Built && site.Racks == HostingCatalog.SiteSizes[0].Racks, "it costs the template price and takes time");
        var cap = t.ServerCapacity;
        for (var d = 0; d < 400 && !site.Built; d++) t.Advance(24);
        Check(site.Built && t.ServerCapacity == cap + site.Racks * HostingCatalog.ServersPerRack, "once built its racks count as hosting room");
        Check(t.CanUpgradeSite(site) == null || t.CanUpgradeSite(site) == "msg_no_money", "a hosting location can grow a size");
        SaveSystem.Save(t, "unit-test-hosting");
        var back = SaveSystem.Load("unit-test-hosting");
        SaveSystem.Delete("unit-test-hosting");
        Check(back.HostingSites.Count() == 1 && back.HostingSites.First().Kind == SiteKind.Hosting && back.Hosting.GongRings == t.Hosting.GongRings, "hosting locations and the gong survive a save");

        // rooms, objects and texts
        foreach (var rt in new[] { RoomType.BurnIn, RoomType.SupportFloor })
        {
            Check(GameState.IsZone(rt) && Catalog.Rooms.ContainsKey(rt), $"{rt} is a zone that furnishes itself");
            var k = "help_" + rt.ToString().ToLowerInvariant();
            Check(Loc.T(k + "_what") != k + "_what", $"{rt} has a help page");
        }
        foreach (var k in new[] { ObjKind.BurnInRack, ObjKind.DdosScrubber, ObjKind.Gong, ObjKind.HostingWall })
            Check(Models.HasMade(k) && Loc.T(Catalog.Objects[k].NameKey) != Catalog.Objects[k].NameKey, $"{k} has a model and a name");
        foreach (var key in new[] { "hh_title", "hsite_title", "hrack_node", "hrack_game", "msg_host_ddos_scrubbed", "msg_host_gong_deal", "news_you_host_site" })
            Check(Loc.T(key) != key, $"text {key} exists");
    }
}
