using System;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect;

/// <summary>Screenshot setup for how vehicles drive: a busy morning on the demo site with the routes drawn on the ground.</summary>
public partial class Main
{
    /// <summary>
    /// --drive-demo [--drive-hours H] [--until-reverse|--until-bay] [--routes]: the demo site with a 4 m access road and a
    /// car park off the driveway, a shift coming in by car and trucks bringing racks and material; runs the site for H game
    /// hours (or until a truck backs up to the dock, or a car turns into a bay) and with --routes draws the way every
    /// vehicle is about to drive as a line on the ground (amber trucks, cyan cars).
    /// </summary>
    void DriveDemo(string[] args)
    {
        var g = Demo.Build();
        g.Options.Creative = false; g.Options.CreativeOptions = new CreativeOptions();
        g.Options.Events = false; g.Options.Disasters = false; g.Options.SupplyDelays = false; g.Options.WeatherEffects = false;
        g.Seed = 4242;
        g.PaintSurface(10, 50, 18, 8, Surface.Parking, out _);
        g.PaintSurface(10, 46, 18, 4, Surface.Asphalt, out _);
        var roles = new[] { StaffRole.Cleaner, StaffRole.Support, StaffRole.RemoteHands, StaffRole.Electrical, StaffRole.Cooling, StaffRole.NetworkEng };
        foreach (var shift in new[] { Shift.Night, Shift.Day })
            for (var i = 0; i < 10; i++) g.Staff.Add(new Employee { Id = 3000 + (int)shift * 500 + i * 7, Name = "Demo", Role = roles[i % roles.Length], Shift = shift });
        g.AddBuilding(BuildingKind.Warehouse, 6, 40, 3, 3, 1);
        var ordered = 0;
        for (var z = 15; z < 33 && ordered < 6; z += 2)
            for (var x = 9; x < 25 && ordered < 6; x++)
                if (g.ObjectAt(x, z) == null && g.AddObject(ObjKind.Rack, x, z, 0, 0) is { } r) { r.Status = ObjStatus.Ordered; ordered++; }
        g.Hours = (new DateTime(2027, 6, 15, 5, 0, 0) - GameState.Epoch).TotalHours;
        StartGame(g, false);
        var hi = Array.IndexOf(args, "--drive-hours");
        var hours = hi >= 0 && hi + 1 < args.Length ? double.Parse(args[hi + 1], System.Globalization.CultureInfo.InvariantCulture) : 2;
        for (var t = 0.0; t < hours; t += 0.005)
        {
            _state.Hours += 0.005; _sim.Tick(0.005);
            if (t > 0.3 && args.Contains("--until-reverse") && _sim.Agents.Any(a => a.Role == Role.Truck && a.Phase == 1 && a.ReverseFrom >= 0 && a.WayI > a.ReverseFrom + 3)) break;
            if (t > 0.3 && args.Contains("--until-bay") && _sim.Agents.Any(a => a.Car && a.Phase == 30 && a.WayI >= a.Way.Count - 6 && a.WayI > 0)) break;
        }
        if (args.Contains("--routes"))
            foreach (var a in _sim.Agents.Where(a => a.Role == Role.Truck || a.Car))
            {
                var pts = new System.Collections.Generic.List<Vector3> { new((float)a.X, 0.07f, (float)a.Z) };
                pts.AddRange(a.Way.Skip(a.WayI).Select(w => new Vector3((float)w.x, 0.07f, (float)w.z)));
                if (pts.Count >= 2) _world.AddChild(Ribbon(pts, a.Car ? new Color(0.25f, 0.85f, 1f) : new Color(1f, 0.7f, 0.15f)));
            }
        var cami = Array.IndexOf(args, "--cam");
        if (cami >= 0 && cami + 1 < args.Length)
        {
            var v = args[cami + 1].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            _cam.SetView(v[0], v[1], v[2], new Vector3(v[3], 0, v[4]));
        }
        _speed = 0;
    }

    /// <summary>
    /// --vehicle-demo [--lights] [--wheels]: every car model in a row on fresh asphalt (each in a few paints), a lorry of
    /// each load and the van, to judge the vehicles up close. --lights switches lamps on (some cars braking, indicating
    /// or reversing; pair with --time ...T21:00 for night), --wheels turns the front wheels as if steering.
    /// </summary>
    void VehicleDemo(string[] args)
    {
        var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true } });
        g.PaintSurface(4, 4, 56, 36, Surface.Asphalt, out _);
        g.PaintSurface(8, 22, 48, 14, Surface.Parking, out _);
        var ti = Array.IndexOf(args, "--time");
        if (ti >= 0 && ti + 1 < args.Length) g.Hours = (DateTime.Parse(args[ti + 1], System.Globalization.CultureInfo.InvariantCulture) - GameState.Epoch).TotalHours;
        StartGame(g, false);
        var lights = args.Contains("--lights");
        var models = new[] { "car_hatch", "car_estate", "car_sedan", "car_suv", "car_ev", "car_ev_suv", "van_delivery" };
        for (var i = 0; i < models.Length; i++)
            for (var k = 0; k < 2; k++)
            {
                var car = World.Vehicles.Car(models[i], (i * 5 + k * 3) % 14);
                car.Position = new Vector3(10 + i * 3.2f + k * 0.0f, 0, 15 - k * 7);
                car.RotationDegrees = new Vector3(0, k == 0 ? 160 : -20, 0);
                _world.AddChild(car);
                if (lights) car.Drive(0.016, true, k == 1 && i == 2, i % 3 == 0 ? 1 : i % 3 == 1 ? -1 : 0, World.Lamps.Night);
                if (args.Contains("--wheels")) foreach (var w in car.FindChildren("Wheel", "", true, false)) if (w is Node3D n3 && n3.Position.Z > 0.5f) n3.RotationDegrees = new Vector3(0, 25, 0);
            }
        var loads = new[] { TruckLoad.Material, TruckLoad.Equipment, TruckLoad.Customer };
        for (var i = 0; i < loads.Length; i++)
        {
            var t = _world.Livery(World.Models.Truck(loads[i]), loads[i]);
            t.Position = new Vector3(14 + i * 6, 0, 34);
            t.RotationDegrees = new Vector3(0, 200, 0);
            _world.AddChild(t);
            if (lights && t is World.VehicleRig r) r.Drive(0.016, true, false, i == 1 ? 1 : 0, World.Lamps.Night);
        }
        _cam.SetView(0.9f, 0.35f, 16, new Vector3(20, 0, 12));
        var cami = Array.IndexOf(args, "--cam");
        if (cami >= 0 && cami + 1 < args.Length)
        {
            var v = args[cami + 1].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            _cam.SetView(v[0], v[1], v[2], new Vector3(v[3], 0, v[4]));
        }
        _speed = 0;
    }

    /// <summary>A flat band 0.25 m wide along the points, unshaded so it reads in any light.</summary>
    static MeshInstance3D Ribbon(System.Collections.Generic.List<Vector3> pts, Color c)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i + 1 < pts.Count; i++)
        {
            var d = pts[i + 1] - pts[i];
            if (d.LengthSquared() < 1e-6f) continue;
            var side = new Vector3(-d.Z, 0, d.X).Normalized() * 0.13f;
            Vector3 a = pts[i] - side, b = pts[i] + side, e = pts[i + 1] - side, f = pts[i + 1] + side;
            st.AddVertex(a); st.AddVertex(b); st.AddVertex(f);
            st.AddVertex(a); st.AddVertex(f); st.AddVertex(e);
        }
        var mat = new StandardMaterial3D { AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        return new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = mat };
    }
}
