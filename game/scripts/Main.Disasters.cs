using System;
using System.Linq;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect;

/// <summary>Multi-site phase M4: the screenshot demo of disasters and DR tests.</summary>
public partial class Main
{
    /// <summary>
    /// --disaster-demo [flood|lightning|fire|gas|drill|map|panel]: the demo HQ in Amsterdam with a second campus in
    /// Middenmeer over an own route, geo customers in the busiest hall, then the chosen incident. flood = the site under
    /// water (the datacenter without barriers, sandbags and a pump; the office with barrier boards), lightning = the bolt on
    /// the tallest building, fire = a hall fire without gas (smoke, fire engines, the staff at the assembly point), gas = the
    /// same with gas suppression (inside view with the mist), drill = a DR test, map = the region map with the failover line,
    /// panel = Infrastructure › Resilience with older reports.
    /// </summary>
    void DisasterDemo(string[] args)
    {
        _playing = true;
        var hq = _state;
        hq.Money += 80_000_000;
        if (!hq.Has(Exec.Network)) hq.Execs.Add(new ExecHire { Role = Exec.Network });
        hq.Researched.Add("net_dwdm"); hq.Researched.Add("net_darkfiber");
        var mid = _company.BuyPlot(Plots.Get("middenmeer-1"), out _);
        if (mid != null)
        {
            mid.PaintSurface(4, 80, 8, 6, Surface.Yard, out _);
            mid.AddBuilding(BuildingKind.Datacenter, 22, 30, 36, 24, 1);
            var l = hq.OrderLink(hq, mid, LinkKind.OwnRoute, 0, out _);
            if (l != null) { l.State = LinkState.Live; l.DugKm = l.Km; }
        }
        var halls = hq.Rooms.Where(r => r.Type == RoomType.DataHall && r.Stage == Stage.Done)
            .OrderByDescending(r => hq.Objects.Count(o => o.Kind == ObjKind.Rack && o.Floor == r.Floor && r.Contains(o.X, o.Z))).ToList();
        var hall = halls.FirstOrDefault();
        var dc = hall != null ? hq.Buildings.FirstOrDefault(b => b.Id == hall.BuildingId) : hq.Buildings.FirstOrDefault();
        hq.ClearNotes(); _company.Inbox.Clear();
        _speed = 0; _hud.SetSpeed(0);
        var rng = new Random(3);

        Disaster Partnered(Disaster d)
        {
            // the demo campus has no racks for the copies: hang the failover on it by hand, like a signed geo customer
            if (d == null || mid == null) return d;
            d.Partner = mid.CampusId;
            if (d.Gbps <= 0) d.Gbps = 14.6;
            if (d.AaCustomers + d.ApCustomers == 0) { d.AaCustomers = 2; d.ApCustomers = 1; d.ApMinutes = 4; }
            return d;
        }

        if (args.Contains("flood"))
        {
            foreach (var b in hq.Buildings.Where(b => b != dc)) b.FloodGuard = true;
            var d = hq.StartDisaster(DisasterKind.Flood, rng);
            Partnered(d);
            hq.Hours = d.StartHour + Math.Min(3, (d.EndHour - d.StartHour) * 0.3);
            if (dc != null) _cam.SetView(0.75f, 0.62f, 46, new Vector3(dc.X + dc.W / 2f, 0, dc.Z + dc.D + 2));
        }
        else if (args.Contains("lightning"))
        {
            var d = hq.StartDisaster(DisasterKind.Lightning, rng);
            _world.BoltDemo();
            var b = hq.Buildings.FirstOrDefault(x => x.Id == d.Building) ?? dc;
            if (b != null) _cam.SetView(0.5f, 0.3f, 80, new Vector3(b.X + b.W / 2f, 12, b.Z + b.D / 2f));
        }
        else if (args.Contains("fire") || args.Contains("gas"))
        {
            if (hall != null && args.Contains("gas")) { hall.GasSuppression = true; _state.Touch(); }
            var d = Partnered(hq.StartDisaster(DisasterKind.HallFire, rng, hall));
            hq.Hours = d.StartHour + 0.4;
            if (args.Contains("gas") && hall != null)
            {
                SetView(hall.Floor, false);
                _cam.SetView(0.6f, 0.9f, Math.Max(hall.W, hall.D) * 1.1f, new Vector3(hall.X + hall.W / 2f, WorldView.Base(hall.Floor), hall.Z + hall.D / 2f));
            }
            else if (dc != null) _cam.SetView(0.45f, 0.4f, 58, new Vector3(dc.X + dc.W / 2f, 2, (dc.Z + dc.D + hq.PlotSize) / 2f + 4));
        }
        else if (args.Contains("drill"))
        {
            var d = Partnered(hq.StartDrill(true));
            if (d != null) hq.Hours = d.StartHour + 0.6;
        }
        else if (args.Contains("map"))
        {
            var d = Partnered(hq.StartDisaster(DisasterKind.HallFire, rng, hall));
            hq.Hours = d.StartHour + 0.23;
            OpenPanel(PanelKind.Map, 0);
            if (_drawer is RegionMapPanel mp) mp.ShowCities("amsterdam", "middenmeer");
        }
        else if (args.Contains("panel"))
        {
            // older reports: a flood the barriers held, a lightning strike without rods, last quarter's DR test
            var t0 = hq.Hours;
            foreach (var b in hq.Buildings) b.FloodGuard = true;
            var f = hq.StartDisaster(DisasterKind.Flood, rng); f.Over = true; f.StartHour = t0 - 24 * 200; f.EndHour = f.StartHour + 14;
            foreach (var b in hq.Buildings) b.FloodGuard = false;
            var li = hq.StartDisaster(DisasterKind.Lightning, rng); li.Over = true; li.StartHour = t0 - 24 * 120; li.EndHour = li.StartHour + 1;
            var dr = Partnered(hq.StartDrill(true)); if (dr != null) { dr.Over = true; dr.StartHour = t0 - 24 * 60; dr.EndHour = dr.StartHour + GameState.DrillHours; }
            hq.SetDrills(true);
            var fire = Partnered(hq.StartDisaster(DisasterKind.HallFire, rng, hall));
            fire.Over = true; fire.StartHour = t0 - 24 * 9; fire.EndHour = fire.StartHour + 3;
            hq.Hours = t0;
            GrowthPanel.OpenReport = fire.Id;
            OpenPanel(PanelKind.Growth, GrowthPanel.TabResilience);
        }
        hq.ClearNotes();
        hq.Touch();
        RefreshCampuses();
    }
}
