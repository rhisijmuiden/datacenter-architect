using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;

namespace DatacenterArchitect.Tests;

/// <summary>Hosting phase A: daily statistics, churn reasons, tickets, traffic over your carriers and the internal settlement.</summary>
public static partial class TestRunner
{
    /// <summary>A quiet demo campus with a running hosting company on its first data hall.</summary>
    static GameState HostingGame(int days)
    {
        var s = Quiet(); Unlock(s);
        s.Money = 200_000_000;
        s.StartHosting("Test Cloud");
        foreach (var h in s.Rooms.Where(x => x.Type == RoomType.DataHall)) h.Zone = HallZone.OwnCloud;
        s.OrderServers(60);
        for (var d = 0; d < days; d++) s.Advance(24);
        return s;
    }

    static void HostingStatsTests()
    {
        var s = HostingGame(60);
        var h = s.Hosting;
        Check(h.Samples.Count >= 59 && h.Samples.Count <= 61, $"one hosting sample per game day ({h.Samples.Count})");
        var last = h.Samples[^1];
        Check(last.TotalCustomers == h.TotalCustomers && last.Servers == h.TotalServers && last.Capacity == s.ServerCapacity, "a sample holds customers, servers and room");
        Check(h.TotalCustomers > 0 && last.TotalRevenue > 0 && Math.Abs(last.TotalRevenue - s.HostingMonthly) <= HostSample.Products, $"revenue per product adds up to the hosting revenue ({last.TotalRevenue} vs {s.HostingMonthly})");
        Check(h.Samples.Sum(x => x.TotalSignups) > 0, "sign-ups are counted per product");
        Check(h.ChurnBy.Values.Sum() == h.Churned, $"every lost customer has a reason ({h.ChurnBy.Values.Sum()} vs {h.Churned})");
        Check(h.Samples.Sum(x => x.TotalChurn) == h.Churned, "the daily churn adds up to the total");

        // traffic: 24 values a day, 30 days kept, 95th percentile between the average and the peak
        Check(h.HourGbps.Count == 720, $"30 days of hourly hosting traffic are kept ({h.HourGbps.Count})");
        Check(last.OutPeak >= last.OutAvg && last.OutAvg > 0 && s.HostingP95 > 0 && s.HostingP95 <= h.HourGbps.Max() + 1e-6, "peak, average and 95th percentile make sense");
        Check(HostingTraffic.Profile(HostProduct.Vps, 21) > HostingTraffic.Profile(HostProduct.Vps, 5) && HostingTraffic.Profile(HostProduct.Backup, 3) > HostingTraffic.Profile(HostProduct.Backup, 15),
            "VPS traffic peaks in the evening, backups at night");
        foreach (var p in Enum.GetValues<HostProduct>())
            Check(Math.Abs(Enumerable.Range(0, 96).Average(i => HostingTraffic.Profile(p, i / 4.0)) - 1) < 0.01, $"{p} day profile averages 1");

        // hosting traffic goes over your own carriers
        s.InvalidateInfra();
        var net = s.Net;
        Check(net.CloudOnline > 0 && net.HostingGbps > 0, $"the network carries hosting traffic ({net.HostingGbps:0.00} Gbit/s)");
        var flat = (net.OnlineRacks - net.CloudOnline) * Catalog.RackGbps * Network.DayCurve(s.Hours);
        Check(Math.Abs(net.DemandGbps - flat - net.HostingGbps) < 1e-6, "cloud racks send hosting traffic instead of the flat rack rate");
        Check(Math.Abs(net.HostingGbps - s.HostingGbpsAt(s.Hours) * net.CloudShare) < 1e-6, "hosting traffic follows the customers");

        // internal settlement: visible, and the group's money stays the same
        Check(s.InternalRackRent == s.CloudRacksBuilt * GameState.InternalRackPrice && s.InternalRackRent > 0, "the hosting company rents its racks at the list price");
        Check(s.InternalBandwidth == (long)Math.Round(s.HostingP95 * 1000 * GameState.InternalMbitPrice), "bandwidth is paid per Mbit of the 95th percentile");
        Check(s.HostingResult == s.HostingMonthly - s.HostingCostMonthly - s.InternalRackRent - s.InternalBandwidth, "the hosting result is after rent and bandwidth");
        var book = s.Books.Last();
        var intern = book.Lines.Where(kv => kv.Key.StartsWith("int_")).ToList();
        Check(intern.Count == 3 && intern.Sum(kv => kv.Value) == 0 && book.Lines.GetValueOrDefault("int_dc_hosting") > 0, "the internal lines are booked and add up to zero");
        Check(s.Stats[^1].Income >= 0 && s.LastMonthProfit == (s.Books.FirstOrDefault(b => b.Month == s.MonthIndex - 1)?.Lines.Where(kv => kv.Key.StartsWith("inc_") || kv.Key.StartsWith("cost_")).Sum(kv => kv.Value) ?? 0), "internal lines stay out of profit");

        // tickets and the ticker
        Check(last.TotalTickets > 0 && h.ResponseHours >= 0 && h.Recent.Count > 0, "tickets come in and some reach the ticker");
        foreach (var k in Enum.GetValues<TicketKind>())
        {
            var key = k.ToString().ToLowerInvariant();
            Check(Loc.T("htk_" + key) != "htk_" + key && Loc.T("htk_kind_" + key) != "htk_kind_" + key && Enumerable.Range(0, 3).All(v => Loc.T($"htk_{key}_{v}") != $"htk_{key}_{v}"), $"ticket kind {key} has a plain text and three funny ones");
        }
        var tk = h.Recent[0];
        Check(HostingPanel.TicketText(tk, true) != HostingPanel.TicketText(tk, false), "funny texts can be switched off");
        foreach (var r in Enum.GetValues<ChurnReason>())
        {
            var key = "hchurn_" + r.ToString().ToLowerInvariant();
            Check(Loc.T(key) != key && Loc.T(key + "_help") != key + "_help" && Loc.T(key + "_fun") != key + "_fun", $"churn reason {r} has a label, help and a funny line");
        }

        // dashboards have data
        Check(HostingPanel.RevenueBars(s).Count >= 2 && HostingPanel.RevenueBars(s).All(b => b.values.Length == HostSample.Products), "revenue per product per month has bars");
        var cells = HostingPanel.NodeCells(s);
        Check(cells.Count > 0 && cells.Count <= 480 && cells.Count(c => c.load >= 0) > 0, "the heatmap has a square per server (at most 480)");
        Check(HostingPanel.TodayByProduct(s).Count > 0, "today's traffic per product has points");

        // forecasts
        var line = Enumerable.Range(0, 30).Select(d => ((double)d, 500.0 + 10 * d - 290)).ToList();
        var full = GameState.FullInDays(line, 1000);
        Check(full is double f && Math.Abs(f - (1000 - line[^1].Item2) / 10) < 0.01, "full in N days follows the trend");
        Check(GameState.FullInDays(Enumerable.Range(0, 30).Select(d => ((double)d, 100.0)).ToList(), 1000) == null, "nothing runs full when nothing grows");

        // samples survive a save, stay compact and thin out
        var json = System.Text.Json.JsonSerializer.Serialize(s);
        var back = System.Text.Json.JsonSerializer.Deserialize<GameState>(json);
        var b2 = back.Hosting.Samples[^1];
        Check(back.Hosting.Samples.Count == h.Samples.Count && b2.Day == last.Day && b2.TotalCustomers == last.TotalCustomers && b2.Churn.SequenceEqual(last.Churn)
              && Math.Abs(b2.P95 - last.P95) < 0.01 && b2.RackRent == last.RackRent, "hosting statistics survive a save");
        Check(back.Hosting.HourGbps.Count == 720 && back.Hosting.ChurnBy.Values.Sum() == h.Churned && back.Hosting.Recent.Count == h.Recent.Count, "traffic, churn reasons and tickets survive a save");
        Check(GameState.EncodeHostSamples(h.Samples).Length < h.Samples.Count * 220, "hosting statistics stay compact");
        var many = new List<HostSample>();
        for (var d = 0; d < 3000; d++) { many.Add(new HostSample { Day = d }); GameState.ThinSamples(many); }
        Check(many.Count <= GameState.MaxHostSamples, "hosting statistics never grow past the limit");
        Check(GameState.DecodeHostSamples("garbage;1,2,3;").Count == 0, "a broken log is ignored");

        // an older save: churn so far counts as natural, statistics start empty
        var old = HostingGame(5);
        old.Hosting.ChurnBy.Clear(); old.Hosting.Churned = 12; old.Hosting.HourGbps = null; old.Hosting.Recent = null;
        old.SaveFormat = 14; old.Notes.Clear();
        old.Migrate();
        Check(old.Hosting.ChurnBy.GetValueOrDefault(ChurnReason.Natural) == 12 && old.Hosting.HourGbps != null && old.Hosting.Recent != null && old.SaveFormat == GameState.CurrentFormat, "old saves get hosting statistics");

        // without a hosting company nothing changes on the network
        var plain = Quiet();
        foreach (var hall in plain.Rooms.Where(x => x.Type == RoomType.DataHall)) hall.Zone = HallZone.OwnCloud;
        plain.InvalidateInfra();
        var pn = plain.Net;
        Check(pn.CloudOnline == 0 && pn.HostingGbps == 0 && Math.Abs(pn.DemandGbps - pn.OnlineRacks * Catalog.RackGbps * Network.DayCurve(plain.Hours)) < 1e-6, "without a hosting company racks send the flat rate");
        Check(plain.InternalRackRent == 0 && plain.HostingAdvice() == null, "no settlement or advice without a hosting company");
    }
}
