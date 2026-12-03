using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>What a plot is: a tight plot in town near the exchange, a business park at the edge, or open land far out.</summary>
public enum PlotKind { City, Park, Greenfield }

/// <summary>A grid substation near a city (fictional): free capacity in MVA and how many places the grid operator's queue is longer there.</summary>
public record SubstationDef(string Name, double X, double Y, int FreeMva, int Queue);

/// <summary>A carrier's fiber route through a city: a straight line through the centre at an angle, shifted sideways by <c>Shift</c> km.</summary>
public record FiberRouteDef(int Carrier, double Angle, double Shift);

/// <summary>A rival's campus on the map (fictional).</summary>
public record RivalSiteDef(int Rival, string City, double X, double Y);

/// <summary>
/// A plot for sale in a real city (multi-site phase M2). Name, operator and position are made up; the city and its distances are
/// real. X/Y are kilometres east/north of the city centre. Everything else (grid, fiber, exchange) follows from the map around it.
/// </summary>
public record PlotDef(string Id, string City, string Name, PlotKind Kind, int Size, double X, double Y, double Land)
{
    public CityDef CityDef => Cities.Get(City);
    public CityMap Map => Plots.MapOf(City);
    /// <summary>The substation the plot connects to: the nearest one.</summary>
    public SubstationDef Substation => Map.Substations.OrderBy(s => Plots.Km(X, Y, s.X, s.Y)).First();
    public double SubstationKm => Plots.Km(X, Y, Substation.X, Substation.Y);
    /// <summary>The highest grid level (<see cref="Catalog.GridLevels"/>) the substation can give.</summary>
    public int GridMax => Plots.GridMaxFor(Substation.FreeMva);
    /// <summary>Extra places in the grid operator's queue on top of the normal queue.</summary>
    public int Queue => Substation.Queue + (SubstationKm > 6 ? 1 : 0);
    public double IxKm => Plots.Km(X, Y, Map.IxX, Map.IxY);
    /// <summary>Carriers whose fiber passes within <see cref="Plots.NearKm"/>: they deliver at the normal speed and price.</summary>
    public int[] Carriers => Map.Routes.Where(r => Plots.RouteKm(Map, r, X, Y) <= Plots.NearKm).Select(r => r.Carrier).Distinct().OrderBy(c => c).ToArray();
    public bool Near(int carrier) => Catalog.Carriers[carrier].Ix ? IxKm <= Plots.NearKm * 2 : Carriers.Contains(carrier);
    public long LandCost => (long)Math.Round(Size * (double)Size * Countries.LandPricePerM2 * CityDef.Land * Land / 1000) * 1000;
    public long Cost => LandCost + Cities.SetupCost;
    public string KindKey => "plot_kind_" + Kind.ToString().ToLowerInvariant();

    /// <summary>Extra delivery days for a carrier here: <see cref="Plots.FarDays"/> for a far route, a day per 2 km to the exchange.</summary>
    public int ExtraDays(int carrier)
    {
        if (carrier < 0 || carrier >= Catalog.Carriers.Length) return 0;
        if (Catalog.Carriers[carrier].Ix) return (int)Math.Ceiling(IxKm / Plots.IxKmPerDay);
        return Near(carrier) ? 0 : Plots.FarDays;
    }

    /// <summary>Extra money for a carrier whose route does not pass: it digs from its nearest route (at least 1 km).</summary>
    public long ExtraCost(int carrier)
    {
        if (carrier < 0 || carrier >= Catalog.Carriers.Length || Catalog.Carriers[carrier].Ix || Near(carrier)) return 0;
        var km = Map.Routes.Where(r => r.Carrier == carrier).Select(r => Plots.RouteKm(Map, r, X, Y)).DefaultIfEmpty(15).Min();
        return (long)Math.Round(Math.Max(1, km) * Plots.FarCostPerKm / 1000) * 1000;
    }
}

/// <summary>The fictional network around a real city: the internet exchange, substations and carrier routes.</summary>
public record CityMap(string City, string Ix, double IxX, double IxY, SubstationDef[] Substations, FiberRouteDef[] Routes);

/// <summary>Plots for sale, substations, exchanges and fiber routes per city (multi-site phase M2).</summary>
public static class Plots
{
    /// <summary>A carrier counts as near when its route passes within this distance (km).</summary>
    public const double NearKm = 2.5;
    /// <summary>A carrier that is not near digs to you: extra days and extra money per km.</summary>
    public const int FarDays = 45;
    public const long FarCostPerKm = 60_000;
    /// <summary>The exchange: a port takes a day longer per 2 km of distance.</summary>
    public const double IxKmPerDay = 2;

    public static double Km(double x1, double y1, double x2, double y2) => Math.Sqrt((x1 - x2) * (x1 - x2) + (y1 - y2) * (y1 - y2));

    public static int GridMaxFor(int mva) => mva >= 50 ? 3 : mva >= 20 ? 2 : 1;

    /// <summary>Both ends of a route: a straight line through the city (shifted sideways), 30 km either side.</summary>
    public static (double x1, double y1, double x2, double y2) RouteLine(CityMap m, FiberRouteDef r)
    {
        var a = r.Angle * Math.PI / 180;
        double dx = Math.Cos(a), dy = Math.Sin(a);
        double cx = -dy * r.Shift, cy = dx * r.Shift;
        return (cx - dx * 30, cy - dy * 30, cx + dx * 30, cy + dy * 30);
    }

    public static double RouteKm(CityMap m, FiberRouteDef r, double x, double y)
    {
        var (x1, y1, x2, y2) = RouteLine(m, r);
        double vx = x2 - x1, vy = y2 - y1;
        var t = Math.Clamp(((x - x1) * vx + (y - y1) * vy) / (vx * vx + vy * vy), 0, 1);
        return Km(x, y, x1 + vx * t, y1 + vy * t);
    }

    static SubstationDef S(string n, double x, double y, int mva, int q = 0) => new(n, x, y, mva, q);
    static FiberRouteDef F(int c, double angle, double shift = 0) => new(c, angle, shift);

    public static readonly CityMap[] Maps =
    {
        new("amsterdam", "AMS-IX Noord", -2, 0.5, new[] { S("Westpoort 150 kV", -9, 2, 12, 3), S("Diemen 380 kV", 6, -4, 60, 2), S("Haarlemmermeer 150 kV", -14, -8, 25, 2) }, new[] { F(0, 15, 3.9), F(1, 75, -6.1), F(2, -35, -2.2), F(3, 140, 14.2) }),
        new("middenmeer", "Kop-IX", -24, -12, new[] { S("Middenmeer 380 kV", 1, -2, 150, 0), S("Wieringermeer 150 kV", -4, 6, 40, 0) }, new[] { F(1, 95, -1.9), F(0, 60, -6.7), F(2, 120, 1.7) }),
        new("eemshaven", "Noord-IX", -28, -25, new[] { S("Eemshaven Oudeschip 380 kV", 1, 0, 200, 0), S("Delfzijl 110 kV", 4, -9, 30, 1) }, new[] { F(0, 40, -0.1), F(3, 55, -0.8), F(1, 80, -4.3) }),
        new("rotterdam", "Maas-IX", 1, 1, new[] { S("Botlek 380 kV", -13, -2, 45, 1), S("Krimpen 380 kV", 9, 1, 30, 2), S("Waalhaven 150 kV", -3, -2, 10, 3) }, new[] { F(0, 0, 2.0), F(2, 60, 1.0), F(1, -20, -5.0), F(3, 100, -0.8) }),
        new("brussels", "BNIX Zaventem", 7, 3, new[] { S("Machelen 380 kV", 4, 6, 35, 1), S("Drogenbos 150 kV", -5, -6, 15, 2), S("Bruegel 380 kV", 9, -11, 60, 0) }, new[] { F(0, 30, 0.6), F(3, 110, -7.3), F(2, -10, -1.5) }),
        new("frankfurt", "Main-IX", 0.5, 0.5, new[] { S("Kelsterbach 380 kV", -9, -2, 25, 3), S("Hanau 380 kV", 14, 0, 70, 1), S("Offenbach 110 kV", 6, -1, 12, 4) }, new[] { F(0, 5, -0.3), F(1, 35, 3.3), F(2, -30, 1.5), F(3, 90, -14.0) }),
        new("paris", "Seine-IX", 2, 2, new[] { S("Saint-Denis 225 kV", 1, 8, 20, 3), S("Marcoussis 400 kV", -6, -22, 90, 1), S("Villejust 225 kV", -2, -15, 40, 2) }, new[] { F(0, 80, -0.8), F(3, 20, 5.9), F(2, 110, 8.3), F(1, 160, -2.6) }),
        new("dublin", "Liffey-IX", 1, 0.5, new[] { S("Finglas 220 kV", -2, 6, 10, 4), S("Grange Castle 220 kV", -13, -3, 30, 3), S("Kildare 400 kV", -30, -14, 80, 1) }, new[] { F(0, 15, -0.6), F(3, -20, 0.9), F(1, 70, 9.9) }),
        new("copenhagen", "Øresund-IX", 1, -1, new[] { S("Avedøre 400 kV", -5, -6, 50, 1), S("Ishøj 132 kV", -15, -9, 25, 0), S("Hovegård 400 kV", -18, 14, 90, 0) }, new[] { F(1, 30, -2.1), F(0, -40, -2.9), F(3, 90, 4.0) }),
        new("stockholm", "Norr-IX", -1, 8, new[] { S("Hagby 400 kV", 0, 14, 60, 1), S("Upplands Väsby 220 kV", -2, 22, 90, 0), S("Bredäng 220 kV", -7, -5, 20, 2) }, new[] { F(1, 80, 3.9), F(0, 30, 5.7), F(2, 120, -3.8) }),
        new("madrid", "Meseta-IX", 0, 1, new[] { S("San Sebastián de los Reyes 400 kV", 2, 14, 60, 1) }, new[] { F(0, 45), F(3, 100) }),
    };

    static PlotDef P(string city, int n, string name, PlotKind k, int size, double x, double y, double land) => new($"{city}-{n}", city, name, k, size, x, y, land);

    /// <summary>Two to four plots per city of the regional map (none in Madrid, which is only there for managed sites).</summary>
    public static readonly PlotDef[] All =
    {
        P("amsterdam", 1, "Havenrand Kavel 7", PlotKind.City, 64, -7, 2.2, 1.25),
        P("amsterdam", 2, "Gaasperpoort Oost", PlotKind.Park, 96, 5, -5, 0.95),
        P("amsterdam", 3, "Polderweg Schiphol-Zuid", PlotKind.Park, 96, -12, -8.5, 1.0),
        P("middenmeer", 1, "Agriport Noordkavel", PlotKind.Park, 128, 2, -1, 1.0),
        P("middenmeer", 2, "Wieringer Akker", PlotKind.Greenfield, 128, -6, 7, 0.75),
        P("eemshaven", 1, "Zeehavenkavel 3", PlotKind.Park, 128, 2, 1.5, 1.0),
        P("eemshaven", 2, "Oostpolder Kwelder", PlotKind.Greenfield, 128, 7, -3, 0.7),
        P("eemshaven", 3, "Delfzijl Chemiepark-West", PlotKind.Park, 96, 3, -8, 0.9),
        P("rotterdam", 1, "Merwe Kade 12", PlotKind.City, 64, 0, 2, 1.3),
        P("rotterdam", 2, "Botlek Datapark", PlotKind.Park, 96, -12, -1, 0.85),
        P("rotterdam", 3, "Nesselande Veld", PlotKind.Greenfield, 128, 9, 6, 0.8),
        P("brussels", 1, "Zaventem Airport Park", PlotKind.Park, 96, 6, 5, 1.0),
        P("brussels", 2, "Anderlecht Kanaalzone", PlotKind.City, 64, -3, -1, 1.2),
        P("brussels", 3, "Bruegel Veld", PlotKind.Greenfield, 128, 10, -12, 0.7),
        P("frankfurt", 1, "Ostend Hafenblock", PlotKind.City, 64, 3, 0, 1.3),
        P("frankfurt", 2, "Kelsterbach Süd", PlotKind.Park, 96, -10, -3, 1.0),
        P("frankfurt", 3, "Hanau Mainfeld", PlotKind.Park, 128, 14, 1.5, 0.85),
        P("frankfurt", 4, "Seligenstadt Acker", PlotKind.Greenfield, 128, 20, -8, 0.65),
        P("paris", 1, "Plaine-Saint-Denis Îlot 4", PlotKind.City, 64, 2, 7, 1.3),
        P("paris", 2, "Courtabœuf Parc", PlotKind.Park, 96, -3, -16, 0.9),
        P("paris", 3, "Marcoussis Plateau", PlotKind.Greenfield, 128, -7, -24, 0.7),
        P("dublin", 1, "Docklands Quay 9", PlotKind.City, 64, 2.5, 0, 1.3),
        P("dublin", 2, "Grange Business Park", PlotKind.Park, 96, -12, -4, 1.0),
        P("dublin", 3, "Kildare Bog Edge", PlotKind.Greenfield, 128, -28, -12, 0.6),
        P("copenhagen", 1, "Avedøre Holme", PlotKind.Park, 96, -4, -7, 1.0),
        P("copenhagen", 2, "Høje Taastrup Mark", PlotKind.Greenfield, 128, -17, 1, 0.75),
        P("copenhagen", 3, "Sydhavn Kaj", PlotKind.City, 64, -1, -3, 1.25),
        P("stockholm", 1, "Kista Norra", PlotKind.City, 64, -2, 11, 1.2),
        P("stockholm", 2, "Väsby Skogsgläntan", PlotKind.Greenfield, 128, -1, 21, 0.7),
        P("stockholm", 3, "Bromma Verkstad", PlotKind.Park, 96, -8, 2, 1.0),
    };

    /// <summary>Rival campuses on the map, per rival in the order of <see cref="Market.RivalNames"/>.</summary>
    public static readonly RivalSiteDef[] RivalSites =
    {
        new(0, "amsterdam", 2, -6), new(0, "frankfurt", -4, 3), new(0, "dublin", 4, -3),
        new(1, "rotterdam", -6, -2), new(1, "brussels", 3, -2), new(1, "paris", 6, 5),
        new(2, "eemshaven", 4, 3), new(2, "amsterdam", -10, 5), new(2, "copenhagen", 3, 4),
        new(3, "dublin", -6, 3), new(3, "middenmeer", 3, 2), new(3, "stockholm", 4, 9),
        new(4, "frankfurt", 9, -4), new(4, "amsterdam", 8, 1), new(4, "paris", -4, 10),
    };

    /// <summary>Long-haul links between cities on the Europe view: power (380/400 kV) and fiber.</summary>
    public static readonly (string a, string b)[] PowerLinks =
    {
        ("eemshaven", "middenmeer"), ("middenmeer", "amsterdam"), ("amsterdam", "rotterdam"), ("rotterdam", "brussels"), ("brussels", "paris"),
        ("brussels", "frankfurt"), ("eemshaven", "frankfurt"), ("frankfurt", "copenhagen"), ("copenhagen", "stockholm"), ("paris", "madrid"),
    };
    public static readonly (string a, string b)[] FiberLinks =
    {
        ("amsterdam", "middenmeer"), ("middenmeer", "eemshaven"), ("amsterdam", "rotterdam"), ("rotterdam", "brussels"), ("brussels", "paris"),
        ("amsterdam", "frankfurt"), ("brussels", "frankfurt"), ("amsterdam", "dublin"), ("amsterdam", "copenhagen"), ("eemshaven", "copenhagen"),
        ("copenhagen", "stockholm"), ("frankfurt", "paris"), ("paris", "madrid"), ("dublin", "paris"),
    };

    public static CityMap MapOf(string city) => Maps.FirstOrDefault(m => m.City == city) ?? Maps[0];
    public static PlotDef Get(string id) => id == null ? null : All.FirstOrDefault(p => p.Id == id);
    public static IEnumerable<PlotDef> In(string city) => All.Where(p => p.City == city);

    /// <summary>The rival campuses that exist in this game: only rivals still in business, and only as many as they have sites.</summary>
    public static IEnumerable<(RivalSiteDef site, Competitor rival)> Rivals(GameState hq)
    {
        if (!hq.Options.AiCompetitors) yield break;
        foreach (var c in hq.Rivals)
        {
            var mine = RivalSites.Where(r => r.Rival == c.Id % Market.RivalNames.Length && Cities.All.Any(x => x.Id == r.City)).Take(Math.Max(1, c.Sites)).ToList();
            foreach (var r in mine) yield return (r, c);
        }
    }
}

/// <summary>The plot a campus stands on (multi-site phase M2) and what it means for the grid and the carriers.</summary>
public partial class GameState
{
    /// <summary>Plot id (<see cref="Plots"/>) of this campus; null for the HQ and campuses from a managed site (no limits).</summary>
    public string Plot { get; set; }
    [JsonIgnore] public PlotDef PlotDef => Plots.Get(Plot);

    /// <summary>Extra queue places at this plot's substation (0 without a plot).</summary>
    [JsonIgnore] public int PlotQueue => PlotDef?.Queue ?? 0;

    /// <summary>The highest grid level this plot's substation can give (the top level without a plot).</summary>
    [JsonIgnore] public int PlotGridMax => PlotDef?.GridMax ?? Catalog.GridLevels.Length - 1;

    /// <summary>Extra delivery days for a carrier at this plot: a trench from a far route, or the way to the exchange.</summary>
    public int CarrierExtraDays(int carrier) => Creative.InstantBuild ? 0 : PlotDef?.ExtraDays(carrier) ?? 0;

    /// <summary>Extra money for a carrier that has to dig to this plot from its nearest route.</summary>
    public long CarrierExtraCost(int carrier) => PlotDef?.ExtraCost(carrier) ?? 0;
}
