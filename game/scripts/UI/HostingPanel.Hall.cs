using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Hosting phase C on the Capacity tab: the own hosting hall (rack kinds), the rooms around it (burn-in, DDoS scrubber,
/// support floor, hosting wall, gong) with what each brings, and the hosting locations with a button to build one from
/// the template. Every line says what to draw when something is missing; the team does the rest.
/// </summary>
public partial class HostingPanel
{
    /// <summary>Colours of the rack kinds, like the lights the racks carry.</summary>
    public static readonly Color[] RackColors = { Brand.Cooling, Brand.Ok, new("6f8fd8"), new("b49cff"), new("ff5fa2") };
    static readonly string[] RackKeys = { "hrack_node", "hrack_dedicated", "hrack_storage", "hrack_game", "hrack_gpu" };

    static PanelContainer HallCard(GameState s)
    {
        var h = s.Hosting;
        var card = Card(Brand.Cooling, out var v);
        v.AddChild(Plain(Loc.T("hh_title"), 15, Brand.Ink, Ui.BodySemi));
        // rack kinds: what the team made of the racks in the hosting halls
        var roles = s.HostRackRoles();
        var halls = s.Rooms.Where(GameState.IsHostingHall).ToList();
        v.AddChild(Plain(halls.Count == 0 ? Loc.T("hh_no_hall") : Loc.T("hh_halls", string.Join(", ", halls.Select(s.HallCode)), N(roles.Count)), 13, halls.Count == 0 ? Brand.Warning : Brand.InkDim));
        var servers = s.ServersByRack();
        for (var i = 0; i < 5; i++)
        {
            var n = roles.Values.Count(r => (int)r == i);
            if (i == 4 && n == 0) continue;
            var r = Row(10);
            var dot = new ColorRect { Color = RackColors[i], CustomMinimumSize = new Vector2(10, 10), SizeFlagsVertical = SizeFlags.ShrinkCenter };
            r.AddChild(dot);
            var l = Plain(Loc.T(RackKeys[i]), 14); l.CustomMinimumSize = new Vector2(170, 0);
            r.AddChild(l);
            r.AddChild(Bar(roles.Count == 0 ? 0 : n * 100.0 / roles.Count, RackColors[i]));
            r.AddChild(Plain(Loc.T("hh_rack_line", N(n), N(servers[i])), 13, Brand.InkDim));
            v.AddChild(r);
        }
        v.AddChild(Wrapped(Loc.T("hh_racks_help")));

        // the rooms around the hall
        v.AddChild(Plain(Loc.T("hh_rooms"), 14, Brand.InkDim, Ui.BodySemi));
        Line(v, s.BurnInRacks > 0, Loc.T("room_burnin"),
            s.BurnInRacks > 0 ? Loc.T("hh_burnin_on", N(s.BurnInRacks), N(s.BurnInPerDay), N(h.DoaCaught), N(h.DoaField)) : Loc.T("hh_burnin_off", N(h.DoaField)));
        var gamers = h.Count(h.Customers, HostProduct.Game);
        var ddos = h.DdosSeen == 0 ? Loc.T("hh_ddos_none") : Loc.T("hh_ddos_seen", N(h.DdosSeen), N(h.DdosScrubbed), N(h.LastDdosGbps));
        Line(v, s.Scrubbers > 0, Loc.T("obj_ddos_scrubber"),
            (s.Scrubbers > 0 ? Loc.T("hh_scrubber_on", N(s.Scrubbers), N(s.ScrubberGbps)) : Loc.T(gamers > 0 ? "hh_scrubber_off_game" : "hh_scrubber_off")) + " · " + ddos);
        Line(v, s.HasSupportFloor, Loc.T("room_support_floor"),
            s.HasSupportFloor ? Loc.T("hh_support_on", N(s.SupportDesks), N((s.SupportFloorBoost - 1) * 100, "0")) : Loc.T("hh_support_off"));
        Line(v, s.HostingWalls > 0, Loc.T("obj_hosting_wall"), Loc.T(s.HostingWalls > 0 ? "hh_wall_on" : "hh_wall_off"));
        Line(v, s.Gongs > 0, Loc.T("obj_gong"),
            s.Gongs > 0 ? Loc.T("hh_gong_on", N(h.GongRings)) + (h.GongWhy != null ? " · " + Loc.T("hh_gong_last_" + h.GongWhy.Substring(5), h.GongArg) : "") : Loc.T("hh_gong_off"));
        return card;
    }

    static void Line(VBoxContainer v, bool ok, string name, string text)
    {
        var r = Row(10);
        var mark = Plain(ok ? "✓" : "○", 14, ok ? Brand.Ok : Brand.InkDim); mark.CustomMinimumSize = new Vector2(16, 0);
        r.AddChild(mark);
        var l = Plain(name, 14, ok ? Brand.Ink : Brand.InkDim); l.CustomMinimumSize = new Vector2(190, 0);
        r.AddChild(l);
        var t = Plain(text, 13, Brand.InkDim); t.AutowrapMode = TextServer.AutowrapMode.WordSmart; t.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        r.AddChild(t);
        v.AddChild(r);
    }

    /// <summary>The hosting locations: racks in use at each, and the template to build another in an open country.</summary>
    PanelContainer SitesCard(GameState s)
    {
        var card = Card(Brand.Fiber, out var v);
        v.AddChild(Plain(Loc.T("hsite_title"), 15, Brand.Ink, Ui.BodySemi));
        var sites = s.HostingSites.ToList();
        if (sites.Count == 0) v.AddChild(Plain(Loc.T("hsite_none"), 13, Brand.InkDim));
        foreach (var site in sites)
        {
            var r = Row(10);
            var l = Plain($"{site.Name} · {Loc.T(Countries.Get(site.Country).Key)}", 14); l.CustomMinimumSize = new Vector2(280, 0); l.ClipText = true;
            r.AddChild(l);
            if (!site.Built) r.AddChild(Plain(Loc.T("loc_building", Loc.T(HostingCatalog.SiteSizes[site.Size].Key), N(Math.Ceiling(site.BuildDaysLeft))), 13, Brand.Amber));
            else
            {
                r.AddChild(Bar(site.Fill * 100, Brand.Fiber));
                r.AddChild(Plain(Loc.T("hsite_line", N(site.Occupied), N(site.Racks), Loc.T(HostingCatalog.SiteSizes[site.Size].Key)), 13, Brand.InkDim));
                if (site.Size < HostingCatalog.SiteSizes.Length - 1 && site.UpgradeTo < 0)
                {
                    var target = site;
                    r.AddChild(Act(Loc.T("loc_expand", Loc.T(HostingCatalog.SiteSizes[site.Size + 1].Key), Ui.Money(s.UpgradeSiteCost(site))), st => st.UpgradeSite(target), s.CanUpgradeSite(site) == null));
                }
            }
            v.AddChild(r);
        }
        v.AddChild(Wrapped(Loc.T("hsite_help")));
        // the template, in every open country
        var flow = new HFlowContainer(); flow.AddThemeConstantOverride("h_separation", 8); flow.AddThemeConstantOverride("v_separation", 8);
        foreach (var c in Countries.All.Where(c => s.CountryOpen(c.Code)))
            foreach (var size in HostingCatalog.SiteSizes)
            {
                var code = c.Code; var sz = size.Size;
                var b = Act(Loc.T("hsite_build", Loc.T(size.Key), Loc.T(c.Key), N(size.Racks), Ui.Money(s.HostSiteCost(code, sz)), N(s.HostSiteDays(code, sz))),
                    st => st.BuildHostSite(code, sz), s.CanBuildHostSite(code, sz) == null);
                flow.AddChild(b);
            }
        v.AddChild(flow);
        return card;
    }
}
