using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>The four kinds of weekly challenge; the ISO week number picks one (week 49 PUE, 50 city plot, 51 two cities, 52 storms).</summary>
public enum WeeklyKind { Storm, Pue, City, Geo }

/// <summary>A storm in the storm-season challenge: the grid goes down at <see cref="Start"/> for <see cref="Hours"/>.</summary>
public record StormDef(double Start, double Hours);

/// <summary>
/// Round Z4: one week's challenge. Everything comes from the week's seed, so every player gets the same start, weather,
/// events, leads and rivals in the same week. The values are proposals to tune later.
/// </summary>
public record WeeklyDef(int Year, int Week, WeeklyKind Kind, int Seed, long Money, int Days, int PlotSize, int MinRacks, bool FixedLand, bool OneCampus,
    double Bronze, double Silver, double Gold, StormDef[] Storms)
{
    public string Key => Weekly.KeyOf(Year, Week);
    public string Id => Weekly.IdOf(Kind);
    public bool LowerIsBetter => Kind == WeeklyKind.Pue;

    ScenarioDef _scenario;
    /// <summary>The weekly challenge as a scenario: same medals, deadline and Progress tab as the step 11 scenarios.</summary>
    public ScenarioDef Scenario => _scenario ??= new ScenarioDef(Id, Kind switch { WeeklyKind.Storm => "bolt", WeeklyKind.Pue => "snow", WeeklyKind.City => "cat_buildings", _ => "globe" },
        Math.Max(1, (int)Math.Round(Days / 365.0)), Kind switch { WeeklyKind.Pue => GoalUnit.Pue, WeeklyKind.City => GoalUnit.Megawatt, WeeklyKind.Geo => GoalUnit.Money, _ => GoalUnit.Count },
        Bronze, Silver, Gold, Measure, LowerIsBetter, Days: Days);

    double Measure(GameState s) => Kind switch
    {
        WeeklyKind.Pue => s.Infra.LiveRacks >= MinRacks && s.Infra.Pue > 0 ? s.Infra.Pue : 9,
        WeeklyKind.City => s.Infra.ItRunningKw,
        WeeklyKind.Geo => s.AllCampuses.Sum(c => c.Deals.Where(d => d.State == DealState.Active && !d.Mirror && d.Geo != GeoKind.None).Sum(d => (double)d.Monthly)),
        _ => s.Weekly?.StormScore ?? 0,
    };
}

/// <summary>A previous result of the player for one week, kept in the profile (Core.Profile).</summary>
public class WeeklyAttempt
{
    public string GameId { get; set; } = "";
    public string Company { get; set; } = "";
    public double Value { get; set; }
    public int Medal { get; set; }
    public string Date { get; set; } = "";
}

/// <summary>What a weekly game keeps in its savegame: which week, the best value so far and how each storm went.</summary>
public class WeeklyRun
{
    public int Year { get; set; }
    public int Week { get; set; }
    /// <summary>Best value on any day so far (NaN = not measured yet). The record and medal follow this, not today's value.</summary>
    public double? BestValue { get; set; }
    [JsonIgnore] public double Best { get => BestValue ?? double.NaN; set => BestValue = double.IsNaN(value) || double.IsInfinity(value) ? null : value; }
    public List<StormRun> Storms { get; set; } = new();
    [JsonIgnore] public double StormScore => Storms.Where(x => x.Done).Sum(x => Math.Max(0, x.Racks));
    WeeklyDef _def;
    [JsonIgnore] public WeeklyDef Def => _def != null && _def.Year == Year && _def.Week == Week ? _def : _def = Weekly.For(Year, Week);
    [JsonIgnore] public string Key => Weekly.KeyOf(Year, Week);
}

public class StormRun
{
    public double Start { get; set; }
    public double Hours { get; set; }
    public bool Started { get; set; }
    public bool Done { get; set; }
    /// <summary>The fewest racks that ran and stayed online during the storm (-1 = not started).</summary>
    public int Racks { get; set; } = -1;
}

public static class Weekly
{
    public const int Rivals = 5, MaxAttempts = 5;
    /// <summary>Fictional AI players that "play along" in the ranking; five of them are picked per week.</summary>
    public static readonly string[] RivalNames =
    {
        "Zuidas Colo", "Rivierhaven DC", "Noordpoort Data", "Kustlijn Data", "Heuvelrug Compute", "Polder Compute", "Deltarack", "Veluwe Cloud", "Dijkstra Hosting", "Kanaalzone DC",
    };

    public static string KeyOf(int year, int week) => $"{year}-W{week:00}";
    public static string IdOf(WeeklyKind k) => "wk_" + k.ToString().ToLowerInvariant();
    public static bool IsWeeklyId(string id) => id != null && id.StartsWith("wk_");

    public static (int year, int week) WeekOf(DateTime date) => (ISOWeek.GetYear(date), ISOWeek.GetWeekOfYear(date));

    public static bool TryParse(string key, out int year, out int week)
    {
        year = week = 0;
        if (key == null || key.Length != 8 || key[4] != '-' || key[5] != 'W') return false;
        return int.TryParse(key[..4], NumberStyles.None, CultureInfo.InvariantCulture, out year) && int.TryParse(key[6..], NumberStyles.None, CultureInfo.InvariantCulture, out week)
            && year is >= 2000 and <= 9999 && week >= 1 && week <= ISOWeek.GetWeeksInYear(year);
    }

    /// <summary>This week's challenge on the player's own clock.</summary>
    public static WeeklyDef Current(DateTime? now = null)
    {
        var (y, w) = WeekOf(now ?? DateTime.Now);
        return For(y, w);
    }

    /// <summary>When the challenge of a week stops being "this week" (Monday 00:00 local time after it).</summary>
    public static DateTime EndsAt(int year, int week) => ISOWeek.ToDateTime(year, week, DayOfWeek.Monday).AddDays(7);

    public static int SeedOf(int year, int week)
    {
        unchecked
        {
            var h = (uint)(year * 53 + week) * 2654435761u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
            return (int)(h & 0x7fffffff);
        }
    }

    /// <summary>The challenge of a week. Pure: the same week always gives the same challenge.</summary>
    public static WeeklyDef For(int year, int week)
    {
        var seed = SeedOf(year, week);
        var rng = new Random(seed);
        var kind = (WeeklyKind)(week % 4);
        switch (kind)
        {
            case WeeklyKind.Pue:
            {
                var money = 4_000_000 + rng.Next(5) * 500_000L;
                var racks = 60 + rng.Next(5) * 10;
                var gold = 1.20 + rng.Next(3) * 0.02;
                return new WeeklyDef(year, week, kind, seed, money, 730, 64, racks, false, true, gold + 0.18, gold + 0.08, gold, Array.Empty<StormDef>());
            }
            case WeeklyKind.City:
            {
                var money = 14_000_000 + rng.Next(4) * 2_000_000L;
                var f = money / 16_000_000.0;
                return new WeeklyDef(year, week, kind, seed, money, 1095, 64, 0, true, true, Math.Round(1200 * f / 100) * 100, Math.Round(2500 * f / 100) * 100, Math.Round(4500 * f / 100) * 100, Array.Empty<StormDef>());
            }
            case WeeklyKind.Geo:
            {
                var money = 35_000_000 + rng.Next(3) * 5_000_000L;
                return new WeeklyDef(year, week, kind, seed, money, 548, 64, 0, false, false, 40_000, 120_000, 250_000, Array.Empty<StormDef>());
            }
            default:
            {
                var money = 10_000_000 + rng.Next(5) * 1_000_000L;
                // three storms in the second half of the year, the last one in December
                var storms = new[] { 160 + rng.Next(40), 250 + rng.Next(35), 330 + rng.Next(25) }
                    .Select(d => new StormDef(d * 24 + 2 + rng.Next(18), 8 + rng.Next(7))).ToArray();
                return new WeeklyDef(year, week, kind, seed, money, 365, 64, 0, false, true, 60, 180, 360, storms);
            }
        }
    }

    /// <summary>A new game for this week's challenge: the same options and seed for everybody, career mode, normal difficulty.</summary>
    public static GameState Start(WeeklyDef w, NewGameOptions o)
    {
        o.Creative = false; o.CreativeOptions = new CreativeOptions(); o.Difficulty = 1; o.Tutorial = false;
        o.AiCompetitors = true; o.Competitors = 3; o.Aggression = 1; o.Events = true; o.News = true; o.DynamicPrices = true;
        o.Disasters = false; o.SupplyDelays = true; o.WeatherEffects = true; o.GridQueue = true;
        o.Scenario = w.Id; o.Weekly = w.Key;
        var s = new GameState { Options = o, Seed = w.Seed, PlotSize = w.PlotSize };
        s.Money = w.Money;
        s.EnsureGrids();
        s.EnsureCompetitors();
        s.ScenarioId = w.Id; s.ScenarioStartDay = s.Hours / 24;
        s.Weekly = new WeeklyRun { Year = w.Year, Week = w.Week, Storms = w.Storms.Select(x => new StormRun { Start = x.Start, Hours = x.Hours }).ToList() };
        s.Notes.Add(("msg_wk_start", $"{w.Week}¦sc_{w.Id}"));
        return s;
    }

    public static bool Better(bool lowerIsBetter, double a, double b) => lowerIsBetter ? a < b : a > b;

    /// <summary>A value on the medal scale: 0 = nothing yet, 1 = bronze, 2 = silver, 3 = gold, 4 = as far past gold as silver is before it.</summary>
    public static double ValueAt(WeeklyDef w, double p)
    {
        var start = w.LowerIsBetter ? w.Bronze + (w.Bronze - w.Gold) * 0.8 : 0;
        var marks = new[] { start, w.Bronze, w.Silver, w.Gold, w.Gold + (w.Gold - w.Silver) };
        p = Math.Clamp(p, 0, 4);
        var i = Math.Min(3, (int)Math.Floor(p));
        return marks[i] + (marks[i + 1] - marks[i]) * (p - i);
    }

    /// <summary>The AI players of the week with their result: the same for everybody, spread over the medals so someone is always above or below you.</summary>
    public static List<(string name, double value)> RivalScores(WeeklyDef w)
    {
        var rng = new Random(w.Seed ^ 0x5eed);
        var names = RivalNames.OrderBy(_ => rng.Next()).Take(Rivals).ToList();
        var bands = new[] { (0.5, 1.1), (1.0, 1.9), (1.7, 2.6), (2.4, 3.2), (2.9, 3.7) };
        var list = new List<(string, double)>();
        for (var i = 0; i < Rivals; i++)
        {
            var (lo, hi) = bands[i];
            var v = ValueAt(w, lo + (hi - lo) * rng.NextDouble());
            list.Add((names[i], w.Kind switch { WeeklyKind.Pue => Math.Round(v, 2), WeeklyKind.Geo => Math.Round(v / 1000) * 1000, _ => Math.Round(v) }));
        }
        return list;
    }

    /// <summary>Keep the best <see cref="MaxAttempts"/> results of a week; one game counts once (its best). Returns true when the list changed.</summary>
    public static bool Merge(List<WeeklyAttempt> list, WeeklyAttempt a, bool lowerIsBetter)
    {
        if (a == null || double.IsNaN(a.Value) || string.IsNullOrEmpty(a.GameId)) return false;
        var mine = list.FirstOrDefault(x => x.GameId == a.GameId);
        if (mine != null)
        {
            if (!Better(lowerIsBetter, a.Value, mine.Value) && a.Medal <= mine.Medal && a.Company == mine.Company) return false;
            if (Better(lowerIsBetter, a.Value, mine.Value)) { mine.Value = a.Value; mine.Date = a.Date; }
            mine.Medal = Math.Max(mine.Medal, a.Medal); mine.Company = a.Company;
        }
        else list.Add(a);
        list.Sort((x, y) => lowerIsBetter ? x.Value.CompareTo(y.Value) : y.Value.CompareTo(x.Value));
        if (list.Count > MaxAttempts) list.RemoveRange(MaxAttempts, list.Count - MaxAttempts);
        return list.Contains(a) || mine != null;
    }

    /// <summary>The ranking of a week: the AI players and your best attempts, best first.</summary>
    public static List<(string name, double value, bool mine, WeeklyAttempt attempt)> Ranking(WeeklyDef w, IEnumerable<WeeklyAttempt> mine)
    {
        var all = RivalScores(w).Select(r => (r.name, r.value, false, (WeeklyAttempt)null))
            .Concat((mine ?? Enumerable.Empty<WeeklyAttempt>()).Select(a => (a.Company, a.Value, true, a))).ToList();
        return w.LowerIsBetter ? all.OrderBy(x => x.Item2).ThenBy(x => x.Item3 ? 0 : 1).ToList() : all.OrderByDescending(x => x.Item2).ThenBy(x => x.Item3 ? 0 : 1).ToList();
    }
}

public partial class GameState
{
    /// <summary>Round Z4: the weekly challenge this game plays (null = none). Kept on the HQ.</summary>
    public WeeklyRun Weekly { get; set; }

    /// <summary>A weekly challenge that keeps the land as it is (city plot) or allows only one campus.</summary>
    [JsonIgnore] public bool WeeklyFixedLand => Head.Weekly?.Def.FixedLand == true;
    [JsonIgnore] public bool WeeklyOneCampus => Head.Weekly?.Def.OneCampus == true;

    /// <summary>Racks that run and are online right now (what counts in a storm).</summary>
    [JsonIgnore] public int UpRacks => (int)Math.Floor(CurrentUptime() * Infra.LiveRacks + 1e-6);

    /// <summary>Every tick on the HQ: start and finish the storms of the storm-season challenge and keep the fewest racks that stayed up.</summary>
    void WeeklyTick()
    {
        if (Weekly == null || Branch || ScenarioEnded) return;
        foreach (var st in Weekly.Storms)
        {
            if (st.Done || Hours < st.Start) continue;
            if (!st.Started)
            {
                st.Started = true;
                var left = st.Start + st.Hours - Hours;
                if (left <= 0) { st.Done = true; st.Racks = 0; continue; }
                StartEvent(EventKind.CityOutage, left);
                st.Racks = UpRacks;
                var no = Weekly.Storms.IndexOf(st) + 1;
                Notes.Add(("msg_wk_storm", $"{no}¦{Weekly.Storms.Count}¦{Math.Round(st.Hours)}"));
                Log("ev_outage");
                continue;
            }
            st.Racks = Math.Min(st.Racks, UpRacks);
            if (Hours >= st.Start + st.Hours)
            {
                st.Done = true;
                Notes.Add(("msg_wk_storm_over", $"{Weekly.Storms.IndexOf(st) + 1}¦{st.Racks}"));
            }
        }
    }

    /// <summary>Daily: the value of the weekly challenge, kept as the best so far.</summary>
    double WeeklyValue(ScenarioDef d, double v)
    {
        if (Weekly == null) return v;
        if (double.IsNaN(Weekly.Best) || Sim.Weekly.Better(d.LowerIsBetter, v, Weekly.Best)) Weekly.Best = v;
        return Weekly.Best;
    }
}
