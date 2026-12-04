using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Round Z2, Infrastructure › Waste heat (of the campus in view): the neighbour who buys the heat, what the heat
/// exchangers deliver now, the season of the contract, the water temperature (liquid-cooled racks give warmer water,
/// worth more) and the monthly statement.
/// </summary>
public partial class GrowthPanel
{
    static readonly Color HeatColor = new("#e8734a");

    static string HeatSig(GameState s) =>
        $"{s.Exchangers.Count}:{(int)(s.HeatKw / 50)}:{(int)s.HeatTemp}:{s.HeatMonths.Count}:{s.HeatLegacy}:{s.TomatoWeek}";

    void HeatTab(GameState s)
    {
        _content.AddChild(Ui.Heading("gr_tab_heat", 16, HeatColor));
        _content.AddChild(Wrapped(Loc.T("heat_help")));
        var kind = s.HeatBuyer;
        var def = HeatReuse.Def(kind);
        var key = def.Key;

        // the neighbour
        var buyer = Card(HeatColor, out var bv);
        bv.AddChild(Title(s.HeatBuyerName));
        bv.AddChild(Plain(Loc.T(key), 13, HeatColor));
        bv.AddChild(Wrapped(Loc.T(key + "_desc")));
        bv.AddChild(Plain(Loc.T("heat_contract", N(def.PeakMw, "0.0"), N(def.PricePerMwh, "0"), N(def.PricePerMwh * (1 + HeatReuse.HotBonus), "0")), 13));
        _content.AddChild(buyer);

        if (s.HeatLegacy && s.Exchangers.Count == 0)
            _content.AddChild(Wrapped(Loc.T("heat_legacy", Ui.Money(s.HeatIncomePerMonth)), 13, Brand.Amber));

        // what flows now
        var now = Card(Brand.Power, out var nv);
        nv.AddChild(Title(Loc.T("heat_now")));
        if (s.Exchangers.Count == 0)
        {
            nv.AddChild(Wrapped(Loc.T(s.Done("cool_heat") ? "heat_none" : "heat_research"), 13, Brand.Amber));
        }
        else
        {
            var it = s.Infra.ItRunningKw;
            Line(nv, Loc.T("heat_exchangers"), Loc.T("heat_exchangers_val", s.Exchangers.Count, N(s.ExchangerKw / 1000, "0.0")));
            Line(nv, Loc.T("heat_demand"), N(s.HeatDemandKw / 1000, "0.00") + " MW");
            Line(nv, Loc.T("heat_delivered"), N(s.HeatKw / 1000, "0.00") + " MW", Brand.Ok);
            var share = it <= 0 ? 0 : s.HeatKw / it;
            var row = Row(10);
            var lab = Plain(Loc.T("heat_share"), 14); lab.CustomMinimumSize = new Vector2(220, 0);
            row.AddChild(lab); row.AddChild(Bar(share * 100, HeatColor)); row.AddChild(Plain(Pct(share), 14));
            nv.AddChild(row);
            Line(nv, Loc.T("heat_temp"), Loc.T("heat_temp_val", N(s.HeatTemp, "0"), Pct(s.LiquidShare())), s.HeatTemp >= 38 ? Brand.Ok : Brand.Ink);
            Line(nv, Loc.T("heat_income"), Ui.Money((long)Math.Round(s.HeatEurDay)) + " / " + Loc.T("heat_day") + " · " + Ui.Money(s.HeatIncomePerMonth) + " / " + Loc.T("heat_month"), Brand.Ok);
            nv.AddChild(Plain(Loc.T("heat_tip_liquid"), 12, Brand.InkDim));
        }
        _content.AddChild(now);

        // the season: what the buyer takes per month
        var season = Card(Brand.Cooling, out var sv);
        sv.AddChild(Title(Loc.T("heat_season")));
        sv.AddChild(Plain(Loc.T("heat_season_help"), 12, Brand.InkDim));
        var peak = Enumerable.Range(1, 12).Max(m => s.HeatDemandIn(m));
        var cap = Math.Min(s.ExchangerKw, s.Infra.ItRunningKw * HeatReuse.Recoverable);
        for (var m = 1; m <= 12; m++)
        {
            var d = s.HeatDemandIn(m);
            var r = Row(8);
            var ml = Plain(new DateTime(2027, m, 1).ToString("MMM", Culture), 13); ml.CustomMinimumSize = new Vector2(46, 0);
            r.AddChild(ml);
            r.AddChild(Bar(peak <= 0 ? 0 : d / peak * 100, m == s.Date.Month ? HeatColor : new Color(HeatColor, 0.5f)));
            var take = Math.Min(d, cap);
            var vl = Plain(N(d / 1000, "0.0") + " MW" + (s.Exchangers.Count > 0 ? " · " + Loc.T("heat_we", N(take / 1000, "0.0")) : ""), 13);
            vl.CustomMinimumSize = new Vector2(170, 0);
            r.AddChild(vl);
            sv.AddChild(r);
        }
        _content.AddChild(season);

        // what the neighbour does with it
        var year = s.HeatMonths.TakeLast(12).ToList();
        var mwh = year.Sum(m => m.Mwh);
        if (mwh > 0)
        {
            var extra = Card(Brand.Ok, out var ev);
            ev.AddChild(Title(Loc.T("heat_year")));
            ev.AddChild(Plain(Loc.T("heat_year_line", N(mwh, "N0"), Ui.Money((long)Math.Round(year.Sum(m => m.Euros)))), 14));
            ev.AddChild(Wrapped(kind switch
            {
                HeatBuyerKind.District => Loc.T("heat_homes", N(mwh / HeatReuse.HomeMwhYear, "N0")),
                HeatBuyerKind.Pool => Loc.T("heat_pool_line", N(mwh / 0.35, "N0")),
                _ => Loc.T("heat_greenhouse_line", N(mwh * 0.06, "N0")),
            }, 13, Brand.Ink));
            if (kind == HeatBuyerKind.Greenhouse)
                ev.AddChild(Plain(s.TomatoWeek ? Loc.T("heat_tomato_week") : Loc.T("heat_grower_visit"), 12, Brand.InkDim));
            _content.AddChild(extra);

            // the statement per month
            _content.AddChild(Ui.Heading("heat_statement", 13));
            var head = Row(8);
            foreach (var (t, w) in new[] { ("heat_col_month", 110), ("heat_col_demand", 110), ("heat_col_mwh", 110), ("heat_col_temp", 80), ("heat_col_eur", 110) })
            { var l = Plain(Loc.T(t), 12, Brand.InkDim); l.CustomMinimumSize = new Vector2(w, 0); head.AddChild(l); }
            _content.AddChild(head);
            foreach (var m in s.HeatMonths.TakeLast(12).Reverse())
            {
                var r = Row(8);
                foreach (var (t, w) in new[]
                {
                    (new DateTime(m.Year, m.Month, 1).ToString("MMM yyyy", Culture), 110), (N(m.DemandMwh, "N0"), 110), (N(m.Mwh, "N0"), 110),
                    (N(m.Temp, "0") + " °C", 80), (Ui.Money((long)Math.Round(m.Euros)), 110),
                })
                { var l = Plain(t, 13); l.CustomMinimumSize = new Vector2(w, 0); r.AddChild(l); }
                _content.AddChild(r);
            }
        }
        _content.AddChild(Plain(Loc.T("heat_esg", N(s.EsgLines().First(l => l.Key == "esg_heat").Points, "0")), 12, Brand.InkDim));
    }

    static void Line(VBoxContainer v, string label, string value, Color? c = null)
    {
        var r = Row(10);
        var l = Plain(label, 14); l.CustomMinimumSize = new Vector2(220, 0);
        r.AddChild(l);
        var val = Plain(value, 14, c ?? Brand.Ink); val.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        r.AddChild(val);
        v.AddChild(r);
    }
}
