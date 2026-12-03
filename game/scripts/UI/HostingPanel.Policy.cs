using System.Collections.Generic;
using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>Hosting phase B: the policy knobs, the hosting director's proposals and the packages per product.</summary>
public partial class HostingPanel
{
    /// <summary>"Starter € 4 · Pro € 9 · Business € 19" at the current price level, or null for a product without packages.</summary>
    public static string TierLine(GameState s, HostProduct p)
    {
        if (!HostingCatalog.Tiers.TryGetValue(p, out var tiers)) return null;
        var f = HostingCatalog.PriceFactor[s.Hosting.Level(p)];
        return string.Join(" · ", tiers.Select(t => Loc.T(t.Key) + " " + TierPrice(t.Price * f)));
    }

    static string TierPrice(double v) => v < 10 && Math.Abs(v - Math.Round(v)) > 0.05 ? "€ " + N(v, "0.00") : Ui.Money((long)Math.Round(v));

    /// <summary>The director's proposal with a button to do it and one to wave it away for 30 days.</summary>
    PanelContainer ProposalCard(GameState s)
    {
        var p = s.HostingProposal();
        var card = Card(Brand.Amber, out var v);
        var fun = Fun(p.Key + "_fun");
        v.AddChild(Wrapped(Loc.T("hd_proposes", Loc.T(p.Key, p.Args)) + (fun.Length > 0 ? " " + fun : ""), 14, Brand.Ink));
        var acts = Row();
        var opt = Loc.T(HostingCatalog.PolicyOptions[p.Policy][p.Value]);
        acts.AddChild(Act(Loc.T("hp_accept", Loc.T("hpol_" + p.Policy.ToString().ToLowerInvariant()), opt), st => { st.AcceptProposal(st.HostingProposal()); return null; }, true, true));
        acts.AddChild(Act(Loc.T("hp_snooze"), st => { st.SnoozeProposal(st.HostingProposal()); return null; }));
        v.AddChild(acts);
        return card;
    }

    /// <summary>What a policy does right now, in one line under its buttons.</summary>
    static string PolicyNow(GameState s, HostPolicy k)
    {
        var h = s.Hosting;
        return k switch
        {
            HostPolicy.Oversub => Loc.T("hpol_now_oversub", s.PerServer(HostProduct.Vps), N(s.VpsFill() * 100, "0")),
            HostPolicy.Support => Loc.T("hpol_now_support", s.CountOf(StaffRole.HostingEngineer), s.HostingEngineersWanted,
                h.ResponseHours >= 1 ? Loc.T("hs_hours", N(h.ResponseHours, "0.0")) : Loc.T("hs_minutes", N(h.ResponseHours * 60, "0"))),
            HostPolicy.Abuse => Loc.T("hpol_now_abuse", N(h.Samples.LastOrDefault()?.Tickets[(int)TicketKind.Abuse] ?? 0, "0"), N(h.ChurnBy.GetValueOrDefault(ChurnReason.Blocked))),
            HostPolicy.Stock => Loc.T("hpol_now_stock", h.MinStock, h.Stock, Ui.Money(h.Stock * HostingCatalog.StockHoldingPerServer)),
            HostPolicy.Peak => Loc.T("hpol_now_peak", G(s.HostingP95)),
            HostPolicy.Backup => Loc.T("hpol_now_backup", N(h.Count(h.Customers, HostProduct.Backup)),
                Ui.Money((long)Math.Round((h.Count(h.Customers, HostProduct.Web) + h.Count(h.Customers, HostProduct.Vps)) * HostingCatalog.BackupStoragePerCustomer * h.Pol(HostPolicy.Backup)))),
            HostPolicy.GpuRack => Loc.T("hpol_now_gpurack", N(s.GpuRacksNeeded), N(s.GpuRackTier.Kw, "0"), N(s.GpuRackTier.Gpus)),
            HostPolicy.GpuSales => Loc.T("hpol_now_gpusales", N(s.GpuCommitted), N(s.GpuTotal)),
            _ => Loc.T("hpol_now_marketing", Ui.Money(HostingCatalog.MarketingCost[h.Pol(HostPolicy.Marketing)])),
        };
    }

    void PolicyTab(GameState s)
    {
        var h = s.Hosting;
        _content.AddChild(Ui.Heading("hs_tab_policy", 16, Brand.Cooling));
        if (!h.Started) { NotStarted(s); return; }
        _content.AddChild(Wrapped(Loc.T("hpol_help")));
        if (s.HostingProposal() != null) _content.AddChild(ProposalCard(s));
        foreach (var k in Enum.GetValues<HostPolicy>())
        {
            var key = "hpol_" + k.ToString().ToLowerInvariant();
            var card = Card(Brand.Line, out var v);
            var head = Row();
            head.AddChild(Title(Loc.T(key), 15));
            head.AddChild(Choice(HostingCatalog.PolicyOptions[k], h.Pol(k), (st, i) => st.SetHostPolicy(k, i)));
            v.AddChild(head);
            v.AddChild(Wrapped(Loc.T(key + "_help"), 12));
            v.AddChild(Plain(PolicyNow(s, k), 13, Brand.Cooling));
            _content.AddChild(card);
        }
        _content.AddChild(Plain(Loc.T("hpol_cost", Ui.Money(s.PolicyCostMonthly)), 13, Brand.InkDim));
    }
}
