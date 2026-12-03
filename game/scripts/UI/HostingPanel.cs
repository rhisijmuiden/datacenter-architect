using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Hosting (hosting phase A): the own hosting company gets its own section on the rail with dashboards for revenue,
/// bandwidth (per hour, 95th percentile, per carrier), customers and churn, capacity (node heatmap and forecast) and support.
/// The player sets prices, stock and campaigns on the Products tab; everything else runs by itself.
/// </summary>
public partial class HostingPanel : Modal
{
    public const int TabOverview = 0, TabBandwidth = 1, TabCustomers = 2, TabCapacity = 3, TabSupport = 4, TabProducts = 5, TabPolicy = 6, TabStatus = 7, TabGpu = 8;
    public static readonly string[] Tabs = { "hs_tab_overview", "hs_tab_bandwidth", "hs_tab_customers", "hs_tab_capacity", "hs_tab_support", "hs_tab_products", "hs_tab_policy", "hs_tab_status", "hs_tab_gpu" };
    public static readonly string[] TabIcons = { "dashboard", "fiber_in", "cat_customers", "cat_halls", "crew", "cloud", "settings", "star", "chip" };
    static readonly int[] Ranges = { 30, 365, 0 };
    static readonly string[] RangeKeys = { "pg_range_30", "pg_range_365", "pg_range_all" };

    readonly Func<GameState> _state;
    readonly Action<string> _fail;
    readonly List<Button> _tabBtns = new();
    readonly VBoxContainer _content;
    readonly StableScroll _scroll;
    int _tab;
    static int _range;
    string _sig;
    double _timer;

    static CultureInfo Culture => Loc.Language == "nl" ? new CultureInfo("nl-NL") : new CultureInfo("en-GB");
    static string N(double v, string f = "N0") => v.ToString(f, Culture);
    static string G(double gbps) => gbps >= 1000 ? N(gbps / 1000, "0.00") + " Tbit/s" : gbps >= 1 ? N(gbps, "0.0") + " Gbit/s" : N(gbps * 1000, "0") + " Mbit/s";
    static bool Funny => AppSettings.Instance.FunnyTexts;

    /// <summary>One fixed colour per product in every chart.</summary>
    public static Color ProductColor(HostProduct p) => p switch
    {
        HostProduct.Vps => Brand.Amber,
        HostProduct.Dedicated => Brand.Ok,
        HostProduct.Gpu => new Color("b49cff"),
        HostProduct.Storage => new Color("6f8fd8"),
        HostProduct.Web => Brand.Cooling,
        HostProduct.Game => new Color("ff7ac8"),
        HostProduct.Domain => new Color("f4efe0"),
        _ => new Color("93a9bc"),
    };

    public HostingPanel(Func<GameState> state, Action<string> fail, int tab = 0) : base("nav_hosting", 1140)
    {
        _state = state; _fail = fail; _tab = Math.Clamp(tab, 0, Tabs.Length - 1);
        var split = new HBoxContainer(); split.AddThemeConstantOverride("separation", 16);
        Body.AddChild(split);
        var tabs = new VBoxContainer { CustomMinimumSize = new Vector2(210, 0) }; tabs.AddThemeConstantOverride("separation", 4);
        for (var i = 0; i < Tabs.Length; i++)
        {
            var idx = i;
            var b = new Button
            {
                Text = Tabs[i], Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 42),
                Icon = GD.Load<Texture2D>($"res://assets/icons/{TabIcons[i]}.svg"), ExpandIcon = false,
            };
            b.AddThemeConstantOverride("icon_max_width", 18);
            b.AddThemeFontOverride("font", Ui.DisplaySemi); b.AddThemeFontSizeOverride("font_size", 19);
            b.Pressed += () => SelectTab(idx);
            _tabBtns.Add(b);
            tabs.AddChild(b);
        }
        split.AddChild(tabs);
        var tabLine = new VSeparator();
        split.AddChild(tabLine);
        OwnTabs(tabs, tabLine);
        _scroll = new StableScroll { CustomMinimumSize = new Vector2(0, 620), SizeFlagsHorizontal = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _content = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _content.AddThemeConstantOverride("separation", 10);
        var pad = Ui.Pad(_content, 0, 0, 14, 0); pad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _scroll.AddChild(pad);
        split.AddChild(_scroll);
        FillHeight(split, _scroll);
        Refresh(true);
    }

    public override void SelectTab(int tab)
    {
        _tab = Math.Clamp(tab, 0, Tabs.Length - 1); _sig = null;
        _scroll.ScrollVertical = 0;
        Refresh(true);
    }

    public override void _Process(double delta)
    {
        _timer -= delta;
        if (_timer > 0) return;
        _timer = 0.5;
        Refresh(false);
    }

    string Signature(GameState s)
    {
        var h = s.Hosting;
        var live = _tab == TabBandwidth ? $"|{(int)(s.Hours * 2)}" : "";
        return $"{_tab}|{_range}|{Loc.Language}|{Funny}|{(int)s.Day}|{h.Started}|{h.Samples.Count}|{h.TotalCustomers}|{h.Stock}|{h.Orders.Count}|{h.BigDeals.Count}:{h.BigDeals.Count(b => b.Signed)}|" +
               $"{h.Campaign}|{string.Join(",", h.PriceLevel.Values)}|{h.MinStock}|{s.Money / 10000}|{s.Revision / 50}|{string.Join(",", h.Policies.Select(kv => $"{kv.Key}{kv.Value}"))}|{h.Snoozed.Count}|{h.RivalWave}|{h.GongRings}|{h.DdosSeen}|{s.Sites.Count}|{h.Reviews.Count}:{h.Reviews.FirstOrDefault()?.Day}|{h.Incidents.Count}:{h.Incidents.FirstOrDefault()?.Day}|{h.Event?.Kind}{h.Event?.Day}|{h.GpuDeals.Count}:{h.GpuDeals.Count(d => d.Signed)}:{h.GpuLog.Count}:{h.GpuStock}" + live;
    }

    void Refresh(bool force)
    {
        var s = _state();
        if (s == null) return;
        var sig = Signature(s);
        if (!force && sig == _sig) return;
        _sig = sig;
        for (var i = 0; i < _tabBtns.Count; i++) Mark(_tabBtns[i], i == _tab);
        foreach (var c in _content.GetChildren()) c.QueueFree();
        if (!s.Hosting.Started && _tab != TabProducts && _tab != TabPolicy) { NotStarted(s); return; }
        switch (_tab)
        {
            case TabOverview: OverviewTab(s); break;
            case TabBandwidth: BandwidthTab(s); break;
            case TabCustomers: CustomersTab(s); break;
            case TabCapacity: CapacityTab(s); break;
            case TabSupport: SupportTab(s); break;
            case TabPolicy: PolicyTab(s); break;
            case TabStatus: StatusTab(s); break;
            case TabGpu: GpuTab(s); break;
            default: ProductsTab(s); break;
        }
    }

    static void Mark(Button b, bool on)
    {
        if (on)
        {
            var st = Ui.Box(Brand.PanelHover, 7, null, 0, 8);
            st.BorderColor = Brand.Amber; st.BorderWidthLeft = 3;
            b.AddThemeStyleboxOverride("normal", st); b.AddThemeStyleboxOverride("hover", st);
            b.AddThemeColorOverride("font_color", Brand.Ink);
        }
        else { b.RemoveThemeStyleboxOverride("normal"); b.RemoveThemeStyleboxOverride("hover"); b.RemoveThemeColorOverride("font_color"); }
    }

    // ---------------- small building blocks ----------------
    static Label Plain(string text, int size = 15, Color? color = null, FontFile font = null)
    {
        var l = Ui.Text(text, size, color ?? Brand.Ink, font);
        l.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        l.AutowrapMode = TextServer.AutowrapMode.Off;
        return l;
    }

    static Label Wrapped(string text, int size = 13, Color? color = null)
    {
        var l = Plain(text, size, color ?? Brand.InkDim);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return l;
    }

    static Label Title(string text, int size = 17)
    {
        var n = Plain(text, size); n.AddThemeFontOverride("font", Ui.BodySemi); n.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return n;
    }

    Button Act(string text, Func<GameState, string> act, bool enabled = true, bool primary = false)
    {
        Action run = () => { var why = act(_state()); if (why != null) _fail(why); _sig = null; Refresh(true); };
        var b = primary ? Ui.Primary(text, run) : Ui.Secondary(text, run);
        b.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        b.AddThemeFontSizeOverride("font_size", primary ? 15 : 13);
        if (primary) b.CustomMinimumSize = new Vector2(0, 34);
        b.Disabled = !enabled;
        return b;
    }

    static PanelContainer Card(Color accent, out VBoxContainer v)
    {
        var p = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var st = Ui.Box(new Color(1, 1, 1, 0.04f), 8, Brand.Line, 1, 12);
        st.BorderColor = new Color(accent, 0.45f);
        p.AddThemeStyleboxOverride("panel", st);
        v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 4);
        p.AddChild(v);
        return p;
    }

    static HBoxContainer Row(int sep = 8) { var h = new HBoxContainer(); h.AddThemeConstantOverride("separation", sep); return h; }

    static ProgressBar Bar(double value, Color c, float width = 0)
    {
        var bar = new ProgressBar { MinValue = 0, MaxValue = 100, Value = value, ShowPercentage = false, CustomMinimumSize = new Vector2(width, 8), SizeFlagsHorizontal = width > 0 ? SizeFlags.Fill : SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        bar.AddThemeStyleboxOverride("fill", Ui.Box(c, 4, null, 0, 0));
        bar.AddThemeStyleboxOverride("background", Ui.Box(new Color(1, 1, 1, 0.08f), 4, null, 0, 0));
        return bar;
    }

    static Color Score(double v) => v >= 65 ? Brand.Ok : v >= 40 ? Brand.Warning : Brand.Critical;

    /// <summary>A figure tile: small heading, big number, optional line under it.</summary>
    static void Tile(HFlowContainer flow, string label, string value, Color c, string sub = null, Color? subColor = null)
    {
        var p = new PanelContainer { CustomMinimumSize = new Vector2(158, 0) };
        p.AddThemeStyleboxOverride("panel", Ui.Box(new Color(1, 1, 1, 0.04f), 8, Brand.Line, 1, 10));
        var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 0);
        v.AddChild(Ui.Heading(label, 11));
        var n = Ui.Number(value, 22); n.AddThemeColorOverride("font_color", c); n.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        v.AddChild(n);
        if (sub != null) v.AddChild(Plain(sub, 12, subColor ?? Brand.InkDim));
        p.AddChild(v);
        flow.AddChild(p);
    }

    static HFlowContainer Tiles()
    {
        var f = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        f.AddThemeConstantOverride("h_separation", 8); f.AddThemeConstantOverride("v_separation", 8);
        return f;
    }

    HBoxContainer RangeBar(GameState s)
    {
        var head = Row();
        var since = s.Hosting.Samples.Count > 0 ? Loc.T("pg_since", DayText(s.Hosting.Samples[0].Day)) : Loc.T("pg_first_day");
        head.AddChild(Wrapped(since, 13));
        for (var i = 0; i < Ranges.Length; i++)
        {
            var idx = i;
            var b = new Button { Text = RangeKeys[i], ToggleMode = true, ButtonPressed = i == _range, CustomMinimumSize = new Vector2(80, 30) };
            b.Pressed += () => { _range = idx; _sig = null; Refresh(true); };
            head.AddChild(b);
        }
        return head;
    }

    /// <summary>A card with a heading, a figure on the right and a line chart.</summary>
    static PanelContainer ChartCard(string title, string now, Color accent, IEnumerable<ChartSeries> series, Func<double, string> xLabel, double? minY = 0, double? maxY = null, float height = 150)
    {
        var card = Card(accent, out var v);
        var top = Row();
        var t = Plain(title, 14, Brand.InkDim, Ui.BodySemi); t.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(t);
        if (now != null) top.AddChild(Plain(now, 17, accent, Ui.DisplaySemi));
        v.AddChild(top);
        var chart = new LineChart(xLabel, height) { MinY = minY, MaxY = maxY };
        var list = series.ToList();
        foreach (var se in list) chart.Add(se);
        v.AddChild(chart);
        if (list.Count > 1)
        {
            var legend = new HFlowContainer(); legend.AddThemeConstantOverride("h_separation", 12);
            foreach (var se in list) legend.AddChild(Plain((se.Dash ? "┄ " : "● ") + se.Name, 12, se.Color));
            v.AddChild(legend);
        }
        return card;
    }

    public static string DayText(double day) => GameState.Epoch.AddDays(day).ToString("d MMM yyyy", Culture);
    static string HourText(double h) => $"{(int)Math.Floor(h) % 24:00}:{(int)Math.Round(h % 1 * 60) % 60:00}";
    static string Money(double v) => Ui.Money((long)Math.Round(v));
    static string Short(double v) => Math.Abs(v) >= 1_000_000 ? "€ " + N(v / 1_000_000, "0.0") + " M" : Math.Abs(v) >= 10_000 ? "€ " + N(v / 1000, "0") + "k" : Money(v);
    static string Days(double? d) => d is double x ? (x <= 0 ? Loc.T("hs_full_now") : Loc.T("hs_days", N(Math.Ceiling(x)))) : Loc.T("hs_not_growing");

    /// <summary>The ticket line the ticker shows: dry and short, or plain when funny texts are off.</summary>
    public static string TicketText(HostTicket t, bool funny)
    {
        var kind = t.Kind.ToString().ToLowerInvariant();
        if (!funny) return Loc.T("htk_" + kind);
        var v = Math.Clamp(t.Variant, 0, HostingCatalog.TicketVariants - 1);
        // gamers have their own worries (the upper half of the lines of a question or an outage)
        if (t.Product == HostProduct.Game && v >= 3 && t.Kind is TicketKind.Question or TicketKind.Outage) return Loc.T($"htk_game_{v - 3}");
        return Loc.T($"htk_{kind}_{v}");
    }

    /// <summary>Text of an optional funny addition; empty when funny texts are off or the key has none.</summary>
    static string Fun(string key)
    {
        if (!Funny) return "";
        var t = Loc.T(key);
        return t == key ? "" : t;
    }

    // ---------------- not started ----------------
    void NotStarted(GameState s)
    {
        _content.AddChild(Ui.Heading(Tabs[_tab], 16, Brand.Cooling));
        _content.AddChild(Wrapped(Loc.T("host_help")));
        _content.AddChild(Wrapped(Loc.T("hs_not_started"), 14, Brand.Ink));
        if (!s.Has(Exec.Hosting)) _content.AddChild(Plain(Loc.T("msg_needs_hosting_dir"), 14, Brand.Warning));
        _content.AddChild(Act(Loc.T("host_start", Ui.Money(HostingCatalog.StartCost)), st => st.StartHosting(), s.CanStartHosting() == null, true));
    }

    // ---------------- overview ----------------
    /// <summary>Monthly revenue per product for the stacked bars: one bar per 30 game days, the average monthly value in that stretch.</summary>
    public static List<(string label, double[] values)> RevenueBars(GameState s, int months = 12)
    {
        var all = s.Hosting.Samples;
        var bars = new List<(string, double[])>();
        if (all.Count == 0) return bars;
        var last = all[^1].Day;
        for (var m = months - 1; m >= 0; m--)
        {
            var to = last - m * 30; var from = to - 30;
            var w = all.Where(x => x.Day > from && x.Day <= to).ToList();
            if (w.Count == 0) continue;
            var vals = Enumerable.Range(0, HostSample.Products).Select(i => w.Average(x => (double)x.Revenue[i])).ToArray();
            bars.Add((GameState.Epoch.AddDays(to).ToString("MMM", Culture), vals));
        }
        return bars;
    }

    void OverviewTab(GameState s)
    {
        var h = s.Hosting;
        var head = Row();
        head.AddChild(Title(h.Name, 22));
        head.AddChild(Plain(Loc.T("hs_since", DayText(h.StartedDay)), 13, Brand.InkDim));
        _content.AddChild(head);
        var st = s.HostSamplesSince(30);
        var month = st.Count > 0 ? st : null;
        var tiles = Tiles();
        var new30 = month?.Sum(x => x.TotalSignups) ?? 0;
        var lost30 = month?.Sum(x => x.TotalChurn) ?? 0;
        Tile(tiles, Loc.T("host_customers"), N(h.TotalCustomers), Brand.Ink, Loc.T("hs_plus_month", N(new30 - lost30)), new30 >= lost30 ? Brand.Ok : Brand.Critical);
        var rev = s.HostingMonthly;
        var revBefore = st.Count > 0 ? st[0].TotalRevenue : rev;
        Tile(tiles, Loc.T("host_revenue"), Short(rev), Brand.Ok, revBefore > 0 ? Loc.T("hs_change", N((rev - revBefore) * 100.0 / revBefore, "+0.0;-0.0;0")) : null);
        var avgCust = month == null ? h.TotalCustomers : month.Average(x => (double)x.TotalCustomers);
        Tile(tiles, Loc.T("hs_churn_month"), avgCust > 0 ? N(lost30 * 100.0 / avgCust, "0.0") + "%" : "-", Brand.Ink, Loc.T("hs_lost_n", N(lost30)));
        var up = month == null ? h.Uptime : month.Average(x => (double)x.Uptime);
        Tile(tiles, Loc.T("hs_uptime_30"), N(up * 100, "0.000") + "%", up >= 0.999 ? Brand.Ok : Brand.Critical, Loc.T("hs_down_min", N((1 - up) * 30 * 24 * 60, "0")));
        var last = h.Samples.LastOrDefault();
        Tile(tiles, Loc.T("hs_peak_today"), last == null ? "-" : G(last.OutPeak), Brand.Fiber, Loc.T("hs_p95_line", G(s.HostingP95)));
        Tile(tiles, Loc.T("host_satisfaction"), N(h.Satisfaction, "0"), Score(h.Satisfaction), Loc.T("hs_tickets_line", N(h.Backlog, "0")));
        Tile(tiles, Loc.T("hs_result"), Short(s.HostingResult), s.HostingResult >= 0 ? Brand.Ok : Brand.Critical, Loc.T("hs_after_internal"));
        _content.AddChild(tiles);

        // the hosting director's one line
        var adv = s.HostingAdvice();
        var advCard = Card(adv == null ? Brand.Ok : Brand.Amber, out var av);
        var key = adv?.key ?? "hd_adv_fine";
        var said = Loc.T(key, adv?.args ?? Array.Empty<object>());
        var extra = Fun(key + "_fun");
        av.AddChild(Wrapped(Loc.T("hd_says", said + (extra.Length > 0 ? " " + extra : "")), 14, Brand.Ink));
        _content.AddChild(advCard);
        if (s.HostingProposal() != null) _content.AddChild(ProposalCard(s));
        // hosting phase D: what is happening right now, and the latest word on Hostkeurder
        if (h.Event != null) _content.AddChild(EventCard(s, h.Event));
        if (h.Reviews.Count > 0) _content.AddChild(ReviewCard(h.Reviews[0], Loc.T("hst_latest_review")));

        // revenue per product per month, stacked
        var bars = RevenueBars(s);
        var rc = Card(Brand.Ok, out var rv);
        rv.AddChild(Plain(Loc.T("hs_revenue_per_product"), 14, Brand.InkDim, Ui.BodySemi));
        var names = HostingCatalog.Products.Select(d => Loc.T(d.Key)).ToArray();
        var cols = HostingCatalog.Products.Select(d => ProductColor(d.Product)).ToArray();
        rv.AddChild(new StackBars(bars, names, cols, Short) { CustomMinimumSize = new Vector2(0, 190) });
        var legend = new HFlowContainer(); legend.AddThemeConstantOverride("h_separation", 12);
        for (var i = 0; i < names.Length; i++) if (s.ProductOpen((HostProduct)i)) legend.AddChild(Plain("● " + names[i], 12, cols[i]));
        rv.AddChild(legend);
        _content.AddChild(rc);

        _content.AddChild(InternalCard(s));
    }

    /// <summary>The hosting company's month: revenue, own costs, rent and bandwidth paid to your datacenter, result.</summary>
    public static PanelContainer InternalCard(GameState s)
    {
        var card = Card(Brand.Amber, out var v);
        v.AddChild(Plain(Loc.T("hs_internal_title", s.Hosting.Name), 15, Brand.Ink, Ui.BodySemi));
        v.AddChild(Wrapped(Loc.T("hs_internal_help", Ui.Money(GameState.InternalRackPrice), N(GameState.InternalMbitPrice, "0.00"))));
        void Line(string label, long value, bool bold = false)
        {
            var r = Row();
            var l = Plain(label, 14, bold ? Brand.Ink : Brand.InkDim, bold ? Ui.BodySemi : null); l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            r.AddChild(l);
            r.AddChild(Plain(Ui.Money(value), 14, value >= 0 ? Brand.Ok : bold ? Brand.Critical : Brand.Ink, bold ? Ui.BodySemi : null));
            v.AddChild(r);
        }
        Line(Loc.T("hs_int_revenue"), s.HostingMonthly);
        Line(Loc.T("hs_int_costs"), -s.HostingCostMonthly);
        Line(Loc.T("hs_int_racks", s.CloudRacksBuilt), -s.InternalRackRent);
        Line(Loc.T("hs_int_mbit", N(s.HostingP95 * 1000)), -s.InternalBandwidth);
        v.AddChild(new HSeparator());
        Line(Loc.T("hs_int_result"), s.HostingResult, true);
        v.AddChild(Plain(Loc.T("hs_int_dc", Ui.Money(s.InternalRackRent + s.InternalBandwidth)), 13, Brand.Amber));
        return card;
    }
}
