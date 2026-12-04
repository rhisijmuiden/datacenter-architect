using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Round Z2, Infrastructure › Server lifecycle (of the campus in view): the server generations on the market, the
/// customers' servers by generation and age with their next refresh (and the ones waiting for room), the refurbish
/// room with its policy and the e-waste report.
/// </summary>
public partial class GrowthPanel
{
    public Action<int> ShowHall;

    static readonly Color LifeColor = new("#8fc26a");

    static string LifecycleSig(GameState s) =>
        $"{s.RefurbPolicy}:{s.OldServers}:{(int)(s.EwasteKg / 100)}:{s.Ewaste.Count}:{s.Ewaste.LastOrDefault()?.In}:{s.GenSeen}:{s.RefurbBenches}:{s.HasEwasteBin}:{s.HasShredder}|" +
        string.Join("", s.Deals.Where(d => d.Gen > 0 && d.State == DealState.Active).Select(d => $"{d.Gen}{(int)d.Refresh}"));

    void LifecycleTab(GameState s)
    {
        _content.AddChild(Ui.Heading("gr_tab_lifecycle", 16, LifeColor));
        _content.AddChild(Wrapped(Loc.T("life_help")));

        // generations on the market
        var gens = Card(Brand.Cooling, out var gv);
        gv.AddChild(Title(Loc.T("life_gens")));
        var cur = s.CurrentGen.Gen;
        foreach (var g in ServerGens.All)
        {
            var r = Row(10);
            var c = g.Gen == cur ? Brand.Ok : g.Gen > cur ? Brand.InkDim : Brand.Ink;
            var name = Plain(g.Name, 14, c); name.CustomMinimumSize = new Vector2(230, 0);
            r.AddChild(name);
            var when = Plain((g.Gen > cur ? Loc.T("life_expected") + " " : "") + g.Launch.ToString("MMM yyyy", Culture), 13, c); when.CustomMinimumSize = new Vector2(150, 0);
            r.AddChild(when);
            r.AddChild(Plain(Loc.T("life_kw", N(Catalog.Objects[ObjKind.Rack].PowerKw * g.Factor, "0.0")), 13, c));
            var count = s.Deals.Where(d => d.State == DealState.Active && d.Gen == g.Gen).Sum(d => d.RackIds.Count);
            if (count > 0) r.AddChild(Plain(Loc.T("life_racks", count), 13, Brand.InkDim));
            if (g.Gen == cur) r.AddChild(Plain(Loc.T("life_current"), 12, Brand.Ok));
            gv.AddChild(r);
        }
        gv.AddChild(Plain(Loc.T("life_gens_tip"), 12, Brand.InkDim));
        _content.AddChild(gens);

        // customers waiting for room for their new servers
        var waiting = s.Deals.Where(d => d.State == DealState.Active && d.Refresh == RefreshState.NoRoom).ToList();
        if (waiting.Count > 0)
        {
            var card = Card(Brand.Critical, out var wv);
            wv.AddChild(Title(Loc.T("life_noroom")));
            wv.AddChild(Wrapped(Loc.T("life_noroom_help"), 12));
            foreach (var d in waiting)
            {
                var hall = s.Rooms.FirstOrDefault(r => r.Id == d.RefreshHall);
                var r = Row(10);
                var l = Plain(Loc.T("life_noroom_line", CompanyPanel.DealName(d), hall != null ? s.HallCode(hall) : "?", N(Math.Ceiling(d.RefreshKw), "0"), N(Math.Max(0, d.RefreshUntil - s.Day), "0")), 13, Brand.Ink);
                l.SizeFlagsHorizontal = SizeFlags.ExpandFill; l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                r.AddChild(l);
                if (hall != null && ShowHall != null)
                {
                    var id = hall.Id;
                    var b = Ui.Secondary(Loc.T("life_goto"), () => ShowHall(id));
                    b.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
                    r.AddChild(Fit(b));
                }
                wv.AddChild(r);
            }
            _content.AddChild(card);
        }

        // customers' servers by age, the next refresh first
        var deals = s.Deals.Where(d => d.State == DealState.Active && d.Gen > 0 && !d.Mirror && d.RackIds.Count > 0)
            .OrderBy(d => ServerGens.Life(d.Id) - s.ServerAge(d)).ToList();
        var ages = Card(LifeColor, out var av);
        av.AddChild(Title(Loc.T("life_customers")));
        if (deals.Count == 0) av.AddChild(Plain(Loc.T("life_no_customers"), 13, Brand.InkDim));
        foreach (var d in deals.Take(14))
        {
            var r = Row(10);
            var n = Plain(CompanyPanel.DealName(d), 13); n.CustomMinimumSize = new Vector2(220, 0); n.ClipText = true; n.AutowrapMode = TextServer.AutowrapMode.Off;
            r.AddChild(n);
            var g = Plain("Gen " + d.Gen, 13, GenColor(d.Gen)); g.CustomMinimumSize = new Vector2(60, 0);
            r.AddChild(g);
            var left = ServerGens.Life(d.Id) - s.ServerAge(d);
            var state = d.Refresh switch
            {
                RefreshState.Underway => Plain(Loc.T("life_underway", "Gen " + d.RefreshTo), 13, Brand.Amber),
                RefreshState.NoRoom => Plain(Loc.T("life_waiting"), 13, Brand.Critical),
                _ => Plain(Loc.T("life_age", N(s.ServerAge(d), "0.0"), left <= 0 || d.RefreshEarly ? Loc.T("life_due") : Loc.T("life_in_years", N(left, "0.0"))), 13, left < 0.5 ? Brand.Amber : Brand.Ink),
            };
            state.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            r.AddChild(state);
            r.AddChild(Plain(Loc.T("life_racks", d.RackIds.Count), 12, Brand.InkDim));
            av.AddChild(r);
        }
        if (deals.Count > 14) av.AddChild(Plain(Loc.T("life_more", deals.Count - 14), 12, Brand.InkDim));
        _content.AddChild(ages);

        // refurbish room and what happens to the old servers
        var rf = Card(Brand.Amber, out var rv);
        rv.AddChild(Title(Loc.T("life_refurb")));
        rv.AddChild(Plain(s.RefurbBenches > 0 ? Loc.T("life_refurb_line", s.RefurbBenches, s.RefurbPerDay, s.OldServers) : Loc.T("life_refurb_none"), 13, s.RefurbBenches > 0 ? Brand.Ink : Brand.Amber));
        var pick = Row(6);
        foreach (var use in Enum.GetValues<RefurbUse>())
        {
            var u = use;
            var on = s.RefurbPolicy == use;
            var b = on ? Ui.Primary(Loc.T("refurb_" + use.ToString().ToLowerInvariant()), () => { }) : Ui.Secondary(Loc.T("refurb_" + use.ToString().ToLowerInvariant()), () => { Cur.RefurbPolicy = u; _sig = null; Refresh(true); });
            b.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            b.AddThemeFontSizeOverride("font_size", 13);
            b.Disabled = use == RefurbUse.Hosting && !s.Head.Hosting.Started;
            pick.AddChild(b);
        }
        rv.AddChild(pick);
        rv.AddChild(Wrapped(Loc.T("refurb_" + s.RefurbPolicy.ToString().ToLowerInvariant() + "_desc"), 12));
        if (s.Head.Hosting.Refurbished > 0) rv.AddChild(Plain(Loc.T("life_hosting_refurb", s.Head.Hosting.Refurbished), 12, Brand.InkDim));
        _content.AddChild(rf);

        // e-waste
        var ew = Card(new Color("#f2c230"), out var ev);
        ev.AddChild(Title(Loc.T("life_ewaste")));
        if (s.HasEwasteBin)
        {
            var r = Row(10);
            var l = Plain(Loc.T("life_bin"), 14); l.CustomMinimumSize = new Vector2(160, 0);
            r.AddChild(l);
            r.AddChild(Bar(s.EwasteKg / GameState.EwasteBinKg * 100, new Color("#f2c230")));
            r.AddChild(Plain(Loc.T("life_bin_kg", N(s.EwasteKg, "N0"), N(GameState.EwasteBinKg, "N0")), 13));
            ev.AddChild(r);
        }
        else ev.AddChild(Plain(Loc.T("life_no_bin"), 13, Brand.InkDim));
        ev.AddChild(Plain(Loc.T(s.HasShredder ? "life_shredder" : "life_no_shredder"), 13, s.HasShredder ? Brand.Ok : Brand.Amber));
        if (!s.HasShredder && s.DisksOutYear > 0) ev.AddChild(Wrapped(Loc.T("life_audit_warn", s.DisksOutYear), 12, Brand.Critical));
        if (s.Ewaste.Count == 0) ev.AddChild(Plain(Loc.T("life_ewaste_none"), 13, Brand.InkDim));
        else
        {
            var head = Row(6);
            var cols = new[] { ("life_col_month", 86), ("life_col_in", 54), ("life_col_resold", 64), ("life_col_donated", 64), ("life_col_hosting", 60), ("life_col_recycled", 70), ("life_col_disks", 150), ("life_col_kg", 64), ("life_col_eur", 90) };
            foreach (var (t, w) in cols) { var l = Plain(Loc.T(t), 11, Brand.InkDim); l.CustomMinimumSize = new Vector2(w, 0); head.AddChild(l); }
            ev.AddChild(head);
            foreach (var m in s.Ewaste.TakeLast(12).Reverse())
            {
                var r = Row(6);
                var vals = new[]
                {
                    new DateTime(m.Year, m.Month, 1).ToString("MMM yyyy", Culture), N(m.In), N(m.Resold), N(m.Donated), N(m.ToHosting), N(m.Recycled + m.Contractor),
                    Loc.T("life_disks", N(m.DisksShredded), N(m.DisksWiped), N(m.DisksOut)), N(m.Kg, "N0"), Ui.Money((long)Math.Round(m.Euros)),
                };
                for (var i = 0; i < vals.Length; i++)
                {
                    var l = Plain(vals[i], 12, i == 6 && m.DisksOut > 0 ? Brand.Amber : Brand.Ink);
                    l.CustomMinimumSize = new Vector2(cols[i].Item2, 0);
                    r.AddChild(l);
                }
                ev.AddChild(r);
            }
            ev.AddChild(Plain(Loc.T("life_disks_key"), 11, Brand.InkDim));
        }
        _content.AddChild(ew);
        _content.AddChild(Plain(Loc.T("life_esg", N(s.EsgLines().First(l => l.Key == "esg_circular").Points + s.EsgLines().First(l => l.Key == "esg_waste").Points, "0")), 12, Brand.InkDim));
    }

    /// <summary>The LED colour of a generation on the rack fronts (World/ServerFill.cs gen_led).</summary>
    public static Color GenColor(int gen) => gen switch
    {
        >= 5 => new Color("#b07cff"),
        4 => new Color("#7fd3ff"),
        1 => new Color("#f2d24a"),
        _ => new Color("#5fd38a"),
    };
}
