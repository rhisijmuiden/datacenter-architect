using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Hosting phase E: the GPU cloud tab. Figures (GPUs online, utilisation, GPU-hours, value), the occupancy chart
/// (reserved, on demand, what was asked), a heat map with the load and temperature of every GPU rack, the rack design and
/// the contracts AI start-ups offer. What is missing (CDUs, room, money) is said in one line each.
/// </summary>
public partial class HostingPanel
{
    static readonly Color GpuColor = new("b49cff");
    static readonly Color ReservedColor = new("ff5fa2");

    void GpuTab(GameState s)
    {
        var h = s.Hosting;
        _content.AddChild(Ui.Heading("hs_tab_gpu", 16, Brand.Cooling));
        _content.AddChild(Wrapped(Loc.T("gpu_help")));
        if (!s.ProductOpen(HostProduct.Gpu)) { _content.AddChild(Plain(Loc.T("gpu_locked"), 14, Brand.Warning)); return; }
        var t = s.GpuRackTier;

        // ---- figures ----
        var tiles = Tiles();
        var online = s.GpuOnline;
        Tile(tiles, Loc.T("gpu_gpus"), $"{N(online)} / {N(s.GpuTotal)}", online < s.GpuTotal ? Brand.Warning : GpuColor, Loc.T("gpu_servers_line", N(s.GpuServers), N(h.GpuStock), N(h.GpuOrders.Sum(o => o.Qty))));
        var use = s.GpuUtilisation();
        Tile(tiles, Loc.T("gpu_util"), use is double u ? N(u * 100, "0") + "%" : "-", use is double u2 && u2 > 0.92 ? Brand.Warning : Brand.Ok, Loc.T("hs_trend_30"));
        Tile(tiles, Loc.T("gpu_hours"), N(h.GpuHoursSold), Brand.Ink, Loc.T("gpu_hour_price", "€ " + N(s.GpuHourPriceNow, "0.00")));
        Tile(tiles, Loc.T("gpu_value"), Short(s.GpuMonthly), Brand.Ok, Loc.T("gpu_value_line", Short(h.GpuOnDemandMonthly), Short(s.GpuReservedMonthly)));
        Tile(tiles, Loc.T("gpu_racks"), N(s.GpuRacksNeeded), Brand.Amber, Loc.T("gpu_racks_line", N(t.Kw, "0"), N(s.GpuRacksNeeded * t.Kw, "0")));
        _content.AddChild(tiles);

        // ---- what the team needs from you ----
        foreach (var (key, args) in GpuAdvice(s))
        {
            var fun = Fun(key + "_fun");
            _content.AddChild(Wrapped("⚠ " + Loc.T(key, args) + (fun.Length > 0 ? " " + fun : ""), 13, Brand.Warning));
        }

        // ---- occupancy over time ----
        _content.AddChild(RangeBar(s));
        var days = Ranges[_range];
        var log = h.GpuLog.Where(x => days == 0 || x.Day > s.Day - days).ToList();
        if (log.Count >= 2)
        {
            List<(double, double)> P(Func<GpuSample, double> f) => log.Select(x => ((double)x.Day, f(x))).ToList();
            var series = new[]
            {
                new ChartSeries(Loc.T("gpu_s_reserved"), ReservedColor, P(x => x.Reserved), v => N(v), true),
                new ChartSeries(Loc.T("gpu_s_busy"), GpuColor, P(x => x.Reserved + x.Busy), v => N(v)),
                new ChartSeries(Loc.T("gpu_s_demand"), Brand.Amber, P(x => x.Reserved + x.Demand), v => N(v), false, true),
                new ChartSeries(Loc.T("gpu_s_online"), Brand.InkDim, P(x => x.Online), v => N(v), false, true),
            };
            _content.AddChild(ChartCard(Loc.T("gpu_chart"), use is double now ? N(now * 100, "0") + "%" : null, GpuColor, series, d => DayText(d)));
        }
        else _content.AddChild(Plain(Loc.T("gpu_chart_empty"), 13, Brand.InkDim));

        // ---- heat per rack ----
        var heat = s.GpuRackHeat();
        var hc = Card(Brand.Critical, out var hv);
        var head = Row();
        head.AddChild(Title(Loc.T("gpu_heat"), 14));
        if (heat.Count > 0) head.AddChild(Plain(Loc.T("gpu_heat_sum", N(heat.Sum(x => x.kw), "0"), N(heat.Where(x => x.on).Select(x => x.temp).DefaultIfEmpty(0).Max(), "0")), 13, Brand.InkDim));
        hv.AddChild(head);
        if (heat.Count == 0) hv.AddChild(Plain(Loc.T("gpu_heat_none"), 13, Brand.InkDim));
        else
        {
            hv.AddChild(new GpuHeatGrid(heat.Select(x => (s.HallCode(s.HallOf(x.rack)) is var code ? code : "", (float)x.kw, (float)x.temp, x.on, (float)t.Kw)).ToList()));
            hv.AddChild(Plain(Loc.T(t.Cdu ? "gpu_heat_key_liquid" : "gpu_heat_key_air", N(t.Liquid * 100, "0")), 12, Brand.InkDim));
        }
        _content.AddChild(hc);

        // ---- the rack design ----
        var dc = Card(Brand.Cooling, out var dv);
        var dh = Row();
        dh.AddChild(Title(Loc.T("hpol_gpurack"), 15));
        dh.AddChild(Choice(HostingCatalog.PolicyOptions[HostPolicy.GpuRack], h.Pol(HostPolicy.GpuRack), (st, i) => st.SetHostPolicy(HostPolicy.GpuRack, i)));
        dv.AddChild(dh);
        dv.AddChild(Wrapped(Loc.T("hpol_gpurack_help"), 12));
        var halls = s.Rooms.Where(GameState.IsHostingHall).ToList();
        foreach (var hall in halls)
        {
            var hi = s.Infra?.Halls.FirstOrDefault(x => x.Room == hall);
            if (hi == null) continue;
            var line = Loc.T("gpu_hall_line", s.HallCode(hall), N(hi.ItKw, "0"), N(hi.AirKw, "0"), N(hi.CrahKw, "0"), N(hi.CduNeedKw, "0"), N(hi.CduKw, "0"));
            dv.AddChild(Plain(line, 13, hi.CduNeedKw > hi.CduKw + 1e-6 || hi.AirKw > hi.CrahKw + 1e-6 ? Brand.Warning : Brand.Cooling));
        }
        _content.AddChild(dc);

        // ---- contracts of AI start-ups ----
        _content.AddChild(new HSeparator());
        var ch = Row();
        ch.AddChild(Title(Loc.T("gpu_deals"), 15));
        ch.AddChild(Choice(HostingCatalog.PolicyOptions[HostPolicy.GpuSales], h.Pol(HostPolicy.GpuSales), (st, i) => st.SetHostPolicy(HostPolicy.GpuSales, i)));
        _content.AddChild(ch);
        _content.AddChild(Wrapped(Loc.T("hpol_gpusales_help"), 12));
        if (h.GpuDeals.Count == 0) _content.AddChild(Plain(Loc.T("gpu_deals_none"), 14, Brand.InkDim));
        foreach (var d in h.GpuDeals.OrderBy(d => d.Signed).ThenBy(d => d.Id))
        {
            var card = Card(d.Signed ? (d.Late ? Brand.Critical : Brand.Ok) : Brand.Amber, out var v);
            v.AddChild(Wrapped(Loc.T("gpu_deal_offer", d.Name, N(d.Gpus), "€ " + N(d.PricePerHour, "0.00"), d.Months, d.DeliverDays), 15, Brand.Ink));
            var quote = Funny ? Loc.T($"gpu_quote_{Math.Clamp(d.Quote, 0, HostingCatalog.GpuQuotes - 1)}") : null;
            if (quote != null) v.AddChild(Wrapped("“" + quote + "”", 13, GpuColor));
            v.AddChild(Plain(Loc.T("gpu_deal_value", Short(d.Gpus * d.PricePerHour * 720)), 13, Brand.InkDim));
            var deal = d;
            if (!d.Signed)
            {
                var free = Math.Max(0, s.GpuOnline - s.GpuReserved);
                v.AddChild(Plain(Loc.T(free >= d.Gpus ? "gpu_deal_fits" : "gpu_deal_short", N(free), N(d.Gpus - free)), 13, free >= d.Gpus ? Brand.Ok : Brand.Warning));
                var acts = Row();
                acts.AddChild(Act(Loc.T("host_big_sign"), st => st.SignGpuDeal(deal), true, true));
                acts.AddChild(Act(Loc.T("host_big_decline"), st => { st.DeclineGpuDeal(deal); return null; }));
                acts.AddChild(Plain(Loc.T("host_big_expires", N(Math.Max(0, d.ExpiresDay - s.Day))), 12, Brand.InkDim));
                v.AddChild(acts);
            }
            else
            {
                var r = Row(10);
                r.AddChild(Plain(Loc.T("gpu_deal_delivered", N(d.Delivered), N(d.Gpus)), 13));
                r.AddChild(Bar(100.0 * d.Delivered / Math.Max(1, d.Gpus), d.Late ? Brand.Critical : Brand.Ok));
                if (d.Delivered < d.Gpus) r.AddChild(Plain(d.Late ? Loc.T("gpu_deal_late") : Loc.T("host_big_deadline", N(Math.Max(0, d.DeadlineDay - s.Day))), 12, d.Late ? Brand.Critical : Brand.Amber));
                else r.AddChild(Plain(Loc.T("gpu_deal_until", DayText(d.EndDay)), 12, Brand.InkDim));
                v.AddChild(r);
            }
            _content.AddChild(card);
        }
    }

    /// <summary>Warnings for the GPU cloud: no room for GPU racks, CDUs short, power or cooling short, sold out, no money.</summary>
    public static List<(string key, object[] args)> GpuAdvice(GameState s)
    {
        var list = new List<(string, object[])>();
        var h = s.Hosting;
        if (!h.Started || !s.ProductOpen(HostProduct.Gpu)) return list;
        var t = s.GpuRackTier;
        var halls = s.Rooms.Where(GameState.IsHostingHall).ToList();
        if (halls.Count == 0) { list.Add(("gpu_adv_no_hall", Array.Empty<object>())); return list; }
        var infra = s.Infra;
        foreach (var hall in halls)
        {
            var hi = infra?.Halls.FirstOrDefault(x => x.Room == hall);
            if (hi == null) continue;
            if (hi.CduNeedKw > hi.CduKw + 1e-6)
                list.Add(("gpu_adv_cdu", new object[] { s.HallCode(hall), Math.Ceiling((hi.CduNeedKw - hi.CduKw) / HostingCatalog.CduKw - 1e-9) }));
        }
        var gpuDown = s.GpuRacks.Count(o => infra?.Down.Contains(o.Id) == true && infra.Reason(o.Id) != DownReason.NoLiquid);
        if (gpuDown > 0) list.Add(("gpu_adv_down", new object[] { gpuDown }));
        var building = s.GpuRacks.Count(o => o.Status != ObjStatus.Live);
        if (building > 0) list.Add(("gpu_adv_building", new object[] { building }));
        if (s.GpuServersWanted > s.GpuServers + h.GpuStock + h.GpuOrders.Sum(o => o.Qty))
        {
            // the team would order more, but the halls have no room: say what is short
            var racks = (int)Math.Ceiling((s.GpuServersWanted - s.GpuServers) / (double)t.Servers);
            var limit = s.GpuLimit;
            list.Add((limit == null ? "gpu_adv_room" : "gpu_adv_limit_" + limit, new object[] { racks, t.Kw.ToString("0") }));
        }
        var sold = h.GpuLog.Where(x => x.Day > s.Day - 30).Count(x => x.Demand > x.Busy + 0.5);
        if (sold >= 5) list.Add(("gpu_adv_soldout", new object[] { sold }));
        return list;
    }
}

/// <summary>One tile per GPU rack: hall code, kW drawn and outlet temperature, coloured from cool to hot; grey when off.</summary>
public partial class GpuHeatGrid : Control
{
    readonly List<(string hall, float kw, float temp, bool on, float max)> _racks;
    const float W = 62, H = 44, Gap = 4;

    public GpuHeatGrid(List<(string hall, float kw, float temp, bool on, float max)> racks)
    {
        _racks = racks;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        CustomMinimumSize = new Vector2(0, H);
        Resized += Fit;
    }

    int Columns => Math.Max(1, (int)((Size.X + Gap) / (W + Gap)));

    void Fit()
    {
        var rows = Math.Max(1, (int)Math.Ceiling(_racks.Count / (double)Columns));
        var h = rows * (H + Gap);
        if (Math.Abs(CustomMinimumSize.Y - h) > 0.5f) CustomMinimumSize = new Vector2(0, h);
        QueueRedraw();
    }

    /// <summary>Cool cyan up to warm amber and red over 40 °C.</summary>
    public static Color Heat(float temp) => temp <= 0 ? new Color(1, 1, 1, 0.07f)
        : temp < 32 ? Brand.Cooling.Lerp(Brand.Ok, (temp - 24) / 8f)
        : temp < 40 ? Brand.Ok.Lerp(Brand.Amber, (temp - 32) / 8f)
        : Brand.Amber.Lerp(Brand.Critical, Math.Min(1, (temp - 40) / 6f));

    public override void _Draw()
    {
        var cols = Columns;
        for (var i = 0; i < _racks.Count; i++)
        {
            var r = _racks[i];
            var x = i % cols * (W + Gap); var y = i / cols * (H + Gap);
            var c = Heat(r.on ? r.temp : 0);
            DrawRect(new Rect2(x, y, W, H), r.on ? new Color(c, 0.85f) : c);
            var ink = r.on ? new Color("0a131d") : Brand.InkDim;
            DrawString(Ui.Body, new Vector2(x + 5, y + 14), r.hall, HorizontalAlignment.Left, W - 8, 11, ink);
            DrawString(Ui.BodySemi, new Vector2(x + 5, y + 29), r.on ? $"{r.kw:0} kW" : Loc.T("gpu_rack_off"), HorizontalAlignment.Left, W - 8, 13, ink);
            if (r.on) DrawString(Ui.Body, new Vector2(x + 5, y + 41), $"{r.temp:0} °C", HorizontalAlignment.Left, W - 8, 11, ink);
        }
    }
}
