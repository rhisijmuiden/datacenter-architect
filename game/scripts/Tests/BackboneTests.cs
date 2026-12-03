using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;

namespace DatacenterArchitect.Tests;

/// <summary>Multi-site phase M3: backbone links between campuses, latency, and the geo products that need them.</summary>
public static partial class TestRunner
{
    /// <summary>Two demo campuses (HQ in Amsterdam, a branch in another city) in one company.</summary>
    static (Company c, GameState hq, GameState b) TwoCampuses(string city = "frankfurt")
    {
        var hq = Quiet(); var b = Quiet();
        hq.Money = 200_000_000;
        b.CampusId = 2; b.City = city; b.Hours = hq.Hours;
        var c = Company.From(new[] { hq, b }, 0);
        return (c, hq, b);
    }

    static void BackboneTests()
    {
        // ---- the latency rule ----
        Check(Math.Abs(Backbone.Rtt(100, 2) - 1.4) < 1e-9, "RTT = 2 x km x 5 µs + 0.2 ms per node (100 km, 2 nodes = 1.4 ms)");
        var (via, km) = Backbone.CarrierRoute("eemshaven", "frankfurt");
        Check(via.First() == "eemshaven" && via.Last() == "frankfurt" && via.Count >= 3, $"a rented route follows the carriers' long-haul network ({string.Join(" > ", via)})");
        Check(km > Cities.Km(Cities.Get("eemshaven"), Cities.Get("frankfurt")), "and is longer than the straight line");
        Check(Backbone.GridOperator("amsterdam") == Backbone.GridOperator("middenmeer") && Backbone.GridOperator("amsterdam") != Backbone.GridOperator("rotterdam"), "Amsterdam and Middenmeer share a grid operator, Rotterdam has its own");

        var (company, hq, fra) = TwoCampuses();
        var wave = Backbone.Quote(hq, fra, LinkKind.Wave);
        var dark = Backbone.Quote(hq, fra, LinkKind.DarkFiber);
        var own = Backbone.Quote(hq, fra, LinkKind.OwnRoute);
        Check(own.Rtt < wave.Rtt && dark.Rtt <= wave.Rtt, $"an own route is faster (dark fiber no slower) than a rented wavelength ({own.Rtt:0.0} / {dark.Rtt:0.0} / {wave.Rtt:0.0} ms)");
        Check(wave.Setup < dark.Setup && dark.Setup < own.Setup && wave.Days < dark.Days, "a wavelength is cheapest and quickest to start, an own trench the dearest");
        Check(own.MonthlyIncome > own.MonthlyCost, "spare fibers in your own trench earn more than they cost");

        // ---- ordering ----
        hq.Execs.RemoveAll(e => e.Role == Exec.Network);
        Check(hq.CanOrderLink(hq, fra, LinkKind.Wave) == "msg_link_needs_network", "the network manager runs the backbone");
        hq.HireExec(Exec.Network);
        if (!hq.Has(Exec.Network)) hq.Execs.Add(new ExecHire { Role = Exec.Network });
        Check(hq.CanOrderLink(hq, fra, LinkKind.DarkFiber) == "msg_link_research" && hq.CanOrderLink(hq, fra, LinkKind.OwnRoute) == "msg_link_research", "dark fiber and an own route need research");
        var money = hq.Money;
        var l = hq.OrderLink(hq, fra, LinkKind.Wave, 10, out var why);
        Check(l != null && why == null && l.State == LinkState.Ordered && !l.Live, "order a wavelength between the campuses");
        Check(hq.Money == money - Backbone.WaveSetup && fra.BackboneLinks.Contains(l), "the company pays the setup; every campus sees the link");
        Check(hq.CanOrderLink(fra, hq, LinkKind.Wave) == "msg_link_exists", "one link of a kind per pair");
        Check(!hq.GeoReady && hq.GeoRoute(2) == null, "no route before it is delivered");
        hq.Options.Events = fra.Options.Events = false;
        for (var i = 0; i < Backbone.WaveDays + 2; i++) { company.Advance(24); company.Flush(); }
        Check(l.Live && hq.GeoReady && fra.GeoReady, $"after {Backbone.WaveDays} days the wavelength is live");
        var route = hq.GeoRoute(fra.CampusId);
        Check(route != null && Math.Abs(route.Rtt - l.RttMs) < 1e-9 && fra.GeoRoute(hq.CampusId) != null, $"a route both ways ({route?.Rtt:0.0} ms)");
        Check(hq.BackboneCostPerMonth > 0 && hq.Books.Any(b => b.Lines.ContainsKey("cost_backbone")), "the lease is booked every day");
        Check(hq.CampusCode(hq) == "AMS-1" && hq.CampusCode(fra) == "FRA-1" && hq.LinkName(l) == "AMS-1 ↔ FRA-1", "campus codes on labels");
        Check(hq.UpgradeLink(l) == null && l.Capacity == 100 && hq.CanUpgradeLink(l) == "msg_link_max", "upgrade the wavelength to 100 Gbit once");

        // an own trench is dug a few km a day, then the network team places DWDM cabinets in both MMRs
        hq.Researched.Add("net_dwdm"); hq.Researched.Add("net_darkfiber");
        var t = hq.OrderLink(hq, fra, LinkKind.OwnRoute, 0, out _);
        Check(t != null && t.State == LinkState.Digging && t.Progress == 0, "start digging an own route");
        company.Advance(24 * 10); company.Flush();
        Check(t.DugKm > 0 && t.DugKm < t.Km && !t.Live, $"the crews dig km by km ({t.DugKm:0} of {t.Km:0} km)");
        var dwdmBefore = hq.Objects.Count(o => o.Kind == ObjKind.Dwdm);
        t.DugKm = t.Km - 0.5;
        company.Advance(24); company.Flush();
        Check(t.Live && t.Capacity == 2 * Backbone.ChannelGbps, "the own route is live with two 400G channels");
        Check(hq.Objects.Count(o => o.Kind == ObjKind.Dwdm) == dwdmBefore + 1 && fra.Objects.Count(o => o.Kind == ObjKind.Dwdm) == 1, "a DWDM cabinet goes in the MMR on both sides");
        Check(hq.Objects.Where(o => o.Kind == ObjKind.Dwdm).All(o => hq.RoomAt(o.X, o.Z, o.Floor)?.Type == RoomType.MeetMe), "in the meet-me room");
        Check(hq.GeoRoute(2).Links.Single() == t, "the fastest route now runs over the own trench");
        Check(hq.SecondRoute(2)?.Links.Single() == l, "the wavelength is a second, separate route");
        Check(hq.EndLink(t) == "msg_nothing_changed" && hq.EndLink(l) == null && hq.SecondRoute(2) == null, "a rented link can be ended, an own route stays");

        // ---- geo products ----
        hq.Researched.Clear();
        GeoTests();
    }

    static void GeoTests()
    {
        var (company, hq, fra) = TwoCampuses();
        if (!hq.Has(Exec.Network)) hq.Execs.Add(new ExecHire { Role = Exec.Network });
        hq.Options.Creative = true; hq.Options.CreativeOptions = new CreativeOptions { InstantBuild = true };
        var wave = hq.OrderLink(hq, fra, LinkKind.Wave, 100, out _);
        hq.Options.Creative = false; hq.Options.CreativeOptions = new CreativeOptions();
        Check(wave.Live, "a link that is live at once (instant build)");

        // a lead asks for a geo product once there is a route
        var rng = new Random(5);
        var geo = Enumerable.Range(0, 400).Select(_ => hq.MakeLead(0, rng, CustomerType.Government)).FirstOrDefault(d => d.Geo != GeoKind.None);
        Check(geo != null && geo.Geo == GeoKind.ActivePassive, "a ministry asks for active-passive DR");
        var plain = hq.MakeLead(0, new Random(5), CustomerType.Startup);
        Check(plain.Geo == GeoKind.None, "start-ups don't buy geo products");
        var single = Quiet();
        Check(Enumerable.Range(0, 100).All(_ => single.MakeLead(0, rng, CustomerType.Bank).Geo == GeoKind.None), "a single campus sells no geo products");

        // backup to Frankfurt: a copy of the data on a quarter of the racks
        var d = new Deal { Id = hq.NextId++, Name = "Geo Test", Type = CustomerType.Cloud, Product = Product.Rack, Racks = 4, State = DealState.Lead, Months = 12, Monthly = 10_000, Geo = GeoKind.Backup, ExpiresDay = hq.Day + 30 };
        hq.Deals.Add(d);
        var reqs = hq.Check(d);
        Check(reqs.Any(r => r.Key == "req_geo_site" && r.Status == ReqStatus.Ok) && reqs.Any(r => r.Key == "req_geo_racks"), "the checklist shows the second site and its racks");
        var why = hq.Sign(d);
        Check(why == null && d.State == DealState.Active && d.GeoCampus == fra.CampusId, $"sign the backup contract ({why})");
        var mirror = fra.MirrorFor(d, hq.CampusId);
        Check(mirror != null && mirror.Racks == 1 && mirror.RackIds.Count == 1 && mirror.Monthly == 0, "Frankfurt keeps one rack for the copy, without billing it twice");
        Check(fra.OriginOf(mirror) == d, "the copy knows its contract");

        // active-active needs < 3 ms and two routes: a rented wavelength to Frankfurt is too slow
        var aa = new Deal { Id = hq.NextId++, Name = "Bank", Type = CustomerType.Bank, Product = Product.Rack, Racks = 2, State = DealState.Lead, Months = 12, Monthly = 20_000, Geo = GeoKind.ActiveActive, ExpiresDay = hq.Day + 30 };
        hq.Deals.Add(aa);
        Check(hq.Check(aa).Any(r => r.Key == "req_geo_latency" && r.Status == ReqStatus.Fail) && hq.Check(aa).Any(r => r.Key == "req_geo_routes" && r.Status == ReqStatus.Fail), "active-active to Frankfurt over one wavelength: too slow and one route");
        // DR in the same grid area is not allowed: Amsterdam and Middenmeer share a grid operator
        var (c2, ams, mid) = TwoCampuses("middenmeer");
        if (!ams.Has(Exec.Network)) ams.Execs.Add(new ExecHire { Role = Exec.Network });
        ams.Options.Creative = true; ams.Options.CreativeOptions = new CreativeOptions { InstantBuild = true };
        ams.Researched.Add("net_dwdm"); ams.Researched.Add("net_darkfiber");
        ams.OrderLink(ams, mid, LinkKind.OwnRoute, 0, out _);
        ams.OrderLink(ams, mid, LinkKind.DarkFiber, 0, out _);
        ams.Options.Creative = false; ams.Options.CreativeOptions = new CreativeOptions();
        var dr = new Deal { Id = ams.NextId++, Name = "Ministry", Type = CustomerType.Government, Product = Product.Rack, Racks = 2, State = DealState.Lead, Months = 12, Monthly = 9_000, Geo = GeoKind.ActivePassive };
        Check(ams.Check(dr).Any(r => r.Key == "req_geo_grid" && r.Status == ReqStatus.Fail), "DR in Middenmeer shares Amsterdam's grid operator: not allowed");
        var aa2 = new Deal { Id = ams.NextId++, Name = "Bank 2", Type = CustomerType.Smb, Product = Product.Rack, Racks = 2, State = DealState.Lead, Months = 12, Monthly = 20_000, Geo = GeoKind.ActiveActive, ExpiresDay = ams.Day + 30 };
        ams.Deals.Add(aa2);
        var aaReqs = ams.Check(aa2).Where(r => r.Key.StartsWith("req_geo")).ToList();
        Check(aaReqs.Where(r => r.Key != "req_geo_gbps").All(r => r.Status == ReqStatus.Ok), "active-active Amsterdam–Middenmeer over two own routes: under 3 ms, two routes");
        Check(ams.Sign(aa2) == null && mid.MirrorFor(aa2, 1)?.Racks == 2, "the bank runs live on two racks in each campus");

        // failover: racks at home go down, the second site carries the customer
        ams.Researched.Clear();
        // (directly: a day of the contract with every rack at home down)
        ams.ClearNotes();
        var carried = ams.GeoServed(aa2, 0, out var broken);
        Check(carried >= 0.999 && !broken, $"active-active: the customer runs on in Middenmeer ({carried:0.00})");
        aa2.Served = carried;
        ams.GeoWarn(aa2, broken, 0);
        Check(ams.Notes.Any(n => n.key == "msg_geo_failover"), "a note says the second site took over");
        aa2.Geo = GeoKind.ActivePassive;
        Check(Math.Abs(ams.GeoServed(aa2, 0, out _) - 0.98) < 1e-9, "active-passive loses a few minutes while the standby starts");
        aa2.Geo = GeoKind.ActiveActive;
        var lost = mid.MirrorFor(aa2, 1);
        lost.State = DealState.Ended;
        ams.GeoServed(aa2, 1, out broken);
        Check(broken, "without its copy the geo contract is broken");
        lost.State = DealState.Active;

        // the copy ends with the contract
        ams.Terminate(aa2);
        mid.Advance(24);
        Check(mid.MirrorFor(aa2, 1) == null, "when the contract ends, the copy on the second campus ends too");

        // edge pack: three linked locations
        var edge = new Deal { Id = ams.NextId++, Name = "Streamer", Type = CustomerType.Streaming, Product = Product.Rack, Racks = 2, State = DealState.Lead, Months = 12, Monthly = 9_000, Geo = GeoKind.Edge };
        Check(ams.Check(edge).Any(r => r.Key == "req_geo_edges" && r.Status == ReqStatus.Fail && r.Have == "1"), "the edge pack needs three linked locations (one so far)");
        ams.Sites.Add(new RemoteSite { Id = ams.NextId++, Name = "Edge A", Kind = SiteKind.Datacenter, Built = true, Linked = true });
        ams.Sites.Add(new RemoteSite { Id = ams.NextId++, Name = "Edge B", Kind = SiteKind.Datacenter, Built = true, Linked = true });
        Check(ams.Check(edge).Any(r => r.Key == "req_geo_edges" && r.Status == ReqStatus.Ok), "managed locations with own fiber count as edge locations");

        // prices
        Check(Backbone.PriceFactor(GeoKind.Backup) < Backbone.PriceFactor(GeoKind.ActivePassive) && Backbone.PriceFactor(GeoKind.ActivePassive) < Backbone.PriceFactor(GeoKind.ActiveActive), "backup < DR < active-active in price");

        // save and load keep links and geo contracts
        SaveSystem.Save(company, "unit-test-backbone");
        var back = SaveSystem.LoadCompany("unit-test-backbone");
        Check(back != null && back.Hq.Links.Count == 1 && back.Hq.Deals.Any(x => x.Geo == GeoKind.Backup && x.GeoCampus == 2) && back.Campuses[1].Deals.Any(x => x.Mirror), "save and load keep the backbone and the geo contracts");
        SaveSystem.Delete("unit-test-backbone");
    }
}
