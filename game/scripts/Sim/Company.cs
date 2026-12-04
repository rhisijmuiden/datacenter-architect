using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>
/// A real city where you can buy a plot and build an own campus (multi-site phase M1). Plots, carriers and grid
/// operators stay fictional; the city, its country and the distances are real. <see cref="Land"/> multiplies the
/// campus land price (<see cref="Countries.LandPricePerM2"/>).
/// </summary>
public record CityDef(string Id, string Country, double Lat, double Lon, double Land)
{
    public string Key => "city_" + Id;
    public CountryDef CountryDef => Countries.Get(Country);
}

public static class Cities
{
    /// <summary>The cities of the regional map (decision 2026-12-03), plus Madrid for managed sites in Spain.</summary>
    public static readonly CityDef[] All =
    {
        new("amsterdam", "nl", 52.37, 4.90, 3.0),
        new("middenmeer", "nl", 52.81, 4.99, 0.7),
        new("eemshaven", "nl", 53.44, 6.83, 0.6),
        new("rotterdam", "nl", 51.92, 4.48, 1.8),
        new("brussels", "be", 50.85, 4.35, 1.6),
        new("frankfurt", "de", 50.11, 8.68, 2.6),
        new("paris", "fr", 48.86, 2.35, 3.2),
        new("dublin", "ie", 53.35, -6.26, 2.4),
        new("copenhagen", "dk", 55.68, 12.57, 2.0),
        new("stockholm", "se", 59.33, 18.07, 1.3),
        new("madrid", "es", 40.42, -3.70, 1.4),
    };

    /// <summary>Where the first campus (HQ) stands when a game never said otherwise: the Amsterdam area.</summary>
    public const string Home = "amsterdam";

    public static CityDef Get(string id) => All.FirstOrDefault(c => c.Id == id) ?? All[0];

    /// <summary>The city a managed site of a country turns into when it becomes an own campus.</summary>
    public static CityDef ForCountry(string country) => All.FirstOrDefault(c => c.Country == country && c.Id != "middenmeer" && c.Id != "eemshaven" && c.Id != "rotterdam") ?? All[0];

    /// <summary>Great-circle distance in km.</summary>
    public static double Km(CityDef a, CityDef b)
    {
        const double R = 6371;
        double Rad(double d) => d * Math.PI / 180;
        var dLat = Rad(b.Lat - a.Lat); var dLon = Rad(b.Lon - a.Lon);
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(Rad(a.Lat)) * Math.Cos(Rad(b.Lat)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    /// <summary>Plot sizes for sale in every city (metres per side).</summary>
    public static readonly int[] PlotSizes = { 64, 96, 128 };
    /// <summary>Permits, site office and the grid and fiber applications of a new campus, on top of the land.</summary>
    public const long SetupCost = 2_500_000;

    public static long LandCost(CityDef c, int size) => (long)Math.Round(size * (double)size * Countries.LandPricePerM2 * c.Land / 1000) * 1000;
    public static long PlotCost(CityDef c, int size) => LandCost(c, size) + SetupCost;
}

/// <summary>
/// The company layer above the campuses (multi-site phase M1): one bank account, one research tree, one logo, one
/// management and one blueprint library (that already lives in the profile). Every campus is a full
/// <see cref="GameState"/>; the first one is the head office (HQ) and holds what belongs to the whole company
/// (management, research, market, hosting company, managed sites, loans of the past). The other campuses delegate
/// those to it (<see cref="GameState.Head"/>). The campus in view runs with people and vehicles; the others simulate
/// power, cooling, customers, faults and money in the background (<see cref="GameState.BackgroundTick"/>).
/// </summary>
public class Company
{
    public const int MaxCampuses = 8;

    public readonly List<GameState> Campuses = new();
    public int Active { get; private set; }
    public GameState Hq => Campuses[0];
    public GameState Current => Campuses[Active];

    /// <summary>Notes from campuses that are not in view, with the campus index, for clickable toasts.</summary>
    public readonly List<(int campus, string key, string arg, NotePlace? at)> Inbox = new();

    readonly List<double> _pending = new();
    int _next;

    /// <summary>A company with this one campus (an older save, a test or a new game).</summary>
    public static Company Of(GameState s)
    {
        if (s.Company != null) return s.Company;
        var c = new Company();
        c.Campuses.Add(s);
        c.Link();
        return c;
    }

    /// <summary>A company from loaded campuses (HQ first).</summary>
    public static Company From(IEnumerable<GameState> campuses, int active)
    {
        var c = new Company();
        c.Campuses.AddRange(campuses);
        c.Active = Math.Clamp(active, 0, c.Campuses.Count - 1);
        c.Link();
        return c;
    }

    /// <summary>Ties every campus to the company and gives the others the HQ's shared lists (research, options).</summary>
    public void Link()
    {
        _pending.Clear();
        var hq = Campuses[0];
        hq.Company = this;
        if (hq.CampusId <= 0) hq.CampusId = 1;
        foreach (var s in Campuses.Skip(1))
        {
            s.Company = this;
            s.Options = hq.Options;
            s.Researched = hq.Researched;
            s.ResearchQueue = hq.ResearchQueue;
        }
        foreach (var _ in Campuses) _pending.Add(0);
    }

    public int IndexOf(GameState s) => Campuses.IndexOf(s);

    /// <summary>Show another campus. Background campuses catch up first, so every campus has the same clock.</summary>
    public void Switch(int index)
    {
        if (index < 0 || index >= Campuses.Count || index == Active) return;
        Flush();
        Active = index;
    }

    /// <summary>
    /// Advance the game clock: the campus in view every frame, the others one per frame in turn with the hours they
    /// missed (each one runs at the same pace, but eight campuses cost no more than two in a frame).
    /// </summary>
    public void Advance(double hours)
    {
        Current.Advance(hours);
        if (Campuses.Count == 1) return;
        while (_pending.Count < Campuses.Count) _pending.Add(0);
        for (var i = 0; i < Campuses.Count; i++) if (i != Active) _pending[i] += hours;
        for (var n = 0; n < Campuses.Count; n++)
        {
            _next = (_next + 1) % Campuses.Count;
            if (_next == Active) continue;
            Step(_next);
            break;
        }
    }

    /// <summary>Bring every background campus up to the clock (before saving or switching).</summary>
    public void Flush()
    {
        for (var i = 0; i < Campuses.Count && i < _pending.Count; i++)
            if (i != Active && _pending[i] > 0) Step(i);
    }

    void Step(int i)
    {
        var s = Campuses[i];
        var h = _pending[i];
        _pending[i] = 0;
        if (h <= 0) return;
        // long gaps (a fast game speed) in slices, so builders and repairs advance in order
        while (h > 1e-9)
        {
            var dt = Math.Min(h, 2);
            h -= dt;
            s.Advance(dt);
            s.BackgroundTick(dt);
        }
        Collect(i);
    }

    /// <summary>Move a background campus's notes to the inbox.</summary>
    void Collect(int i)
    {
        var s = Campuses[i];
        for (var n = 0; n < s.Notes.Count; n++)
            Inbox.Add((i, s.Notes[n].key, s.Notes[n].arg, s.NotePlaces.TryGetValue(n, out var p) ? p : null));
        s.ClearNotes();
        // notes the HQ got on behalf of a branch (hires, news) while the HQ is not in view
    }

    /// <summary>Notes collected from background campuses and the HQ, cleared by the caller.</summary>
    public void CollectAll()
    {
        for (var i = 0; i < Campuses.Count; i++) if (i != Active && Campuses[i].Notes.Count > 0) Collect(i);
    }

    // ---------------- buying a plot ----------------
    public string CanAddCampus(CityDef city, int size)
    {
        if (Campuses.Count >= MaxCampuses) return "msg_campus_max";
        if (!Cities.PlotSizes.Contains(size)) return "msg_nothing_changed";
        if (!Hq.CanAfford(Cities.PlotCost(city, size))) return "msg_no_money";
        return null;
    }

    /// <summary>Plots that one of your campuses stands on: not for sale any more.</summary>
    public bool Taken(PlotDef plot) => plot != null && Campuses.Any(c => c.Plot == plot.Id);
    public GameState CampusOn(PlotDef plot) => plot == null ? null : Campuses.FirstOrDefault(c => c.Plot == plot.Id);

    public string CanBuyPlot(PlotDef plot)
    {
        if (plot == null) return "msg_nothing_changed";
        if (Taken(plot)) return "msg_plot_taken";
        if (Hq.WeeklyOneCampus) return "msg_wk_one_campus";
        if (Campuses.Count >= MaxCampuses) return "msg_campus_max";
        if (!Hq.CanAfford(plot.Cost)) return "msg_no_money";
        return null;
    }

    /// <summary>Buy a plot from the region map (multi-site phase M2): the campus gets its size, grid and carriers from the plot.</summary>
    public GameState BuyPlot(PlotDef plot, out string why)
    {
        why = CanBuyPlot(plot);
        if (why != null) return null;
        var hq = Hq;
        if (!hq.Creative.UnlimitedMoney) { hq.Money -= plot.Cost; hq.Book("cost_land", -plot.Cost); }
        var s = AddCampus(plot.CityDef, plot.Size, out why, free: true);
        if (s == null) return null;
        s.Plot = plot.Id;
        return s;
    }

    /// <summary>Buy a plot in a city and start an empty campus there. Returns the new campus, or null with <paramref name="why"/>.</summary>
    public GameState AddCampus(CityDef city, int size, out string why, bool free = false)
    {
        why = Hq.WeeklyOneCampus ? "msg_wk_one_campus" : free ? (Campuses.Count >= MaxCampuses ? "msg_campus_max" : null) : CanAddCampus(city, size);
        if (why != null) return null;
        var hq = Hq;
        var cost = free ? 0 : Cities.PlotCost(city, size);
        if (cost > 0 && !hq.Creative.UnlimitedMoney) { hq.Money -= cost; hq.Book("cost_land", -cost); }
        var s = GameState.New(hq.Options);
        s.PlotSize = size;
        s.EnsureGrids();
        s.Hours = hq.Hours;
        s.CampusId = Campuses.Max(c => c.CampusId) + 1;
        s.City = city.Id;
        // a new location starts with half the name you made; the HQ's reputation helps sales there
        s.Reputation = Math.Round(Math.Max(10, hq.Reputation * 0.6));
        s.EnergyStartDay = hq.Hours / 24;
        s.NextTenderDay = hq.Hours / 24 + 30;
        s.Supplier = hq.Supplier;
        Campuses.Add(s);
        _pending.Add(0);
        Link();
        hq.Notes.Add(("msg_campus_bought", city.Key));
        hq.AddNews("news_you_campus", $"{hq.Options.Company}¦{city.Key}", 3);
        hq.Touch(false);
        return s;
    }

    /// <summary>The campus whose number is shown on its tab (1 = HQ).</summary>
    public GameState ById(int id) => Campuses.FirstOrDefault(c => c.CampusId == id);
}

/// <summary>Campus identity and the delegation to the head office (multi-site phase M1).</summary>
public partial class GameState
{
    /// <summary>Number of this campus in the company (1 = HQ). Saved, so files and tabs keep their numbers.</summary>
    public int CampusId { get; set; } = 1;
    /// <summary>City id (<see cref="Cities"/>) of this campus; null for an HQ from before multi-site (Amsterdam area).</summary>
    public string City { get; set; }
    /// <summary>Optional name the player gave the campus.</summary>
    public string CampusName { get; set; }

    /// <summary>The company this campus belongs to (set when loaded or started; null in tests that never ask).</summary>
    [JsonIgnore] public Company Company { get; set; }
    /// <summary>A campus other than the head office: company matters go to <see cref="Head"/>.</summary>
    [JsonIgnore] public bool Branch => Company != null && Company.Campuses.Count > 1 && !ReferenceEquals(Company.Campuses[0], this);
    /// <summary>The head office: this campus, or the HQ of the company.</summary>
    [JsonIgnore] public GameState Head => Branch ? Company.Campuses[0] : this;
    [JsonIgnore] public CityDef CityDef => Cities.Get(City ?? Cities.Home);
    /// <summary>Energy prices of the campus's country against the Netherlands.</summary>
    [JsonIgnore] public double CampusEnergy => City == null ? 1 : CityDef.CountryDef.Energy;
    /// <summary>Every campus of the company (just this one without a company).</summary>
    [JsonIgnore] public IReadOnlyList<GameState> AllCampuses => Company?.Campuses ?? (IReadOnlyList<GameState>)new[] { this };

    /// <summary>Managed sites (step 9) that became an own campus keep running; this is their campus.</summary>
    public GameState ConvertSite(int siteId, out string why)
    {
        why = null;
        var hq = Head;
        if (hq != this) return hq.ConvertSite(siteId, out why);
        var site = Sites.FirstOrDefault(x => x.Id == siteId);
        if (site == null || site.Kind == SiteKind.Office || !site.Built) { why = "msg_nothing_changed"; return null; }
        if (site.CampusId != 0) { why = "msg_nothing_changed"; return null; }
        var c = Company.Of(this);
        if (c.Campuses.Count >= Company.MaxCampuses) { why = "msg_campus_max"; return null; }
        // the land is already yours: a plot that fits the size of the managed site, without paying for it again
        var size = Cities.PlotSizes[Math.Clamp(site.Size, 0, Cities.PlotSizes.Length - 1)];
        var s = c.AddCampus(Cities.ForCountry(site.Country), size, out why, free: true);
        if (s == null) return null;
        s.CampusName = site.Name;
        site.CampusId = s.CampusId;
        Touch(false);
        return s;
    }
}
