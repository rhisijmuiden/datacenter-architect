using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>
/// Hosting phase B: the knobs the player turns instead of micromanaging. Each has a clear trade-off that shows up in the dashboards.
/// New ones go at the end (saves store them by name, but defaults and option counts are indexed).
/// </summary>
public enum HostPolicy { Oversub, Support, Abuse, Stock, Peak, Backup, Marketing, GpuRack, GpuSales }

/// <summary>A rival hosting company in the market (fictional), with its own price level.</summary>
public class HostRival
{
    public string Name { get; set; } = "";
    public double Customers { get; set; }
    public int Level { get; set; } = 1;
}

/// <summary>A proposal of the hosting director: a text, its arguments and the policy change that goes with it.</summary>
public record HostProposal(string Key, object[] Args, HostPolicy Policy, int Value);

public static partial class HostingCatalog
{
    /// <summary>Option keys per policy, in order; the value of a policy is the index.</summary>
    public static readonly Dictionary<HostPolicy, string[]> PolicyOptions = new()
    {
        [HostPolicy.Oversub] = new[] { "hpol_oversub_0", "hpol_oversub_1", "hpol_oversub_2" },
        [HostPolicy.Support] = new[] { "hpol_support_0", "hpol_support_1", "hpol_support_2" },
        [HostPolicy.Abuse] = new[] { "hpol_abuse_0", "hpol_abuse_1", "hpol_abuse_2" },
        [HostPolicy.Stock] = new[] { "hpol_stock_0", "hpol_stock_1", "hpol_stock_2" },
        [HostPolicy.Peak] = new[] { "hpol_peak_0", "hpol_peak_1" },
        [HostPolicy.Backup] = new[] { "hpol_backup_0", "hpol_backup_1" },
        [HostPolicy.Marketing] = new[] { "hpol_marketing_0", "hpol_marketing_1", "hpol_marketing_2" },
        // phase E: GPU rack design (rear door 40 kW, liquid 70 kW, rack-scale 100 kW) and how much sales may reserve
        [HostPolicy.GpuRack] = new[] { "hpol_gpurack_0", "hpol_gpurack_1", "hpol_gpurack_2" },
        [HostPolicy.GpuSales] = new[] { "hpol_gpusales_0", "hpol_gpusales_1", "hpol_gpusales_2" },
    };

    /// <summary>Defaults from the sketch: 1:4, mail + chat, normal, normal stock, scale up at a peak, backup on, normal marketing.</summary>
    public static int PolicyDefault(HostPolicy k) => k == HostPolicy.GpuRack ? 0 : 1;

    /// <summary>Customers per VPS node and how much more the neighbours notice each other: 1:2, 1:4, 1:8.</summary>
    public static readonly double[] OversubShare = { 0.5, 1, 2 };
    public static readonly double[] OversubSlow = { 0.6, 1, 1.8 };
    public static readonly double[] OversubChurn = { 0.9, 1, 1.25 };
    /// <summary>Support level (mail, mail + chat, 24/7 phone): tickets answered per engineer, first answer, satisfaction, team size.</summary>
    public static readonly double[] SupportAnswer = { 1.15, 1, 0.85 };
    public static readonly double[] SupportSatisfaction = { -6, 0, 7 };
    public static readonly double[] SupportTeam = { 0.8, 1, 1.5 };
    /// <summary>Abuse policy (mild, normal, strict): abuse tickets, satisfaction of the neighbours, customers blocked by mistake per day.</summary>
    public static readonly double[] AbuseTickets = { 1.7, 1, 0.6 };
    public static readonly double[] AbuseSatisfaction = { -4, 0, 0 };
    public const double StrictBlockPerDay = 0.00015;
    /// <summary>Stock policy (tight, normal, ample): days of installs kept in stock, the least stock, and what a server in stock costs per month.</summary>
    public static readonly int[] StockDays = { 5, 14, 30 };
    public static readonly int[] StockFloor = { 5, 10, 25 };
    public const long StockHoldingPerServer = 15;
    /// <summary>At a peak: throttle caps traffic at this share of the day average; scaling up bills a little burst traffic on these products.</summary>
    public const double ThrottleCap = 1.25, BurstBilling = 1.03;
    /// <summary>Backup on by default: more backup customers, storage per web/VPS customer, happier customers after an accident.</summary>
    public const double BackupSignups = 2.0, BackupStoragePerCustomer = 0.3, BackupSatisfaction = 2;
    /// <summary>Marketing budget: sign-ups and cost per month.</summary>
    public static readonly double[] MarketingSignups = { 0.75, 1, 1.35 };
    public static readonly long[] MarketingCost = { 1500, 6000, 20000 };

    public static readonly (string name, double customers, int level)[] RivalStart =
    {
        ("HostHamster", 4000, 0), ("Wolkje Hosting", 2400, 1), ("Brikserve Cloud", 1500, 2),
    };
    public const int RivalWaveDays = 21;
}

public partial class GameState
{
    public void SetHostPolicy(HostPolicy k, int value)
    {
        var n = HostingCatalog.PolicyOptions[k].Length;
        Hosting.Policies ??= new();
        Hosting.Policies[k] = Math.Clamp(value, 0, n - 1);
        if (k == HostPolicy.Stock) UpdateStockTarget();
        Touch(false);
    }

    /// <summary>Customers that fit on one server of a product, with the VPS oversubscription policy.</summary>
    public int PerServer(HostProduct p)
    {
        var d = HostingCatalog.Def(p);
        return p == HostProduct.Vps ? (int)Math.Round(d.PerServer * HostingCatalog.OversubShare[Hosting.Pol(HostPolicy.Oversub)]) : d.PerServer;
    }

    /// <summary>Products that run on servers shared by many customers (not dedicated, not domains).</summary>
    public static bool Shared(HostDef d) => !d.Dedicated && !d.NoServers;

    /// <summary>Burst billing when the policy is to scale up at a peak.</summary>
    public double BurstFactor(HostProduct p) =>
        Hosting.Pol(HostPolicy.Peak) == 1 && p is HostProduct.Vps or HostProduct.Web or HostProduct.Game ? HostingCatalog.BurstBilling : 1;

    /// <summary>The day profile of a product with the peak policy: throttling cuts the busiest hours.</summary>
    public double PeakProfile(HostProduct p, double hours)
    {
        var f = HostingTraffic.Profile(p, hours);
        return Hosting.Pol(HostPolicy.Peak) == 0 ? Math.Min(f, HostingCatalog.ThrottleCap) : f;
    }

    /// <summary>Tickets answered per day by the hosting engineers at the chosen support level.</summary>
    [JsonIgnore] public double TicketsAnswered => CountOf(StaffRole.HostingEngineer) * 12 * (Support247 ? 1.3 : 1) * HostingCatalog.SupportAnswer[Hosting.Pol(HostPolicy.Support)] * SupportFloorBoost;

    /// <summary>Hours to a first answer with an empty queue: mail is slow, chat quicker, the phone at once.</summary>
    [JsonIgnore]
    public double BaseAnswerHours => Hosting.Pol(HostPolicy.Support) switch
    {
        0 => Support247 ? 4 : 8,
        1 => Support247 ? 0.5 : 3,
        _ => 0.25,
    };

    /// <summary>Customers weighted by how many tickets their product sends (a web customer asks more than a storage customer).</summary>
    [JsonIgnore] public double TicketCustomers => HostingCatalog.Products.Sum(d => Hosting.Count(Hosting.Customers, d.Product) * d.TicketRate);

    /// <summary>Policy part of the satisfaction the customers drift towards.</summary>
    double PolicySatisfaction()
    {
        var h = Hosting;
        var v = HostingCatalog.SupportSatisfaction[h.Pol(HostPolicy.Support)] + HostingCatalog.AbuseSatisfaction[h.Pol(HostPolicy.Abuse)];
        if (h.Pol(HostPolicy.Backup) == 1) v += HostingCatalog.BackupSatisfaction;
        if (h.Pol(HostPolicy.Peak) == 0) v -= 2;
        if (VpsFill() > 0.9) v -= 5;
        return v;
    }

    /// <summary>How full the VPS nodes are (customers against what fits at the current oversubscription).</summary>
    public double VpsFill()
    {
        var n = Hosting.Count(Hosting.Servers, HostProduct.Vps);
        return n == 0 ? 0 : Hosting.Count(Hosting.Customers, HostProduct.Vps) / (double)(n * PerServer(HostProduct.Vps));
    }

    /// <summary>Monthly costs of the policies: marketing, servers waiting in stock and backup storage.</summary>
    [JsonIgnore]
    public long PolicyCostMonthly
    {
        get
        {
            var h = Hosting;
            if (!h.Started) return 0;
            double v = HostingCatalog.MarketingCost[h.Pol(HostPolicy.Marketing)] + h.Stock * HostingCatalog.StockHoldingPerServer;
            if (h.Pol(HostPolicy.Backup) == 1)
                v += (h.Count(h.Customers, HostProduct.Web) + h.Count(h.Customers, HostProduct.Vps)) * HostingCatalog.BackupStoragePerCustomer;
            return (long)Math.Round(v);
        }
    }

    /// <summary>The stock the team keeps: days of installs at the recent pace (plus who is waiting), never below the policy's floor.</summary>
    void UpdateStockTarget()
    {
        var h = Hosting;
        var k = h.Pol(HostPolicy.Stock);
        var st = HostSamplesSince(30);
        var rate = st.Count >= 2 ? Math.Max(0, st[^1].Servers - st[0].Servers) / (double)Math.Max(1, st[^1].Day - st[0].Day) : 0;
        var waiting = h.Waiting.Values.Sum();
        h.MinStock = Math.Clamp(Math.Max(HostingCatalog.StockFloor[k], (int)Math.Ceiling(rate * HostingCatalog.StockDays[k]) + waiting), 0, 500);
    }

    /// <summary>Share of the market the own hosting company has against the rival hosters.</summary>
    [JsonIgnore]
    public double HostingShare
    {
        get
        {
            var h = Hosting;
            var all = h.TotalCustomers + h.Rivals.Sum(r => r.Customers);
            return all <= 0 ? 0 : h.TotalCustomers / all;
        }
    }

    /// <summary>The rival hosters, added once (also for older saves).</summary>
    void EnsureHostRivals()
    {
        var h = Hosting;
        h.Rivals ??= new();
        if (h.Rivals.Count > 0) return;
        foreach (var (name, c, lvl) in HostingCatalog.RivalStart) h.Rivals.Add(new HostRival { Name = name, Customers = c, Level = lvl });
        if (h.NextRivalMove <= 0) h.NextRivalMove = Math.Floor(Day) + 90;
    }

    /// <summary>Rivals grow with the market and now and then change their prices: a dearer rival sends customers your way, a cheaper one takes some.</summary>
    void RivalsDay(int day, Random rng)
    {
        var h = Hosting;
        EnsureHostRivals();
        foreach (var r in h.Rivals) r.Customers *= 1 + 0.0008 - 0.0004 * (r.Level - 1);
        if (h.RivalWave != 0 && day >= h.RivalUntil) { h.RivalWave = 0; h.RivalName = null; }
        if (day < h.NextRivalMove) return;
        h.NextRivalMove = day + 90 + rng.Next(60);
        var rival = h.Rivals[rng.Next(h.Rivals.Count)];
        var up = rival.Level == 0 || (rival.Level < 2 && rng.NextDouble() < 0.5);
        rival.Level = Math.Clamp(rival.Level + (up ? 1 : -1), 0, 2);
        h.RivalWave = up ? 1 : -1; h.RivalUntil = day + HostingCatalog.RivalWaveDays; h.RivalName = rival.Name;
        Notes.Add((up ? "msg_host_rival_up" : "msg_host_rival_down", rival.Name));
        AddNews(up ? "news_host_rival_up" : "news_host_rival_down", rival.Name, 2);
    }

    /// <summary>Customers that grow into a bigger product today, per ladder step. The last step leaves for colocation in your datacenter.</summary>
    int[] LadderDay(int day, Random rng, int[] extra)
    {
        var h = Hosting;
        var moved = new int[HostingCatalog.Ladder.Length];
        var boost = h.Satisfaction / 75 * (h.Pol(HostPolicy.Support) == 2 ? 1.2 : 1);
        for (var i = 0; i < HostingCatalog.Ladder.Length; i++)
        {
            var (from, to, rate) = HostingCatalog.Ladder[i];
            if (to is HostProduct t && !ProductOpen(t)) continue;
            var cust = h.Count(h.Customers, from);
            var n = Math.Min(cust, (int)Math.Floor(cust * rate * boost + rng.NextDouble()));
            if (n <= 0) continue;
            h.Customers[from] = cust - n;
            moved[i] = n;
            h.LadderBy[i] += n;
            if (to is HostProduct target) extra[(int)target] += n;
            else
            {
                // a dedicated customer outgrows hosting and asks your sales team for racks of its own
                if (Deals.Count(d => d.State == DealState.Lead) < Org.MaxLeads) Deals.Add(MakeLead(day, rng, CustomerType.Hosting));
                Notes.Add(("msg_host_colo", n.ToString()));
            }
        }
        return moved;
    }

    /// <summary>
    /// What the hosting director proposes when something is out of balance, with the policy change. Null when all is in balance
    /// (or the proposal was waved away less than 30 days ago).
    /// </summary>
    public HostProposal HostingProposal()
    {
        var h = Hosting;
        if (!h.Started) return null;
        var list = new List<HostProposal>();
        var fill = VpsFill();
        var vpsNodes = h.Count(h.Servers, HostProduct.Vps);
        int P(HostPolicy k) => h.Pol(k);
        if (fill > 0.9 && P(HostPolicy.Oversub) == 2) list.Add(new("hp_oversub_down", new object[] { Math.Round(fill * 100) }, HostPolicy.Oversub, 1));
        if (h.ResponseHours > 12 && P(HostPolicy.Support) == 0) list.Add(new("hp_support_up", new object[] { Math.Round(h.ResponseHours) }, HostPolicy.Support, 1));
        if (h.Backlog > 30 && P(HostPolicy.Support) == 2) list.Add(new("hp_support_down", new object[] { Math.Round(h.Backlog) }, HostPolicy.Support, 1));
        var waiting = h.Waiting.Values.Sum();
        if (waiting > 5 && P(HostPolicy.Stock) == 0) list.Add(new("hp_stock_up", new object[] { waiting }, HostPolicy.Stock, 1));
        if (StockDaysLeft is double sd && sd > 90 && h.Stock > 30 && P(HostPolicy.Stock) == 2) list.Add(new("hp_stock_down", new object[] { h.Stock }, HostPolicy.Stock, 1));
        var st = HostSamplesSince(30);
        var tickets = st.Sum(x => x.TotalTickets);
        if (tickets > 0 && st.Sum(x => x.Tickets[(int)TicketKind.Abuse]) / tickets > 0.15 && P(HostPolicy.Abuse) == 0)
            list.Add(new("hp_abuse_up", Array.Empty<object>(), HostPolicy.Abuse, 1));
        var lost = st.Sum(x => x.TotalChurn);
        var blocked = st.Sum(x => x.Churn[(int)ChurnReason.Blocked]);
        if (lost > 10 && blocked > lost * 0.15 && P(HostPolicy.Abuse) == 2) list.Add(new("hp_abuse_down", new object[] { blocked }, HostPolicy.Abuse, 1));
        if (RacksFullInDays is double f && f < 30 && P(HostPolicy.Marketing) == 2) list.Add(new("hp_marketing_down", new object[] { Math.Ceiling(f) }, HostPolicy.Marketing, 1));
        if (ServerCapacity > 0 && h.TotalServers < ServerCapacity * 0.5 && P(HostPolicy.Marketing) == 0 && h.Samples.Count >= 30 && HostingResult > 0)
            list.Add(new("hp_marketing_up", Array.Empty<object>(), HostPolicy.Marketing, 1));
        if (vpsNodes >= 4 && fill < 0.5 && P(HostPolicy.Oversub) == 0) list.Add(new("hp_oversub_up", new object[] { Math.Round(fill * 100) }, HostPolicy.Oversub, 1));
        // phase E: the GPU cloud
        if (GpuServers > 0)
        {
            var cduHave = Rooms.Where(IsHostingHall).Sum(CduKwIn);
            var liquid = HostingCatalog.GpuTiers[1];
            var liquidNeed = (int)Math.Ceiling(GpuServers / (double)liquid.Servers) * liquid.Kw * liquid.Liquid;
            if (P(HostPolicy.GpuRack) == 0 && cduHave >= liquidNeed) list.Add(new("hp_gpu_liquid", new object[] { Math.Round(cduHave) }, HostPolicy.GpuRack, 1));
            var noLiquid = Infra.Why.Count(kv => kv.Value == DownReason.NoLiquid);
            if (P(HostPolicy.GpuRack) > 0 && noLiquid > 0 && cduHave <= 0) list.Add(new("hp_gpu_reardoor", new object[] { noLiquid }, HostPolicy.GpuRack, 0));
            var soldOut = h.GpuLog.Where(x => x.Day > Day - 30).Count(x => x.Demand > x.Busy + 0.5);
            if (soldOut >= 5 && P(HostPolicy.GpuSales) == 2) list.Add(new("hp_gpu_sales_down", new object[] { soldOut }, HostPolicy.GpuSales, 1));
        }
        return list.FirstOrDefault(p => !(h.Snoozed != null && h.Snoozed.TryGetValue(p.Key, out var until) && Day < until));
    }

    public void AcceptProposal(HostProposal p)
    {
        if (p == null) return;
        SetHostPolicy(p.Policy, p.Value);
        Notes.Add(("msg_host_policy_set", "@hpol_" + p.Policy.ToString().ToLowerInvariant()));
    }

    public void SnoozeProposal(HostProposal p)
    {
        if (p == null) return;
        Hosting.Snoozed ??= new();
        Hosting.Snoozed[p.Key] = Day + 30;
        Touch(false);
    }

    /// <summary>Hosting in an older savegame (format 16): policies at their defaults, rivals in the market, a note when the company runs.</summary>
    void MigrateHostingPhaseB()
    {
        Hosting ??= new();
        Hosting.Policies ??= new(); Hosting.Snoozed ??= new(); Hosting.Rivals ??= new();
        if (Hosting.LadderBy == null || Hosting.LadderBy.Length < HostingCatalog.Ladder.Length) Hosting.LadderBy = new int[HostingCatalog.Ladder.Length];
        if (Hosting.Started) { EnsureHostRivals(); Notes.Add(("msg_hosting_phase_b", null)); }
    }
}
