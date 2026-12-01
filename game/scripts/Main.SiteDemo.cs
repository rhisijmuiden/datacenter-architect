using System;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect;

/// <summary>
/// Screenshot flags for the site and dock HD pass:
/// --site-demo [--close|--compound|--small]: a big two-storey datacenter going up (tower cranes, scaffold all round,
/// fence with banners, site compound) and a small office next to it with its mobile crane.
/// --dock-demo [--inside] (with --in-game): the demo loading dock with an equipment truck backed onto the bay, the
/// signal red, the forklift lifting a load out of the trailer and delivered equipment crated in the dock.
/// </summary>
public partial class Main
{
    GameState SiteDemoGame()
    {
        var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true } });
        g.Options.Events = false;
        var big = g.AddBuilding(BuildingKind.Datacenter, 6, 8, 36, 26, 2);
        big.Stage = Stage.Walls; big.Work = GameState.WorkNeed(big) * 0.7;
        var small = g.AddBuilding(BuildingKind.Office, 46, 8, 12, 10, 1, Facade.Brick);
        small.Stage = Stage.Walls; small.Work = GameState.WorkNeed(small) * 0.45;
        g.PaintSurface(0, 44, g.PlotSize, 6, Surface.Asphalt, out _);
        g.Touch();
        return g;
    }

    void SiteDemoView(string[] args)
    {
        _speed = 0;
        _cam.SetView(0.7f, 0.62f, 70, new Vector3(30, 4, 26));
        if (args.Contains("--close")) _cam.SetView(0.45f, 0.32f, 26, new Vector3(24, 5, 36));
        if (args.Contains("--compound")) _cam.SetView(0.2f, 0.42f, 30, new Vector3(22, 2, 40));
        if (args.Contains("--small")) _cam.SetView(-0.6f, 0.45f, 30, new Vector3(52, 3, 16));
    }

    void DockDemo(string[] args)
    {
        var s = _state;
        s.Options.Events = false;
        var dock = _sim.Docks().FirstOrDefault();
        if (dock.dock == null) { GD.Print("dock demo: no dock"); return; }
        // delivered equipment waiting in the dock for the fitters
        foreach (var o in s.Objects.Where(o => o.Kind == ObjKind.Rack).Take(5).Concat(s.Objects.Where(o => o.Kind is ObjKind.Crah or ObjKind.Pdu).Take(3)))
        {
            o.Status = ObjStatus.Delivered; o.Dock = dock.dock.Id;
        }
        s.Touch();
        // an equipment truck backed onto the first bay
        var (ax, az) = dock.apron; var (ix, iz) = dock.inside;
        float ox = ax - ix, oz = az - iz;
        var door = new Vector3((ax + ix) / 2f + 0.5f, 0, (az + iz) / 2f + 0.5f);
        var truck = _world.Livery(World.Models.Truck(TruckLoad.Equipment), TruckLoad.Equipment);
        truck.Position = door + new Vector3(ox, 0, oz) * (float)(Simulation.TruckRear + 0.1);
        truck.Rotation = new Vector3(0, Mathf.Atan2(ox, oz), 0);
        _world.AddChild(truck);
        _world.Sync(0);
        var at = Array.IndexOf(args, "--dock-demo");
        var secs = at + 1 < args.Length && float.TryParse(args[at + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 8f;
        _world.DockDemo(secs);
        _speed = 0;
        _cam.SetView(2.6f, 0.42f, 20, door + new Vector3(ox, 0, oz) * 4);
        if (args.Contains("--inside")) { SetView(0, false); _cam.SetView(0.2f, 0.7f, 16, door - new Vector3(ox, 0, oz) * 3); }
        GD.Print($"dock demo: door {door} out {ox},{oz}");
        var cami = Array.IndexOf(args, "--cam");
        if (cami >= 0 && cami + 1 < args.Length)
        {
            var c = args[cami + 1].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            _cam.SetView(c[0], c[1], c[2], new Vector3(c[3], 0, c[4]));
        }
    }
}
