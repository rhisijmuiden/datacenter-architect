using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>Who buys the waste heat next to a campus (round Z2): a greenhouse complex, a district heating network or a swimming pool.</summary>
public enum HeatBuyerKind { Greenhouse, District, Pool }

/// <summary>
/// A heat buyer: peak demand in winter (MW), how much of that is left in high summer, the price per MWh at 30 °C and the
/// fictional name pattern. Warmer water (liquid-cooled racks) is worth more: up to <see cref="HeatReuse.HotBonus"/> extra at 45 °C.
/// </summary>
public record HeatBuyerDef(HeatBuyerKind Kind, string Key, double PeakMw, double Summer, double PricePerMwh, string[] Names);

/// <summary>One month of waste heat: what the buyer wanted, what went over, and what it paid.</summary>
public class HeatMonth
{
    public int Year { get; set; }
    public int Month { get; set; }
    public double DemandMwh { get; set; }
    public double Mwh { get; set; }
    public double Euros { get; set; }
    public double TempSum { get; set; }
    public int Days { get; set; }
    [JsonIgnore] public double Temp => Days == 0 ? 0 : TempSum / Days;
}

/// <summary>Buyers, demand per month and the warm-water rule.</summary>
public static class HeatReuse
{
    /// <summary>Heat one exchanger can pass on (kW).</summary>
    public const double ExchangerKw = 1500;
    /// <summary>Share of the IT heat the exchangers can catch (the rest leaves through the normal cooling).</summary>
    public const double Recoverable = 0.85;
    /// <summary>Water temperature with air cooling only, and with everything liquid cooled.</summary>
    public const double AirTemp = 30, LiquidTemp = 45;
    /// <summary>Price bonus for water at 45 °C instead of 30 °C.</summary>
    public const double HotBonus = 0.5;
    /// <summary>A home on a heat network uses about this much heat a year (MWh), for the "homes warmed" line.</summary>
    public const double HomeMwhYear = 9;

    public static readonly HeatBuyerDef[] Buyers =
    {
        new(HeatBuyerKind.Greenhouse, "heat_buyer_greenhouse", 4.2, 0.3, 19, new[] { "De Glazen Tuin", "Kwekerij Zonnegloed", "Tomatenhof Noord", "Kassen Polderlicht" }),
        new(HeatBuyerKind.District, "heat_buyer_district", 9, 0.15, 24, new[] { "Warmtenet {0}", "Stadswarmte {0}", "Fjernvarme {0}" }),
        new(HeatBuyerKind.Pool, "heat_buyer_pool", 1.4, 0.55, 27, new[] { "Zwembad De Golf", "Sportbad Het Wed", "Aquacentrum De Branding" }),
    };

    public static HeatBuyerDef Def(HeatBuyerKind k) => Buyers[(int)k];

    /// <summary>Share of the winter peak a buyer wants in a month (1 = January): high in winter, low in summer.</summary>
    public static double Season(HeatBuyerKind k, int month)
    {
        var def = Def(k);
        // a cosine over the year, coldest in mid January
        var t = Math.Cos((month - 1.5) / 12.0 * Math.PI * 2);
        return def.Summer + (1 - def.Summer) * (t + 1) / 2;
    }

    /// <summary>The buyer next to a plot: open land has greenhouses, business parks a heat network or greenhouses, town plots a network or a pool.</summary>
    public static HeatBuyerKind ForPlot(PlotDef p)
    {
        var h = Hash(p.Id);
        if (p.City is "copenhagen" or "stockholm") return HeatBuyerKind.District;
        return p.Kind switch
        {
            PlotKind.Greenfield => HeatBuyerKind.Greenhouse,
            PlotKind.Park => h % 3 == 0 ? HeatBuyerKind.Greenhouse : HeatBuyerKind.District,
            _ => h % 2 == 0 ? HeatBuyerKind.Pool : HeatBuyerKind.District,
        };
    }

    /// <summary>The buyer's name (fictional), for a plot or a campus without one.</summary>
    public static string NameFor(HeatBuyerKind k, string seed, string cityName)
    {
        var names = Def(k).Names;
        return string.Format(names[(int)(Hash(seed ?? "") % (uint)names.Length)], cityName ?? "");
    }

    /// <summary>Water temperature from the share of heat that comes out of liquid-cooled racks.</summary>
    public static double Temperature(double liquidShare) => AirTemp + (LiquidTemp - AirTemp) * Math.Clamp(liquidShare, 0, 1);

    /// <summary>Price per MWh at a water temperature.</summary>
    public static double Price(HeatBuyerKind k, double temp) => Def(k).PricePerMwh * (1 + HotBonus * Math.Clamp((temp - AirTemp) / (LiquidTemp - AirTemp), 0, 1));

    public static uint Hash(string s)
    {
        uint h = 2166136261;
        foreach (var c in s) { h ^= c; h *= 16777619; }
        return h;
    }
}

/// <summary>
/// Round Z2, waste heat (sketch board 07). Research "sell waste heat" unlocks the heat exchanger, an outdoor unit beside the
/// cooling. Every campus has one buyer next to its plot; once an exchanger runs, the buyer takes what it needs each day
/// (much in winter, little in summer) up to what the exchangers and the IT load can give. Liquid-cooled racks give warmer
/// water, which pays more. No contract to sign: the first exchanger starts it.
/// </summary>
public partial class GameState
{
    /// <summary>Older saves that researched waste heat before exchangers existed keep the flat research income until they build one.</summary>
    public bool HeatLegacy { get; set; }
    /// <summary>Months of delivered heat, newest last (two years kept).</summary>
    public List<HeatMonth> HeatMonths { get; set; } = new();
    /// <summary>Game day the first exchanger started delivering (-1 = never).</summary>
    public double HeatSince { get; set; } = -1;
    /// <summary>The last day's delivery: demand and delivered (kW), water temperature and euros.</summary>
    public double HeatDemandKw { get; set; }
    public double HeatKw { get; set; }
    public double HeatTemp { get; set; }
    public double HeatEurDay { get; set; }
    /// <summary>Greenhouse buyers: the grower's yearly visit with a crate of tomatoes (game hour; 0 = none planned), and tomato soup week.</summary>
    public double GrowerHour { get; set; }
    public double TomatoUntil { get; set; }
    public int GrowerYear { get; set; }

    [JsonIgnore] public HeatBuyerKind HeatBuyer => PlotDef is { } p ? HeatReuse.ForPlot(p)
        : City is "copenhagen" or "stockholm" ? HeatBuyerKind.District
        : CampusId <= 1 ? HeatBuyerKind.Greenhouse : (HeatBuyerKind)(HeatReuse.Hash("c" + CampusId + City) % 3);

    [JsonIgnore] public string HeatBuyerName => HeatReuse.NameFor(HeatBuyer, Plot ?? "campus" + CampusId + City, CityTitle(City ?? "amsterdam"));

    public static string CityTitle(string id) => string.IsNullOrEmpty(id) ? "" : char.ToUpperInvariant(id[0]) + id[1..];

    [JsonIgnore] public List<PlacedObject> Exchangers => Objects.Where(o => o.Kind == ObjKind.HeatExchanger && o.Status == ObjStatus.Live && !IsPlanned(o)).ToList();

    /// <summary>What the exchangers can pass on right now (kW): working units only.</summary>
    [JsonIgnore] public double ExchangerKw => Objects.Count(o => o.Kind == ObjKind.HeatExchanger && o.Status == ObjStatus.Live && !o.Broken && !IsPlanned(o)) * HeatReuse.ExchangerKw;

    /// <summary>The buyer's demand in a month (kW, averaged over the day).</summary>
    public double HeatDemandIn(int month) => HeatReuse.Def(HeatBuyer).PeakMw * 1000 * HeatReuse.Season(HeatBuyer, month);

    /// <summary>Share of the IT heat that comes out of liquid-cooled racks: GPU racks on CDUs and AI customers' racks.</summary>
    public double LiquidShare()
    {
        var it = Infra.ItRunningKw;
        if (it <= 0) return 0;
        var roles = GpuRoles();
        var running = WorkingRacks();
        var liquid = 0.0;
        if (roles != null)
            foreach (var o in HostRacks) if (running.Contains(o.Id)) liquid += CduNeedOf(o, roles);
        var ids = Objects.Where(o => o.Kind == ObjKind.Rack).ToDictionary(o => o.Id);
        foreach (var d in Deals.Where(d => d.State == DealState.Active && d.Type == CustomerType.Ai))
            foreach (var id in d.RackIds)
                if (running.Contains(id) && ids.TryGetValue(id, out var o)) liquid += RackKwOf(o, roles);
        return Math.Clamp(liquid / it, 0, 1);
    }

    /// <summary>Waste heat income per month: from the last day of deliveries, or the old flat research income for older saves.</summary>
    [JsonIgnore] public long HeatIncomePerMonth => HeatLegacy && Done("cool_heat") ? (long)Math.Round(Infra.ItRunningKw * HeatPerKwMonth) : (long)Math.Round(HeatEurDay * 30);

    /// <summary>Share of the IT heat that went to the buyer on the last day.</summary>
    [JsonIgnore] public double HeatReuseShare => Infra.ItRunningKw <= 0 ? 0 : Math.Clamp(HeatKw / Infra.ItRunningKw, 0, 1);

    /// <summary>One day of waste heat: what the buyer takes, at what temperature and price; a monthly line for the report.</summary>
    internal void HeatDay(int day)
    {
        var date = Epoch.AddDays(day);
        var cap = ExchangerKw;
        if (cap > 0 && HeatLegacy) HeatLegacy = false;
        if (cap <= 0) { HeatKw = 0; HeatEurDay = 0; HeatDemandKw = HeatDemandIn(date.Month); HeatTemp = 0; return; }
        if (HeatSince < 0)
        {
            HeatSince = day;
            if (Exchangers.FirstOrDefault() is { } ex) Note("msg_heat_started", HeatBuyerName, NotePlace.Of(ex));
            else Notes.Add(("msg_heat_started", HeatBuyerName));
        }
        var demand = HeatDemandIn(date.Month);
        var have = Infra.ItRunningKw * HeatReuse.Recoverable;
        var kw = Math.Max(0, Math.Min(cap, Math.Min(have, demand)));
        var temp = HeatReuse.Temperature(LiquidShare());
        var eur = kw / 1000 * 24 * HeatReuse.Price(HeatBuyer, temp);
        HeatDemandKw = demand; HeatKw = kw; HeatTemp = kw > 0 ? temp : 0; HeatEurDay = eur;
        var m = HeatMonths.LastOrDefault();
        if (m == null || m.Year != date.Year || m.Month != date.Month)
        {
            m = new HeatMonth { Year = date.Year, Month = date.Month };
            HeatMonths.Add(m);
            if (HeatMonths.Count > 24) HeatMonths.RemoveAt(0);
        }
        m.DemandMwh += demand / 1000 * 24; m.Mwh += kw / 1000 * 24; m.Euros += eur; m.TempSum += HeatTemp; m.Days++;
        GrowerDay(day, date);
    }

    /// <summary>
    /// The small detail of board 07: once a year (late August, the tomato season) the grower next door comes by with a crate
    /// of tomatoes for the canteen, and the cooks serve tomato soup that week. Heat networks and pools send a thank-you note.
    /// </summary>
    void GrowerDay(int day, DateTime date)
    {
        if (HeatSince < 0 || day - HeatSince < 20 || GrowerYear == date.Year || date.Month != 8 || date.Day < 20) return;
        if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return;
        GrowerYear = date.Year;
        var homes = HeatMonths.Where(x => x.Year == date.Year - 1 || x.Year == date.Year && x.Month < date.Month || x.Year == date.Year - 1 && x.Month >= date.Month).Sum(x => x.Mwh) / HeatReuse.HomeMwhYear;
        switch (HeatBuyer)
        {
            case HeatBuyerKind.Greenhouse:
                GrowerHour = day * 24.0 + 10.5;
                TomatoUntil = day + 7;
                if (Rooms.FirstOrDefault(r => r.Type == RoomType.Canteen && r.Stage == Stage.Done) is { } canteen) Note("msg_heat_tomatoes", HeatBuyerName, NotePlace.Of(canteen));
                else Notes.Add(("msg_heat_tomatoes", HeatBuyerName));
                break;
            case HeatBuyerKind.District:
                Notes.Add(("msg_heat_homes", HeatBuyerName + "¦" + Math.Max(1, Math.Round(homes))));
                break;
            default:
                Notes.Add(("msg_heat_pool", HeatBuyerName));
                break;
        }
    }

    [JsonIgnore] public bool TomatoWeek => TomatoUntil > Day;

    /// <summary>Old saves: waste heat researched before there were exchangers keeps its flat income until an exchanger runs.</summary>
    void MigrateHeat()
    {
        if (Researched.Contains("cool_heat") && !Objects.Any(o => o.Kind == ObjKind.HeatExchanger)) HeatLegacy = true;
    }
}
