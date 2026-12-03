using System;
using System.Globalization;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// The incident card of a disaster or DR test (sketch board 06): where it hit, which campus took over and how much traffic
/// moved, how long the failover runs, what happened to each kind of customer, and the money. Used in Infrastructure ›
/// Resilience and on the region map while it runs.
/// </summary>
public static class IncidentCard
{
    static CultureInfo Culture => Loc.Language == "nl" ? new CultureInfo("nl-NL") : new CultureInfo("en-GB");

    public static Color Accent(Disaster d) => d.Drill ? Brand.Cooling : d.Mitigated ? Brand.Ok : Brand.Critical;

    public static string Title(GameState s, Disaster d)
    {
        var where = d.Hall != 0 && s.Rooms.FirstOrDefault(r => r.Id == d.Hall) is { } r ? s.CampusCode(s) + " · " + s.HallCode(r) : s.CampusCode(s);
        return Loc.T("inc_title", where, Loc.T("dis_" + GameState.Key(d.Kind)));
    }

    /// <summary>Game time as h:mm:ss (a failover is about minutes).</summary>
    public static string Clock(double hours)
    {
        var t = TimeSpan.FromHours(Math.Max(0, hours));
        return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
    }

    public static PanelContainer Build(GameState s, Disaster d, bool compact = false)
    {
        var p = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var st = Ui.Box(new Color(Brand.Panel, 0.96f), 10, Accent(d), 1, 12);
        st.BorderWidthLeft = 4;
        p.AddThemeStyleboxOverride("panel", st);
        var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 3);
        p.AddChild(v);
        var date = GameState.Epoch.AddHours(d.StartHour).ToString("d MMM yyyy · HH:mm", Culture);
        v.AddChild(Ui.Text(Title(s, d), 16, Brand.Ink, Ui.DisplaySemi));
        v.AddChild(Ui.Text(date, 12, Brand.InkDim));
        var partner = d.Partner != 0 ? s.CampusById(d.Partner) : null;
        if (partner != null)
            v.AddChild(Ui.Text(Loc.T(d.Drill ? "inc_partner_drill" : "inc_partner", s.CampusCode(partner), d.Gbps.ToString("0.#", Culture)), 14, Brand.Fiber));
        else if (!d.Mitigated || d.Drill) v.AddChild(Ui.Text(Loc.T("inc_no_partner"), 13, Brand.InkDim));
        var running = !d.Over && s.Hours >= d.StartHour;
        var elapsed = Math.Min(s.Hours, d.Over ? d.EndHour : s.Hours) - d.StartHour;
        if (running && (partner != null || d.Drill)) v.AddChild(Ui.Text(Loc.T(d.Drill ? "inc_test_running" : "inc_active", Clock(elapsed)), 15, d.Drill ? Brand.Cooling : Brand.Amber));
        else if (d.Over) v.AddChild(Ui.Text(Loc.T("inc_done", Clock(d.EndHour - d.StartHour)), 12, Brand.InkDim));
        if (d.Mitigated && !d.Drill) v.AddChild(Ui.Text("✓ " + Loc.T("inc_held"), 14, Brand.Ok));
        if (compact) return p;

        v.AddChild(new HSeparator());
        if (d.AaCustomers > 0) v.AddChild(Line(Loc.T("inc_aa", d.AaCustomers), Brand.Ok));
        if (d.ApCustomers > 0) v.AddChild(Line(Loc.T("inc_ap", d.ApCustomers, d.ApMinutes.ToString("0", Culture)), Brand.Ok));
        if (d.BackupCustomers > 0 && !d.Drill) v.AddChild(Line(Loc.T("inc_backup", d.BackupCustomers), Brand.Amber));
        if (d.PlainRacks > 0 && !d.Drill) v.AddChild(Line(Loc.T("inc_plain", d.PlainRacks), Brand.Critical));
        if (d.AaCustomers + d.ApCustomers + d.BackupCustomers + d.PlainRacks == 0) v.AddChild(Line(Loc.T("inc_nothing"), Brand.InkDim));
        if (d.Drill) v.AddChild(Line(Loc.T("inc_recovery", d.ApMinutes.ToString("0", Culture)), Brand.Cooling));
        if (d.Kind == DisasterKind.Flood) v.AddChild(Line(Loc.T("inc_depth", d.Depth.ToString("0.00", Culture)), Brand.Cooling));
        if (d.RacksBroken + d.DevicesBroken > 0) v.AddChild(Line(Loc.T("inc_broken", d.RacksBroken, d.DevicesBroken), Brand.Amber));
        if (!d.Drill)
        {
            var money = new HFlowContainer(); money.AddThemeConstantOverride("h_separation", 18);
            money.AddChild(Ui.Text(Loc.T("inc_damage", Ui.Money(d.Damage)), 13, Brand.Ink));
            money.AddChild(Ui.Text(Loc.T("inc_payout", Ui.Money(d.Payout)), 13, Brand.Ok));
            money.AddChild(Ui.Text(Loc.T("inc_penalties", Ui.Money(d.Penalties)), 13, d.Penalties > 0 ? Brand.Critical : Brand.InkDim));
            foreach (var c in money.GetChildren()) if (c is Label ml) ml.AutowrapMode = TextServer.AutowrapMode.Off;
            v.AddChild(money);
        }
        if (Math.Abs(d.RepChange) > 1e-9) v.AddChild(Line(Loc.T("inc_rep", (d.RepChange > 0 ? "+" : "") + d.RepChange.ToString("0.#", Culture)), d.RepChange > 0 ? Brand.Ok : Brand.Critical));
        if (d.Findings.Count > 0)
        {
            v.AddChild(Ui.Heading("inc_findings", 12));
            foreach (var f in d.Findings)
            {
                var (key, arg) = GameState.Finding(f);
                var good = key is "find_rods_held" or "find_wadis_helped" or "find_gas_held";
                v.AddChild(Line((good ? "✓ " : "• ") + Loc.T(key, arg), good ? Brand.Ok : Brand.Ink));
            }
        }
        return p;
    }

    static Label Line(string text, Color c)
    {
        var l = Ui.Text(text, 13, c);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return l;
    }
}
