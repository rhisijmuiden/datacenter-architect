using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>The dashboards of the Hosting section: bandwidth, customers, capacity, support and the products the player steers.</summary>
public partial class HostingPanel
{
    // ---------------- bandwidth ----------------
    /// <summary>Today's traffic per product per hour (with the same wobble as the recorded day), for the 24-hour chart.</summary>
    public static List<(HostProduct p, List<(double, double)> pts)> TodayByProduct(GameState s)
    {
        var day = (int)Math.Floor(s.Day);
        var list = new List<(HostProduct, List<(double, double)>)>();
        foreach (var d in HostingCatalog.Products)
        {
            if (s.Hosting.Count(s.Hosting.Customers, d.Product) <= 0 && !(d.Product == HostProduct.Dedicated && s.Hosting.BigDeals.Any(b => b.Signed && b.Delivered > 0))) continue;
            var pts = new List<(double, double)>();
            for (var q = 0; q <= 96; q++)
            {
                var h = q / 4.0;
                pts.Add((h, s.ProductGbpsAt(d.Product, h) * HostingTraffic.Wobble(day, (int)h % 24) * s.Hosting.Uptime));
            }
            list.Add((d.Product, pts));
        }
        return list;
    }

    void BandwidthTab(GameState s)
    {
        var h = s.Hosting;
        var net = s.Net;
        _content.AddChild(Ui.Heading("hs_tab_bandwidth", 16, Brand.Fiber));
        _content.AddChild(Wrapped(Loc.T("hs_bw_help")));
        var last = h.Samples.LastOrDefault();
        var tiles = Tiles();
        Tile(tiles, Loc.T("hs_bw_now"), G(net.HostingGbps), Brand.Fiber, Loc.T("hs_bw_share", N(net.HostingPart * 100, "0")));
        Tile(tiles, Loc.T("hs_bw_peak"), last == null ? "-" : G(last.OutPeak), Brand.Fiber, last == null ? null : Loc.T("hs_bw_avg", G(last.OutAvg)));
        Tile(tiles, Loc.T("hs_bw_p95"), G(s.HostingP95), Brand.Amber, Loc.T("hs_bw_p95_sub"));
        Tile(tiles, Loc.T("hs_bw_in"), last == null ? "-" : G(last.InAvg), Brand.Cooling, Loc.T("hs_bw_in_sub"));
        Tile(tiles, Loc.T("hs_bw_cost"), Ui.Money(s.InternalBandwidth), Brand.Ink, Loc.T("hs_per_month"));
        _content.AddChild(tiles);

        // today by the hour, per product, with the 95th percentile line
        var today = TodayByProduct(s);
        var series = new List<ChartSeries>();
        if (today.Count > 0)
        {
            var total = today[0].pts.Select((p, i) => (p.Item1, today.Sum(t => t.pts[i].Item2))).ToList();
            series.Add(new ChartSeries(Loc.T("hs_total"), Brand.Fiber, total, G, true));
            foreach (var (p, pts) in today) series.Add(new ChartSeries(Loc.T(HostingCatalog.Def(p).Key), ProductColor(p), pts, G));
            var p95 = s.HostingP95;
            if (p95 > 0) series.Add(new ChartSeries(Loc.T("hs_bw_p95"), Brand.Ink, new List<(double, double)> { (0, p95), (24, p95) }, G, false, true));
        }
        _content.AddChild(ChartCard(Loc.T("hs_bw_today"), Loc.T("hs_bw_now_at", HourText(s.Hours % 24)), Brand.Fiber, series, HourText));

        // history: average, peak and 95th percentile per day
        _content.AddChild(RangeBar(s));
        var st = s.HostSamplesSince(Ranges[_range]);
        List<(double, double)> P(Func<HostSample, double> f) => st.Select(x => ((double)x.Day, f(x))).ToList();
        _content.AddChild(ChartCard(Loc.T("hs_bw_history"), last == null ? null : G(last.P95), Brand.Fiber, new[]
        {
            new ChartSeries(Loc.T("hs_bw_peak_short"), Brand.Fiber, P(x => x.OutPeak), G),
            new ChartSeries(Loc.T("hs_bw_avg_short"), new Color(Brand.Fiber, 0.55f), P(x => x.OutAvg), G, true),
            new ChartSeries(Loc.T("hs_bw_p95"), Brand.Amber, P(x => x.P95), G, false, true),
            new ChartSeries(Loc.T("hs_bw_in_short"), Brand.Cooling, P(x => x.InAvg), G),
        }, DayText));

        // per carrier and the internet exchange: the hosting share of what each link carries right now
        var card = Card(Brand.Fiber, out var v);
        v.AddChild(Plain(Loc.T("hs_bw_links"), 14, Brand.InkDim, Ui.BodySemi));
        v.AddChild(Wrapped(Loc.T("hs_bw_links_help")));
        var part = net.HostingPart;
        var any = false;
        foreach (var c in net.Carriers.Where(c => c.Up))
        {
            any = true;
            LinkRow(v, c.Def.Name + (c.Def.Ix ? " · IX" : ""), c.Gbps * part, c.Gbps, c.Contract.PortGbps, c.Def.Ix ? Brand.Cooling : Brand.Fiber);
        }
        foreach (var (rival, g) in net.PeerFlows)
        {
            any = true;
            LinkRow(v, Loc.T("hs_bw_peer", Catalog.Rivals[rival].Name), g * part, g, 10, Brand.Ok);
        }
        if (net.Overflow > 0.001) v.AddChild(Plain(Loc.T("hs_bw_overflow", G(net.Overflow * part)), 13, Brand.Critical));
        if (!any) v.AddChild(Plain(Loc.T("hs_bw_no_links"), 13, Brand.Warning));
        _content.AddChild(card);
    }

    static void LinkRow(VBoxContainer v, string name, double hosting, double all, double port, Color c)
    {
        var r = Row(10);
        var l = Plain(name, 14); l.CustomMinimumSize = new Vector2(230, 0); l.ClipText = true;
        r.AddChild(l);
        r.AddChild(Bar(port <= 0 ? 0 : Math.Min(100, all * 100 / port), c));
        r.AddChild(Plain(Loc.T("hs_bw_link_line", G(hosting), G(all), G(port)), 13, Brand.InkDim));
        v.AddChild(r);
    }

    // ---------------- customers ----------------
    void CustomersTab(GameState s)
    {
        var h = s.Hosting;
        _content.AddChild(Ui.Heading("hs_tab_customers", 16, Brand.Ok));
        var m = s.HostSamplesSince(30);
        var new30 = m.Sum(x => x.TotalSignups); var lost30 = m.Sum(x => x.TotalChurn);
        var avg = m.Count == 0 ? h.TotalCustomers : m.Average(x => (double)x.TotalCustomers);
        var tiles = Tiles();
        Tile(tiles, Loc.T("host_customers"), N(h.TotalCustomers), Brand.Ink);
        Tile(tiles, Loc.T("hs_new_30"), N(new30), Brand.Ok);
        Tile(tiles, Loc.T("hs_lost_30"), N(lost30), Brand.Critical);
        Tile(tiles, Loc.T("hs_churn_month"), avg > 0 ? N(lost30 * 100.0 / avg, "0.0") + "%" : "-", Brand.Ink);
        var waiting = HostingCatalog.Products.Sum(d => h.Count(h.Waiting, d.Product));
        Tile(tiles, Loc.T("hs_waiting"), N(waiting), waiting > 0 ? Brand.Warning : Brand.InkDim, Loc.T("hs_waiting_sub"));
        _content.AddChild(tiles);

        _content.AddChild(RangeBar(s));
        var st = s.HostSamplesSince(Ranges[_range]);
        var per = HostingCatalog.Products.Where(d => s.ProductOpen(d.Product) || st.Any(x => x.Customers[(int)d.Product] > 0))
            .Select(d => new ChartSeries(Loc.T(d.Key), ProductColor(d.Product), st.Select(x => ((double)x.Day, (double)x.Customers[(int)d.Product])).ToList(), v => N(v)));
        _content.AddChild(ChartCard(Loc.T("hs_cust_per_product"), N(h.TotalCustomers), Brand.Ok, per, DayText));
        // sign-ups and churn per week (rolling 7 days, so a quiet day doesn't look like a crash)
        List<(double, double)> Week(Func<HostSample, double> f)
        {
            var all = s.Hosting.Samples;
            return st.Select(x => ((double)x.Day, all.Where(y => y.Day > x.Day - 7 && y.Day <= x.Day).Sum(f))).ToList();
        }
        _content.AddChild(ChartCard(Loc.T("hs_in_out"), null, Brand.Ok, new[]
        {
            new ChartSeries(Loc.T("hs_signups_week"), Brand.Ok, Week(x => x.TotalSignups), v => N(v)),
            new ChartSeries(Loc.T("hs_churn_week"), Brand.Critical, Week(x => x.TotalChurn), v => N(v)),
        }, DayText));

        // why customers leave
        var card = Card(Brand.Critical, out var v);
        v.AddChild(Plain(Loc.T("hs_why_leave"), 15, Brand.Ink, Ui.BodySemi));
        var reasons = new int[HostSample.Reasons];
        foreach (var x in m) for (var i = 0; i < reasons.Length; i++) reasons[i] += x.Churn[i];
        var total = reasons.Sum();
        if (total == 0) v.AddChild(Plain(Loc.T("hs_nobody_left"), 13, Brand.InkDim));
        foreach (var i in Enumerable.Range(0, reasons.Length).OrderByDescending(i => reasons[i]))
        {
            if (reasons[i] == 0) continue;
            var key = "hchurn_" + ((ChurnReason)i).ToString().ToLowerInvariant();
            var r = Row(10);
            var l = Plain(Loc.T(key), 14); l.CustomMinimumSize = new Vector2(220, 0);
            r.AddChild(l);
            r.AddChild(Bar(reasons[i] * 100.0 / Math.Max(1, total), ChurnColor((ChurnReason)i)));
            r.AddChild(Plain($"{N(reasons[i])} · {N(reasons[i] * 100.0 / total, "0")}%", 13, Brand.InkDim));
            v.AddChild(r);
            var fun = Fun(key + "_fun");
            v.AddChild(Wrapped(Loc.T(key + "_help") + (fun.Length > 0 ? "  " + fun : ""), 12));
        }
        var since = h.ChurnBy.Values.Sum();
        if (since > 0) v.AddChild(Plain(Loc.T("hs_lost_total", N(since)), 12, Brand.InkDim));
        _content.AddChild(card);
        _content.AddChild(LadderCard(s, m));
        _content.AddChild(MarketCard(s));
    }

    /// <summary>The customer ladder: how many grew into a bigger product in the last 30 days and since the start.</summary>
    static PanelContainer LadderCard(GameState s, List<HostSample> month)
    {
        var h = s.Hosting;
        var card = Card(Brand.Cooling, out var v);
        v.AddChild(Plain(Loc.T("hs_ladder"), 15, Brand.Ink, Ui.BodySemi));
        v.AddChild(Wrapped(Loc.T("hs_ladder_help")));
        for (var i = 0; i < HostingCatalog.Ladder.Length; i++)
        {
            var (from, to, _) = HostingCatalog.Ladder[i];
            var n30 = month.Sum(x => x.Ladder[i]);
            var r = Row(10);
            var name = Loc.T(HostingCatalog.Def(from).Key) + " → " + (to is HostProduct t ? Loc.T(HostingCatalog.Def(t).Key) : Loc.T("hs_ladder_colo"));
            var l = Plain(name, 14, ProductColor(from)); l.CustomMinimumSize = new Vector2(300, 0);
            r.AddChild(l);
            var c = Plain(Loc.T("hs_ladder_line", N(n30), N(h.LadderBy[i])), 13, Brand.InkDim); c.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            r.AddChild(c);
            v.AddChild(r);
        }
        if (h.LadderBy[2] > 0) v.AddChild(Plain(Loc.T("hs_ladder_colo_help"), 12, Brand.Amber));
        return card;
    }

    /// <summary>Market share against the rival hosters, and what a rival's price move is doing right now.</summary>
    static PanelContainer MarketCard(GameState s)
    {
        var h = s.Hosting;
        var card = Card(Brand.Amber, out var v);
        v.AddChild(Plain(Loc.T("hs_market"), 15, Brand.Ink, Ui.BodySemi));
        var all = h.TotalCustomers + h.Rivals.Sum(r => r.Customers);
        var rows = h.Rivals.Select((r, i) => (name: r.Name, n: r.Customers, line: Loc.T("hs_rival_" + Math.Min(i, 2)) + " · " + Loc.T("host_price_" + r.Level), mine: false))
            .Append((name: h.Name, n: (double)h.TotalCustomers, line: Loc.T("hs_rival_you"), mine: true)).OrderByDescending(x => x.n);
        foreach (var x in rows)
        {
            var r = Row(10);
            var l = Plain(x.name, 14, x.mine ? Brand.Cooling : Brand.Ink, x.mine ? Ui.BodySemi : null); l.CustomMinimumSize = new Vector2(180, 0);
            r.AddChild(l);
            var share = all <= 0 ? 0 : x.n * 100 / all;
            r.AddChild(Bar(share, x.mine ? Brand.Cooling : new Color(Brand.InkDim, 0.7f)));
            r.AddChild(Plain($"{N(share, "0")}%", 13, Brand.Ink));
            v.AddChild(r);
            v.AddChild(Plain(x.line, 12, Brand.InkDim));
        }
        // hosting phase D: the rivals' own slogans, now and then a new one (funny texts only)
        if (Funny && h.Rivals.Count > 0)
        {
            var i = (int)(s.Day / 30) % Math.Min(3, h.Rivals.Count);
            v.AddChild(Plain(Loc.T($"hs_rival_{i}_quip"), 12, Brand.Amber));
        }
        if (h.RivalWave != 0 && s.Day < h.RivalUntil)
            v.AddChild(Plain(Loc.T(h.RivalWave > 0 ? "hs_rival_wave_up" : "hs_rival_wave_down", h.RivalName, N(Math.Ceiling(h.RivalUntil - s.Day))), 13, h.RivalWave > 0 ? Brand.Ok : Brand.Warning));
        return card;
    }

    static Color ChurnColor(ChurnReason r) => r switch
    {
        ChurnReason.Natural => new Color("93a9bc"),
        ChurnReason.Cheaper => Brand.Amber,
        ChurnReason.Slow => Brand.Fiber,
        ChurnReason.Outage => Brand.Critical,
        ChurnReason.Support => new Color("b49cff"),
        _ => Brand.Warning,
    };

    // ---------------- capacity ----------------
    /// <summary>
    /// One cell per server slot in the cloud racks: how busy that server is (0..1), or -1 for an empty slot. Shared products spread their
    /// customers over their servers with a small spread per server; dedicated and GPU servers are busy with one customer each.
    /// At most <paramref name="max"/> cells; beyond that a cell stands for several slots.
    /// </summary>
    public static List<(float load, HostProduct? p)> NodeCells(GameState s, int max = 480)
    {
        var h = s.Hosting;
        var cells = new List<(float, HostProduct?)>();
        var cap = Math.Max(s.ServerCapacity, h.TotalServers);
        var per = Math.Max(1, (int)Math.Ceiling(cap / (double)max));
        var id = 0;
        float Spread(int i) { var x = (uint)(i * 2654435761u); x ^= x >> 16; return (x % 1000) / 1000f - 0.5f; }
        void Add(HostProduct p, int n, double load)
        {
            for (var i = 0; i < n; i += per, id++)
                cells.Add(((float)Math.Clamp(load + Spread(id) * 0.3, 0.03, 1), p));
        }
        foreach (var d in HostingCatalog.Products)
        {
            var n = h.Count(h.Servers, d.Product);
            if (n == 0) continue;
            var load = d.Dedicated ? 0.7 : h.Count(h.Customers, d.Product) / (double)(n * s.PerServer(d.Product));
            Add(d.Product, n, load);
        }
        var big = h.BigDeals.Where(b => b.Signed).Sum(b => b.Delivered);
        if (big > 0) Add(HostProduct.Dedicated, big, 0.8);
        var empty = Math.Max(0, cap - h.TotalServers);
        for (var i = 0; i < empty; i += per) cells.Add((-1, null));
        return cells;
    }

    void CapacityTab(GameState s)
    {
        var h = s.Hosting;
        _content.AddChild(Ui.Heading("hs_tab_capacity", 16, Brand.Cooling));
        var tiles = Tiles();
        Tile(tiles, Loc.T("host_servers"), $"{N(h.TotalServers)} / {N(s.ServerCapacity)}", h.TotalServers >= s.ServerCapacity ? Brand.Warning : Brand.Cooling, Loc.T("host_racks_line", s.CloudRacks, s.CloudRacksBuilt, HostingCatalog.ServersPerRack));
        var full = s.RacksFullInDays;
        Tile(tiles, Loc.T("hs_racks_full"), Days(full), full is double f && f < 45 ? Brand.Warning : Brand.Ink, Loc.T("hs_trend_30"));
        var sd = s.StockDaysLeft;
        Tile(tiles, Loc.T("host_stock"), $"{h.Stock} / {s.StockCapacity}", h.Stock == 0 ? Brand.Warning : Brand.Ink, h.Stock == 0 ? Loc.T("hs_stock_empty") : sd is double x ? Loc.T("hs_stock_days", N(Math.Ceiling(x))) : null);
        Tile(tiles, Loc.T("hs_node_fill"), N(s.SharedFill() * 100, "0") + "%", s.SharedFill() > 0.85 ? Brand.Warning : Brand.Ok, Loc.T("hs_node_fill_sub"));
        _content.AddChild(tiles);

        var card = Card(Brand.Cooling, out var v);
        v.AddChild(Plain(Loc.T("hs_heatmap"), 14, Brand.InkDim, Ui.BodySemi));
        var cells = NodeCells(s);
        v.AddChild(new HeatGrid(cells.Select(c => c.load).ToList()));
        var key = Row(14);
        foreach (var (k, c) in new[] { ("hs_heat_empty", HeatGrid.Tone(-1)), ("hs_heat_low", HeatGrid.Tone(0.3f)), ("hs_heat_mid", HeatGrid.Tone(0.8f)), ("hs_heat_high", HeatGrid.Tone(1)) })
            key.AddChild(Plain("■ " + Loc.T(k), 12, k == "hs_heat_empty" ? Brand.InkDim : c));
        v.AddChild(key);
        var per = Math.Max(1, (int)Math.Ceiling(Math.Max(s.ServerCapacity, h.TotalServers) / 480.0));
        if (per > 1) v.AddChild(Plain(Loc.T("hs_heat_per", per), 12, Brand.InkDim));
        _content.AddChild(card);

        // per product: servers, how full they are, when they run full at this pace
        var pc = Card(Brand.Cooling, out var pv);
        pv.AddChild(Plain(Loc.T("hs_per_product"), 14, Brand.InkDim, Ui.BodySemi));
        foreach (var d in HostingCatalog.Products.Where(d => s.ProductOpen(d.Product) && !d.NoServers))
        {
            var p = d.Product;
            var servers = h.Count(h.Servers, p);
            var r = Row(10);
            var l = Plain(Loc.T(d.Key), 14, ProductColor(p)); l.CustomMinimumSize = new Vector2(190, 0);
            r.AddChild(l);
            var load = d.Dedicated ? (servers == 0 ? 0 : 1) : servers == 0 ? 0 : h.Count(h.Customers, p) / (double)(servers * s.PerServer(p));
            r.AddChild(Bar(load * 100, load > 0.9 ? Brand.Critical : load > 0.8 ? Brand.Warning : Brand.Ok));
            var line = d.Dedicated
                ? Loc.T("hs_ded_line", N(servers), N(h.Count(h.Waiting, p)))
                : Loc.T("hs_node_line", N(servers), N(load * 100, "0"), Days(s.NodesFullInDays(p)));
            r.AddChild(Plain(line, 13, Brand.InkDim));
            pv.AddChild(r);
        }
        pv.AddChild(Wrapped(Loc.T("hs_nodes_help")));
        _content.AddChild(pc);
        // hosting phase C: the own hosting hall, the rooms around it and the hosting locations
        _content.AddChild(HallCard(s));
        _content.AddChild(SitesCard(s));

        _content.AddChild(RangeBar(s));
        var st = s.HostSamplesSince(Ranges[_range]);
        _content.AddChild(ChartCard(Loc.T("hs_servers_chart"), $"{N(h.TotalServers)} / {N(s.ServerCapacity)}", Brand.Cooling, new[]
        {
            new ChartSeries(Loc.T("hs_servers_used"), Brand.Cooling, st.Select(x => ((double)x.Day, (double)x.Servers)).ToList(), v => N(v), true),
            new ChartSeries(Loc.T("hs_servers_room"), Brand.Ink, st.Select(x => ((double)x.Day, (double)x.Capacity)).ToList(), v => N(v), false, true),
            new ChartSeries(Loc.T("host_stock"), Brand.Amber, st.Select(x => ((double)x.Day, (double)x.Stock)).ToList(), v => N(v)),
        }, DayText));
        if (s.CloudRacksBuilt == 0) _content.AddChild(Wrapped(Loc.T("host_no_racks"), 14, Brand.Warning));
        _content.AddChild(Plain(Loc.T("host_warehouse_line", s.Workbenches, s.PalletRacks, s.CountOf(StaffRole.Logistics), s.PrepPerDay, s.CountOf(StaffRole.HostingEngineer)), 13, Brand.InkDim));
    }

    // ---------------- support ----------------
    static readonly Color[] TicketColors = { Brand.Cooling, Brand.Fiber, Brand.Critical, new("b49cff"), Brand.Amber };

    void SupportTab(GameState s)
    {
        var h = s.Hosting;
        _content.AddChild(Ui.Heading("hs_tab_support", 16, Brand.Cooling));
        var last = h.Samples.LastOrDefault();
        var tiles = Tiles();
        Tile(tiles, Loc.T("host_tickets"), last == null ? "-" : N(last.TotalTickets, "0"), Brand.Ink);
        Tile(tiles, Loc.T("hs_open"), N(h.Backlog, "0"), h.Backlog > 20 ? Brand.Warning : Brand.Ink);
        Tile(tiles, Loc.T("hs_first_answer"), h.ResponseHours >= 1 ? Loc.T("hs_hours", N(h.ResponseHours, "0.0")) : Loc.T("hs_minutes", N(h.ResponseHours * 60, "0")), h.ResponseHours > 12 ? Brand.Critical : h.ResponseHours > 4 ? Brand.Warning : Brand.Ok);
        Tile(tiles, Loc.T("host_satisfaction"), N(h.Satisfaction, "0"), Score(h.Satisfaction));
        Tile(tiles, Loc.T("hs_engineers"), N(s.CountOf(StaffRole.HostingEngineer)), Brand.Ink, Loc.T("hs_engineers_want", s.HostingEngineersWanted));
        _content.AddChild(tiles);
        _content.AddChild(Wrapped(Loc.T(s.Support247 ? "hs_support_247" : "hs_support_day")));

        // the ticker
        var tc = Card(Brand.Amber, out var tv);
        tv.AddChild(Plain(Loc.T("hs_ticker"), 14, Brand.InkDim, Ui.BodySemi));
        if (h.Recent.Count == 0) tv.AddChild(Plain(Loc.T("hs_no_tickets"), 13, Brand.InkDim));
        foreach (var t in h.Recent.Take(10))
        {
            var r = Row(10);
            var when = Plain(GameState.Epoch.AddDays(t.Day).ToString("d MMM HH:mm", Culture), 12, Brand.InkDim); when.CustomMinimumSize = new Vector2(100, 0);
            r.AddChild(when);
            var kind = Plain(Loc.T("htk_kind_" + t.Kind.ToString().ToLowerInvariant()), 12, TicketColors[(int)t.Kind], Ui.BodySemi); kind.CustomMinimumSize = new Vector2(90, 0);
            r.AddChild(kind);
            var text = Wrapped(TicketText(t, Funny), 13, Brand.Ink);
            r.AddChild(text);
            r.AddChild(Plain(t.Customer + " · " + Loc.T(HostingCatalog.Def(t.Product).Key), 12, Brand.InkDim));
            tv.AddChild(r);
        }
        _content.AddChild(tc);

        _content.AddChild(RangeBar(s));
        var st = s.HostSamplesSince(Ranges[_range]);
        var series = Enum.GetValues<TicketKind>().Select(k => new ChartSeries(Loc.T("htk_kind_" + k.ToString().ToLowerInvariant()), TicketColors[(int)k], st.Select(x => ((double)x.Day, (double)x.Tickets[(int)k])).ToList(), v => N(v, "0")));
        _content.AddChild(ChartCard(Loc.T("hs_tickets_chart"), null, Brand.Amber, series, DayText));
        _content.AddChild(ChartCard(Loc.T("hs_answer_chart"), null, Brand.Cooling, new[]
        {
            new ChartSeries(Loc.T("hs_open"), Brand.Amber, st.Select(x => ((double)x.Day, (double)x.Backlog)).ToList(), v => N(v, "0"), true),
            new ChartSeries(Loc.T("hs_first_answer_h"), Brand.Cooling, st.Select(x => ((double)x.Day, (double)x.ResponseH)).ToList(), v => N(v, "0.0")),
        }, DayText));
    }

    // ---------------- products (what the player steers) ----------------
    static readonly string[] PriceKeys = { "host_price_0", "host_price_1", "host_price_2" };

    HBoxContainer Choice(string[] keys, int current, Action<GameState, int> set)
    {
        var h = Row(4);
        var group = new ButtonGroup();
        for (var i = 0; i < keys.Length; i++)
        {
            var idx = i;
            var b = new Button { Text = Loc.T(keys[i]), ToggleMode = true, ButtonPressed = i == current, ButtonGroup = group, AutoTranslateMode = AutoTranslateModeEnum.Disabled, CustomMinimumSize = new Vector2(96, 32) };
            b.AddThemeFontSizeOverride("font_size", 13);
            b.Pressed += () => { set(_state(), idx); _sig = null; Refresh(true); };
            h.AddChild(b);
        }
        return h;
    }

    void ProductsTab(GameState s)
    {
        var h = s.Hosting;
        _content.AddChild(Ui.Heading("hs_tab_products", 16, Brand.Cooling));
        if (!h.Started) { NotStarted(s); return; }
        _content.AddChild(Wrapped(Loc.T("hs_products_help")));
        foreach (var def in HostingCatalog.Products)
        {
            var p = def.Product;
            var open = s.ProductOpen(p);
            var card = Card(open ? ProductColor(p) : Brand.Line, out var v);
            var head = Row();
            head.AddChild(Title(Loc.T(def.Key), 15));
            var line = !open ? Loc.T("host_needs_research", Loc.T("rs_" + def.Research))
                : def.NoServers ? Loc.T("host_product_line_noserver", N(h.Count(h.Customers, p)), Ui.Money(s.HostPrice(p)))
                : Loc.T("host_product_line", N(h.Count(h.Customers, p)), N(h.Count(h.Servers, p)), Ui.Money(s.HostPrice(p)));
            head.AddChild(Plain(line, 13, open ? Brand.Ink : Brand.Warning));
            v.AddChild(head);
            v.AddChild(Wrapped(Loc.T(def.Key + "_desc"), 12));
            var tiers = TierLine(s, p);
            if (tiers != null) v.AddChild(Plain(tiers, 13, ProductColor(p)));
            if (open)
            {
                v.AddChild(Choice(PriceKeys, h.Level(p), (st, i) => st.SetHostPrice(p, i)));
                if (def.Dedicated && h.Count(h.Waiting, p) > 0) v.AddChild(Plain(Loc.T("host_waiting", h.Count(h.Waiting, p)), 12, Brand.Warning));
            }
            _content.AddChild(card);
        }

        _content.AddChild(new HSeparator());
        _content.AddChild(Ui.Heading("host_stock_title", 15, Brand.Ink));
        _content.AddChild(Wrapped(Loc.T("host_stock_help")));
        var sr = Row();
        sr.AddChild(Plain(Loc.T("host_stock_target", h.MinStock, Loc.T(HostingCatalog.PolicyOptions[HostPolicy.Stock][h.Pol(HostPolicy.Stock)])), 14));
        sr.AddChild(Act(Loc.T("host_order", 20, Ui.Money(20 * HostingCatalog.Def(HostProduct.Dedicated).ServerCost)), st => st.OrderServers(20)));
        _content.AddChild(sr);
        foreach (var o in h.Orders) _content.AddChild(Plain(Loc.T("host_order_line", o.Qty, o.Brand, N(Math.Max(0, o.ArriveDay - s.Day))), 13, Brand.InkDim));
        if (h.Unpacked > 0) _content.AddChild(Plain(Loc.T("host_unpacked", h.Unpacked), 13, Brand.Amber));

        _content.AddChild(new HSeparator());
        _content.AddChild(Ui.Heading("host_campaigns", 15, Brand.Ink));
        var cr = new HFlowContainer(); cr.AddThemeConstantOverride("h_separation", 8);
        for (var i = 0; i < HostingCatalog.Campaigns.Length; i++)
        {
            var idx = i; var c = HostingCatalog.Campaigns[i];
            cr.AddChild(Act(Loc.T(c.key, Ui.Money(c.cost), c.days), st => st.StartCampaign(idx), s.CanCampaign(i) == null));
        }
        _content.AddChild(cr);
        if (h.Campaign != null && s.Day < h.CampaignUntil) _content.AddChild(Plain(Loc.T("host_campaign_on", Loc.T(h.Campaign + "_name"), N(Math.Ceiling(h.CampaignUntil - s.Day))), 13, Brand.Ok));

        _content.AddChild(new HSeparator());
        _content.AddChild(Ui.Heading("host_big", 15, Brand.Ink));
        if (h.BigDeals.Count == 0) _content.AddChild(Plain(Loc.T("host_big_none"), 14, Brand.InkDim));
        foreach (var b in h.BigDeals)
        {
            var card = Card(b.Signed ? Brand.Ok : Brand.Amber, out var v);
            v.AddChild(Wrapped(Loc.T("host_big_quote", Main.ArgText(b.Name), N(b.Servers), Ui.Money(b.Monthly), b.Months), 15, Brand.Ink));
            var deal = b;
            if (!b.Signed)
            {
                var acts = Row();
                acts.AddChild(Act(Loc.T("host_big_sign"), st => st.SignHostDeal(deal), true, true));
                acts.AddChild(Act(Loc.T("host_big_decline"), st => { st.DeclineHostDeal(deal); return null; }));
                acts.AddChild(Plain(Loc.T("host_big_expires", N(Math.Max(0, b.ExpiresDay - s.Day))), 12, Brand.InkDim));
                v.AddChild(acts);
            }
            else
            {
                var r = Row(10);
                r.AddChild(Plain(Loc.T("host_big_delivered", b.Delivered, b.Servers), 13));
                r.AddChild(Bar(100.0 * b.Delivered / Math.Max(1, b.Servers), Brand.Ok));
                if (b.Delivered < b.Servers) r.AddChild(Plain(Loc.T("host_big_deadline", N(Math.Max(0, b.DeadlineDay - s.Day))), 12, Brand.Amber));
                v.AddChild(r);
            }
            _content.AddChild(card);
        }
    }
}

/// <summary>Stacked bars (revenue per product per month): one bar per label, a segment per series, the total above the last bar.</summary>
public partial class StackBars : Control
{
    readonly List<(string label, double[] values)> _bars;
    readonly string[] _names;
    readonly Color[] _colors;
    readonly Func<double, string> _fmt;
    int _hover = -1;

    public StackBars(List<(string label, double[] values)> bars, string[] names, Color[] colors, Func<double, string> fmt)
    {
        _bars = bars; _names = names; _colors = colors; _fmt = fmt;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Pass;
    }

    const float PadL = 8, PadR = 8, PadT = 22, PadB = 20;

    int BarAt(float x)
    {
        if (_bars.Count == 0) return -1;
        var bw = (Size.X - PadL - PadR) / _bars.Count;
        var i = (int)((x - PadL) / bw);
        return i >= 0 && i < _bars.Count ? i : -1;
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseMotion m) { var i = BarAt(m.Position.X); if (i != _hover) { _hover = i; QueueRedraw(); } }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationMouseExit) { _hover = -1; QueueRedraw(); }
    }

    public override void _Draw()
    {
        var font = Ui.Body;
        var plot = new Rect2(PadL, PadT, Math.Max(10, Size.X - PadL - PadR), Math.Max(10, Size.Y - PadT - PadB));
        for (var i = 0; i <= 3; i++)
        {
            var y = plot.Position.Y + plot.Size.Y * i / 3f;
            DrawLine(new Vector2(plot.Position.X, y), new Vector2(plot.End.X, y), new Color(Brand.Line, i == 3 ? 0.5f : 0.22f), 1);
        }
        if (_bars.Count == 0)
        {
            DrawString(font, new Vector2(plot.Position.X, plot.Position.Y + plot.Size.Y / 2), Loc.T("pg_no_data"), HorizontalAlignment.Center, plot.Size.X, 14, Brand.InkDim);
            return;
        }
        var max = Math.Max(1e-9, _bars.Max(b => b.values.Sum()));
        var bw = plot.Size.X / _bars.Count;
        for (var i = 0; i < _bars.Count; i++)
        {
            var (label, values) = _bars[i];
            var x = plot.Position.X + i * bw + Math.Min(6, bw * 0.15f);
            var w = bw - 2 * Math.Min(6, bw * 0.15f);
            var y = plot.End.Y;
            for (var k = 0; k < values.Length; k++)
            {
                var hgt = (float)(values[k] / max * plot.Size.Y);
                if (hgt <= 0) continue;
                DrawRect(new Rect2(x, y - hgt, w, hgt), new Color(_colors[k], i == _hover || _hover < 0 ? 1 : 0.6f));
                y -= hgt;
            }
            DrawString(font, new Vector2(plot.Position.X + i * bw, Size.Y - 4), label, HorizontalAlignment.Center, bw, 12, Brand.InkDim);
            if (i == _bars.Count - 1) DrawString(font, new Vector2(plot.Position.X + i * bw - 30, y - 6), _fmt(values.Sum()), HorizontalAlignment.Center, bw + 60, 13, Brand.Ink);
        }
        if (_hover < 0) return;
        var hb = _bars[_hover];
        var lines = new List<(string, Color)> { (hb.label + ": " + _fmt(hb.values.Sum()), Brand.Ink) };
        for (var k = 0; k < hb.values.Length; k++) if (hb.values[k] > 0) lines.Add((_names[k] + ": " + _fmt(hb.values[k]), _colors[k]));
        var boxW = lines.Max(l => font.GetStringSize(l.Item1, HorizontalAlignment.Left, -1, 13).X) + 16;
        var bx = Math.Min(plot.Position.X + (_hover + 1) * bw + 4, Size.X - boxW - 2);
        var box = new Rect2(bx, plot.Position.Y, boxW, lines.Count * 17 + 8);
        DrawStyleBox(Ui.Box(Brand.PanelSolid, 6, Brand.Line, 1, 4), box);
        for (var i = 0; i < lines.Count; i++)
            DrawString(font, new Vector2(bx + 8, box.Position.Y + 18 + i * 17), lines[i].Item1, HorizontalAlignment.Left, -1, 13, lines[i].Item2);
    }
}

/// <summary>A heatmap of server slots: one small square per server, green when quiet, amber when busy, red when full; dim when empty.</summary>
public partial class HeatGrid : Control
{
    readonly List<float> _cells;
    const float Cell = 11, Gap = 2;

    public HeatGrid(List<float> cells)
    {
        _cells = cells;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        CustomMinimumSize = new Vector2(0, Cell);
        Resized += Fit;
    }

    int Columns => Math.Max(1, (int)((Size.X + Gap) / (Cell + Gap)));

    void Fit()
    {
        var rows = Math.Max(1, (int)Math.Ceiling(_cells.Count / (double)Columns));
        var h = rows * (Cell + Gap);
        if (Math.Abs(CustomMinimumSize.Y - h) > 0.5f) CustomMinimumSize = new Vector2(0, h);
        QueueRedraw();
    }

    public static Color Tone(float load)
    {
        if (load < 0) return new Color(1, 1, 1, 0.07f);
        if (load < 0.75f) return Brand.Ok.Lerp(Brand.Amber, load / 0.75f * 0.6f);
        if (load < 0.92f) return Brand.Amber;
        return Brand.Critical;
    }

    public override void _Draw()
    {
        var cols = Columns;
        if (_cells.Count == 0)
        {
            DrawString(Ui.Body, new Vector2(0, Cell), Loc.T("hs_heat_none"), HorizontalAlignment.Left, -1, 13, Brand.InkDim);
            return;
        }
        for (var i = 0; i < _cells.Count; i++)
        {
            var x = i % cols * (Cell + Gap); var y = i / cols * (Cell + Gap);
            DrawRect(new Rect2(x, y, Cell, Cell), Tone(_cells[i]));
        }
    }
}
