using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;

namespace DatacenterArchitect.Tests;

/// <summary>Round Z4: the weekly challenge (seed per week, four kinds, local records, AI players in the ranking).</summary>
public static partial class TestRunner
{
    static void WeeklyTests()
    {
        // ---- the week decides everything ----
        Check(Weekly.WeekOf(new DateTime(2026, 12, 4)) == (2026, 49), "4 December 2026 is ISO week 49");
        Check(Weekly.WeekOf(new DateTime(2027, 1, 1)) == (2026, 53), "1 January 2027 still belongs to week 53 of 2026");
        Check(Weekly.For(2026, 49).Kind == WeeklyKind.Pue && Weekly.For(2026, 50).Kind == WeeklyKind.City
            && Weekly.For(2026, 51).Kind == WeeklyKind.Geo && Weekly.For(2026, 52).Kind == WeeklyKind.Storm, "weeks 49-52 give the four kinds of the sketch");
        var a = Weekly.For(2026, 49); var b = Weekly.For(2026, 49);
        Check(a.Seed == b.Seed && a.Money == b.Money && a.MinRacks == b.MinRacks && a.Gold == b.Gold, "the same week always gives the same challenge");
        Check(Weekly.For(2026, 48).Seed != a.Seed && Weekly.For(2027, 49).Seed != a.Seed, "another week has another seed");
        Check(Weekly.TryParse(a.Key, out var py, out var pw) && py == 2026 && pw == 49 && a.Key == "2026-W49", "a week key reads back");
        Check(!Weekly.TryParse("2026-W60", out _, out _) && !Weekly.TryParse("../x", out _, out _) && !Weekly.TryParse(null, out _, out _), "bad week keys are refused");
        Check(Weekly.EndsAt(2026, 49) == new DateTime(2026, 12, 7), "the week ends on Monday 00:00");
        for (var w = 1; w <= 52; w++)
        {
            var d = Weekly.For(2027, w);
            var ok = d.Money > 0 && d.Days > 0 && (d.LowerIsBetter ? d.Gold < d.Silver && d.Silver < d.Bronze : d.Gold > d.Silver && d.Silver > d.Bronze);
            if (d.Kind == WeeklyKind.Storm) ok &= d.Storms.Length == 3 && d.Storms.All(x => x.Start / 24 < d.Days && x.Hours >= 8) && d.Storms.Zip(d.Storms.Skip(1)).All(p => p.First.Start < p.Second.Start);
            if (!ok) { Check(false, $"week {w} of 2027 has sound settings"); break; }
        }

        // ---- a weekly game: same start for everybody ----
        var o1 = new NewGameOptions { Company = "Alpha", Difficulty = 0, Creative = true, Disasters = true };
        var g1 = Weekly.Start(Weekly.For(2026, 52), o1);
        var g2 = Weekly.Start(Weekly.For(2026, 52), new NewGameOptions { Company = "Beta", Competitors = 5 });
        Check(g1.Seed == g2.Seed && g1.Money == g2.Money && g1.Money == Weekly.For(2026, 52).Money, "two players get the same seed and money");
        Check(g1.Competitors.Count == g2.Competitors.Count && g1.Competitors.Select(c => c.CapacityMw).SequenceEqual(g2.Competitors.Select(c => c.CapacityMw)), "the same rivals");
        Check(!g1.Options.Creative && !g1.Options.Disasters && g1.Options.Difficulty == 1 && g1.Options.Events && g1.Options.WeatherEffects, "the options are fixed for a weekly game");
        Check(g1.Scenario?.Id == "wk_storm" && g1.Weekly.Storms.Count == 3 && Math.Abs(g1.ScenarioDaysLeft - 365) < 1, "the storm season is a one-year scenario with three storms");
        Check(g1.Notes.Any(n => n.key == "msg_wk_start"), "the player is told about the week");
        var json = System.Text.Json.JsonSerializer.Serialize(g1);
        var back = System.Text.Json.JsonSerializer.Deserialize<GameState>(json);
        Check(back.Weekly?.Key == "2026-W52" && back.Weekly.Storms.Count == 3 && back.Options.Weekly == "2026-W52" && back.Scenario?.Id == "wk_storm", "a weekly game survives a save");
        var geo = Weekly.Start(Weekly.For(2026, 51), new NewGameOptions());
        Check(geo.Scenario.TotalDays == 548 && Math.Abs(geo.ScenarioDaysLeft - 548) < 1, "two cities, one bank runs 18 months");

        // ---- city plot: no land, one campus ----
        var city = Weekly.Start(Weekly.For(2026, 50), new NewGameOptions());
        Check(city.CanBuyLand() == "msg_wk_no_land", "a city plot cannot grow");
        var comp = Company.Of(city);
        Check(comp.CanBuyPlot(Plots.All.First()) == "msg_wk_one_campus" && comp.AddCampus(Cities.All.First(), 64, out var why, free: true) == null && why == "msg_wk_one_campus", "and has one campus");
        var geoComp = Company.Of(geo);
        Check(geoComp.CanBuyPlot(Plots.All.First(p => p.Cost < geo.Money)) == null, "two cities may buy a plot");

        // ---- best value counts, gold does not end a weekly game ----
        var pue = Quiet();
        pue.ScenarioId = "wk_pue"; pue.ScenarioStartDay = pue.Hours / 24;
        pue.Weekly = new WeeklyRun { Year = 2026, Week = 49 };
        var def = pue.Weekly.Def;
        Check(pue.Scenario?.Id == "wk_pue" && pue.Scenario.LowerIsBetter, "the weekly run gives the scenario");
        var m = pue.Scenario;
        Check(Math.Abs(GetWeeklyValue(pue, m, 1.5) - 1.5) < 1e-9 && Math.Abs(GetWeeklyValue(pue, m, 1.3) - 1.3) < 1e-9 && Math.Abs(GetWeeklyValue(pue, m, 1.45) - 1.3) < 1e-9, "the lowest PUE stays the best");
        pue.Weekly.Best = def.Gold - 0.05;
        pue.ClearNotes();
        pue.Advance(24);
        Check(pue.ScenarioMedal == 3 && !pue.ScenarioEnded, $"gold in a weekly game keeps it running to the deadline ({pue.ScenarioMedal})");
        pue.ScenarioStartDay -= def.Days + 2; pue.Advance(24);
        Check(pue.ScenarioEnded && pue.Notes.Any(n => n.key == "msg_wk_over"), "the weekly game ends at its deadline");

        // ---- storms: the grid goes down and racks that stay up count ----
        var st = Quiet();
        foreach (var g in st.Objects.Where(o => o.Kind is ObjKind.Generator or ObjKind.Switchgear or ObjKind.Transformer)) g.Status = ObjStatus.Live;
        st.ScenarioId = "wk_storm"; st.ScenarioStartDay = st.Hours / 24;
        st.Weekly = new WeeklyRun { Year = 2026, Week = 52, Storms = new() { new StormRun { Start = st.Hours + 2, Hours = 6 } } };
        var up = st.UpRacks;
        for (var i = 0; i < 6; i++) st.Advance(0.5);
        Check(st.GridDown && st.Weekly.Storms[0].Started && st.Notes.Any(n => n.key == "msg_wk_storm"), "the storm takes the grid down on its hour");
        for (var i = 0; i < 20; i++) st.Advance(0.5);
        var storm = st.Weekly.Storms[0];
        Check(storm.Done && !st.GridDown && st.Notes.Any(n => n.key == "msg_wk_storm_over"), "the storm passes");
        Check(storm.Racks > 0 && storm.Racks <= up && st.Weekly.StormScore == storm.Racks, $"racks on generators count ({storm.Racks} of {up})");

        // ---- records in the profile ----
        var list = new List<WeeklyAttempt>();
        Check(Weekly.Merge(list, new WeeklyAttempt { GameId = "g1", Company = "A", Value = 1.4, Medal = 1 }, true), "a first attempt is kept");
        Check(!Weekly.Merge(list, new WeeklyAttempt { GameId = "g1", Company = "A", Value = 1.5, Medal = 1 }, true) && list[0].Value == 1.4, "a worse value of the same game changes nothing");
        Weekly.Merge(list, new WeeklyAttempt { GameId = "g1", Company = "A", Value = 1.3, Medal = 2 }, true);
        Check(list.Count == 1 && list[0].Value == 1.3 && list[0].Medal == 2, "one game counts once, with its best");
        for (var i = 0; i < 8; i++) Weekly.Merge(list, new WeeklyAttempt { GameId = "x" + i, Company = "B", Value = 1.2 + i * 0.03 }, true);
        Check(list.Count == Weekly.MaxAttempts && list.Zip(list.Skip(1)).All(p => p.First.Value <= p.Second.Value) && list[0].Value == 1.2, "the best attempts are kept, best first");
        Check(!Weekly.Merge(list, new WeeklyAttempt { GameId = "", Value = 1 }, true) && !Weekly.Merge(list, new WeeklyAttempt { GameId = "n", Value = double.NaN }, true), "empty attempts are ignored");
        var enc = Profile.EncodeAttempts(new[] { new WeeklyAttempt { GameId = "abc", Company = "Pipe | Semi; Co", Value = 1234.5, Medal = 2, Date = "2026-12-04" } });
        var dec = Profile.DecodeAttempts(enc);
        Check(dec.Count == 1 && dec[0].Value == 1234.5 && dec[0].Medal == 2 && dec[0].GameId == "abc" && !dec[0].Company.Contains('|') && !dec[0].Company.Contains(';'), "attempts survive the profile file");
        Check(Profile.DecodeAttempts("junk;a|NaN|1|d|c;b|x|1|d|c").Count == 0, "a broken profile line is skipped");

        // ---- ranking with the AI players ----
        foreach (var w in new[] { Weekly.For(2026, 49), Weekly.For(2026, 50), Weekly.For(2026, 51), Weekly.For(2026, 52) })
        {
            var r1 = Weekly.RivalScores(w); var r2 = Weekly.RivalScores(w);
            Check(r1.Count == Weekly.Rivals && r1.SequenceEqual(r2) && r1.Select(x => x.name).Distinct().Count() == Weekly.Rivals, $"{w.Id}: five AI players, the same for everybody");
            var medals = r1.Select(x => Scenarios.MedalFor(w.Scenario, x.value)).ToList();
            Check(medals.Min() <= 1 && medals.Max() >= 2, $"{w.Id}: the AI players spread over the medals ({string.Join(",", medals)})");
            var mine = new List<WeeklyAttempt> { new() { GameId = "me", Company = "Me", Value = Weekly.ValueAt(w, 2.5) } };
            var rank = Weekly.Ranking(w, mine);
            var at = rank.FindIndex(x => x.mine);
            Check(rank.Count == Weekly.Rivals + 1 && at > 0 && at < rank.Count - 1, $"{w.Id}: a silver-and-a-half result sits between the AI players");
        }
        Check(Math.Abs(Weekly.ValueAt(a, 1) - a.Bronze) < 1e-9 && Math.Abs(Weekly.ValueAt(a, 3) - a.Gold) < 1e-9 && Weekly.ValueAt(a, 4) < a.Gold, "the medal scale follows the thresholds (also for lower is better)");

        // ---- texts ----
        foreach (var k in Enum.GetValues<WeeklyKind>())
            foreach (var key in new[] { "sc_" + Weekly.IdOf(k), "sc_" + Weekly.IdOf(k) + "_desc", "sc_" + Weekly.IdOf(k) + "_goal" })
                Check(Loc.T(key) != key, $"text {key} exists");
        Check(ProgressPanel.WeeklyRules(Weekly.For(2026, 50)).Count >= 4 && ProgressPanel.WeeklyValue(Weekly.For(2026, 52), 120).Contains("120"), "the rules and values are written out");
    }

    static double GetWeeklyValue(GameState s, ScenarioDef d, double v)
    {
        var m = typeof(GameState).GetMethod("WeeklyValue", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        return (double)m.Invoke(s, new object[] { d, v });
    }
}
