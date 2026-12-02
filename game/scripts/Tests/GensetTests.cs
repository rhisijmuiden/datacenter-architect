using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;
using DatacenterArchitect.World;

namespace DatacenterArchitect.Tests;

/// <summary>Generators: container size, when they run (smoke and sound), the cold-start smoke curve and the grid alarm.</summary>
public static partial class TestRunner
{
    static void GensetTests()
    {
        Loc.Load();
        Check(Catalog.Objects[ObjKind.Generator].W == 6 && Catalog.Objects[ObjKind.Generator].D == 3, "a 1 MW generator is a 20 ft container (6 x 3 cells)");
        var s = Quiet();
        var gens = s.Objects.Where(o => o.Kind == ObjKind.Generator).ToList();
        Check(gens.Count == 4, "the demo site has four generators (" + gens.Count + ")");
        foreach (var g in gens) g.Status = ObjStatus.Live;
        s.Touch();
        // a quiet Tuesday: nothing runs
        s.Hours = Math.Floor(s.Hours / 24) * 24 + 12;
        while (s.Date.DayOfWeek != DayOfWeek.Tuesday) s.Hours += 24;
        Check(s.GeneratorsRunning == 0 && !s.GeneratorTestRun, "with the grid up the generators stand still");
        // the weekly test run: Monday 10:00 to 11:00
        while (s.Date.DayOfWeek != DayOfWeek.Monday) s.Hours += 24;
        s.Hours = Math.Floor(s.Hours / 24) * 24 + 10.5;
        Check(s.GeneratorTestRun && s.GeneratorsRunning == 4, "Monday 10:00 all generators do their test run");
        s.Hours += 1;
        Check(!s.GeneratorTestRun && s.GeneratorsRunning == 0, "the test run is over at 11:00");
        // a city power cut: the generators take over and the alarm says so
        s.StartEvent(EventKind.CityOutage, 6);
        Check(s.GridDown && s.OnGeneratorPower && s.GeneratorsRunning == 4, "in a power cut the generators run");
        Check(Math.Abs(s.GridBackInHours - 6) < 1e-6 && s.FuelLeftHours > 0, "the alarm knows when the grid is back and how much diesel is left");
        var (title, text) = Hud.GridAlarmText(s);
        Check(title == Loc.T("alarm_grid_title") && text.Contains("4"), "alarm on generators: " + title + " / " + text);
        gens[0].Broken = true;
        Check(s.GeneratorsRunning == 3, "a broken generator does not run");
        gens[0].Broken = false;
        // no switchgear: nothing starts the generators, the site goes dark
        foreach (var sw in s.Objects.Where(o => o.Kind == ObjKind.Switchgear).ToList()) s.Objects.Remove(sw);
        s.Touch();
        Check(!s.OnGeneratorPower && s.GeneratorsRunning == 0, "without an ATS the generators stay off");
        (title, text) = Hud.GridAlarmText(s);
        Check(title == Loc.T("alarm_dark_title") && text == Loc.T("alarm_grid_noats", Math.Max(0, s.Infra.LiveRacks - s.Infra.RunningRacks), 6), "alarm when dark: " + text);
        // cold start: no smoke while cranking, a full black burst, then thinning; longer on a cold day
        Check(WorldView.SootAt(0.2f, 10) == 0 && WorldView.SootAt(1.5f, 10) == 1, "black burst right after the start");
        Check(WorldView.SootAt(10, 10) < 0.5f && WorldView.SootAt(10, -5) > WorldView.SootAt(10, 25), "the black smoke thins, slower when it is cold");
        Check(WorldView.SootAt(120, 10) > 0 && WorldView.HazeAt(10) == 1, "a running engine keeps a light haze");
        Check(NoteStyle.Color("msg_ev_outage_gen") == Brand.Critical, "the grid failure toast is red");
        foreach (var k in new[] { "alarm_grid_title", "alarm_dark_title", "alarm_grid_gen", "alarm_fuel", "alarm_fuel_tech", "alarm_grid_short", "alarm_grid_dry", "alarm_grid_noats", "alarm_grid_nogen", "alarm_grid_click", "alarm_grid_tip" })
            Check(Loc.Table["nl"].ContainsKey(k), "Dutch text for " + k);
    }
}
