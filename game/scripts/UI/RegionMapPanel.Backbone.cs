using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Multi-site phase M3: the backbone card of the region map. Your links with their route, latency, capacity and what they
/// allow you to sell; a planner that compares a rented wavelength, dark fiber and an own trench between two campuses; and
/// the geo contracts that run over the backbone. The network team does the rest (no micromanagement).
/// </summary>
public partial class RegionMapPanel
{
    bool _backbone;
    int _from = 1, _to;

    /// <summary>Show the backbone card (the bar button, a click on a link, a screenshot flag).</summary>
    public void ShowBackbone(BackboneLink pick = null)
    {
        _backbone = true;
        _map.Link = pick;
        if (pick != null) { _from = pick.A; _to = pick.B; }
        Changed(keepMode: true);
    }

    /// <summary>Screenshots: the planner with a pair picked and an own route previewed.</summary>
    public void PlanDemo(int from, int to)
    {
        _backbone = true; _from = from; _to = to;
        var c = _map.Company?.Invoke();
        if (c != null) _map.Planned = (c.ById(from), c.ById(to), LinkKind.OwnRoute);
        Changed(keepMode: true);
    }

    string BackboneSig(Company c) => string.Join(",", c.Hq.Links.Select(l => $"{l.Id}:{l.State}:{(int)(l.Progress * 100)}:{l.Gbps}:{l.Channels}:{(int)l.UsedGbps}")) + $"|{_from}>{_to}|{_map.Link?.Id}|{c.Hq.Done("net_dwdm")}{c.Hq.Done("net_darkfiber")}{c.Hq.Has(Exec.Network)}";

    void BackboneCard(Company c)
    {
        var hq = c.Hq;
        _side.AddChild(Ui.Heading("bb_title", 15, Brand.Fiber));
        _side.AddChild(Wrapped(Loc.T("bb_help")));
        if (c.Campuses.Count < 2)
        {
            _side.AddChild(Plain(Loc.T("bb_one_campus"), 13, Brand.Warning));
            return;
        }
        if (!hq.Has(Exec.Network)) _side.AddChild(Plain(Loc.T("msg_link_needs_network"), 13, Brand.Warning));
        if (_err != null) { _side.AddChild(Plain(Loc.T(_err), 13, Brand.Critical)); _err = null; }

        // totals
        var sum = Card(Brand.Fiber, out var sv);
        sv.AddChild(Fact("bb_links", hq.Links.Count(l => l.Live) + " / " + hq.Links.Count, Brand.Ink));
        sv.AddChild(Fact("bb_cost", Ui.Money((long)hq.BackboneCostPerMonth) + Loc.T("bb_per_month"), Brand.Warning));
        if (hq.BackboneIncomePerMonth > 0) sv.AddChild(Fact("bb_income", Ui.Money((long)hq.BackboneIncomePerMonth) + Loc.T("bb_per_month"), Brand.Ok));
        var geo = hq.GeoContracts.ToList();
        sv.AddChild(Fact("bb_geo_count", geo.Count + " · " + Ui.Money(geo.Sum(g => g.deal.Monthly)) + Loc.T("bb_per_month"), geo.Count > 0 ? Brand.Ok : Brand.InkDim));
        _side.AddChild(sum);

        // the links
        foreach (var l in hq.Links.OrderBy(l => l.A).ThenBy(l => l.B).ThenBy(l => l.Kind)) LinkCard(c, l);

        // the planner
        Planner(c);

        // geo contracts
        if (geo.Count > 0)
        {
            _side.AddChild(Ui.Heading("bb_geo_title", 12, Brand.InkDim));
            foreach (var (site, d) in geo.OrderByDescending(g => g.deal.Monthly))
            {
                var other = c.ById(d.GeoCampus);
                var route = other == null ? null : site.GeoRoute(other.CampusId);
                var where = d.Geo == GeoKind.Edge ? Loc.T("bb_geo_edges", site.EdgeLocations) : $"{hq.CampusCode(site)} ↔ {hq.CampusCode(other)}" + (route != null ? $" · {N(route.Rtt, "0.0")} ms" : "");
                var line = Plain($"{CompanyPanel.DealName(d)} · {Loc.T(Backbone.Key(d.Geo))} · {where}", 12, d.Satisfaction >= 60 ? Brand.Ink : Brand.Warning);
                _side.AddChild(line);
            }
        }
    }

    void LinkCard(Company c, BackboneLink l)
    {
        var hq = c.Hq;
        var sel = ReferenceEquals(_map.Link, l);
        var card = Card(l.Live ? Brand.Fiber : Brand.Amber, out var v);
        if (sel) ((StyleBoxFlat)card.GetThemeStylebox("panel")).BgColor = new Color(Brand.Fiber, 0.1f);
        var head = Row();
        head.AddChild(Title(hq.LinkName(l), 15));
        var ll = l;
        if (!sel) head.AddChild(Small("bb_show", () => { _map.Link = ll; Changed(keepMode: true); }));
        v.AddChild(head);
        v.AddChild(Plain(Loc.T("bb_kind_" + l.Kind.ToString().ToLowerInvariant()) + " · " + string.Join(" › ", l.Via.Select(x => Loc.T(Cities.Get(x).Key))), 12, Brand.InkDim));
        switch (l.State)
        {
            case LinkState.Ordered:
                v.AddChild(Plain(Loc.T("bb_ordered", N(Math.Max(0, Math.Ceiling(l.ReadyDay - hq.Day)))), 13, Brand.Amber));
                break;
            case LinkState.Digging:
                v.AddChild(Plain(Loc.T("bb_digging", N(l.DugKm), N(l.Km), N(Math.Ceiling((l.Km - l.DugKm) / Backbone.DigKmPerDay))), 13, Brand.Amber));
                v.AddChild(Bar(l.Progress, Brand.Amber));
                break;
        }
        v.AddChild(Fact("bb_route", Loc.T("bb_km_nodes", N(l.Km), l.Nodes), Brand.Ink));
        v.AddChild(Fact("bb_rtt", N(l.RttMs, "0.0") + " ms", l.RttMs < Backbone.AaMs ? Brand.Ok : l.RttMs < Backbone.ApMs ? Brand.Ink : Brand.Warning));
        if (l.Live)
        {
            v.AddChild(Fact("bb_capacity", Loc.T("bb_used", N(l.UsedGbps, "0.#"), N(l.Capacity)), l.UsedGbps > l.Capacity ? Brand.Critical : Brand.Ink));
            v.AddChild(Bar(l.Capacity <= 0 ? 0 : l.UsedGbps / l.Capacity, l.UsedGbps > l.Capacity ? Brand.Critical : Brand.Fiber));
        }
        v.AddChild(Fact("bb_monthly", Ui.Money((long)hq.LinkMonthlyCost(l)) + (hq.LinkMonthlyIncome(l) > 0 ? "  (+" + Ui.Money((long)hq.LinkMonthlyIncome(l)) + ")" : ""), Brand.InkDim));
        v.AddChild(Products(l.RttMs));
        var acts = Row();
        var up = hq.CanUpgradeLink(l);
        if (up != "msg_link_max")
        {
            var b = Small("", () => Act(hq.UpgradeLink(ll)));
            b.Text = l.Kind == LinkKind.Wave ? Loc.T("bb_upgrade_100", Ui.Money(hq.UpgradeCost(l))) : Loc.T("bb_add_channel", Ui.Money(hq.UpgradeCost(l)));
            b.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            b.Disabled = up != null;
            if (up != null) b.TooltipText = Loc.T(up);
            acts.AddChild(b);
        }
        if (l.Kind != LinkKind.OwnRoute || !l.Live)
        {
            var end = Small(l.Kind == LinkKind.OwnRoute ? "bb_stop_dig" : "bb_end", () => Act(hq.EndLink(ll)));
            end.TooltipText = Loc.T("bb_end_tip");
            acts.AddChild(end);
        }
        v.AddChild(acts);
        _side.AddChild(card);
    }

    /// <summary>Which geo products a round trip allows: ✓ geo-backup, DR under 10 ms, active-active under 3 ms.</summary>
    static Label Products(double rtt)
    {
        string Mark(bool ok, string key) => (ok ? "✓ " : "✕ ") + Loc.T(key);
        return Plain(string.Join("   ", Mark(true, "geo_backup"), Mark(rtt < Backbone.ApMs, "geo_activepassive"), Mark(rtt < Backbone.AaMs, "geo_activeactive")), 12, rtt < Backbone.AaMs ? Brand.Ok : Brand.Cooling);
    }

    void Planner(Company c)
    {
        var hq = c.Hq;
        _side.AddChild(Ui.Heading("bb_new", 12, Brand.InkDim));
        if (c.ById(_from) == null) _from = 1;
        if (c.ById(_to) == null || _to == _from) _to = c.Campuses.First(x => x.CampusId != _from).CampusId;
        _side.AddChild(Picker("bb_from", c, _from, id => { _from = id; if (_to == id) _to = 0; }));
        _side.AddChild(Picker("bb_to", c, _to, id => _to = id, _from));
        var a = c.ById(_from); var b = c.ById(_to);
        if (a == null || b == null) return;
        _side.AddChild(Plain(Loc.T("bb_straight", N(Backbone.Direct(a, b))), 12, Brand.InkDim));
        foreach (var kind in Enum.GetValues<LinkKind>())
        {
            var q = Backbone.Quote(a, b, kind);
            var card = Card(Brand.Line, out var v);
            var head = Row();
            head.AddChild(Title(Loc.T("bb_kind_" + kind.ToString().ToLowerInvariant()), 14));
            var k = kind;
            var preview = Small("bb_preview", () => { _map.Planned = (a, b, k); _map.QueueRedraw(); });
            head.AddChild(preview);
            v.AddChild(head);
            v.AddChild(Wrapped(Loc.T("bb_kind_" + kind.ToString().ToLowerInvariant() + "_help")));
            v.AddChild(Fact("bb_route", Loc.T("bb_km_nodes", N(q.Km), q.Nodes), Brand.Ink));
            v.AddChild(Fact("bb_rtt", N(q.Rtt, "0.0") + " ms", q.Rtt < Backbone.AaMs ? Brand.Ok : q.Rtt < Backbone.ApMs ? Brand.Ink : Brand.Warning));
            v.AddChild(Fact("bb_setup", Ui.Money(q.Setup), Brand.Ink));
            v.AddChild(Fact("bb_monthly", Ui.Money((long)q.MonthlyCost) + (q.MonthlyIncome > 0 ? "  (+" + Ui.Money((long)q.MonthlyIncome) + ")" : ""), Brand.InkDim));
            v.AddChild(Fact("bb_time", kind == LinkKind.OwnRoute ? Loc.T("bb_days_dig", q.Days) : Loc.T("bb_days", q.Days), Brand.InkDim));
            v.AddChild(Fact("bb_capacity", kind == LinkKind.Wave ? "10 / 100 Gbit/s" : Loc.T("bb_channels", N(q.Gbps)), Brand.InkDim));
            v.AddChild(Products(q.Rtt));
            var why = hq.CanOrderLink(a, b, kind);
            var acts = Row();
            foreach (var gbps in kind == LinkKind.Wave ? new[] { 10, 100 } : new[] { 0 })
            {
                var g = gbps;
                var order = Ui.Primary("", () => { _map.Planned = null; Act(hq.OrderLink(a, b, k, g, out var w) == null ? w : null); });
                order.Text = kind == LinkKind.Wave ? Loc.T("bb_order_wave", g) : Loc.T("bb_order");
                order.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
                order.AddThemeFontSizeOverride("font_size", 13);
                order.Disabled = why != null;
                acts.AddChild(order);
            }
            v.AddChild(acts);
            if (why != null) v.AddChild(Plain(why == "msg_link_research" ? Loc.T("bb_needs_research", Loc.T("rs_" + Backbone.Needs(kind))) : Loc.T(why), 12, Brand.Warning));
            _side.AddChild(card);
        }
    }

    HBoxContainer Picker(string key, Company c, int current, Action<int> pick, int skip = 0)
    {
        var row = Row();
        var l = Plain(Loc.T(key), 12, Brand.InkDim); l.CustomMinimumSize = new Vector2(40, 0); l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(l);
        var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        flow.AddThemeConstantOverride("h_separation", 4); flow.AddThemeConstantOverride("v_separation", 4);
        foreach (var s in c.Campuses.Where(x => x.CampusId != skip))
        {
            var id = s.CampusId;
            var b = new Button { Text = c.Hq.CampusCode(s), ToggleMode = true, ButtonPressed = id == current, AutoTranslateMode = AutoTranslateModeEnum.Disabled, CustomMinimumSize = new Vector2(0, 28) };
            b.AddThemeFontSizeOverride("font_size", 12);
            b.AddThemeStyleboxOverride("normal", Ui.Box(new Color(1, 1, 1, 0.04f), 6, Brand.Line, 1, 6));
            b.AddThemeStyleboxOverride("pressed", Ui.Box(new Color(Brand.Fiber, 0.25f), 6, Brand.Fiber, 1, 6));
            b.TooltipText = Main.CampusLabel(s);
            b.Pressed += () => { pick(id); _map.Planned = null; Changed(keepMode: true); };
            flow.AddChild(b);
        }
        row.AddChild(flow);
        return row;
    }

    string _err;

    void Act(string why)
    {
        _err = why;
        Changed(keepMode: true);
    }

    static Control Bar(double share, Color c)
    {
        var bg = new PanelContainer { CustomMinimumSize = new Vector2(0, 6), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bg.AddThemeStyleboxOverride("panel", Ui.Box(new Color(1, 1, 1, 0.08f), 3, null, 0, 0));
        var fill = new ColorRect { Color = c, CustomMinimumSize = new Vector2(0, 6), AnchorRight = (float)Math.Clamp(share, 0, 1), AnchorBottom = 1 };
        var holder = new Control { CustomMinimumSize = new Vector2(0, 6), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        holder.AddChild(bg); bg.SetAnchorsPreset(LayoutPreset.FullRect);
        holder.AddChild(fill);
        return holder;
    }
}
