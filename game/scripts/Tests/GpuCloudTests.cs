using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;

namespace DatacenterArchitect.Tests;

/// <summary>Hosting phase E: GPU racks of 40-100 kW, CDUs for direct liquid cooling, GPU-hours on demand and AI start-up contracts.</summary>
public static partial class TestRunner
{
    /// <summary>A hosting game with liquid cooling researched and this many 8-GPU servers installed.</summary>
    static GameState GpuGame(int servers, int days = 2)
    {
        var s = HostingGame(days);
        s.Researched.Add("cool_liquid");
        s.Hosting.Servers[HostProduct.Gpu] = servers;
        s.Touch(false); s.InvalidateInfra();
        return s;
    }

    /// <summary>Put a live CDU in the hall at the first free spot.</summary>
    static PlacedObject PlaceCdu(GameState s, Room hall)
    {
        for (var z = hall.Z; z < hall.Z + hall.D; z++)
            for (var x = hall.X; x < hall.X + hall.W; x++)
                foreach (var rot in new[] { 0, 1 })
                    if (s.AddObject(ObjKind.Cdu, x, z, rot, hall.Floor) is { } o) { o.Status = ObjStatus.Live; s.InvalidateInfra(); return o; }
        return null;
    }

    static void GpuCloudTests()
    {
        // ---- the product and the rack designs ----
        var plain = HostingGame(2);
        Check(!plain.ProductOpen(HostProduct.Gpu) && plain.GpuRacks.Count == 0 && plain.GpuRoles() == null, "without liquid cooling there is no GPU cloud and no GPU rack");
        Check(HostingCatalog.GpuTiers.Select(t => t.Kw).SequenceEqual(new double[] { 40, 70, 100 }) && HostingCatalog.GpuTiers.All(t => t.Gpus == t.Servers * 8), "GPU racks of 40, 70 and 100 kW with 8 GPUs per server");
        Check(plain.Hosting.Pol(HostPolicy.GpuRack) == 0 && plain.GpuRackTier.Key == "gpu_tier_reardoor", "the rear-door design is the default (no CDU needed)");

        var s = GpuGame(8);
        var h = s.Hosting;
        var hall = s.Rooms.First(GameState.IsHostingHall);
        var roles = s.HostRackRoles();
        var gpuRacks = s.GpuRacks;
        Check(gpuRacks.Count == 2 && s.GpuRacksNeeded == 2, $"8 GPU servers fill two rear-door GPU racks ({gpuRacks.Count})");
        Check(gpuRacks.All(o => s.RackKwOf(o) == 40) && s.HostRacks.Where(o => roles[o.Id] != HostRack.Gpu).All(o => s.RackKwOf(o) == 6), "a GPU rack draws 40 kW, the others 6 kW");
        Check(s.HostRacks.TakeLast(2).All(o => roles[o.Id] == HostRack.Gpu), "GPU racks sit together at the end of the hosting hall");
        Check(s.HostSlotsUsed == h.TotalServers - 8 + 2 * HostingCatalog.ServersPerRack, "a GPU rack takes a whole rack of server places");
        var inf = s.Infra;
        var info = inf.Halls.First(x => x.Room == hall);
        Check(Math.Abs(info.ItKw - (s.HostRacks.Count * 6 + 2 * 34)) < 1e-6 || info.ItKw > s.HostRacks.Count * 6, $"the hall's IT load counts the GPU racks at 40 kW ({info.ItKw:0} kW)");
        Check(info.AirKw < info.ItKw && info.CduNeedKw == 0, $"the rear door takes heat out of the air, no CDU needed ({info.AirKw:0} of {info.ItKw:0} kW in the air)");
        Check(inf.Tree.RackFeeds.Where(kv => gpuRacks.Any(o => o.Id == kv.Key)).All(kv => kv.Value.a.FailoverKw >= 40), "the power tree books 40 kW on the feed of a GPU rack");

        // ---- liquid cooling: without a CDU the dense racks stay off, with one they run ----
        s.SetHostPolicy(HostPolicy.GpuRack, 1);
        s.InvalidateInfra();
        Check(s.GpuRackTier.Kw == 70 && s.GpuRacksNeeded == 2, "the liquid design: 70 kW, 48 GPUs (8 servers still need 2 racks)");
        inf = s.Infra;
        var liquidDown = s.GpuRacks.Count(o => inf.Reason(o.Id) == DownReason.NoLiquid);
        Check(liquidDown == s.GpuRacks.Count(o => o.Status == ObjStatus.Live) && liquidDown > 0, $"without a CDU the liquid-cooled GPU racks stay off ({liquidDown})");
        var outage = Outages.For(s).FirstOrDefault(o => o.Cause == OutageCause.NoCdu);
        Check(outage != null && outage.Fix == FixKind.Place && outage.Place == ObjKind.Cdu && outage.Hall == hall, "the outage says: place a CDU in the hosting hall");
        var rep = HallReport.Build(s, hall);
        Check(rep.CduNeedKw > 0 && rep.CoolLevel == HallLevel.Short && rep.Upgrades.Any(u => u.Kind == HallUpgradeKind.Cdu && u.Count >= 2), "the hall card offers CDUs (one spare)");
        var noResearch = HostingGame(1);
        var nh = noResearch.Rooms.First(GameState.IsHostingHall);
        Check(PlaceCdu(noResearch, nh) == null, "a CDU needs the liquid cooling research");
        var cdu = PlaceCdu(s, hall);
        Check(cdu != null && s.CduKwIn(hall) == HostingCatalog.CduKw, "a CDU in the hall carries 800 kW of liquid heat");
        inf = s.Infra;
        Check(s.GpuRacks.All(o => inf.Reason(o.Id) != DownReason.NoLiquid), "with a CDU the GPU racks run on liquid cooling");
        Check(Catalog.Objects[ObjKind.Cdu].Where == Where.Hall && s.AddObject(ObjKind.Cdu, 2, 2, 0, 0) == null, "a CDU stands in a data hall only");

        // ---- a day of the GPU cloud ----
        var g = GpuGame(12);
        var gh = g.Hosting;
        gh.Customers[HostProduct.Gpu] = 10;
        g.Advance(24);
        var last = gh.GpuLog.LastOrDefault();
        Check(last != null && last.Gpus == g.GpuTotal && last.Online <= last.Gpus, $"one GPU sample a day ({gh.GpuLog.Count})");
        Check(last.Busy <= Math.Max(0, last.Online - last.Reserved) + 1e-6 && last.Utilisation >= 0 && last.Utilisation <= 1, "on-demand use never exceeds the free GPUs");
        Check(last.Online == 0 || gh.GpuOnDemandMonthly > 0, $"busy GPUs earn per GPU-hour ({gh.GpuOnDemandMonthly})");
        Check(Math.Abs(g.ProductMonthly(HostProduct.Gpu) - g.GpuMonthly * gh.Uptime) <= 1, "the GPU product's revenue is the GPU cloud's value");
        Check(gh.GpuHoursSold > 0 || last.Online == 0, "GPU-hours are counted");
        var normal = g.GpuHourPriceNow;
        g.SetHostPrice(HostProduct.Gpu, 2);
        Check(normal == HostingCatalog.GpuHourPrice && g.GpuHourPriceNow > normal, "the price level sets the price per GPU-hour");

        // the team orders GPU servers when customers want more than there is, as far as the halls have room
        var o0 = GpuGame(0);
        o0.Hosting.Customers[HostProduct.Gpu] = 30;
        var money = o0.Money;
        var (extra, limit) = o0.GpuHeadroom();
        o0.Advance(24);
        var ordered = o0.Hosting.GpuOrders.Sum(x => x.Qty) + o0.Hosting.GpuStock + o0.GpuServers;
        Check(extra == 0 ? ordered == 0 && limit != null : ordered > 0 && o0.Money < money, $"GPU servers are ordered only with room in the hall (room {extra} racks, limit {limit}, ordered {ordered})");
        Check(HostingPanel.GpuAdvice(o0).Count > 0 || ordered > 0, "when the cloud cannot grow the GPU tab says why");

        // ---- AI start-ups ----
        var d = GpuGame(24);
        var dh = d.Hosting;
        dh.Customers[HostProduct.Gpu] = 4;
        dh.NextGpuDealDay = d.Day;
        d.Advance(24);
        var offer = dh.GpuDeals.FirstOrDefault();
        Check(offer != null && !offer.Signed && offer.Gpus >= 64 && offer.Gpus % 64 == 0 && offer.PricePerHour < HostingCatalog.GpuHourPrice, $"an AI start-up offers a block of GPUs below the on-demand price ({offer?.Gpus})");
        Check(offer == null || offer.Gpus <= d.GpuTotal * HostingCatalog.GpuReserveCap[1] + 64, "sales reserve no more than the policy allows");
        if (offer != null)
        {
            Check(d.SignGpuDeal(offer) == null && offer.Signed && offer.DeadlineDay > d.Day, "signing a GPU contract sets a delivery date");
            d.Advance(24);
            var sample = dh.GpuLog[^1];
            Check(offer.Delivered > 0 || sample.Online == 0, $"reserved GPUs are handed over first ({offer.Delivered}/{offer.Gpus})");
            Check(sample.Reserved == d.GpuReserved && sample.Busy + sample.Reserved <= sample.Online + 1e-6, "reserved and on-demand use fit in the GPUs online");
            Check(d.GpuReservedMonthly == offer.Monthly && offer.Monthly > 0 || sample.Online == 0, "a reserved contract earns per delivered GPU");
        }
        // too late: a penalty and a note
        var late = new GpuDeal { Id = d.NextId++, Name = "Promptly", Gpus = 100_000, PricePerHour = 1.6, Months = 3, DeliverDays = 1, ExpiresDay = d.Day + 5 };
        dh.GpuDeals.Add(late);
        d.SignGpuDeal(late);
        late.DeadlineDay = d.Day;
        var before = d.Money;
        d.Notes.Clear();
        d.Advance(24);
        Check(late.Late && d.Money < before && d.Notes.Any(n => n.key == "msg_gpu_deal_late"), "a contract delivered late costs a penalty");

        // ---- policy and proposals ----
        Check(HostingCatalog.PolicyOptions[HostPolicy.GpuRack].Length == 3 && HostingCatalog.PolicyOptions[HostPolicy.GpuSales].Length == 3, "two GPU policies with three options each");
        var p = GpuGame(8);
        p.SetHostPolicy(HostPolicy.GpuRack, 1);
        p.InvalidateInfra();
        var prop = p.HostingProposal();
        Check(prop != null && prop.Key == "hp_gpu_reardoor" && prop.Value == 0, $"GPU racks off without a CDU: the director proposes rear doors ({prop?.Key})");

        // ---- rendering: GPU racks hold GPU servers that fit in 42U ----
        foreach (var role in new[] { 4, 5, 6 })
        {
            var units = World.ServerFill.ForHost(1000 + role, role);
            Check(units.Any(u => u.Model is World.ServerFill.Model.Gpu8U or World.ServerFill.Model.Gpu3U) && units.All(u => u.U + u.Height <= World.ServerFill.RackUnits), $"GPU rack design {role - 4} is filled with GPU servers");
        }
        Check(HostingPanel.Tabs.Length == 9 && HostingPanel.Tabs[HostingPanel.TabGpu] == "hs_tab_gpu", "the Hosting section has a GPU cloud tab");

        // ---- saves ----
        var json = System.Text.Json.JsonSerializer.Serialize(d);
        var back = System.Text.Json.JsonSerializer.Deserialize<GameState>(json);
        Check(back.Hosting.GpuDeals.Count == dh.GpuDeals.Count && back.Hosting.GpuLog.Count == dh.GpuLog.Count && back.Hosting.GpuHoursSold == dh.GpuHoursSold
              && back.Hosting.Pol(HostPolicy.GpuRack) == dh.Pol(HostPolicy.GpuRack), "the GPU cloud survives a save");
        var old = GpuGame(2);
        old.Hosting.GpuDeals = null; old.Hosting.GpuLog = null; old.Hosting.GpuOrders = null;
        old.Hosting.Waiting[HostProduct.Gpu] = 3;
        old.SaveFormat = 17; old.Notes.Clear();
        old.Migrate();
        Check(old.Hosting.GpuDeals != null && old.Hosting.GpuLog != null && !old.Hosting.Waiting.ContainsKey(HostProduct.Gpu) && old.Notes.Any(n => n.key == "msg_gpu_cloud_open") && old.SaveFormat == GameState.CurrentFormat,
            "old saves open the GPU cloud with a note");
    }
}
