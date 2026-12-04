using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;

namespace DatacenterArchitect;

/// <summary>Round Z4: the weekly challenge keeps its record in the profile and starts from the Progress screen.</summary>
public partial class Main
{
    double _weeklySave;

    /// <summary>Once a second (and on a medal): the best value of a weekly game goes into the week's list. Written to disk at most every 20 s unless forced.</summary>
    void WeeklyRecord(bool force)
    {
        var hq = _state?.Head;
        var w = hq?.Weekly;
        if (w == null || double.IsNaN(w.Best)) return;
        var d = w.Def;
        if (d.LowerIsBetter ? w.Best >= 9 : w.Best <= 0) return;
        _weeklySave -= 1;
        var save = force || _weeklySave <= 0;
        Profile.Instance.RecordWeek(w.Key, new WeeklyAttempt
        {
            GameId = hq.GameId, Company = hq.Options.Company, Value = w.Best, Medal = hq.ScenarioMedal, Date = DateTime.Now.ToString("yyyy-MM-dd"),
        }, d.LowerIsBetter, save);
        if (save) _weeklySave = 20;
    }

    /// <summary>The new-game dialog with this week's challenge picked; the running game is saved first.</summary>
    void OpenWeeklyDialog() => _ui.AddChild(new NewGameDialog(o => { Autosave(); StartNew(o); }, weekly: true));

    /// <summary>
    /// Screenshot setup: --weekly-demo panel (this week as the running game, a few attempts and earlier weeks; use with --section 7,5),
    /// storm (the storm season with storm 2 blowing, generators running) or menu (the new-game dialog with this week's challenge).
    /// </summary>
    void WeeklyDemo(string mode)
    {
        if (mode == "menu") { _ui.AddChild(new NewGameDialog(_ => { }, weekly: true)); return; }
        var s = _state;
        s.Options.Creative = false; s.Options.CreativeOptions = new CreativeOptions();
        var now = Weekly.Current();
        var prof = Profile.Instance;
        if (mode == "storm")
        {
            var w = Weekly.For(now.Year, 52);
            s.ScenarioId = w.Id; s.ScenarioStartDay = s.Hours / 24 - 250; s.Options.Weekly = w.Key;
            s.Weekly = new WeeklyRun { Year = w.Year, Week = w.Week };
            s.Weekly.Storms.Add(new StormRun { Start = s.Hours - 24 * 80, Hours = 10, Started = true, Done = true, Racks = s.LiveRacks - 4 });
            s.Weekly.Storms.Add(new StormRun { Start = s.Hours + 1, Hours = 12 });
            s.Weekly.Storms.Add(new StormRun { Start = s.Hours + 24 * 70, Hours = 9 });
            foreach (var g in s.Objects.Where(o => o.Kind is ObjKind.Generator or ObjKind.Switchgear or ObjKind.Transformer)) g.Status = ObjStatus.Live;
            s.Options.Events = false;
            s.Advance(1.5);
            s.Weekly.Best = s.Weekly.StormScore;
            s.ScenarioMedal = Scenarios.MedalFor(w.Scenario, s.Weekly.Best);
            _world.SmokeDemo(3f);
        }
        else
        {
            s.ScenarioId = now.Id; s.ScenarioStartDay = s.Hours / 24 - 260; s.Options.Weekly = now.Key;
            s.Weekly = new WeeklyRun { Year = now.Year, Week = now.Week, Best = Weekly.ValueAt(now, 1.6) };
            s.ScenarioMedal = Scenarios.MedalFor(now.Scenario, s.Weekly.Best);
            prof.Weeks.Remove(now.Key);
            prof.RecordWeek(now.Key, new WeeklyAttempt { GameId = s.GameId, Company = s.Options.Company, Value = s.Weekly.Best, Medal = s.ScenarioMedal, Date = DateTime.Now.ToString("yyyy-MM-dd") }, now.LowerIsBetter, false);
            prof.RecordWeek(now.Key, new WeeklyAttempt { GameId = "demo1", Company = s.Options.Company, Value = Weekly.ValueAt(now, 0.8), Medal = 0, Date = DateTime.Now.AddDays(-2).ToString("yyyy-MM-dd") }, now.LowerIsBetter, false);
            for (var back = 1; back <= 3; back++)
            {
                var (y, wk) = Weekly.WeekOf(DateTime.Now.AddDays(-7 * back));
                var w = Weekly.For(y, wk);
                prof.Weeks.Remove(w.Key);
                var p = back switch { 1 => 2.3, 2 => 3.2, _ => 1.4 };
                prof.RecordWeek(w.Key, new WeeklyAttempt { GameId = "old" + back, Company = s.Options.Company, Value = Weekly.ValueAt(w, p), Medal = (int)Math.Floor(p), Date = DateTime.Now.AddDays(-7 * back).ToString("yyyy-MM-dd") }, w.LowerIsBetter, false);
            }
        }
        s.ClearNotes();
        s.Touch();
    }
}
