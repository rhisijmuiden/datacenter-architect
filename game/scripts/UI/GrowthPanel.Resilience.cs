using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Multi-site M4, Infrastructure › Resilience (of the campus in view): the running incident, how ready the campus is for a
/// flood, lightning and fire, the countermeasures per building and per hall, the quarterly DR test and the incident reports.
/// </summary>
public partial class GrowthPanel
{
    static int _openReport = -1;

    /// <summary>The incident report shown in full (screenshots).</summary>
    public static int OpenReport { set => _openReport = value; }

    static string ResilienceSig(GameState s) =>
        $"{s.Disasters.Count}:{s.ActiveDisaster?.Id}:{(s.ActiveDisaster != null ? (int)(s.Hours * 60) : 0)}:{s.DrDrills}:{s.LastDrill}:{s.Wadis}:{_openReport}|" +
        string.Join("", s.Buildings.Select(b => (b.LightningRods ? 1 : 0) + (b.FloodGuard ? 2 : 0))) + "|" +
        string.Join("", s.Rooms.Where(r => r.Type == RoomType.DataHall).Select(r => $"{(r.GasSuppression ? 1 : 0)}{r.Upgrade}"));

    void ResilienceTab(GameState s)
    {
        _content.AddChild(Ui.Heading("gr_tab_resilience", 16, Brand.Critical));
        _content.AddChild(Wrapped(Loc.T("res_help")));
        if (!s.Head.Options.Disasters) _content.AddChild(Plain(Loc.T("res_off"), 13, Brand.Amber));

        // the incident that runs now
        if (s.ActiveDisaster is { } live) _content.AddChild(IncidentCard.Build(s, live));

        // readiness per disaster
        var (flood, lightning, fire) = s.Readiness();
        var ready = Card(Brand.Cooling, out var rv);
        rv.AddChild(Title(Loc.T("res_ready", s.CampusCode(s))));
        var bs = s.Buildings.Where(b => b.Stage == Stage.Done).ToList();
        var halls = s.Rooms.Where(r => r.Type == RoomType.DataHall && r.Stage == Stage.Done).OrderBy(r => r.HallNo).ToList();
        var tall = bs.OrderByDescending(b => b.Floors).ThenByDescending(b => b.W * b.D).ThenBy(b => b.Id).FirstOrDefault();
        ReadyRow(rv, "res_flood", flood, Loc.T("res_flood_line", s.Wadis, Pct(s.WadiCover), bs.Count(b => b.FloodGuard), bs.Count));
        ReadyRow(rv, "res_lightning", lightning, Loc.T("res_lightning_line", bs.Count(b => b.LightningRods), bs.Count, Loc.T(tall?.LightningRods == true ? "res_yes" : "res_no")));
        ReadyRow(rv, "res_fire", fire, Loc.T("res_fire_line", halls.Count(r => r.GasSuppression), halls.Count));
        rv.AddChild(Plain(Loc.T("res_wadi_tip"), 12, Brand.InkDim));
        rv.AddChild(Plain(Loc.T("res_insurance", Loc.T("risk_ins_" + Math.Clamp(s.Head.Insurance, 0, 2))), 12, Brand.InkDim));
        _content.AddChild(ready);

        // countermeasures per building
        if (bs.Count > 0)
        {
            var card = Card(Brand.Amber, out var bv);
            bv.AddChild(Title(Loc.T("res_buildings")));
            foreach (var b in bs.OrderBy(b => b.Id))
            {
                var row = Row(10);
                var name = Loc.T("bld_" + b.Kind.ToString().ToLowerInvariant()) + " · " + Loc.T("res_floors", b.Floors) + (b.Basement ? " " + Loc.T("res_basement") : "");
                var l = Plain(name, 14); l.SizeFlagsHorizontal = SizeFlags.ExpandFill; l.ClipText = true; l.AutowrapMode = TextServer.AutowrapMode.Off; l.CustomMinimumSize = new Vector2(160, 0);
                row.AddChild(l);
                var bb = b;
                row.AddChild(Fit(b.LightningRods ? Plain(Loc.T("res_rods_have"), 13, Brand.Ok)
                    : Act(Loc.T("res_rods", Ui.Money(GameState.RodsCost(b))), st => st.Protect(bb, true), s.CanProtect(b, true) == null)));
                row.AddChild(Fit(b.FloodGuard ? Plain(Loc.T("res_guard_have"), 13, Brand.Ok)
                    : Act(Loc.T("res_guard", Ui.Money(s.GuardCost(b))), st => st.Protect(bb, false), s.CanProtect(b, false) == null)));
                bv.AddChild(row);
            }
            _content.AddChild(card);
        }

        // gas suppression per hall
        if (halls.Count > 0)
        {
            var card = Card(Brand.Critical, out var hv);
            hv.AddChild(Title(Loc.T("res_halls")));
            foreach (var r in halls)
            {
                var row = Row(10);
                var l = Plain($"{s.HallCode(r)} · {r.Area} m²" + (string.IsNullOrEmpty(r.Name) ? "" : " · " + r.Name), 14); l.SizeFlagsHorizontal = SizeFlags.ExpandFill; l.ClipText = true; l.AutowrapMode = TextServer.AutowrapMode.Off; l.CustomMinimumSize = new Vector2(160, 0);
                row.AddChild(l);
                var rr = r;
                row.AddChild(Fit(r.GasSuppression ? Plain(Loc.T("res_gas_have"), 13, Brand.Ok)
                    : r.Upgrade == 3 || r.UpgradeQueue.Contains(3) ? Plain(Loc.T("res_gas_busy"), 13, Brand.Amber)
                    : Act(Loc.T("res_gas", Ui.Money(GameState.GasCost(r))), st => st.InstallGas(rr), s.CanGas(r) == null)));
                hv.AddChild(row);
            }
            _content.AddChild(card);
        }

        // DR test
        var dr = Card(Brand.Cooling, out var dv);
        dv.AddChild(Title(Loc.T("res_drill")));
        dv.AddChild(Wrapped(Loc.T("res_drill_help")));
        var cb = new CheckButton { Text = Loc.T("res_drill_on", Ui.Money(GameState.DrillCost)), ButtonPressed = s.DrDrills, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
        cb.Toggled += on => { Cur.SetDrills(on); _sig = null; };
        dv.AddChild(cb);
        var last = s.LastDrill < 0 ? Loc.T("res_drill_never") : GameState.Epoch.AddDays(s.LastDrill).ToString("d MMM yyyy", Culture);
        var next = s.DrDrills ? NextDrill(s.Date).ToString("d MMM yyyy", Culture) : Loc.T("res_drill_none");
        dv.AddChild(Plain(Loc.T("res_drill_last", last, next), 13));
        var geo = s.Deals.Where(d => d.State == DealState.Active && !d.Mirror).ToList();
        dv.AddChild(Plain(Loc.T("res_drill_geo", geo.Count(d => d.Geo == GeoKind.ActiveActive), geo.Count(d => d.Geo == GeoKind.ActivePassive)), 13, Brand.InkDim));
        dv.AddChild(Plain(Loc.T("res_failover", s.FailoverMinutes().ToString("0", Culture)), 12, Brand.InkDim));
        dv.AddChild(Act(Loc.T("res_drill_now"), st => st.ActiveDisaster != null ? "msg_upgrade_busy" : st.StartDrill(true) == null ? "msg_needs_hall" : null, s.ActiveDisaster == null && halls.Count > 0));
        _content.AddChild(dr);

        // incident reports, newest first
        _content.AddChild(Ui.Heading("res_reports", 13));
        var reports = s.Disasters.Where(d => d.Over || d.StartHour > s.Hours || d != s.ActiveDisaster).Reverse().ToList();
        if (reports.Count == 0) _content.AddChild(Plain(Loc.T("res_none"), 13, Brand.InkDim));
        foreach (var d in reports)
        {
            var open = d.Id == _openReport;
            _content.AddChild(IncidentCard.Build(s, d, !open));
            var id = d.Id;
            var b = Ui.Secondary(Loc.T(open ? "res_hide" : "res_show"), () => { _openReport = open ? -1 : id; _sig = null; Refresh(true); });
            b.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            b.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            _content.AddChild(b);
        }
    }

    /// <summary>A button or status label at the end of a row: its own width, no wrapping.</summary>
    static Control Fit(Control c)
    {
        c.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        if (c is Label l) l.AutowrapMode = TextServer.AutowrapMode.Off;
        return c;
    }

    static DateTime NextDrill(DateTime now)
    {
        var d = now.Date.AddDays(1);
        for (var i = 0; i < 400; i++, d = d.AddDays(1)) if (GameState.DrillSunday(d)) return d;
        return d;
    }

    void ReadyRow(VBoxContainer v, string key, double value, string line)
    {
        var c = value >= 0.8 ? Brand.Ok : value >= 0.4 ? Brand.Amber : Brand.Critical;
        var row = Row(10);
        var t = Plain(Loc.T(key), 15); t.CustomMinimumSize = new Vector2(120, 0);
        row.AddChild(t);
        row.AddChild(Bar(value * 100, c, 220));
        row.AddChild(Plain(Pct(value), 14, c));
        v.AddChild(row);
        v.AddChild(Plain(line, 12, Brand.InkDim));
    }
}
