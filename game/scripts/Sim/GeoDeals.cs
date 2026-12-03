using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>Multi-site phase M3: a contract over two locations, and the copy it keeps on the second campus.</summary>
public partial class Deal
{
    /// <summary>Geo product: a backup copy, a standby site, both sites live, or edge locations near the users.</summary>
    public GeoKind Geo { get; set; }
    /// <summary>The campus (id) of the second location once signed (0 = none yet / edge).</summary>
    public int GeoCampus { get; set; }
    /// <summary>On the second campus: the contract this copy belongs to (deal id and campus id; 0 = an ordinary contract).</summary>
    public int MirrorOf { get; set; }
    public int MirrorCampus { get; set; }
    /// <summary>Day the customer last complained about a broken geo setup (one note a week).</summary>
    public double GeoWarnDay { get; set; }
    [JsonIgnore] public bool Mirror => MirrorOf != 0;
}

public partial class GameState
{
    /// <summary>One in this many leads asks for a geo product once you have two connected campuses (by deal id, no random draws).</summary>
    public const int GeoShare = 40;

    /// <summary>The geo product a customer type asks for (Edge only for streaming and social, active-active mostly for banks).</summary>
    public static GeoKind GeoFor(CustomerType t, int id) => t switch
    {
        CustomerType.Bank => id % 3 == 0 ? GeoKind.ActivePassive : GeoKind.ActiveActive,
        CustomerType.Government => GeoKind.ActivePassive,
        CustomerType.Municipality => GeoKind.Backup,
        CustomerType.Cloud or CustomerType.Hyperscaler => (id % 3) switch { 0 => GeoKind.Backup, 1 => GeoKind.ActivePassive, _ => GeoKind.ActiveActive },
        CustomerType.GreenCloud => id % 2 == 0 ? GeoKind.Backup : GeoKind.ActivePassive,
        CustomerType.Streaming or CustomerType.Social => GeoKind.Edge,
        CustomerType.Startup => GeoKind.None,
        _ => GeoKind.Backup,
    };

    /// <summary>Make a fresh lead a geo product when the company can sell one here. Called after the lead is priced.</summary>
    void MaybeGeo(Deal d)
    {
        if (d.Product == Product.PerU || d.Mirror || !GeoReady) return;
        if ((d.Id * 7919 + 13) % 100 >= GeoShare && d.Type != CustomerType.Bank) return;
        var g = GeoFor(d.Type, d.Id);
        if (g == GeoKind.None) return;
        if (g == GeoKind.Edge && EdgeLocations < 1) g = GeoKind.Backup;
        d.Geo = g;
        // banks only show up over a fast line: their geo contracts are bigger
        if (d.Type == CustomerType.Bank && g == GeoKind.ActiveActive) d.Racks = (int)Math.Ceiling(d.Racks * 1.25);
        d.Monthly = (long)Math.Round(d.Monthly * Backbone.PriceFactor(g) / 10) * 10;
    }

    /// <summary>A copy of a contract as the second campus rents it out: plain racks, no money of its own.</summary>
    public static Deal MirrorTemplate(Deal d, int campusId) => new()
    {
        Name = d.Name, NameKey = d.NameKey, Type = d.Type, Product = Product.Rack, Racks = Backbone.MirrorRacks(d.Geo, d.Racks),
        Amp32 = d.Amp32, AB = d.AB, State = DealState.Lead, MirrorOf = d.Id, MirrorCampus = campusId, Months = d.Months,
    };

    /// <summary>What a second location offers a geo contract: the route, the checks and how many racks are free there.</summary>
    public record GeoOption(GameState Site, GeoPath Route, GeoPath Second, int FreeRacks, int Need, bool LatencyOk, bool RoutesOk, bool GridOk, double FreeGbps)
    {
        public bool Fits => Site != null && Route != null && LatencyOk && RoutesOk && GridOk && FreeRacks >= Need;
        public int Score => (Route != null ? 4 : 0) + (LatencyOk ? 2 : 0) + (RoutesOk ? 1 : 0) + (GridOk ? 1 : 0) + (FreeRacks >= Need ? 2 : 0);
    }

    /// <summary>Every other campus as the second location of this contract, best first.</summary>
    public List<GeoOption> GeoOptions(Deal d)
    {
        var list = new List<GeoOption>();
        if (d.Geo is GeoKind.None or GeoKind.Edge) return list;
        foreach (var c in AllCampuses.Where(c => c != this))
        {
            var route = GeoRoute(c.CampusId);
            var second = d.Geo == GeoKind.ActiveActive ? SecondRoute(c.CampusId) : null;
            var need = Backbone.MirrorRacks(d.Geo, d.Racks);
            var free = c.FreeRacksFor(MirrorTemplate(d, CampusId), out _).Count;
            var limit = d.Geo switch { GeoKind.ActivePassive => Backbone.ApMs, GeoKind.ActiveActive => Backbone.AaMs, _ => double.MaxValue };
            var lat = route != null && route.Rtt < limit;
            var routes = d.Geo != GeoKind.ActiveActive || second != null;
            var grid = d.Geo != GeoKind.ActivePassive || c.CityDef.Country != CityDef.Country || Backbone.GridOperator(c.CityDef.Id) != Backbone.GridOperator(CityDef.Id);
            var gbps = route == null ? 0 : route.Links.Min(l => l.Capacity - l.UsedGbps);
            list.Add(new GeoOption(c, route, second, free, need, lat, routes, grid, gbps));
        }
        return list.OrderByDescending(o => o.Fits).ThenByDescending(o => o.Score).ThenBy(o => o.Route?.Rtt ?? 999).ToList();
    }

    /// <summary>The geo lines of a contract's checklist.</summary>
    void GeoReqs(Deal d, List<Req> list)
    {
        if (d.Geo == GeoKind.None || d.Mirror) return;
        var inv = CultureInfo.InvariantCulture;
        if (d.Geo == GeoKind.Edge)
        {
            var n = EdgeLocations;
            list.Add(new Req("req_geo_edges", n.ToString(), Backbone.EdgeSites.ToString(), n >= Backbone.EdgeSites ? ReqStatus.Ok : ReqStatus.Fail));
            return;
        }
        var best = GeoOptions(d).FirstOrDefault();
        list.Add(new Req("req_geo_site", best?.Route != null ? CampusCode(best.Site) : "-", "", best?.Route != null ? ReqStatus.Ok : ReqStatus.Fail));
        if (best?.Route == null) return;
        if (d.Geo is GeoKind.ActivePassive or GeoKind.ActiveActive)
            list.Add(new Req("req_geo_latency", best.Route.Rtt.ToString("0.0", inv) + " ms", "< " + (d.Geo == GeoKind.ActiveActive ? Backbone.AaMs : Backbone.ApMs).ToString("0", inv) + " ms", best.LatencyOk ? ReqStatus.Ok : ReqStatus.Fail));
        if (d.Geo == GeoKind.ActiveActive)
            list.Add(new Req("req_geo_routes", best.Second != null ? "2" : "1", "2", best.RoutesOk ? ReqStatus.Ok : ReqStatus.Fail));
        if (d.Geo == GeoKind.ActivePassive)
            list.Add(new Req("req_geo_grid", "", "", best.GridOk ? ReqStatus.Ok : ReqStatus.Fail));
        list.Add(new Req("req_geo_racks", best.FreeRacks.ToString(), best.Need.ToString(), best.FreeRacks >= best.Need ? ReqStatus.Ok : ReqStatus.Fail));
        var traffic = Backbone.Traffic(d.Geo, d.Racks);
        list.Add(new Req("req_geo_gbps", Math.Max(0, best.FreeGbps).ToString("0.#", inv) + " Gbit/s", traffic.ToString("0.#", inv) + " Gbit/s", best.FreeGbps >= traffic ? ReqStatus.Ok : ReqStatus.Warn));
    }

    /// <summary>On signing: the racks on the second campus are reserved for the customer.</summary>
    void GeoActivate(Deal d)
    {
        if (d.Mirror || d.Geo is GeoKind.None or GeoKind.Edge) return;
        var best = GeoOptions(d).FirstOrDefault();
        if (best?.Site == null) return;
        d.GeoCampus = best.Site.CampusId;
        best.Site.AddMirror(d, CampusId);
    }

    internal void AddMirror(Deal d, int campusId)
    {
        var m = MirrorTemplate(d, campusId);
        m.Id = NextId++;
        m.RackIds = FreeRacksFor(m, out _).Take(m.Racks).ToList();
        m.State = DealState.Active;
        m.StartDay = Day; m.EndDay = double.MaxValue; m.Served = 1; m.Satisfaction = 100;
        Deals.Add(m);
        Notes.Add(("msg_geo_mirror", $"{DisplayArg(d)}¦{CampusCode(CampusById(campusId))}"));
        Touch(false);
    }

    /// <summary>The copy on this campus of a geo contract, if it is here.</summary>
    public Deal MirrorFor(Deal d, int campusId) => Deals.FirstOrDefault(m => m.Mirror && m.MirrorOf == d.Id && m.MirrorCampus == campusId && m.State == DealState.Active);

    /// <summary>The contract a copy belongs to (on its own campus).</summary>
    public Deal OriginOf(Deal m) => m.Mirror ? CampusById(m.MirrorCampus)?.DealById(m.MirrorOf) : null;

    /// <summary>A copy follows its contract: it ends when the contract ends.</summary>
    bool MirrorDay(Deal m)
    {
        var origin = OriginOf(m);
        if (origin != null && origin.State == DealState.Active) return false;
        m.State = DealState.Ended; m.EndDay = Day; m.RackIds.Clear();
        return true;
    }

    /// <summary>
    /// How well a geo contract is served today: with a standby (active-passive) or a live second site (active-active) the
    /// customer keeps running when racks at home are down, as long as the route is up. A broken geo setup (no route, no copy,
    /// a full link) costs satisfaction even while the racks run.
    /// </summary>
    internal double GeoServed(Deal d, double served, out bool broken)
    {
        broken = false;
        if (d.Geo is GeoKind.None || d.Mirror) return served;
        if (d.Geo == GeoKind.Edge) { broken = EdgeLocations < Backbone.EdgeSites; return served; }
        var site = CampusById(d.GeoCampus);
        var mirror = site?.MirrorFor(d, CampusId);
        var route = site == null ? null : GeoRoute(site.CampusId);
        var full = route != null && route.Links.Any(l => l.UsedGbps > l.Capacity + 1e-9);
        broken = mirror == null || route == null || full || d.Geo == GeoKind.ActiveActive && SecondRoute(site.CampusId) == null;
        if (mirror == null || route == null) return served;
        // failover: active-passive loses a few minutes while the standby starts, active-active nothing
        return d.Geo switch
        {
            GeoKind.ActivePassive => Math.Max(served, mirror.Served * 0.98),
            GeoKind.ActiveActive => Math.Max(served, mirror.Served),
            _ => served,
        };
    }

    internal void GeoWarn(Deal d, bool broken, double primary)
    {
        if (broken)
        {
            d.Satisfaction = Math.Max(0, d.Satisfaction - 1.5);
            if (Day - d.GeoWarnDay >= 7) { d.GeoWarnDay = Day; Notes.Add(("msg_geo_broken", DisplayArg(d))); }
        }
        else if (primary < 0.999 && d.Served >= 0.97 && Day - d.GeoWarnDay >= 1)
        {
            // the second site carried the customer: worth a note (and the reason they pay for it)
            d.GeoWarnDay = Day;
            Notes.Add(("msg_geo_failover", $"{DisplayArg(d)}¦{CampusCode(CampusById(d.GeoCampus))}"));
        }
    }

    /// <summary>Geo contracts of every campus (for the backbone screen).</summary>
    [JsonIgnore] public IEnumerable<(GameState site, Deal deal)> GeoContracts =>
        AllCampuses.SelectMany(c => c.Deals.Where(d => d.State == DealState.Active && d.Geo != GeoKind.None && !d.Mirror).Select(d => (c, d)));
}
