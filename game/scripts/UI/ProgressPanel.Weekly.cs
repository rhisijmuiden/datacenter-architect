using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Round Z4 (sketch board 12): the weekly challenge. This week's start and rules, the ranking with the AI players
/// and your own best attempts, and earlier weeks. Offline: everything is kept in the local profile.
/// </summary>
public partial class ProgressPanel
{
    /// <summary>A weekly result as text (storm racks, MW, PUE, € per month).</summary>
    public static string WeeklyValue(WeeklyDef w, double v) => w.Kind == WeeklyKind.Storm ? Loc.T("wk_racks", N(v)) : GoalText(w.Scenario, v);

    /// <summary>The rules of a week in short lines: start money, time, plot, and what is special about it.</summary>
    public static List<string> WeeklyRules(WeeklyDef w)
    {
        var list = new List<string>
        {
            Loc.T("wk_rule_money", Ui.Money(w.Money)),
            w.Days == 365 ? Loc.T("wk_rule_year") : w.Days % 365 == 0 ? Loc.T("wk_rule_years", w.Days / 365) : Loc.T("wk_rule_months", Math.Round(w.Days / 30.4)),
        };
        if (w.FixedLand) list.Add(Loc.T("wk_rule_fixed_land", w.PlotSize));
        if (w.OneCampus) list.Add(Loc.T("wk_rule_one_campus"));
        if (w.MinRacks > 0) list.Add(Loc.T("wk_rule_min_racks", w.MinRacks));
        if (w.Storms.Length > 0) list.Add(Loc.T("wk_rule_storms", w.Storms.Length));
        return list;
    }

    static string TimeLeftText(DateTime until)
    {
        var left = until - DateTime.Now;
        if (left.TotalHours < 1) return Loc.T("wk_new_soon");
        return left.TotalDays >= 1 ? Loc.T("wk_new_in_days", (int)left.TotalDays, left.Hours) : Loc.T("wk_new_in_hours", (int)left.TotalHours);
    }

    void WeeklyTab(GameState s)
    {
        var week = Weekly.Current();
        var playing = s.Weekly;
        var shown = playing != null && playing.Key != week.Key ? playing.Def : week;

        // ---- this week ----
        var card = Card(Brand.Amber, out var v);
        var top = new HBoxContainer(); top.AddThemeConstantOverride("separation", 10);
        top.AddChild(new TextureRect { Texture = GD.Load<Texture2D>("res://assets/icons/calendar.svg"), CustomMinimumSize = new Vector2(30, 30), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Modulate = Brand.Amber });
        var title = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; title.AddThemeConstantOverride("separation", 0);
        title.AddChild(Plain(Loc.T("wk_week", week.Week, week.Year), 13, Brand.Amber, Ui.BodySemi));
        title.AddChild(Plain(Loc.T("sc_" + week.Id), 22, Brand.Ink, Ui.DisplayBold));
        top.AddChild(title);
        top.AddChild(Plain(TimeLeftText(Weekly.EndsAt(week.Year, week.Week)), 14, Brand.InkDim, Ui.BodySemi));
        v.AddChild(top);
        v.AddChild(Wrapped(Loc.T("sc_" + week.Id + "_desc"), 14, Brand.Ink));
        v.AddChild(Plain(Loc.T("sc_" + week.Id + "_goal"), 15, Brand.Ink, Ui.BodySemi));
        var chips = new HFlowContainer(); chips.AddThemeConstantOverride("h_separation", 8); chips.AddThemeConstantOverride("v_separation", 6);
        foreach (var r in WeeklyRules(week))
        {
            var chip = new PanelContainer();
            chip.AddThemeStyleboxOverride("panel", Ui.Box(new Color(1, 1, 1, 0.05f), 12, Brand.Line, 1, 6));
            chip.AddChild(Plain(r, 13, Brand.Ink));
            chips.AddChild(chip);
        }
        v.AddChild(chips);
        v.AddChild(MedalRow(week, playing?.Key == week.Key ? s.ScenarioMedal : 0));
        if (playing?.Key == week.Key)
        {
            v.AddChild(new HSeparator());
            var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 10);
            var now = Plain(Loc.T("wk_your_best", double.IsNaN(playing.Best) ? "-" : WeeklyValue(week, playing.Best)), 18, Brand.Amber, Ui.DisplaySemi);
            now.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(now);
            row.AddChild(Plain(s.ScenarioEnded ? Loc.T("pg_scenario_over") : Loc.T("pg_days_left", N(s.ScenarioDaysLeft)), 15, s.ScenarioEnded ? Brand.Ok : Brand.Amber, Ui.BodySemi));
            v.AddChild(row);
            if (week.Kind == WeeklyKind.Storm) v.AddChild(StormRow(playing));
        }
        else
        {
            var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 10);
            row.AddChild(Wrapped(Loc.T("wk_same_start"), 13));
            if (StartWeekly != null) row.AddChild(Ui.Primary("wk_start", () => StartWeekly()));
            v.AddChild(row);
        }
        _content.AddChild(card);

        // a weekly game from an earlier week keeps counting for that week
        if (shown != week && playing != null)
        {
            var old = Card(Brand.Cooling, out var ov);
            ov.AddChild(Plain(Loc.T("wk_playing_old", shown.Week, Loc.T("sc_" + shown.Id)), 16, Brand.Ink, Ui.BodySemi));
            ov.AddChild(Plain(Loc.T("wk_your_best", double.IsNaN(playing.Best) ? "-" : WeeklyValue(shown, playing.Best)), 16, Brand.Amber, Ui.DisplaySemi));
            if (shown.Kind == WeeklyKind.Storm) ov.AddChild(StormRow(playing));
            _content.AddChild(old);
        }

        // ---- ranking ----
        _content.AddChild(Ui.Heading(Loc.T("wk_ranking", shown.Week)));
        var mine = Profile.Instance.Attempts(shown.Key);
        var ranking = Weekly.Ranking(shown, mine);
        var current = playing?.Key == shown.Key ? s.GameId : null;
        var rank = 1;
        foreach (var (name, value, me, attempt) in ranking)
        {
            var medal = Scenarios.MedalFor(shown.Scenario, value);
            var line = new PanelContainer();
            line.AddThemeStyleboxOverride("panel", Ui.Box(me ? new Color(Brand.Amber, 0.08f) : new Color(1, 1, 1, 0.02f), 6, me ? new Color(Brand.Amber, 0.5f) : Brand.Line, 1, 8));
            var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 10);
            var r = Plain($"{rank}.", 16, rank <= 3 ? MedalColor(4 - rank) : Brand.InkDim, Ui.DisplaySemi); r.CustomMinimumSize = new Vector2(34, 0);
            row.AddChild(r);
            var who = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; who.AddThemeConstantOverride("separation", 0);
            who.AddChild(Plain(name, 15, me ? Brand.Amber : Brand.Ink, me ? Ui.BodySemi : null));
            who.AddChild(Plain(me ? Loc.T(attempt.GameId == current ? "wk_this_game" : "wk_attempt_on", attempt.Date) : Loc.T("wk_ai_player"), 12, Brand.InkDim));
            row.AddChild(who);
            if (medal > 0)
                row.AddChild(new TextureRect { Texture = GD.Load<Texture2D>("res://assets/icons/medal.svg"), CustomMinimumSize = new Vector2(20, 20), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Modulate = MedalColor(medal), SizeFlagsVertical = SizeFlags.ShrinkCenter });
            var val = Plain(WeeklyValue(shown, value), 15, me ? Brand.Amber : Brand.Ink, Ui.BodySemi); val.CustomMinimumSize = new Vector2(130, 0); val.HorizontalAlignment = HorizontalAlignment.Right;
            row.AddChild(val);
            line.AddChild(row);
            _content.AddChild(line);
            rank++;
        }
        if (mine.Count == 0) _content.AddChild(Wrapped(Loc.T("wk_no_attempts"), 13));
        var best = mine.FirstOrDefault();
        if (best != null && Timelapse.Frames(best.GameId).Count > 0)
        {
            var tools = new HBoxContainer(); tools.AddThemeConstantOverride("separation", 8);
            tools.AddChild(Ui.Secondary("wk_best_timelapse", () => { var dir = Timelapse.DirOf(best.GameId); DirAccess.MakeDirRecursiveAbsolute(dir); OS.ShellOpen(ProjectSettings.GlobalizePath(dir)); }));
            _content.AddChild(tools);
        }
        _content.AddChild(Wrapped(Loc.T("wk_ranking_help"), 12));

        // ---- earlier weeks ----
        var earlier = Profile.Instance.Weeks.Where(kv => kv.Key != shown.Key && kv.Value.Count > 0).OrderByDescending(kv => kv.Key).Take(12).ToList();
        if (earlier.Count > 0)
        {
            _content.AddChild(Ui.Heading("wk_history"));
            foreach (var (key, list) in earlier)
            {
                if (!Weekly.TryParse(key, out var y, out var wk)) continue;
                var def = Weekly.For(y, wk);
                var top1 = list[0];
                var medal = list.Max(a => a.Medal);
                var place = Weekly.Ranking(def, list).FindIndex(x => x.mine) + 1;
                var c = Card(MedalColor(medal), out var cv);
                var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 10);
                row.AddChild(Plain(Loc.T("wk_week_short", wk), 14, Brand.InkDim, Ui.BodySemi));
                var n = Plain(Loc.T("sc_" + def.Id), 15, Brand.Ink, Ui.BodySemi); n.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(n);
                row.AddChild(Plain(Loc.T("wk_place", place, Weekly.Rivals + list.Count), 13, Brand.InkDim));
                row.AddChild(Plain(WeeklyValue(def, top1.Value), 14, Brand.Ink));
                row.AddChild(Plain(medal > 0 ? Loc.T(Scenarios.MedalKey(medal)) : Loc.T("medal_none"), 14, MedalColor(medal), Ui.BodySemi));
                cv.AddChild(row);
                _content.AddChild(c);
            }
        }
    }

    static HBoxContainer MedalRow(WeeklyDef w, int got)
    {
        var medals = new HBoxContainer(); medals.AddThemeConstantOverride("separation", 10);
        foreach (var (m, t) in new[] { (1, w.Bronze), (2, w.Silver), (3, w.Gold) })
        {
            var mc = Card(MedalColor(m), out var mv);
            if (got < m) mc.Modulate = new Color(1, 1, 1, got > 0 ? 0.55f : 0.85f);
            var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 6);
            row.AddChild(new TextureRect { Texture = GD.Load<Texture2D>("res://assets/icons/medal.svg"), CustomMinimumSize = new Vector2(22, 22), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Modulate = MedalColor(m) });
            row.AddChild(Plain(Loc.T(Scenarios.MedalKey(m)) + (got >= m ? "  ✓" : ""), 16, MedalColor(m), Ui.DisplaySemi));
            mv.AddChild(row);
            mv.AddChild(Plain(WeeklyValue(w, t), 14, Brand.Ink));
            medals.AddChild(mc);
        }
        return medals;
    }

    static HBoxContainer StormRow(WeeklyRun run)
    {
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 8);
        for (var i = 0; i < run.Storms.Count; i++)
        {
            var st = run.Storms[i];
            var state = st.Done ? Loc.T("wk_storm_done", st.Racks) : st.Started ? Loc.T("wk_storm_now", Math.Max(0, st.Racks)) : Loc.T("wk_storm_due", DayText(st.Start / 24));
            var c = Card(st.Done ? Brand.Ok : st.Started ? Brand.Critical : Brand.Line, out var cv);
            cv.AddChild(Plain(Loc.T("wk_storm_no", i + 1), 14, Brand.Ink, Ui.BodySemi));
            cv.AddChild(Plain(state, 13, st.Started && !st.Done ? Brand.Critical : Brand.InkDim));
            row.AddChild(c);
        }
        return row;
    }
}
