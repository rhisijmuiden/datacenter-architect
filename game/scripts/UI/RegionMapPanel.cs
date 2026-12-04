using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Multi-site phase M2: the region map screen (Growth › Map, key M). The map on the left, layer switches above it, and on
/// the right a card for what you picked: your locations and the cities, a city with its plots and rivals, or a plot with
/// everything that decides where to build (grid capacity and queue, fiber nearby, distance to the exchange, land and energy
/// prices, demand) and the button that buys it.
/// </summary>
public partial class RegionMapPanel : Modal
{
    readonly Func<Company> _company;
    readonly Action<PlotDef> _buy;
    readonly Action<int> _goTo;
    readonly RegionMap _map;
    readonly VBoxContainer _side;
    readonly StableScroll _scroll;
    readonly Dictionary<MapLayer, Button> _layerBtns = new();
    string _sig;
    double _timer;
    static readonly Dictionary<string, Texture2D> _photos = new();

    static CultureInfo Culture => Loc.Language == "nl" ? new CultureInfo("nl-NL") : new CultureInfo("en-GB");
    static string N(double v, string f = "N0") => v.ToString(f, Culture);

    public RegionMapPanel(Func<Company> company, Action<PlotDef> buy, Action<int> goTo) : base("map_title", 1300)
    {
        _company = company; _buy = buy; _goTo = goTo;
        var bar = new HBoxContainer(); bar.AddThemeConstantOverride("separation", 6);
        var europe = Ui.Secondary("map_europe", () => { _map.ShowEurope(); Changed(); });
        europe.AddThemeFontSizeOverride("font_size", 13);
        bar.AddChild(europe);
        var bb = Ui.Secondary("bb_title", () => ShowBackbone());
        bb.AddThemeFontSizeOverride("font_size", 13);
        bar.AddChild(bb);
        bar.AddChild(new VSeparator());
        foreach (var (layer, key, color) in new[] { (MapLayer.Plots, "map_layer_plots", Brand.Amber), (MapLayer.Power, "map_layer_power", Brand.Power), (MapLayer.Fiber, "map_layer_fiber", Brand.Fiber), (MapLayer.Rivals, "map_layer_rivals", new Color("#c58bff")), (MapLayer.Backbone, "map_layer_backbone", new Color("#c58bff")) })
        {
            var l = layer;
            var b = new Button { Text = key, ToggleMode = true, ButtonPressed = true, CustomMinimumSize = new Vector2(0, 34) };
            b.AddThemeFontSizeOverride("font_size", 13);
            b.AddThemeStyleboxOverride("normal", Ui.Box(new Color(1, 1, 1, 0.04f), 7, Brand.Line, 1, 8));
            b.AddThemeStyleboxOverride("pressed", Ui.Box(new Color(color, 0.22f), 7, color, 1, 8));
            b.AddThemeStyleboxOverride("hover_pressed", Ui.Box(new Color(color, 0.3f), 7, color, 1, 8));
            b.Toggled += on => { _map.Layers = on ? _map.Layers | l : _map.Layers & ~l; _map.QueueRedraw(); };
            _layerBtns[l] = b;
            bar.AddChild(b);
        }
        bar.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var hint = Ui.Text("map_hint", 12, Brand.InkDim); hint.AutowrapMode = TextServer.AutowrapMode.Off; hint.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        bar.AddChild(hint);
        Body.AddChild(bar);

        var split = new HBoxContainer(); split.AddThemeConstantOverride("separation", 14);
        FillHeight(split);
        Body.AddChild(split);
        var frame = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(560, 560) };
        frame.AddThemeStyleboxOverride("panel", Ui.Box(new Color("#0d2131"), 10, Brand.Line, 1, 0));
        _map = new RegionMap { Company = _company, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        _map.Picked = () => Changed();
        _map.LinkPicked = l => ShowBackbone(l);
        frame.AddChild(_map);
        split.AddChild(frame);
        _scroll = new StableScroll { CustomMinimumSize = new Vector2(370, 560), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        FillHeight(_scroll);
        _side = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _side.AddThemeConstantOverride("separation", 8);
        var pad = Ui.Pad(_side, 0, 0, 10, 0); pad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _scroll.AddChild(pad);
        split.AddChild(_scroll);
        Refresh(true);
    }

    /// <summary>Open on a city or a plot (a demo, or a link from another screen).</summary>
    public void Focus(string city, PlotDef plot = null)
    {
        if (plot != null) _map.ShowPlot(plot, true);
        else if (city != null) _map.ShowCity(city, true);
        Changed();
    }

    /// <summary>Frame a few cities on the map (screenshots).</summary>
    public void ShowCities(params string[] ids) => _map.ShowCities(ids);

    public override void SelectTab(int tab) { }

    /// <summary>Switch layers from outside (screenshots); the buttons follow.</summary>
    public void SetLayers(MapLayer layers)
    {
        _map.Layers = layers;
        foreach (var (l, b) in _layerBtns) b.SetPressedNoSignal((layers & l) != 0);
        _map.QueueRedraw();
    }

    void Changed(bool keepMode = false)
    {
        if (!keepMode) { _backbone = false; _map.Link = null; _map.Planned = null; }
        else _keepScroll = true;
        _sig = null;
        if (!_keepScroll) _scroll.ScrollVertical = 0;
        _keepScroll = false;
        Refresh(true);
    }

    bool _keepScroll;

    public override void _Process(double delta)
    {
        _timer -= delta;
        if (_timer > 0) return;
        _timer = 0.5;
        Refresh(false);
    }

    void Refresh(bool force)
    {
        var c = _company();
        if (c == null) return;
        var hq = c.Hq;
        var sig = $"{_backbone}|{(_backbone ? BackboneSig(c) : "")}|{_map.City}|{_map.Plot?.Id}|{Loc.Language}|{c.Campuses.Count}|{c.Active}|{hq.Money / 100_000}|{(int)hq.Day}|{string.Join(",", c.Campuses.Select(x => x.CampusName))}";
        if (!force && sig == _sig) return;
        _sig = sig;
        foreach (var n in _side.GetChildren()) n.QueueFree();
        if (_backbone) BackboneCard(c);
        else if (_map.Plot != null) PlotCard(c, _map.Plot);
        else if (_map.City != null) CityCard(c, Cities.Get(_map.City));
        else Overview(c);
        _map.QueueRedraw();
    }

    // ---------------- side cards ----------------
    void Overview(Company c)
    {
        _side.AddChild(Ui.Heading("map_title", 15, Brand.Fiber));
        _side.AddChild(Wrapped(Loc.T("map_help", c.Campuses.Count, Company.MaxCampuses)));
        _side.AddChild(Ui.Heading("map_your_sites", 12, Brand.InkDim));
        var home = c.Hq.CityDef;
        foreach (var s in c.Campuses)
        {
            var i = c.IndexOf(s);
            var card = Card(Brand.Cooling, out var v);
            var head = Row();
            head.AddChild(Title($"{i + 1}. {Main.CampusLabel(s)}"));
            if (!ReferenceEquals(s, c.Current)) head.AddChild(Small("campus_go", () => _goTo?.Invoke(s.CampusId)));
            v.AddChild(head);
            var where = Loc.T(s.CityDef.Key) + (s.Branch ? " · " + Loc.T("campus_km", N(Cities.Km(home, s.CityDef))) : "") + (s.PlotDef is { } p ? " · " + p.Name : "")
                + (s.Branch && s.GeoRoute(c.Hq.CampusId) is { } r ? " · " + N(r.Rtt, "0.0") + " ms" : "");
            v.AddChild(Plain(where, 12, Brand.InkDim));
            v.AddChild(Plain(Loc.T("campus_line", s.PlotSize, s.Infra.LiveRacks, N(s.Infra.ItRunningKw, "0")), 12, Brand.InkDim));
            _side.AddChild(card);
        }
        if (c.Campuses.Count > 1)
        {
            var bb = Ui.Secondary("", () => ShowBackbone());
            bb.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            bb.Text = Loc.T("bb_open", c.Hq.Links.Count(l => l.Live), c.Hq.GeoContracts.Count());
            bb.AddThemeFontSizeOverride("font_size", 13);
            _side.AddChild(bb);
        }
        _side.AddChild(Ui.Heading("map_cities", 12, Brand.InkDim));
        foreach (var city in Cities.All.OrderBy(x => Cities.Km(home, x)))
        {
            var free = Plots.In(city.Id).Count(p => !c.Taken(p));
            var id = city.Id;
            var b = Ui.Secondary("", () => { _map.ShowCity(id); Changed(); });
            b.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            b.Alignment = HorizontalAlignment.Left;
            b.Text = $"{Loc.T(city.Key)} · {Loc.T("campus_km", N(Cities.Km(home, city)))}" + (free > 0 ? " · " + Loc.T("map_plots_n", free) : "");
            b.AddThemeFontSizeOverride("font_size", 13);
            b.CustomMinimumSize = new Vector2(0, 32);
            _side.AddChild(b);
        }
    }

    void CityCard(Company c, CityDef city)
    {
        var hq = c.Hq;
        var country = city.CountryDef;
        _side.AddChild(Ui.Heading("map_city", 12, Brand.InkDim));
        _side.AddChild(Title(Loc.T(city.Key) + " · " + Loc.T(country.Key), 20));
        var km = Cities.Km(hq.CityDef, city);
        if (km > 1) _side.AddChild(Plain(Loc.T("map_from_hq", N(km)), 13, Brand.Cooling));
        _side.AddChild(Wrapped(Loc.T("campus_city_" + city.Id)));
        var stats = Card(Brand.Line, out var sv);
        sv.AddChild(Fact("map_energy", Pct(country.Energy), country.Energy < 1 ? Brand.Ok : country.Energy > 1 ? Brand.Warning : Brand.Ink));
        sv.AddChild(Fact("map_land", "€ " + N(Countries.LandPricePerM2 * city.Land, "0") + "/m²", Brand.Ink));
        sv.AddChild(Fact("map_demand", Pct(country.Demand), country.Demand >= 1 ? Brand.Ok : Brand.InkDim));
        sv.AddChild(Fact("map_green", N(country.Green * 100, "0") + "%", Brand.Ok));
        var map = Plots.MapOf(city.Id);
        sv.AddChild(Fact("map_ix", map.Ix, Brand.Fiber));
        sv.AddChild(Fact("map_carriers", string.Join(", ", map.Routes.Select(r => Catalog.Carriers[r.Carrier].Name).Distinct()), Brand.Fiber));
        _side.AddChild(stats);

        // your campus here, with the last timelapse picture
        foreach (var s in c.Campuses.Where(x => (x.City ?? Cities.Home) == city.Id)) CampusCard(c, s);

        var plots = Plots.In(city.Id).ToList();
        _side.AddChild(Ui.Heading("map_plots", 12, Brand.InkDim));
        if (plots.Count == 0) _side.AddChild(Wrapped(Loc.T("map_no_plots")));
        foreach (var p in plots)
        {
            var mine = c.CampusOn(p);
            var card = Card(mine != null ? Brand.Cooling : Brand.Amber, out var v);
            var head = Row();
            head.AddChild(Title(p.Name, 15));
            var pp = p;
            head.AddChild(Small("map_view_plot", () => { _map.ShowPlot(pp); Changed(); }));
            v.AddChild(head);
            v.AddChild(Plain($"{Loc.T(p.KindKey)} · {p.Size} x {p.Size} m · {Ui.Money(p.Cost)}", 12, Brand.InkDim));
            v.AddChild(Plain(mine != null ? Loc.T("map_plot_yours", Main.CampusLabel(mine)) : Loc.T("map_plot_line", Catalog.GridLevels[p.GridMax].Mva, p.Carriers.Length, N(p.IxKm, "0.0")), 12, mine != null ? Brand.Cooling : Brand.InkDim));
            _side.AddChild(card);
        }

        var rivals = Plots.Rivals(hq).Where(r => r.site.City == city.Id).ToList();
        if (rivals.Count > 0)
        {
            _side.AddChild(Ui.Heading("map_rivals", 12, Brand.InkDim));
            foreach (var (_, rival) in rivals)
                _side.AddChild(Plain(Loc.T(rival.Utilisation > 0.85 ? "map_rival_building" : "map_rival_line", rival.Name, N(rival.CapacityMw, "0"), N(rival.Utilisation * 100, "0")), 13, new Color("#c58bff")));
        }
    }

    void PlotCard(Company c, PlotDef p)
    {
        var hq = c.Hq;
        var city = p.CityDef;
        var mine = c.CampusOn(p);
        var back = Small("", () => { _map.ShowCity(city.Id); Changed(); });
        back.Text = "‹ " + Loc.T(city.Key);
        back.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _side.AddChild(back);
        _side.AddChild(Title(p.Name, 20));
        _side.AddChild(Plain($"{Loc.T(p.KindKey)} · {Loc.T(city.Key)}, {Loc.T(city.CountryDef.Key)}", 13, Brand.InkDim));
        _side.AddChild(Wrapped(Loc.T(p.KindKey + "_help")));

        // the size and the money
        var land = Card(Brand.Amber, out var lv);
        lv.AddChild(Ui.Heading("map_plot_land", 12, Brand.Amber));
        lv.AddChild(Fact("map_size", Loc.T("map_size_value", p.Size, N(p.Size * p.Size / 10000.0, "0.0")), Brand.Ink));
        lv.AddChild(Fact("map_land_price", Ui.Money(p.LandCost), Brand.Ink));
        lv.AddChild(Fact("map_setup", Ui.Money(Cities.SetupCost), Brand.InkDim));
        lv.AddChild(Fact("map_total", Ui.Money(p.Cost), Brand.Amber));
        // round Z2: the neighbour who would buy the waste heat
        var heat = HeatReuse.ForPlot(p);
        lv.AddChild(Fact("map_heat", Loc.T(HeatReuse.Def(heat).Key) + " · " + Loc.T("map_heat_mw", N(HeatReuse.Def(heat).PeakMw, "0.0")), Brand.Ok));
        lv.AddChild(Plain(HeatReuse.NameFor(heat, p.Id, GameState.CityTitle(p.City)), 11, Brand.InkDim));
        _side.AddChild(land);

        // the grid
        var sub = p.Substation;
        var grid = Card(Brand.Power, out var gv);
        gv.AddChild(Ui.Heading("map_plot_grid", 12, Brand.Power));
        gv.AddChild(Fact("map_substation", $"{sub.Name} · {N(p.SubstationKm, "0.0")} km", Brand.Ink));
        gv.AddChild(Fact("map_free_mva", Loc.T("map_mva", sub.FreeMva), sub.FreeMva >= 50 ? Brand.Ok : sub.FreeMva >= 20 ? Brand.Ink : Brand.Warning));
        gv.AddChild(Fact("map_grid_max", Loc.T("map_mva", Catalog.GridLevels[p.GridMax].Mva), p.GridMax >= 3 ? Brand.Ok : p.GridMax >= 2 ? Brand.Ink : Brand.Warning));
        var queue = p.Queue;
        if (!hq.Options.GridQueue) gv.AddChild(Fact("map_queue", Loc.T("map_queue_off"), Brand.InkDim));
        else gv.AddChild(Fact("map_queue", queue <= 0 ? Loc.T("map_queue_none") : Loc.T("map_queue_places", queue, N(queue * GameState.GridQueueStep)), queue <= 0 ? Brand.Ok : queue >= 3 ? Brand.Critical : Brand.Warning));
        _side.AddChild(grid);

        // fiber
        var fib = Card(Brand.Fiber, out var fv);
        fv.AddChild(Ui.Heading("map_plot_fiber", 12, Brand.Fiber));
        fv.AddChild(Fact("map_ix", $"{p.Map.Ix} · {N(p.IxKm, "0.0")} km", p.IxKm <= Plots.NearKm * 2 ? Brand.Ok : Brand.Ink));
        foreach (var carrier in Catalog.Carriers.Where(x => !x.Ix))
        {
            var near = p.Near(carrier.Id);
            fv.AddChild(Fact(carrier.Name, near ? Loc.T("map_carrier_near") : Loc.T("map_carrier_far", Plots.FarDays, Ui.Money(p.ExtraCost(carrier.Id))), near ? Brand.Ok : Brand.InkDim, false));
        }
        var ixDays = p.ExtraDays(Catalog.Carriers.First(x => x.Ix).Id);
        if (ixDays > 0) fv.AddChild(Plain(Loc.T("map_ix_days", ixDays), 11, Brand.InkDim));
        _side.AddChild(fib);

        // the country
        var country = city.CountryDef;
        var cc = Card(Brand.Line, out var cv);
        cv.AddChild(Ui.Heading("map_plot_country", 12, Brand.InkDim));
        cv.AddChild(Fact("map_energy", Pct(country.Energy), country.Energy < 1 ? Brand.Ok : country.Energy > 1 ? Brand.Warning : Brand.Ink));
        cv.AddChild(Fact("map_demand", Pct(country.Demand), country.Demand >= 1 ? Brand.Ok : Brand.InkDim));
        cv.AddChild(Fact("map_green", N(country.Green * 100, "0") + "%", Brand.Ok));
        var km = Cities.Km(hq.CityDef, city);
        if (km > 1) cv.AddChild(Fact("map_hq_km", Loc.T("campus_km", N(km)), Brand.Cooling));
        _side.AddChild(cc);

        if (mine != null) { CampusCard(c, mine); return; }
        var why = c.CanBuyPlot(p);
        var buy = Ui.Primary(Loc.T("map_buy", Ui.Money(p.Cost)), () => _buy?.Invoke(p));
        buy.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        buy.Disabled = why != null;
        _side.AddChild(buy);
        if (why != null) _side.AddChild(Plain(Loc.T(why), 12, Brand.Warning));
        else _side.AddChild(Wrapped(Loc.T("map_buy_help")));
    }

    void CampusCard(Company c, GameState s)
    {
        var card = Card(Brand.Cooling, out var v);
        var head = Row();
        head.AddChild(Title($"{c.IndexOf(s) + 1}. {Main.CampusLabel(s)}", 15));
        if (!ReferenceEquals(s, c.Current)) head.AddChild(Small("campus_go", () => _goTo?.Invoke(s.CampusId)));
        else { var l = Plain(Loc.T("map_in_view"), 12, Brand.Amber); l.AutowrapMode = TextServer.AutowrapMode.Off; head.AddChild(l); }
        v.AddChild(head);
        if (Photo(s) is { } tex)
            v.AddChild(new TextureRect { Texture = tex, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, CustomMinimumSize = new Vector2(0, 150) });
        v.AddChild(Plain(Loc.T("campus_line", s.PlotSize, s.Infra.LiveRacks, N(s.Infra.ItRunningKw, "0")), 12, Brand.InkDim));
        _side.AddChild(card);
    }

    /// <summary>The newest timelapse picture of a campus, if it has one (small detail on the card).</summary>
    static Texture2D Photo(GameState s)
    {
        var frames = Timelapse.Frames(s.GameId);
        if (frames.Count == 0) return null;
        var path = frames[^1].path;
        if (_photos.TryGetValue(path, out var t)) return t;
        var img = Image.LoadFromFile(ProjectSettings.GlobalizePath(path));
        t = img == null || img.IsEmpty() ? null : ImageTexture.CreateFromImage(img);
        if (_photos.Count > 16) _photos.Clear();
        _photos[path] = t;
        return t;
    }

    // ---------------- building blocks ----------------
    static string Pct(double v) => N(v * 100, "0") + "%";

    static Label Plain(string text, int size = 14, Color? color = null)
    {
        var l = Ui.Text(text, size, color ?? Brand.Ink);
        l.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        return l;
    }

    static Label Wrapped(string text) { var l = Plain(text, 13, Brand.InkDim); l.SizeFlagsHorizontal = SizeFlags.ExpandFill; return l; }

    static Label Title(string text, int size = 16)
    {
        var l = Plain(text, size); l.AddThemeFontOverride("font", Ui.BodySemi); l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return l;
    }

    static HBoxContainer Row() { var h = new HBoxContainer(); h.AddThemeConstantOverride("separation", 8); return h; }

    static HBoxContainer Fact(string key, string value, Color c, bool translate = true)
    {
        var h = Row();
        var k = Plain(translate ? Loc.T(key) : key, 13, Brand.InkDim); k.SizeFlagsHorizontal = SizeFlags.ExpandFill; k.AutowrapMode = TextServer.AutowrapMode.Off;
        h.AddChild(k);
        var v = Plain(value, 13, c); v.AutowrapMode = TextServer.AutowrapMode.Off; v.HorizontalAlignment = HorizontalAlignment.Right;
        h.AddChild(v);
        return h;
    }

    static Button Small(string key, Action a)
    {
        var b = Ui.Secondary(key, a);
        b.AddThemeFontSizeOverride("font_size", 12);
        b.CustomMinimumSize = new Vector2(0, 28);
        return b;
    }

    static PanelContainer Card(Color accent, out VBoxContainer v)
    {
        var p = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var st = Ui.Box(new Color(1, 1, 1, 0.035f), 8, Brand.Line, 1, 10);
        st.BorderColor = accent; st.BorderWidthLeft = 3;
        p.AddThemeStyleboxOverride("panel", st);
        v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 3);
        p.AddChild(v);
        return p;
    }
}
