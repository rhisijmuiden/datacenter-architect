using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;

namespace DatacenterArchitect.Tests;

/// <summary>Hosting phase B: new products, the customer ladder, policies with their trade-offs, rival hosters and the director's proposals.</summary>
public static partial class TestRunner
{
    static void HostingPolicyTests()
    {
        var s = HostingGame(90);
        var h = s.Hosting;
        foreach (var p in new[] { HostProduct.Web, HostProduct.Game, HostProduct.Domain })
            Check(s.ProductOpen(p) && h.Count(h.Customers, p) > 0, $"{p} customers sign up ({h.Count(h.Customers, p)})");
        Check(h.Count(h.Servers, HostProduct.Web) > 0 && h.Count(h.Servers, HostProduct.Domain) == 0, "webhosting runs on servers, domains don't");
        Check(h.Samples[^1].Customers.Length == HostSample.Products && HostSample.Products == Enum.GetValues<HostProduct>().Length, "statistics have a column per product");
        foreach (var d in HostingCatalog.Products)
            Check(Loc.T(d.Key) != d.Key && Loc.T(d.Key + "_desc") != d.Key + "_desc", $"{d.Product} has a name and a description");
        foreach (var (p, tiers) in HostingCatalog.Tiers)
        {
            Check(Math.Abs(tiers.Sum(t => t.Share) - 1) < 1e-9 && Math.Abs(tiers.Sum(t => t.Price * t.Share) - HostingCatalog.Def(p).Price) / HostingCatalog.Def(p).Price < 0.1,
                $"{p} packages add up to its price");
            Check(tiers.All(t => Loc.T(t.Key) != t.Key) && HostingPanel.TierLine(s, p).Contains("€"), $"{p} packages have names and prices");
        }
        Check(HostingTraffic.Profile(HostProduct.Game, 21.5) > HostingTraffic.Profile(HostProduct.Game, 9) && HostingTraffic.Profile(HostProduct.Web, 13) > HostingTraffic.Profile(HostProduct.Web, 4),
            "gamers play in the evening, websites are busy by day");

        // churn is tuned down from phase A: a few percent a month, not eight
        var st = s.HostSamplesSince(30);
        var churn = st.Sum(x => x.TotalChurn) / Math.Max(1.0, st.Average(x => (double)x.TotalCustomers));
        Check(churn < 0.05, $"monthly churn is a few percent ({churn:P1})");

        // a short stock goes to the fullest shared product, not just the first in line
        var shelf = HostingGame(1);
        var sh = shelf.Hosting;
        sh.Servers[HostProduct.Vps] = 5; sh.Customers[HostProduct.Vps] = (int)(5 * shelf.PerServer(HostProduct.Vps) * 0.85);
        sh.Servers[HostProduct.Web] = 1; sh.Customers[HostProduct.Web] = shelf.PerServer(HostProduct.Web);
        sh.Stock = 3; sh.Orders.Clear(); sh.Unpacked = 0; sh.Waiting.Clear();
        var webBefore = sh.Count(sh.Servers, HostProduct.Web);
        shelf.Advance(24);
        Check(sh.Count(sh.Servers, HostProduct.Web) > webBefore, "the last server on the shelf goes to the fullest product");

        // the ladder moves customers up and hands colocation leads to sales
        var ladder = HostingGame(1);
        ladder.Hosting.Customers[HostProduct.Web] = 4000; ladder.Hosting.Customers[HostProduct.Vps] = 3000; ladder.Hosting.Customers[HostProduct.Dedicated] = 2000;
        ladder.Hosting.Servers[HostProduct.Dedicated] = 2000;
        var leads = ladder.Deals.Count(d => d.State == DealState.Lead);
        ladder.Deals.RemoveAll(d => d.State == DealState.Lead);
        for (var d = 0; d < 20; d++) ladder.Advance(24);
        var lb = ladder.Hosting.LadderBy;
        Check(lb[0] > 0 && lb[1] > 0 && lb[2] > 0, $"customers climb the ladder ({lb[0]}, {lb[1]}, {lb[2]})");
        Check(ladder.Hosting.Samples.Sum(x => x.Ladder.Sum()) == lb.Sum(), "the ladder is counted per day");
        Check(ladder.Deals.Any(d => d.Type == CustomerType.Hosting) || ladder.Notes.Any(n => n.key == "msg_host_colo"), "customers that outgrow dedicated become colocation leads");

        // policies: defaults from the sketch, and each one has its trade-off
        var fresh = new HostingCompany();
        Check(Enum.GetValues<HostPolicy>().Where(k => k < HostPolicy.GpuRack).All(k => fresh.Pol(k) == 1) && fresh.Pol(HostPolicy.GpuRack) == 0, "every policy starts at its default (1:4, chat, normal, scale up, backup on, rear-door GPU racks)");
        foreach (var k in Enum.GetValues<HostPolicy>())
        {
            var key = "hpol_" + k.ToString().ToLowerInvariant();
            Check(Loc.T(key) != key && Loc.T(key + "_help") != key + "_help" && HostingCatalog.PolicyOptions[k].All(o => Loc.T(o) != o), $"policy {k} has a name, help and option names");
        }
        var t = HostingGame(30);
        var vpsBefore = t.PerServer(HostProduct.Vps);
        t.SetHostPolicy(HostPolicy.Oversub, 2);
        Check(t.PerServer(HostProduct.Vps) == vpsBefore * 2, "1:8 puts twice the customers on a VPS node");
        t.SetHostPolicy(HostPolicy.Oversub, 9);
        Check(t.Hosting.Pol(HostPolicy.Oversub) == 2, "a policy stays within its options");
        var vpsNow = t.Hosting.Count(t.Hosting.Customers, HostProduct.Vps);
        t.SetHostPolicy(HostPolicy.Oversub, 0); t.Advance(24);
        Check(t.Hosting.Count(t.Hosting.Customers, HostProduct.Vps) >= vpsNow - 10, "squeezing the nodes sends nobody away");
        t.SetHostPolicy(HostPolicy.Oversub, 1);

        var answered = t.TicketsAnswered;
        t.SetHostPolicy(HostPolicy.Support, 2);
        Check(t.TicketsAnswered < answered && t.BaseAnswerHours < 1, "the phone answers fast but fewer tickets per engineer");
        var team = t.HostingEngineersWanted;
        t.SetHostPolicy(HostPolicy.Support, 0);
        Check(t.HostingEngineersWanted <= team && t.BaseAnswerHours > 2, "mail needs a smaller team and is slow");
        t.SetHostPolicy(HostPolicy.Support, 1);

        var cost = t.PolicyCostMonthly;
        t.SetHostPolicy(HostPolicy.Marketing, 2);
        Check(t.PolicyCostMonthly > cost, "a high marketing budget costs more");
        t.SetHostPolicy(HostPolicy.Marketing, 1);
        t.SetHostPolicy(HostPolicy.Stock, 2);
        Check(t.Hosting.MinStock >= HostingCatalog.StockFloor[2], $"an ample stock policy raises the target stock ({t.Hosting.MinStock})");
        t.SetHostPolicy(HostPolicy.Stock, 0);
        Check(t.Hosting.MinStock < HostingCatalog.StockFloor[2] || t.Hosting.MinStock <= 25 + t.Hosting.Waiting.Values.Sum() + 30, "a tight stock policy keeps less");
        t.SetHostPolicy(HostPolicy.Stock, 1);

        var peak = t.HostingGbpsAt(21);
        var bill = t.HostingMonthly;
        t.SetHostPolicy(HostPolicy.Peak, 0);
        Check(t.HostingGbpsAt(21) < peak && t.HostingMonthly <= bill, "throttling cuts the evening peak and the burst billing");
        t.SetHostPolicy(HostPolicy.Peak, 1);
        Check(t.HostingCostMonthly == t.Hosting.TotalServers * HostingCatalog.LicencePerServer + 2500 + t.PolicyCostMonthly, "policy costs count in the hosting costs");

        // a strict abuse policy blocks the odd innocent customer
        var strict = HostingGame(1);
        strict.Hosting.Customers[HostProduct.Web] = 20000;
        strict.SetHostPolicy(HostPolicy.Abuse, 2);
        for (var d = 0; d < 10; d++) strict.Advance(24);
        Check(strict.Hosting.ChurnBy.GetValueOrDefault(ChurnReason.Blocked) > 0, "a strict abuse policy blocks some customers by mistake");
        Check(strict.Hosting.ChurnBy.Values.Sum() == strict.Hosting.Churned, "blocked customers count as churn with a reason");

        // the director proposes a change when something is out of balance, and can be waved away
        var dir = HostingGame(10);
        dir.SetHostPolicy(HostPolicy.Oversub, 2);
        dir.Hosting.Servers[HostProduct.Vps] = 10;
        dir.Hosting.Customers[HostProduct.Vps] = 10 * dir.PerServer(HostProduct.Vps);
        var prop = dir.HostingProposal();
        Check(prop != null && prop.Key == "hp_oversub_down" && Loc.T(prop.Key, prop.Args) != prop.Key, "the director proposes to ease the nodes");
        dir.SnoozeProposal(prop);
        Check(dir.HostingProposal()?.Key != "hp_oversub_down", "a waved-away proposal stays away for a while");
        dir.Hosting.Snoozed.Clear();
        dir.AcceptProposal(dir.HostingProposal());
        Check(dir.Hosting.Pol(HostPolicy.Oversub) == 1, "accepting a proposal sets the policy");

        // rival hosters and price moves
        Check(h.Rivals.Count == HostingCatalog.RivalStart.Length && s.HostingShare > 0 && s.HostingShare < 1, $"rival hosters share the market ({s.HostingShare:P0})");
        var war = HostingGame(1);
        war.Hosting.NextRivalMove = war.Day;
        war.Advance(24);
        Check(war.Hosting.RivalWave != 0 && war.Hosting.RivalName != null && war.News.Any(n => n.Key.StartsWith("news_host_rival")), "a rival changes its prices and it makes the news");

        // save format 16: everything survives, old saves get policies and rivals
        var json = System.Text.Json.JsonSerializer.Serialize(t);
        var back = System.Text.Json.JsonSerializer.Deserialize<GameState>(json);
        Check(back.Hosting.Policies.Count == t.Hosting.Policies.Count && back.Hosting.LadderBy.SequenceEqual(t.Hosting.LadderBy) && back.Hosting.Rivals.Count == t.Hosting.Rivals.Count
              && back.Hosting.Samples[^1].Ladder.SequenceEqual(t.Hosting.Samples[^1].Ladder), "policies, ladder and rivals survive a save");
        Check(GameState.DecodeHostSamples("5,1/2/3/4/5,1/2/3/4/5,0/0/0/0/0,0/0/0/0/0/0,1/1/1/1/1,0,0,1,1,1,1,80,1,1,1,1,1,1;").Count == 1, "phase A statistics still load");
        var old = HostingGame(3);
        old.Hosting.Policies = null; old.Hosting.Rivals = new(); old.Hosting.LadderBy = null; old.Hosting.Snoozed = null;
        old.SaveFormat = 15; old.Notes.Clear();
        old.Migrate();
        Check(old.Hosting.Policies != null && old.Hosting.Rivals.Count > 0 && old.Hosting.LadderBy.Length == 3 && old.Notes.Any(n => n.key == "msg_hosting_phase_b") && old.SaveFormat == GameState.CurrentFormat,
            "old saves get policies, rivals and a note");
    }
}
