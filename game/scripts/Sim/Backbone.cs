using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>How a backbone link between two campuses is built (multi-site phase M3).</summary>
public enum LinkKind
{
    /// <summary>A wavelength rented from a carrier: quick, 10 or 100 Gbit, over the carrier's network (detours and nodes).</summary>
    Wave,
    /// <summary>Rented dark fiber with your own DWDM cabinets in both MMRs: 400G channels, still over the carrier's ducts.</summary>
    DarkFiber,
    /// <summary>Your own trench: slow and dear, the shortest route, and spare fibers let to carriers.</summary>
    OwnRoute,
}

public enum LinkState { Ordered, Digging, Live }

/// <summary>A link between two own campuses (by campus id). Owned by the company: the list lives on the HQ.</summary>
public class BackboneLink
{
    public int Id { get; set; }
    public int A { get; set; }
    public int B { get; set; }
    public LinkKind Kind { get; set; }
    public LinkState State { get; set; }
    /// <summary>Wave: 10 or 100 Gbit. DarkFiber/OwnRoute: lit 400G channels.</summary>
    public int Gbps { get; set; }
    public int Channels { get; set; }
    /// <summary>Route length in km (fixed when ordered) and the DWDM/ROADM nodes on the way, both ends included.</summary>
    public double Km { get; set; }
    public int Nodes { get; set; }
    /// <summary>Cities the route runs through (rented links follow the carriers' long-haul network).</summary>
    public List<string> Via { get; set; } = new();
    /// <summary>Game day the link goes live (ordered links) and km dug so far (own route).</summary>
    public double ReadyDay { get; set; }
    public double DugKm { get; set; }
    public double OrderedDay { get; set; }
    /// <summary>Gbit/s of geo traffic on the link yesterday (for the map and the cards).</summary>
    public double UsedGbps { get; set; }

    [JsonIgnore] public bool Live => State == LinkState.Live;
    [JsonIgnore] public double Capacity => Kind == LinkKind.Wave ? Gbps : Channels * Backbone.ChannelGbps;
    /// <summary>Round-trip time in ms: 2 x route-km x 5 µs + 0.2 ms per node.</summary>
    [JsonIgnore] public double RttMs => Backbone.Rtt(Km, Nodes);
    [JsonIgnore] public double Progress => State == LinkState.Live ? 1 : Kind == LinkKind.OwnRoute ? (Km <= 0 ? 1 : Math.Clamp(DugKm / Km, 0, 1)) : 0;
    public bool Joins(int campus) => A == campus || B == campus;
    public int Other(int campus) => A == campus ? B : A;
    public bool Between(int a, int b) => A == a && B == b || A == b && B == a;
}

/// <summary>What a link would be if you ordered it now: route, latency, money, time.</summary>
public record LinkQuote(LinkKind Kind, double Km, int Nodes, List<string> Via, long Setup, double MonthlyCost, double MonthlyIncome, int Days, double Gbps)
{
    public double Rtt => Backbone.Rtt(Km, Nodes);
}

/// <summary>Products a customer can buy over two or more of your locations (multi-site phase M3).</summary>
public enum GeoKind { None, Backup, ActivePassive, ActiveActive, Edge }

/// <summary>A path over the backbone from one campus to another: links, total km and latency.</summary>
public record GeoPath(List<BackboneLink> Links, double Rtt)
{
    public double Km => Links.Sum(l => l.Km);
}

/// <summary>Rules and numbers of the backbone and the geo products.</summary>
public static class Backbone
{
    /// <summary>One way light in fiber: 5 µs per km; every DWDM/ROADM node adds 0.2 ms round trip.</summary>
    public const double UsPerKm = 5, MsPerNode = 0.2;
    public const double ChannelGbps = 400;
    public const int MaxChannels = 96;
    /// <summary>
    /// A rented route follows the carriers' long-haul network with detours (at least 1.5 x the straight line, or 1.25 x the
    /// carriers' own city-to-city route); an own trench follows the motorway: 1.3 x the straight line.
    /// </summary>
    public const double RentedFactor = 1.5, CarrierFactor = 1.25, OwnFactor = 1.3;

    // money and time (euros)
    public const long WaveSetup = 25_000;
    public const double Wave10PerKm = 15, Wave100PerKm = 45;
    public const int WaveDays = 14;
    public const long DwdmKit = 180_000, ChannelCost = 25_000;
    public const double DarkPerKm = 20;
    public const int DarkDays = 45;
    public const long DigPerKm = 55_000;
    public const double DigKmPerDay = 3, OwnUpkeepPerKm = 3, OwnLeasePerKm = 12;

    // geo products
    public const double ApMs = 10, AaMs = 3;
    public const int EdgeSites = 3;
    public static double Rtt(double km, int nodes) => 2 * km * UsPerKm / 1000 + MsPerNode * nodes;

    public static double PriceFactor(GeoKind g) => g switch
    {
        GeoKind.Backup => 1.15,
        GeoKind.ActivePassive => 1.35,
        GeoKind.ActiveActive => 1.6,
        GeoKind.Edge => 1 + 0.1 * EdgeSites,
        _ => 1,
    };

    /// <summary>Racks the customer also takes at the second location.</summary>
    public static int MirrorRacks(GeoKind g, int racks) => g switch
    {
        GeoKind.Backup => Math.Max(1, (int)Math.Ceiling(racks / 4.0)),
        GeoKind.ActivePassive or GeoKind.ActiveActive => racks,
        _ => 0,
    };

    /// <summary>Gbit/s of replication between the two locations.</summary>
    public static double Traffic(GeoKind g, int racks) => g switch
    {
        GeoKind.Backup => 0.1 * racks,
        GeoKind.ActivePassive => 0.25 * racks,
        GeoKind.ActiveActive => 0.8 * racks,
        _ => 0,
    };

    public static string Key(GeoKind g) => "geo_" + g.ToString().ToLowerInvariant();

    /// <summary>The fictional grid operator of a city (a DR site must not share one with the main site, or be in another country).</summary>
    public static string GridOperator(string city) => city switch
    {
        "amsterdam" or "middenmeer" => "Amstelnet",
        "eemshaven" => "Noordnet",
        "rotterdam" => "Deltanet",
        _ => "grid_" + Cities.Get(city).Country,
    };

    /// <summary>Straight-line km between two campuses: between the cities, or between the plots in one city.</summary>
    public static double Direct(GameState a, GameState b)
    {
        var ca = a.CityDef; var cb = b.CityDef;
        if (ca.Id != cb.Id) return Cities.Km(ca, cb);
        double ax = a.PlotDef?.X ?? 0, ay = a.PlotDef?.Y ?? 0, bx = b.PlotDef?.X ?? 0, by = b.PlotDef?.Y ?? 0;
        return Math.Max(3, Plots.Km(ax, ay, bx, by));
    }

    /// <summary>The carriers' long-haul route between two cities: cities on the way and its length (Dijkstra over <see cref="Plots.FiberLinks"/>).</summary>
    public static (List<string> via, double km) CarrierRoute(string from, string to)
    {
        if (from == to) return (new List<string> { from }, 0);
        var dist = Cities.All.ToDictionary(c => c.Id, _ => double.MaxValue);
        var prev = new Dictionary<string, string>();
        var open = new HashSet<string>(dist.Keys);
        dist[from] = 0;
        while (open.Count > 0)
        {
            var u = open.OrderBy(x => dist[x]).First();
            open.Remove(u);
            if (u == to || dist[u] == double.MaxValue) break;
            foreach (var (a, b) in Plots.FiberLinks)
            {
                var v = a == u ? b : b == u ? a : null;
                if (v == null || !open.Contains(v)) continue;
                var d = dist[u] + Cities.Km(Cities.Get(u), Cities.Get(v));
                if (d < dist[v]) { dist[v] = d; prev[v] = u; }
            }
        }
        if (dist[to] == double.MaxValue) return (new List<string> { from, to }, Cities.Km(Cities.Get(from), Cities.Get(to)));
        var path = new List<string> { to };
        while (path[^1] != from) path.Add(prev[path[^1]]);
        path.Reverse();
        return (path, dist[to]);
    }

    /// <summary>What a link between two campuses would be, per kind.</summary>
    public static LinkQuote Quote(GameState a, GameState b, LinkKind kind, int gbps = 10)
    {
        var direct = Direct(a, b);
        if (kind == LinkKind.OwnRoute)
        {
            var km = Math.Round(direct * OwnFactor, 1);
            return new LinkQuote(kind, km, 2, new List<string> { a.CityDef.Id, b.CityDef.Id }, (long)Math.Round(km * DigPerKm / 1000) * 1000 + DwdmKit,
                km * OwnUpkeepPerKm, km * OwnLeasePerKm, (int)Math.Ceiling(km / DigKmPerDay), 2 * ChannelGbps);
        }
        var (via, carrierKm) = CarrierRoute(a.CityDef.Id, b.CityDef.Id);
        var rented = Math.Round(Math.Max(direct * RentedFactor, (carrierKm + (a.CityDef.Id == b.CityDef.Id ? direct : 0)) * CarrierFactor), 1);
        if (kind == LinkKind.Wave)
            // a wavelength passes the carrier's ROADM in every city on the way
            return new LinkQuote(kind, rented, 2 + Math.Max(0, via.Count - 2), via, WaveSetup, rented * (gbps >= 100 ? Wave100PerKm : Wave10PerKm), 0, WaveDays, gbps >= 100 ? 100 : 10);
        return new LinkQuote(kind, rented, 2, via, DwdmKit, rented * DarkPerKm, 0, DarkDays, 2 * ChannelGbps);
    }

    /// <summary>Research a link kind needs first (null = none).</summary>
    public static string Needs(LinkKind kind) => kind switch { LinkKind.DarkFiber => "net_dwdm", LinkKind.OwnRoute => "net_darkfiber", _ => null };
}

/// <summary>The company's backbone: links between own campuses, ordered and run by the network team (no micromanagement).</summary>
public partial class GameState
{
    /// <summary>Backbone links of the company (on the HQ; branches read the HQ's list).</summary>
    public List<BackboneLink> Links { get; set; } = new();
    [JsonIgnore] public List<BackboneLink> BackboneLinks => Head.Links;

    /// <summary>The geo product of a contract and, on the second location, the contract it copies.</summary>
    public GameState CampusById(int id) => AllCampuses.FirstOrDefault(c => c.CampusId == id);

    public BackboneLink LinkBetween(int a, int b, LinkKind kind) => BackboneLinks.FirstOrDefault(l => l.Kind == kind && l.Between(a, b));

    public string CanOrderLink(GameState a, GameState b, LinkKind kind)
    {
        var hq = Head;
        if (a == null || b == null || ReferenceEquals(a, b)) return "msg_nothing_changed";
        if (LinkBetween(a.CampusId, b.CampusId, kind) != null) return "msg_link_exists";
        if (!hq.Has(Exec.Network)) return "msg_link_needs_network";
        if (Backbone.Needs(kind) is { } r && !hq.Done(r)) return "msg_link_research";
        if (!hq.CanAfford(Backbone.Quote(a, b, kind).Setup)) return "msg_no_money";
        return null;
    }

    /// <summary>Order a link: a wavelength or dark fiber is delivered after a lead time; an own route is dug km by km.</summary>
    public BackboneLink OrderLink(GameState a, GameState b, LinkKind kind, int gbps, out string why)
    {
        why = CanOrderLink(a, b, kind);
        if (why != null) return null;
        var hq = Head;
        var q = Backbone.Quote(a, b, kind, gbps);
        if (!hq.Creative.UnlimitedMoney) { hq.Money -= q.Setup; hq.Book("cost_backbone", -q.Setup); }
        var l = new BackboneLink
        {
            Id = hq.NextId++, A = Math.Min(a.CampusId, b.CampusId), B = Math.Max(a.CampusId, b.CampusId), Kind = kind,
            State = kind == LinkKind.OwnRoute ? LinkState.Digging : LinkState.Ordered, Km = q.Km, Nodes = q.Nodes, Via = q.Via,
            Gbps = kind == LinkKind.Wave ? (int)q.Gbps : 0, Channels = kind == LinkKind.Wave ? 0 : 2,
            OrderedDay = hq.Day, ReadyDay = hq.Day + (hq.Creative.InstantBuild ? 0 : q.Days),
        };
        if (hq.Creative.InstantBuild) { l.State = LinkState.Live; l.DugKm = l.Km; }
        hq.Links.Add(l);
        hq.Notes.Add(("msg_link_ordered", $"{LinkName(l)}¦{(int)Math.Ceiling(l.ReadyDay - hq.Day)}"));
        hq.Touch(false);
        return l;
    }

    /// <summary>"AMS-1 ↔ EEM-1": the campus codes of both ends.</summary>
    public string LinkName(BackboneLink l) => $"{CampusCode(CampusById(l.A))} ↔ {CampusCode(CampusById(l.B))}";

    /// <summary>A short code for a campus on posts and labels: the first three letters of its city and its number in that city.</summary>
    public string CampusCode(GameState c)
    {
        if (c == null) return "?";
        var city = c.City ?? Cities.Home;
        var n = AllCampuses.Where(x => (x.City ?? Cities.Home) == city).OrderBy(x => x.CampusId).ToList().IndexOf(c) + 1;
        return city.Substring(0, 3).ToUpperInvariant() + "-" + Math.Max(1, n);
    }

    /// <summary>A wavelength from 10 to 100 Gbit, or one more 400G channel on dark fiber / an own route.</summary>
    public long UpgradeCost(BackboneLink l) => l.Kind == LinkKind.Wave ? (l.Gbps >= 100 ? 0 : Backbone.WaveSetup) : Backbone.ChannelCost;

    public string CanUpgradeLink(BackboneLink l)
    {
        if (l == null || !BackboneLinks.Contains(l)) return "msg_nothing_changed";
        if (l.Kind == LinkKind.Wave ? l.Gbps >= 100 : l.Channels >= Backbone.MaxChannels) return "msg_link_max";
        if (!Head.CanAfford(UpgradeCost(l))) return "msg_no_money";
        return null;
    }

    public string UpgradeLink(BackboneLink l)
    {
        var why = CanUpgradeLink(l);
        if (why != null) return why;
        var hq = Head;
        var cost = UpgradeCost(l);
        if (!hq.Creative.UnlimitedMoney) { hq.Money -= cost; hq.Book("cost_backbone", -cost); }
        if (l.Kind == LinkKind.Wave) l.Gbps = 100; else l.Channels++;
        hq.Touch(false);
        return null;
    }

    /// <summary>End a rented link (an own route stays yours). Contracts that need it start to suffer.</summary>
    public string EndLink(BackboneLink l)
    {
        if (l == null || !BackboneLinks.Contains(l) || l.Kind == LinkKind.OwnRoute && l.Live) return "msg_nothing_changed";
        Head.Links.Remove(l);
        Head.Touch(false);
        return null;
    }

    public double LinkMonthlyCost(BackboneLink l) => l.Kind switch
    {
        LinkKind.Wave => l.Km * (l.Gbps >= 100 ? Backbone.Wave100PerKm : Backbone.Wave10PerKm),
        LinkKind.DarkFiber => l.Km * Backbone.DarkPerKm,
        _ => l.Live ? l.Km * Backbone.OwnUpkeepPerKm : 0,
    };

    public double LinkMonthlyIncome(BackboneLink l) => l.Kind == LinkKind.OwnRoute && l.Live ? l.Km * Backbone.OwnLeasePerKm : 0;

    [JsonIgnore] public double BackboneCostPerMonth => BackboneLinks.Sum(LinkMonthlyCost);
    [JsonIgnore] public double BackboneIncomePerMonth => BackboneLinks.Sum(LinkMonthlyIncome);

    /// <summary>One day of the backbone on the HQ: deliveries, the dig crews and the traffic on every link.</summary>
    void BackboneDay(int day)
    {
        if (Branch || Links.Count == 0) return;
        foreach (var l in Links.ToList())
        {
            if (CampusById(l.A) == null || CampusById(l.B) == null) { Links.Remove(l); continue; }
            if (l.State == LinkState.Ordered && Day >= l.ReadyDay) Live(l);
            else if (l.State == LinkState.Digging)
            {
                // the crews dig a little slower in deep winter
                var winter = Date.Month is 1 or 2 or 12 ? 0.7 : 1;
                l.DugKm = Math.Min(l.Km, l.DugKm + Backbone.DigKmPerDay * winter);
                if (l.DugKm >= l.Km - 1e-6) Live(l);
            }
        }
        // replication traffic of all geo contracts over the links they use
        foreach (var l in Links) l.UsedGbps = 0;
        foreach (var c in AllCampuses)
            foreach (var d in c.Deals.Where(d => d.State == DealState.Active && d.Geo is GeoKind.Backup or GeoKind.ActivePassive or GeoKind.ActiveActive))
                if (c.GeoRoute(d.GeoCampus) is { } path)
                    foreach (var l in path.Links) l.UsedGbps += Backbone.Traffic(d.Geo, d.Racks);
        foreach (var l in Links.Where(l => l.Live && l.UsedGbps > l.Capacity + 1e-9))
            if (day % 7 == 0) Notes.Add(("msg_link_full", LinkName(l)));
    }

    void Live(BackboneLink l)
    {
        l.State = LinkState.Live;
        l.DugKm = l.Km;
        Notes.Add(("msg_link_live", $"{LinkName(l)}¦{l.RttMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}"));
        if (l.Kind == LinkKind.OwnRoute) AddNews("news_you_backbone", $"{Options.Company}¦{LinkName(l)}", 2);
        // the network team puts a DWDM cabinet in the MMR at both ends
        if (l.Kind != LinkKind.Wave)
            foreach (var c in new[] { CampusById(l.A), CampusById(l.B) }) c?.PlaceDwdm();
        Touch(false);
    }

    // ---------------- routes over the backbone ----------------
    /// <summary>The fastest live route from this campus to another (Dijkstra on latency; 0.2 ms extra per campus passed).</summary>
    public GeoPath GeoRoute(int to, ICollection<BackboneLink> skip = null)
    {
        if (to == CampusId || to <= 0) return null;
        var links = BackboneLinks.Where(l => l.Live && (skip == null || !skip.Contains(l))).ToList();
        var best = new Dictionary<int, (double rtt, BackboneLink via, int from)> { [CampusId] = (0, null, 0) };
        var open = new HashSet<int> { CampusId };
        var done = new HashSet<int>();
        while (open.Count > 0)
        {
            var u = open.OrderBy(x => best[x].rtt).First();
            open.Remove(u); done.Add(u);
            if (u == to) break;
            foreach (var l in links.Where(l => l.Joins(u)))
            {
                var v = l.Other(u);
                if (done.Contains(v)) continue;
                var r = best[u].rtt + l.RttMs + (u == CampusId ? 0 : Backbone.MsPerNode);
                if (!best.TryGetValue(v, out var cur) || r < cur.rtt) { best[v] = (r, l, u); open.Add(v); }
            }
        }
        if (!best.ContainsKey(to)) return null;
        var path = new List<BackboneLink>();
        for (var n = to; n != CampusId; n = best[n].from) path.Add(best[n].via);
        path.Reverse();
        return new GeoPath(path, best[to].rtt);
    }

    /// <summary>A second route that shares no link with the fastest one (active-active wants two separate routes).</summary>
    public GeoPath SecondRoute(int to)
    {
        var first = GeoRoute(to);
        return first == null ? null : GeoRoute(to, first.Links);
    }

    /// <summary>Own campuses and managed locations with own fiber that count as edge locations for this campus.</summary>
    public int EdgeLocations => AllCampuses.Count(c => c != this && GeoRoute(c.CampusId) != null) + Head.Sites.Count(x => x.Linked && x.Built && x.Kind != SiteKind.Office);

    /// <summary>Is the company ready to sell geo products from this campus (another campus over a live link)?</summary>
    [JsonIgnore] public bool GeoReady => AllCampuses.Any(c => c != this && GeoRoute(c.CampusId) != null);

    /// <summary>DWDM cabinets this campus needs: one per dark-fiber or own-route link that is live here.</summary>
    [JsonIgnore] public int DwdmNeeded => BackboneLinks.Count(l => l.Live && l.Kind != LinkKind.Wave && l.Joins(CampusId));

    /// <summary>The network team puts the DWDM / DCI cabinets in the first finished MMR (along the wall, delivered and fitted as usual).</summary>
    public int PlaceDwdm()
    {
        var have = Objects.Count(o => o.Kind == ObjKind.Dwdm);
        var need = DwdmNeeded - have;
        if (need <= 0) return 0;
        var mmr = Rooms.Where(r => r.Type == RoomType.MeetMe && r.Stage == Stage.Done).OrderBy(r => r.Id).FirstOrDefault();
        if (mmr == null) return 0;
        var placed = PlaceInHall(mmr, ObjKind.Dwdm, need);
        if (placed > 0) Notes.Add(("msg_dwdm_placed", placed.ToString()));
        return placed;
    }
}
