using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Round Z1 in the reputation screen: the inspector's visit and findings on each certificate card (show + fix per
/// finding), and the Visitors tab with the viewing gallery, this week's tours and what they brought.
/// </summary>
public partial class ReputationPanel
{
    Action<Finding> _showFinding, _fixFinding;
    /// <summary>Set by Main after the panel is built: the cards are rebuilt so the Show and Fix buttons appear.</summary>
    public Action<Finding> ShowFinding { get => _showFinding; set { _showFinding = value; _sig = null; } }
    public Action<Finding> FixFinding { get => _fixFinding; set { _fixFinding = value; _sig = null; } }

    /// <summary>A finding as one line: its title and, where it has one, the place or device.</summary>
    public static string FindingText(Finding f)
    {
        var arg = f.Arg == "" ? "" : Main.ArgText(f.Arg);
        return arg == "" ? Loc.T(f.Key) : $"{Loc.T(f.Key)} · {arg}";
    }

    static string Clock(double hour) => GameState.Epoch.AddHours(hour).ToString("ddd d MMM, HH:mm", Culture);

    string VisitSig(GameState s) =>
        string.Join(",", s.Audits.Select(v => $"{v.Id}{v.Done}{v.Reached}{v.Open}")) + "|" + string.Join(",", s.Certs.Select(c => (int)c.VisitHour)) +
        "|" + string.Join(",", s.Tours.Select(t => $"{t.Id}{t.Applied}{t.Done}")) + s.ToursOff + s.Galleries.Count();

    /// <summary>Under a certificate's checks: the next visit, or the last visit's report with its findings.</summary>
    void VisitBlock(GameState s, CertKind k, Certificate c, VBoxContainer v)
    {
        if (c is { VisitHour: > 0 })
            v.AddChild(Plain(Loc.T("audit_visit_planned", Clock(c.VisitHour)), 13, Brand.Amber));
        var visit = s.LastVisit(k);
        if (visit == null) return;
        if (!visit.Done)
        {
            v.AddChild(Plain(Loc.T("audit_visit_walking", visit.Reached, visit.Stops.Count), 13, Brand.Amber));
        }
        else
        {
            var head = visit.Findings.Count == 0 ? Loc.T("audit_visit_clean", When(visit.DoneHour / 24))
                : Loc.T("audit_visit_report", When(visit.DoneHour / 24), visit.Findings.Count, visit.Open);
            v.AddChild(Plain(head, 13, visit.OpenMajor > 0 ? Brand.Critical : visit.Open > 0 ? Brand.Warning : Brand.Ok));
        }
        foreach (var f in visit.Findings.Where(f => f.Seen).OrderBy(f => f.Fixed).ThenByDescending(f => f.Major))
        {
            var row = Row(6);
            var mark = f.Fixed ? "✓" : f.Major ? "●" : "○";
            var tag = f.Fixed ? Loc.T("finding_fixed") : Loc.T(f.Major ? "finding_major" : "finding_minor");
            var l = Plain($"{mark}  {FindingText(f)}  ({tag})", 13, f.Fixed ? Brand.Ok : f.Major ? Brand.Critical : Brand.Warning);
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AddChild(l);
            var ff = f;
            if (ShowFinding != null && s.FlagPlace(f) != null)
                row.AddChild(Act(Loc.T("finding_show"), _ => { ShowFinding(ff); return null; }));
            if (!f.Fixed && FixFinding != null && GameState.FixOf(f).fix != FindingFix.None)
                row.AddChild(Act(Loc.T("finding_fix"), _ => { FixFinding(ff); return null; }, true, f.Major));
            v.AddChild(row);
        }
        if (visit.Done && visit.Open > 0 && !s.HasCert(k))
            v.AddChild(Wrapped(Loc.T(visit.OpenMajor > 0 ? "audit_major_help" : "audit_minor_help", (int)(GameState.MinorCost * 100))));
    }

    // ---------------- visitors and tours ----------------

    void VisitorsTab(GameState s)
    {
        _content.AddChild(Ui.Heading("rp_tab_visitors", 16, Brand.Cooling));
        _content.AddChild(Wrapped(Loc.T("tour_help")));
        // the gallery
        {
            var gals = s.Galleries.ToList();
            var view = s.HasGalleryView;
            var card = Card(view ? Brand.Ok : gals.Count > 0 ? Brand.Warning : Brand.Line, out var v);
            v.AddChild(Ui.Heading("tour_gallery", 13, Brand.Cooling));
            v.AddChild(Plain(gals.Count == 0 ? Loc.T("tour_gallery_none") : view ? Loc.T("tour_gallery_ok", gals.Sum(g => s.GallerySpots(g).Count))
                : Loc.T("tour_gallery_blind"), 13, view ? Brand.Ok : Brand.Warning));
            v.AddChild(Wrapped(Loc.T("tour_gallery_help")));
            _content.AddChild(card);
        }
        // per kind: what is needed, the score, how many a week
        {
            var card = Card(Brand.Amber, out var v);
            v.AddChild(Ui.Heading("tour_kinds", 13, Brand.Amber));
            foreach (var k in Enum.GetValues<TourKind>())
            {
                var row = Row(10);
                var n = Plain(Loc.T("tour_kind_" + k.ToString().ToLowerInvariant()), 14); n.CustomMinimumSize = new Vector2(170, 0);
                row.AddChild(n);
                var why = s.CanTour(k);
                if (why != null) { var w = Plain(Loc.T(why), 13, Brand.InkDim); w.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(w); }
                else
                {
                    var score = s.TourScore(k) * 100;
                    row.AddChild(Bar(score, Score(score)));
                    row.AddChild(Plain(Loc.T("tour_per_week", N(s.ToursPerWeek(k), "0.#")), 13, Brand.InkDim));
                }
                v.AddChild(row);
            }
            var acts = Row();
            acts.AddChild(Act(Loc.T(s.ToursOff ? "tour_open" : "tour_close"), st => { st.SetToursOff(!st.ToursOff); return null; }, true, s.ToursOff));
            v.AddChild(acts);
            _content.AddChild(card);
        }
        // this week and what the last tours brought
        var now = s.Hours;
        var coming = s.Tours.Where(t => !t.Done).ToList();
        var past = s.Tours.Where(t => t.Done).Reverse().Take(8).ToList();
        {
            var card = Card(Brand.Cooling, out var v);
            v.AddChild(Ui.Heading("tour_planned", 13, Brand.Cooling));
            if (coming.Count == 0) v.AddChild(Plain(Loc.T("tour_none_planned"), 13, Brand.InkDim));
            foreach (var t in coming)
            {
                var here = now >= t.Hour;
                v.AddChild(Plain($"{Clock(t.Hour)}  ·  {Loc.T("tour_kind_" + t.Kind.ToString().ToLowerInvariant())}  ·  {Main.ArgText(t.Who)}  ·  {Loc.T("tour_people", t.Size)}" +
                                 (here ? "  ·  " + Loc.T("tour_here") : ""), 13, here ? Brand.Ok : Brand.Ink));
            }
            if (s.ToursThisWeek() >= 3) v.AddChild(Plain(Loc.T("tour_busy_week"), 13, Brand.Amber));
            _content.AddChild(card);
        }
        if (past.Count > 0)
        {
            var card = Card(Brand.Ok, out var v);
            v.AddChild(Ui.Heading("tour_results", 13, Brand.Ok));
            foreach (var t in past)
            {
                var res = t.Result == "" ? "" : Loc.T(t.Result, Main.ArgText(t.ResultArg));
                v.AddChild(Plain($"{When(t.Hour / 24)}  ·  {Loc.T("tour_kind_" + t.Kind.ToString().ToLowerInvariant())}  ·  {Main.ArgText(t.Who)}  ·  {res}", 13, t.Result == "tour_cancelled" ? Brand.InkDim : Brand.Ink));
            }
            _content.AddChild(card);
        }
    }
}
