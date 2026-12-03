using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Hosting phase D: the Status &amp; reviews tab. The status page (a bar per day, incidents with an honest post-mortem)
/// and the reviews on Hostkeurder. Texts are dry and short with funny texts on, plain without.
/// </summary>
public partial class HostingPanel
{
    /// <summary>Text of an incident's post-mortem: the title, and the explanation (or its funny version).</summary>
    public static (string title, string text) PostMortem(HostIncident i, bool funny)
    {
        var k = "hpm_" + i.Kind.ToString().ToLowerInvariant();
        var arg = i.Arg ?? "";
        var fun = funny && Loc.Has(k + "_fun");
        return (Loc.T(k, arg), Loc.T(fun ? k + "_fun" : k + "_text", arg));
    }

    /// <summary>A review's quote: one of the funny lines, or the plain summary.</summary>
    public static string ReviewText(HostReview r, bool funny)
    {
        var k = "hrev_" + r.Topic;
        if (!funny) return Loc.T(k);
        var t = Loc.T($"{k}_{Math.Clamp(r.Variant, 0, HostingCatalog.ReviewVariants - 1)}");
        return t.StartsWith("hrev_") ? Loc.T(k) : t;
    }

    static string Stars(int n) => new string('★', Math.Clamp(n, 0, 5)) + new string('☆', 5 - Math.Clamp(n, 0, 5));

    static PanelContainer ReviewCard(HostReview r, string head = null)
    {
        var card = Card(r.Stars >= 4 ? Brand.Ok : r.Stars <= 2 ? Brand.Critical : Brand.Amber, out var v);
        var top = Row();
        if (head != null) { var hl = Plain(head, 13, Brand.InkDim, Ui.BodySemi); top.AddChild(hl); }
        top.AddChild(Plain(Stars(r.Stars), 16, Brand.Amber));
        var sp = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill }; top.AddChild(sp);
        top.AddChild(Plain(DayText(r.Day), 12, Brand.InkDim));
        v.AddChild(top);
        v.AddChild(Wrapped(ReviewText(r, Funny), 14, Brand.Ink));
        v.AddChild(Plain(Loc.T("hst_who", r.Customer, Loc.T(HostingCatalog.Def(r.Product).Key), r.Months), 12, Brand.InkDim));
        return card;
    }

    static PanelContainer EventCard(GameState s, HostEvent e)
    {
        var card = Card(e.Outcome > 0 ? Brand.Ok : e.Outcome < 0 ? Brand.Critical : Brand.Amber, out var v);
        v.AddChild(Plain(Loc.T("hev_title"), 13, Brand.InkDim, Ui.BodySemi));
        var k = "hev_" + e.Kind.ToString().ToLowerInvariant();
        var arg = e.Kind == HostEventKind.Viral && long.TryParse(e.Arg, out var euro) ? Ui.Money(euro) : e.Arg ?? "";
        var line = Loc.T($"{k}_{e.Outcome}", e.Customer, arg);
        var extra = Fun(k + "_fun");
        v.AddChild(Wrapped(line + (extra.Length > 0 ? " " + extra : ""), 14, Brand.Ink));
        return card;
    }

    void StatusTab(GameState s)
    {
        var h = s.Hosting;
        _content.AddChild(Ui.Heading("hs_tab_status", 16, Brand.Cooling));
        var tiles = Tiles();
        var score = s.HostScore;
        Tile(tiles, Loc.T("hst_score"), "★ " + N(score, "0.0"), score >= 4 ? Brand.Ok : score >= 3 ? Brand.Amber : Brand.Critical, Loc.T("hst_reviews_n", N(h.Reviews.Count)));
        var clean = s.DaysWithoutIncident;
        Tile(tiles, Loc.T("hst_no_incident"), Loc.T("hst_days", N(Math.Floor(clean))), clean >= 30 ? Brand.Ok : Brand.Ink);
        var st = s.HostSamplesSince(90);
        var up = st.Count == 0 ? h.Uptime : st.Average(x => (double)x.Uptime);
        Tile(tiles, Loc.T("hst_uptime_90"), N(up * 100, "0.000") + "%", up >= 0.999 ? Brand.Ok : Brand.Critical);
        _content.AddChild(tiles);
        if (h.Event != null) _content.AddChild(EventCard(s, h.Event));

        // ---- the status page ----
        var sc = Card(Brand.Ok, out var sv);
        var domain = new string(h.Name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        sv.AddChild(Plain(Loc.T("hst_status_title", (domain.Length == 0 ? "hosting" : domain) + (Loc.Language == "nl" ? ".nl" : ".com")), 15, Brand.Ink, Ui.BodySemi));
        var open = h.Incidents.FirstOrDefault(i => i.Impact >= 1 && i.Day > s.Day - 1);
        var okKey = open == null ? "hst_all_ok" : "hst_degraded";
        var ok = Plain(open == null ? (Funny ? Loc.T("hst_all_ok_fun") : Loc.T("hst_all_ok")) : Loc.T(okKey), 15, open == null ? Brand.Ok : Brand.Warning, Ui.BodySemi);
        sv.AddChild(ok);
        sv.AddChild(new StatusBars(StatusDays(s, 90)) { CustomMinimumSize = new Vector2(0, 34) });
        sv.AddChild(Wrapped(Loc.T("hst_status_help"), 12));
        _content.AddChild(sc);

        var ic = Card(Brand.Amber, out var iv);
        iv.AddChild(Plain(Loc.T("hst_incidents"), 14, Brand.InkDim, Ui.BodySemi));
        if (h.Incidents.Count == 0) iv.AddChild(Plain(Funny ? Loc.T("hst_no_incidents_fun") : Loc.T("hst_no_incidents"), 13, Brand.InkDim));
        foreach (var i in h.Incidents.Take(8))
        {
            var (title, text) = PostMortem(i, Funny);
            var r = Row(10);
            var when = Plain(DayText(i.Day), 12, Brand.InkDim); when.CustomMinimumSize = new Vector2(96, 0);
            r.AddChild(when);
            var t = Plain(title, 14, Brand.Ink, Ui.BodySemi); t.SizeFlagsHorizontal = SizeFlags.ExpandFill; t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            r.AddChild(t);
            if (i.Minutes > 0) r.AddChild(Plain(i.Minutes >= 120 ? Loc.T("hst_hours", N(i.Minutes / 60.0, "0")) : Loc.T("hst_minutes", N(i.Minutes)), 12, Brand.InkDim));
            var tone = i.Impact >= 2 ? Brand.Critical : i.Impact == 1 ? Brand.Warning : Brand.Ok;
            r.AddChild(Plain(Loc.T("hst_impact_" + Math.Clamp(i.Impact, 0, 2)), 12, tone, Ui.BodySemi));
            iv.AddChild(r);
            var body = Wrapped(text, 13);
            var pad = Ui.Pad(body, 106, 0, 0, 4);
            iv.AddChild(pad);
        }
        _content.AddChild(ic);

        // ---- Hostkeurder ----
        _content.AddChild(Plain(Loc.T("hst_reviews_title"), 15, Brand.Ink, Ui.BodySemi));
        _content.AddChild(Wrapped(Loc.T("hst_reviews_help")));
        if (h.Reviews.Count == 0) _content.AddChild(Plain(Loc.T("hst_no_reviews"), 13, Brand.InkDim));
        foreach (var r in h.Reviews.Take(8)) _content.AddChild(ReviewCard(r));
    }

    /// <summary>One value per day for the status bars: -1 no data, 0 fine, 1 small incident, 2 outage.</summary>
    public static List<int> StatusDays(GameState s, int days)
    {
        var h = s.Hosting;
        var today = (int)Math.Floor(s.Day);
        var list = new List<int>();
        for (var d = today - days + 1; d <= today; d++)
        {
            if (d < Math.Floor(h.StartedDay)) { list.Add(-1); continue; }
            var worst = h.Incidents.Where(i => (int)Math.Floor(i.Day) == d).Select(i => i.Impact).DefaultIfEmpty(0).Max();
            var sample = h.Samples.FirstOrDefault(x => x.Day == d);
            if (sample != null && sample.Uptime < 0.99f) worst = 2;
            list.Add(worst);
        }
        return list;
    }
}

/// <summary>The status page's row of day bars: green, amber for a small incident, red for an outage, dim before the start.</summary>
public partial class StatusBars : Control
{
    readonly List<int> _days;

    public StatusBars(List<int> days)
    {
        _days = days;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Resized += QueueRedraw;
    }

    public override void _Draw()
    {
        if (_days.Count == 0) return;
        var w = Size.X / _days.Count;
        for (var i = 0; i < _days.Count; i++)
        {
            var c = _days[i] switch { < 0 => new Color(1, 1, 1, 0.07f), 0 => Brand.Ok, 1 => Brand.Amber, _ => Brand.Critical };
            DrawRect(new Rect2(i * w + 0.5f, 2, Math.Max(1, w - 1.5f), Size.Y - 4), c);
        }
    }
}
