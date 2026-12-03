using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;

namespace DatacenterArchitect.Tests;

/// <summary>Hosting phase D: reviews on Hostkeurder, the status page with post-mortems, events settled by the policies, funny texts.</summary>
public static partial class TestRunner
{
    static void HostingLifeTests()
    {
        var s = HostingGame(120);
        var h = s.Hosting;
        Check(h.TotalCustomers >= 100, $"the demo hosting company has customers ({h.TotalCustomers})");
        Check(h.Reviews.Count > 0 && h.Reviews.All(r => r.Stars is >= 1 and <= 5), $"customers write reviews on Hostkeurder ({h.Reviews.Count})");
        Check(h.Reviews.Count <= HostingCatalog.MaxReviews && h.Incidents.Count <= HostingCatalog.MaxIncidents, "reviews and incidents are capped");
        Check(s.HostScore is >= 1 and <= 5, $"the Hostkeurder score is 1-5 stars ({s.HostScore})");
        Check(h.Reviews.Zip(h.Reviews.Skip(1)).All(p => p.First.Day >= p.Second.Day - 1), "reviews are newest first");

        // texts: every topic and incident kind has a plain and a funny line in both languages
        foreach (var r in h.Reviews)
        {
            var fun = HostingPanel.ReviewText(r, true); var plain = HostingPanel.ReviewText(r, false);
            Check(!fun.StartsWith("hrev_") && !plain.StartsWith("hrev_") && fun != plain, $"review topic {r.Topic} has a funny and a plain line");
        }
        foreach (var k in Enum.GetValues<IncidentKind>())
        {
            var (t1, x1) = HostingPanel.PostMortem(new HostIncident { Kind = k, Arg = "42" }, true);
            var (t2, x2) = HostingPanel.PostMortem(new HostIncident { Kind = k, Arg = "42" }, false);
            Check(!t1.StartsWith("hpm_") && !x1.StartsWith("hpm_") && !x2.StartsWith("hpm_") && x1 != x2 && t1 == t2, $"incident {k} has a post-mortem, funny and plain");
        }
        foreach (var kind in Enum.GetValues<TicketKind>())
            for (var v = 0; v < HostingCatalog.TicketVariants; v++)
                foreach (var p in new[] { HostProduct.Vps, HostProduct.Game })
                {
                    var t = HostingPanel.TicketText(new HostTicket { Kind = kind, Variant = v, Product = p }, true);
                    Check(!t.StartsWith("htk_"), $"ticket line {kind} {v} {p} exists");
                }
        Check(Loc.T("htk_question_3").Contains("pink"), "the pink server question is in the ticker");

        // events, each settled by a policy
        s.SetHostPolicy(HostPolicy.Peak, 1);
        var money = s.Money;
        var ev = s.TriggerHostEvent(HostEventKind.Viral);
        Check(ev.Kind == HostEventKind.Viral && ev.Outcome == 1 && s.Money > money, "a viral customer is billed when the peak policy scales up");
        Check(h.Reviews[0].Topic == "viral_ok" && h.Reviews[0].Stars == 5, "and leaves a shiny review");
        s.SetHostPolicy(HostPolicy.Peak, 0);
        Check(s.TriggerHostEvent(HostEventKind.Viral).Outcome == -1 && h.Reviews[0].Topic == "viral_bad" && h.Incidents[0].Kind == IncidentKind.Viral && h.Incidents[0].Impact == 1, "throttling a viral site gives a bad review and an incident");
        s.SetHostPolicy(HostPolicy.Abuse, 2);
        var vps = h.Count(h.Customers, HostProduct.Vps);
        Check(s.TriggerHostEvent(HostEventKind.Miner).Outcome == 1 && h.Count(h.Customers, HostProduct.Vps) == vps - 1, "a strict abuse policy removes the crypto miner within the hour");
        s.SetHostPolicy(HostPolicy.Abuse, 0);
        var backlog = h.Backlog;
        Check(s.TriggerHostEvent(HostEventKind.Miner).Outcome == -1 && h.Backlog > backlog && h.Incidents[0].Minutes >= 60 * 24, "a mild abuse policy lets the miner slow the neighbours for days");
        var dns = s.TriggerHostEvent(HostEventKind.DnsIntern);
        Check(dns.Kind == HostEventKind.DnsIntern && h.Incidents[0].Kind == IncidentKind.Dns && h.Incidents[0].Minutes == 14, "the intern and the DNS: a 14-minute incident on the status page");
        s.SetHostPolicy(HostPolicy.Backup, 1);
        Check(s.TriggerHostEvent(HostEventKind.Oops).Outcome == 1 && h.Reviews[0].Topic == "oops_hero", "with backups on a deleted website makes us the hero");
        s.SetHostPolicy(HostPolicy.Backup, 0);
        var backups = h.Count(h.Customers, HostProduct.Backup);
        Check(s.TriggerHostEvent(HostEventKind.Oops).Outcome == -1 && h.Count(h.Customers, HostProduct.Backup) > backups, "without backups it is a lesson, and backups sell");
        h.RivalWave = 0;
        var rd = s.TriggerHostEvent(HostEventKind.RivalDown);
        Check(rd.Kind == HostEventKind.RivalDown && h.RivalWave == 1 && h.Rivals.Any(r => r.Name == rd.Customer), "a rival that is down sends a wave of sign-ups");
        Check(Enum.GetValues<HostEventKind>().All(k => Loc.Has($"hev_{k.ToString().ToLowerInvariant()}_fun")), "every event has a funny line");

        // status page: one bar per day, red on an outage day
        var bars = HostingPanel.StatusDays(s, 90);
        Check(bars.Count == 90 && bars.Any(b => b >= 1), "the status page has 90 day bars and shows today's incidents");
        s.Incident(s.Day, IncidentKind.Outage, 30, 2);
        Check(HostingPanel.StatusDays(s, 3)[^1] == 2 && s.DaysWithoutIncident < 1, "an outage turns today's bar red");

        // Black Friday comes every year and is held with room to spare
        Check(GameState.IsBlackFriday(new DateTime(2027, 11, 26)) && !GameState.IsBlackFriday(new DateTime(2027, 11, 19)), "Black Friday is the last Friday of November");
        var bf = HostingGame(0);
        bf.Hosting.Customers[HostProduct.Web] = 400;
        var target = new DateTime(2027, 11, 26);
        while (GameState.Epoch.AddDays(bf.Day).Date < target.AddDays(-1)) bf.Advance(24 * 7);
        for (var d = 0; d < 4; d++) bf.Advance(24);
        Check(bf.Hosting.Incidents.Any(i => i.Kind == IncidentKind.BlackFriday), "Black Friday shows on the status page");

        // reviews steer sign-ups a little
        h.Reviews.Clear();
        for (var i = 0; i < 10; i++) h.Reviews.Add(new HostReview { Day = s.Day, Stars = 5 });
        var good = s.ReviewFactor;
        for (var i = 0; i < 10; i++) h.Reviews[i].Stars = 1;
        Check(good > 1 && s.ReviewFactor < 1, $"a good Hostkeurder score brings sign-ups, a bad one costs them ({good:0.00} / {s.ReviewFactor:0.00})");

        // old saves
        var old = HostingGame(2);
        old.Hosting.Reviews = null; old.Hosting.Incidents = null; old.SaveFormat = 16;
        old.Migrate();
        Check(old.Hosting.Reviews != null && old.Hosting.Incidents != null && old.SaveFormat == GameState.CurrentFormat, "older saves get empty reviews and a status page");
        Check(Achievements.ById.ContainsKey("hosting_1k") && Achievements.ById.ContainsKey("hosting_clean_year") && Achievements.ById.ContainsKey("hosting_black_friday"), "hosting achievements exist");
    }
}
