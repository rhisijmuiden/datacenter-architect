using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;

namespace DatacenterArchitect.Tests;

/// <summary>Round Z2: waste heat to the neighbour (exchangers, season, price, ESG, the grower) and the server lifecycle
/// (generations, rack power, refresh, refurbish policies, e-waste container, the data-wipe finding).</summary>
public static partial class TestRunner
{
    static void HeatLifecycleTests()
    {
        // ---- the buyers: a season with a winter peak, warmer water pays more ----
        foreach (var k in Enum.GetValues<HeatBuyerKind>())
        {
            Check(HeatReuse.Season(k, 1) > HeatReuse.Season(k, 7) && HeatReuse.Season(k, 1) <= 1.0001 && HeatReuse.Season(k, 7) > 0, $"{k} wants most heat in winter");
            Check(Loc.Has(HeatReuse.Def(k).Key) && Loc.Has(HeatReuse.Def(k).Key + "_desc"), $"{k} has a name and a text");
        }
        Check(Math.Abs(HeatReuse.Temperature(0) - HeatReuse.AirTemp) < 1e-9 && Math.Abs(HeatReuse.Temperature(1) - HeatReuse.LiquidTemp) < 1e-9, "air-cooled 30 °C, liquid-cooled 45 °C");
        Check(Math.Abs(HeatReuse.Price(HeatBuyerKind.Pool, 45) - HeatReuse.Def(HeatBuyerKind.Pool).PricePerMwh * 1.5) < 1e-9, "hot water pays half more");
        Check(Plots.All.Any(p => HeatReuse.ForPlot(p) == HeatBuyerKind.Greenhouse) && Plots.All.Any(p => HeatReuse.ForPlot(p) == HeatBuyerKind.District)
              && Plots.All.Any(p => HeatReuse.ForPlot(p) == HeatBuyerKind.Pool), "the region map has plots with each kind of buyer");

        // ---- an exchanger needs the research, then the heat flows ----
        var s = Quiet();
        s.Money = 50_000_000;
        var spot = FreeOutside(s, ObjKind.HeatExchanger);
        Check(spot != null, "there is room for a heat exchanger");
        var probe = new PlacedObject { Kind = ObjKind.HeatExchanger, X = spot.Value.x, Z = spot.Value.z };
        Check(s.CanPlace(probe) == "msg_needs_research", "the heat exchanger needs the research");
        s.Researched.Add("cool_heat");
        var ex = s.AddObject(ObjKind.HeatExchanger, spot.Value.x, spot.Value.z, 0, 0);
        Check(ex != null, "with the research it can be placed");
        ex.Status = ObjStatus.Live;
        s.InvalidateInfra();
        Check(s.HeatBuyer == HeatBuyerKind.Greenhouse, "the first campus has the greenhouses next door");
        var day = (int)s.Day;
        s.HeatDay(day);
        Check(s.HeatKw > 0 && s.HeatKw <= s.ExchangerKw + 1e-6 && s.HeatKw <= s.Infra.ItRunningKw * HeatReuse.Recoverable + 1e-6, $"heat is delivered within what we have ({s.HeatKw:0} kW)");
        Check(s.HeatEurDay > 0 && s.HeatIncomePerMonth > 0, "and paid for");
        Check(s.Notes.Any(n => n.key == "msg_heat_started"), "the first delivery gets a note");
        Check(s.HeatMonths.Count == 1 && s.HeatMonths[0].Mwh > 0, "the month statement starts");
        Check(s.EsgLines().First(l => l.Key == "esg_heat").Points > 0, "reused heat gives ESG points");
        Check(Math.Abs(s.EsgLines().Sum(l => l.Max) - 100) < 1e-9, "the ESG lines still add up to 100");
        // summer: less demand
        var jan = s.HeatDemandIn(1); var jul = s.HeatDemandIn(7);
        Check(jan > jul * 2, $"the greenhouses take far more in January ({jan:0} kW) than in July ({jul:0} kW)");

        // ---- the grower comes once a year after the summer with a crate of tomatoes ----
        var aug = (int)(new DateTime(2027, 8, 23) - GameState.Epoch).TotalDays;   // a Monday
        s.HeatSince = aug - 100;
        s.Hours = aug * 24 + 1;
        s.HeatDay(aug);
        Check(s.TomatoWeek && s.GrowerYear == 2027 && s.Notes.Any(n => n.key == "msg_heat_tomatoes"), "the grower brings tomatoes: soup week in the canteen");
        s.TomatoUntil = 0;
        s.HeatDay(aug + 1);
        Check(!s.TomatoWeek, "only once a year");

        // ---- an old save with the old contract keeps earning until an exchanger is placed ----
        var old = Quiet();
        old.Researched.Add("cool_heat");
        old.SaveFormat = 18;
        old.Migrate();
        Check(old.HeatLegacy && old.HeatIncomePerMonth > 0, "an old save keeps its heat contract");

        // ---- server generations ----
        Check(ServerGens.All.Length == 5 && ServerGens.All.Zip(ServerGens.All.Skip(1)).All(p => p.Second.Launch > p.First.Launch && p.Second.Factor > p.First.Factor), "five generations, each newer one uses more power");
        Check(ServerGens.At(new DateTime(2027, 1, 1)).Gen == 3 && ServerGens.At(new DateTime(2033, 1, 1)).Gen == 5, "the generation on sale follows the date");
        var l = Quiet();
        l.Money = 50_000_000;
        l.LifecycleDay((int)l.Day);
        var deals = l.Deals.Where(d => d.State == DealState.Active && d.RackIds.Count > 0).ToList();
        Check(deals.Count > 0 && deals.All(d => d.Gen >= 1 && d.Gen <= 3), "every customer gets servers of the generation it bought them in");
        var d0 = deals.OrderByDescending(d => d.RackIds.Count).First();
        var rack = l.Objects.First(o => o.Id == d0.RackIds[0]);
        Check(rack.Gen == d0.Gen, "its racks carry that generation");
        var kw = l.RackKwOf(rack, null);
        d0.Gen = 5; l.SyncRackGens();
        Check(l.RackKwOf(rack, null) > kw + 1e-6, "a newer generation draws more power per rack");
        d0.Gen = 3; l.SyncRackGens();

        // ---- a refresh: new servers in, old servers to the refurbish room ----
        d0.ServerDay = l.Day - 7 * 365;
        Check(l.RefreshDue(d0), "servers older than their life are due");
        var today = (int)l.Day;
        l.LifecycleDay(today);
        Check(d0.Refresh is RefreshState.Underway or RefreshState.NoRoom, "the refresh starts, or waits for room");
        if (d0.Refresh == RefreshState.Underway)
        {
            l.LifecycleDay((int)d0.RefreshUntil);
            Check(d0.Refresh == RefreshState.None && d0.Refreshes == 1 && d0.Gen == l.CurrentGen.Gen, "the customer runs on the new generation");
            Check(l.Notes.Any(n => n.key == "msg_refresh_done"), "with a note");
        }
        // without a refurbish room a contractor takes the old servers away
        l.Objects.RemoveAll(o => o.Kind == ObjKind.Shredder);
        l.OldServers = 40;
        var before = l.Money;
        var c0 = l.Ewaste.LastOrDefault()?.Contractor ?? 0; var o0 = l.Ewaste.LastOrDefault()?.DisksOut ?? 0;
        l.RefurbDay();
        Check(l.OldServers == 0 && l.Money < before && l.Ewaste.Last().Contractor - c0 == 40, "no refurbish room: the contractor takes them for a fee");
        Check(l.Ewaste.Last().DisksOut - o0 == 40 * GameState.DisksPerServer, "and the disks leave whole without a shredder");
        Check(l.AuditFindings(CertKind.TierIII).Any(f => f.Kind == FindingKind.DataWipe), "the auditor writes that down");

        // ---- no room in the hall: the customer waits, then leaves ----
        var w = Quiet();
        w.LifecycleDay((int)w.Day);
        var dw = w.Deals.First(d => d.State == DealState.Active && d.RackIds.Count > 0);
        dw.Refresh = RefreshState.NoRoom; dw.RefreshTo = 5; dw.RefreshUntil = w.Day;
        var fit = w.RefreshFit(dw, 5);
        w.LifecycleDay((int)w.Day);
        Check(fit.hall == null ? dw.Refresh == RefreshState.Underway : dw.State == DealState.Ended && w.Notes.Any(n => n.key == "msg_refresh_left"),
            fit.hall == null ? "with room the waiting customer starts after all" : "after the waiting time the customer leaves for a rival");

        // ---- a refurbish room: benches, policies ----
        var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
        g.Options.Events = false; g.Options.Disasters = false;
        g.AddBuilding(BuildingKind.Warehouse, 4, 4, 16, 12, 1);
        var room = g.AddRoom(RoomType.Refurbish, 4, 4, 10, 8, 0);
        g.AddDoor(DoorType.Double, 8, 12, 1, 0);
        Check(room != null && room.Stage == Stage.Done, "a refurbish room can be built");
        Check(g.In(room, ObjKind.RefurbBench).Any() || g.AddObject(ObjKind.RefurbBench, 6, 6, 0, 0) != null, "it gets a bench");
        Check(g.RefurbBenches > 0 && g.RefurbPerDay == g.RefurbBenches * GameState.BenchPerDay, "each bench does eight servers a day");
        g.Options.Creative = false; g.Options.CreativeOptions = new CreativeOptions();
        g.Money = 1_000_000;
        g.OldServers = 100; g.GenSeen = 4; g.RefurbPolicy = RefurbUse.Resell;
        var m0 = g.Money;
        g.RefurbDay();
        Check(g.OldServers == 100 - g.RefurbPerDay && g.Money > m0 && g.Ewaste.Last().Resold > 0, "resold servers bring money");
        g.RefurbPolicy = RefurbUse.Donate;
        var rep = g.Reputation;
        g.RefurbDay();
        Check(g.Reputation > rep && g.Ewaste.Last().Donated > 0, "donated servers bring reputation");
        g.RefurbPolicy = RefurbUse.Hosting;
        g.RefurbDay();
        Check(g.Ewaste.Last().ToHosting == 0, "without a hosting company they are resold instead");
        Check(g.Ewaste.Last().DisksWiped > 0, "good servers keep their wiped disks");

        // ---- the e-waste container fills up and is collected on a weekday ----
        var bin = FreeOutside(g, ObjKind.EwasteBin);
        Check(bin != null && g.AddObject(ObjKind.EwasteBin, bin.Value.x, bin.Value.z, 0, 0) != null, "an e-waste container can be placed outside");
        g.Objects.Last().Status = ObjStatus.Live;
        Check(g.HasEwasteBin && g.EsgLines().First(e => e.Key == "esg_circular").Points == 2, "a bench and a container give circular ESG points");
        g.EwasteKg = GameState.EwasteBinKg * 0.9;
        var monday = (int)(new DateTime(2027, 3, 1) - GameState.Epoch).TotalDays;
        g.Hours = monday * 24;
        g.EwasteBinDay(monday);
        Check(g.EwasteKg == 0 && Math.Abs(g.PickupHour - (monday * 24 + 10)) < 1e-9 && g.Notes.Any(n => n.key == "msg_ewaste_pickup"), "a nearly full container is collected at ten");
        g.Hours = monday * 24 + 10.75;
        Check(g.PickupShare > 0.4 && g.PickupShare < 0.6, "the hook-lift lorry is busy for an hour and a half");

        // ---- saved and loaded ----
        g.HeatSince = 3; g.GrowerYear = 2027;
        var copy = SaveRoundTrip(g);
        Check(copy.RefurbPolicy == RefurbUse.Hosting && copy.Ewaste.Count == g.Ewaste.Count && copy.HeatSince == 3 && copy.GrowerYear == 2027 && Math.Abs(copy.PickupHour - g.PickupHour) < 1e-9, "the lifecycle and heat state survive a save");
        var dc = SaveRoundTrip(l).Deals.First(d => d.Id == d0.Id);
        Check(dc.Gen == d0.Gen && Math.Abs(dc.ServerDay - d0.ServerDay) < 1e-9, "the customer's server generation is saved");

        // ---- texts ----
        foreach (var k in new[] { "obj_heat_exchanger", "obj_refurb_bench", "obj_ewaste_bin", "room_refurbish", "gr_tab_heat", "gr_tab_lifecycle", "esg_circular", "news_gen_launch",
                     "msg_refresh_room", "msg_refresh_left", "msg_ewaste_pickup", "refurb_resell_desc", "refurb_donate_desc", "refurb_recycle_desc", "refurb_hosting_desc", "help_refurbish_what" })
            Check(Loc.Has(k), $"text {k}");
    }

    /// <summary>A free outdoor spot on the plot for an object (null when the plot is full).</summary>
    static (int x, int z)? FreeOutside(GameState s, ObjKind k)
    {
        for (var z = s.PlotSize - 4; z > 2; z -= 2)
            for (var x = s.PlotSize - 5; x > 2; x -= 2)
            {
                var o = new PlacedObject { Kind = k, X = x, Z = z, Floor = 0 };
                if (s.CanPlace(o) == null || s.CanPlace(o) == "msg_needs_research") return (x, z);
            }
        return null;
    }
}
