using System;
using System.Linq;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect;

/// <summary>Multi-site phase M3: the screenshot demo of the backbone and the geo products.</summary>
public partial class Main
{
    /// <summary>
    /// --backbone-demo [map|card|plan|contracts|mmr|post]: the demo HQ in Amsterdam with campuses in Middenmeer, Eemshaven and
    /// Frankfurt; an own route and dark fiber to Middenmeer, a wavelength to Frankfurt, an own trench to Eemshaven being dug,
    /// and geo contracts over them. map = the region map with the backbone, card = the backbone card, plan = the planner,
    /// contracts = Company › Contracts, mmr = the DWDM cabinet in the meet-me room, post = the route marker at the cable entry.
    /// </summary>
    void BackboneDemo(string[] args)
    {
        _playing = true;
        var hq = _state;
        hq.Money += 120_000_000;
        if (!hq.Has(Exec.Network)) hq.Execs.Add(new ExecHire { Role = Exec.Network });
        hq.Researched.Add("net_optics"); hq.Researched.Add("net_dwdm"); hq.Researched.Add("net_darkfiber");
        var mid = _company.BuyPlot(Plots.Get("middenmeer-1"), out _);
        var eem = _company.BuyPlot(Plots.Get("eemshaven-1"), out _);
        var fra = _company.BuyPlot(Plots.Get("frankfurt-2"), out _);
        foreach (var c in new[] { mid, eem, fra })
        {
            c.PaintSurface(4, 80, 8, 6, Surface.Yard, out _);
            c.AddBuilding(BuildingKind.Datacenter, 22, 30, 36, 24, 1);
        }
        BackboneLink Live(GameState a, GameState b, LinkKind k, int gbps)
        {
            var l = hq.OrderLink(a, b, k, gbps, out _);
            if (l == null) return null;
            l.State = LinkState.Live; l.DugKm = l.Km;
            return l;
        }
        var own = Live(hq, mid, LinkKind.OwnRoute, 0);
        Live(hq, mid, LinkKind.DarkFiber, 0);
        var wave = Live(hq, fra, LinkKind.Wave, 100);
        var dig = hq.OrderLink(mid, eem, LinkKind.OwnRoute, 0, out _);
        if (dig != null) dig.DugKm = dig.Km * 0.42;
        if (own != null) { own.Channels = 4; own.UsedGbps = 610; }
        if (wave != null) wave.UsedGbps = 38;
        hq.PlaceDwdm();
        foreach (var o in hq.Objects.Where(o => o.Kind == ObjKind.Dwdm)) o.Status = ObjStatus.Live;

        // geo contracts on the HQ (copies in Middenmeer and Frankfurt)
        var rng = new Random(7);
        foreach (var (type, geo, racks, to) in new[] { (CustomerType.Smb, GeoKind.ActiveActive, 4, mid), (CustomerType.Cloud, GeoKind.Backup, 8, fra), (CustomerType.Smb, GeoKind.ActivePassive, 3, fra) })
        {
            var d = hq.MakeLead(0, rng, type);
            d.Geo = geo; d.Product = Product.Rack; d.Racks = racks; d.TwoN = false; d.AB = false; d.Green = false; d.GreenGold = false; d.Security = false; d.Carriers = 1; d.Gbps = 0.5;
            d.Monthly = (long)(Org.ListPrice(d) * Backbone.PriceFactor(geo));
            hq.Deals.Add(d);
            // the demo campuses have no racks yet: sign as a plain contract, then hang the copy on the partner
            d.Geo = GeoKind.None;
            if (hq.Sign(d) != null) { hq.Deals.Remove(d); continue; }
            d.Geo = geo; d.GeoCampus = to.CampusId;
            to.AddMirror(d, hq.CampusId);
        }
        var lead = hq.MakeLead(0, rng, CustomerType.Government);
        lead.Geo = GeoKind.ActivePassive; lead.Monthly = (long)(lead.Monthly * Backbone.PriceFactor(GeoKind.ActivePassive));
        hq.Deals.Add(lead);
        hq.ClearNotes(); _company.Inbox.Clear();
        foreach (var c in _company.Campuses) c.ClearNotes();
        RefreshCampuses();
        _speed = 0; _hud.SetSpeed(0);

        if (args.Contains("map") || args.Contains("card") || args.Contains("plan"))
        {
            OpenPanel(PanelKind.Map, 0);
            if (_drawer is RegionMapPanel mp)
            {
                if (args.Contains("card") || args.Contains("plan")) mp.ShowBackbone(args.Contains("plan") ? null : own);
                if (args.Contains("plan")) mp.PlanDemo(1, fra.CampusId);
                mp.ShowCities("amsterdam", "eemshaven", "frankfurt");
            }
        }
        else if (args.Contains("contracts")) OpenPanel(PanelKind.Company, CompanyPanel.TabContracts);
        else if (args.Contains("mmr"))
        {
            var dw = hq.Objects.FirstOrDefault(o => o.Kind == ObjKind.Dwdm);
            if (dw != null)
            {
                SetView(dw.Floor, false);
                // stand in the aisle in front of it and look at its front, a little from the side
                var (fx, fz) = GameState.FrontDir(dw.Rot);
                var yaw = Mathf.Atan2(fx, fz);
                var stand = new Vector3(dw.X + 0.5f + fx * 1.05f + fz * 0.3f, 0, dw.Z + 0.5f + fz * 1.05f - fx * 0.3f);
                _cam.SetView(yaw, 0.8f, 20, stand);
                StartWalk();
                _fp.Yaw = yaw + 0.25f; _fp.Pitch = -0.12f;
            }
        }
        else if (args.Contains("post"))
        {
            var entry = hq.Objects.Where(o => o.Kind == ObjKind.FiberPit).OrderBy(o => o.Id).FirstOrDefault();
            if (entry != null)
            {
                // the posts stand along the border beside the entry, their signs to the road (WorldView.SyncBackbone)
                var side = hq.BorderSide(entry.X, entry.Z);
                var along = side is 0 or 2 ? new Vector3(1, 0, 0) : new Vector3(0, 0, 1);
                var inward = side switch { 0 => new Vector3(0, 0, 1), 1 => new Vector3(-1, 0, 0), 2 => new Vector3(0, 0, -1), _ => new Vector3(1, 0, 0) };
                var at = new Vector3(entry.X + 0.5f, 1.0f, entry.Z + 0.5f) + along * 2.6f + inward * 0.3f;
                _cam.SetView(Mathf.Atan2(-inward.X, -inward.Z) - 0.4f, 0.28f, 4.2f, at);
            }
        }
    }
}
