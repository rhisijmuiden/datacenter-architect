using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Sim;

namespace DatacenterArchitect.Tests;

/// <summary>Playtest: trucks and cars follow the roads in smooth bends, and never cross fences, grass or buildings.</summary>
public static partial class TestRunner
{
    /// <summary>
    /// Drives a busy day on the demo site (material and equipment trucks, a shift change) and follows every vehicle:
    /// its centre, its nose and (for a truck) the rear of its trailer must stay on paving a truck may use, its heading may
    /// not jump at a corner, and the vehicle slows down for a bend.
    /// </summary>
    static void VehicleTests()
    {
        LaneOverYardTest();
        var s = Quiet();
        // a car park behind a 4 m wide access road off the driveway: room for a truck to swing in and back up to the dock
        s.PaintSurface(10, 50, 18, 8, Surface.Parking, out _);
        s.PaintSurface(10, 46, 18, 4, Surface.Asphalt, out _);
        var roles = new[] { StaffRole.Cleaner, StaffRole.Support, StaffRole.RemoteHands, StaffRole.Electrical, StaffRole.Cooling, StaffRole.NetworkEng };
        foreach (var shift in new[] { Shift.Night, Shift.Day })
            for (var i = 0; i < 10; i++) s.Staff.Add(new Employee { Id = 3000 + (int)shift * 500 + i * 7, Name = "Demo", Role = roles[i % roles.Length], Shift = shift });
        // work for the trucks: a new building needs material in the yard, and racks are on order for the dock
        s.AddBuilding(BuildingKind.Warehouse, 6, 40, 3, 3, 1);
        var ordered = 0;
        for (var z = 15; z < 33 && ordered < 6; z += 2)
            for (var x = 9; x < 25 && ordered < 6; x++)
                if (s.ObjectAt(x, z) == null && s.AddObject(ObjKind.Rack, x, z, 0, 0) is { } r) { r.Status = ObjStatus.Ordered; ordered++; }
        s.Hours = (new DateTime(2027, 6, 15, 5, 0, 0) - GameState.Epoch).TotalHours;
        var sim = new Simulation(s);
        var nav = new Nav(s);
        bool Road(double x, double z)
        {
            int cx = (int)Math.Floor(x), cz = (int)Math.Floor(z);
            return !s.InPlot(cx, cz) || nav.TruckCell(cx, cz);
        }
        var trails = new Dictionary<int, List<(double x, double z)>>();
        var lastHeading = new Dictionary<int, double>();
        var off = new Dictionary<string, int>();
        var jumps = 0; var trucks = new HashSet<int>(); var cars = new HashSet<int>();
        var cornerSpeeds = new List<double>(); var straightSpeeds = new List<double>();
        var backTurn = new Dictionary<int, (double first, double most)>();
        void Off(string what, Agent a, double x, double z)
        {
            int cx = (int)Math.Floor(x), cz = (int)Math.Floor(z);
            var key = $"{what} {(a.Car ? "car" : a.Load.ToString())} ph{a.Phase} cell {cx},{cz} ({s.SurfaceAt(cx, cz)}{(s.FenceAt(cx, cz) != FenceType.None ? "+fence" : "")}{(s.BuildingAt(cx, cz) != null ? "+building" : "")})";
            off[key] = off.GetValueOrDefault(key) + 1;
            if (off[key] == 1 && off.Count <= 4) Godot.GD.Print($"    first off: {key} at {a.X:0.00},{a.Z:0.00} h{a.Heading:0.00} wayI {a.WayI} rto {a.ReverseTo} way {string.Join(" ", a.Way.Skip(Math.Max(0, a.WayI - 6)).Take(14).Select(w => $"{w.x:0.0},{w.z:0.0}"))}");
        }
        const double dt = 0.005;
        for (var t = 0.0; t < 8; t += dt)
        {
            var before = sim.Agents.Where(a => a.Car || a.Role == Role.Truck).ToDictionary(a => a.Id, a => (a.X, a.Z));
            s.Hours += dt; sim.Tick(dt);
            foreach (var a in sim.Agents.Where(a => a.Car || a.Role == Role.Truck))
            {
                if (a.Role == Role.Truck) trucks.Add(a.Id); else cars.Add(a.Id);
                double hx = Math.Sin(a.Heading), hz = Math.Cos(a.Heading);
                var reversing = a.ReverseFrom >= 0 && a.WayI >= a.ReverseFrom || a.WayI < a.ReverseTo;
                if (!Road(a.X, a.Z)) Off("centre", a, a.X, a.Z);
                var nose = a.Role == Role.Truck ? 2.4 : 1.6;
                if (!Road(a.X + hx * nose, a.Z + hz * nose)) Off("nose", a, a.X + hx * nose, a.Z + hz * nose);
                if (!trails.TryGetValue(a.Id, out var trail)) trails[a.Id] = trail = new();
                if (trail.Count == 0 || Math.Abs(trail[^1].x - a.X) + Math.Abs(trail[^1].z - a.Z) > 0.3) trail.Add((a.X, a.Z));
                if (a.Role == Role.Truck)
                {
                    // the rear of the trailer: straight behind while backing up, else on the track the kingpin drove
                    (double x, double z)? rear = null;
                    if (reversing) { rear = Simulation.AheadOnWay(a, Simulation.TruckRear - 0.5); trail.Clear(); }
                    else
                    {
                        var left = Simulation.TruckRear - 0.5; var from = (a.X, a.Z);
                        for (var i = trail.Count - 1; i >= 0; i--)
                        {
                            var d = Math.Sqrt(Math.Pow(trail[i].x - from.Item1, 2) + Math.Pow(trail[i].z - from.Item2, 2));
                            if (d >= left) { rear = (from.Item1 + (trail[i].x - from.Item1) * left / d, from.Item2 + (trail[i].z - from.Item2) * left / d); break; }
                            left -= d; from = trail[i];
                        }
                    }
                    if (rear is { } r && !Road(r.x, r.z)) Off("rear", a, r.x, r.z);
                }
                // the heading may turn at most this far in one sample while moving (no snapping round a corner)
                if (before.TryGetValue(a.Id, out var b) && lastHeading.TryGetValue(a.Id, out var h0))
                {
                    var moved = Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Z - b.Z, 2));
                    var turn = Math.Abs(Math.IEEERemainder(a.Heading - h0, 2 * Math.PI));
                    if (moved > 0.01 && turn > 0.5 && !reversing && a.Phase != 2) { jumps++; if (jumps < 6) Godot.GD.Print($"    jump {(a.Car ? "car" : a.Load.ToString())} ph{a.Phase} at {a.X:0.0},{a.Z:0.0} from {b.X:0.0},{b.Z:0.0} h {h0:0.00}->{a.Heading:0.00} wayI {a.WayI}/{a.Way.Count} rto {a.ReverseTo} rfrom {a.ReverseFrom} way {string.Join(" ", a.Way.Skip(Math.Max(0, a.WayI - 5)).Take(9).Select(w => $"{w.x:0.0},{w.z:0.0}"))}"); }
                    if (moved > 0.01 && !reversing && a.Role == Role.Truck && moved / dt > 1) (turn / moved > 0.1 ? cornerSpeeds : turn < 1e-4 ? straightSpeeds : new List<double>()).Add(moved / dt);
                }
                lastHeading[a.Id] = a.Heading;
                // how far a truck swings round while backing up to the dock
                if (a.Role == Role.Truck && reversing && a.Phase == 1)
                {
                    var bt = backTurn.TryGetValue(a.Id, out var v) ? v : (a.Heading, 0.0);
                    backTurn[a.Id] = (bt.Item1, Math.Max(bt.Item2, Math.Abs(Math.IEEERemainder(a.Heading - bt.Item1, 2 * Math.PI))));
                }
            }
        }
        if (off.Count > 0) foreach (var (k, n) in off.OrderByDescending(p => p.Value).Take(12)) Godot.GD.Print($"    off road: {k} x{n}");
        Godot.GD.Print($"    {trucks.Count} trucks, {cars.Count} cars, heading jumps {jumps}, truck speed in bends {(cornerSpeeds.Count > 0 ? cornerSpeeds.Average() : 0):0} ({cornerSpeeds.Count}) vs straight {(straightSpeeds.Count > 0 ? straightSpeeds.Average() : 0):0}");
        Check(trucks.Count >= 2 && cars.Count >= 6, $"trucks and cars drove on the site ({trucks.Count} trucks, {cars.Count} cars)");
        Check(off.Count == 0, $"vehicles stay on the road: no fence, grass or building under them ({off.Values.Sum()} samples off)");
        Check(jumps == 0, $"vehicles steer round corners instead of snapping ({jumps} jumps)");
        Check(backTurn.Values.Any(v => v.most > 1.0), $"a truck swings in from the side road and backs round to the dock ({string.Join(",", backTurn.Values.Select(v => v.most.ToString("0.00")))})");
        Check(cornerSpeeds.Count > 0 && cornerSpeeds.Average() < straightSpeeds.Average() * 0.8, "vehicles slow down for a bend");
    }
    
    /// <summary>
    /// Playtest (Reinder's save): from an open yard through a fenced 6 m driveway with a large sliding gate. Measured
    /// across the yard, a short run of the route asked for a lane metres aside, so leaving cars cut over the grass and
    /// through the fence beside the gate. Every lane line and corner must stay on the paving.
    /// </summary>
    static void LaneOverYardTest()
    {
        var s = GameState.New(new NewGameOptions { Company = "Lane", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true } });
        s.PaintSurface(4, 20, 40, 10, Surface.Asphalt, out _);
        s.PaintSurface(30, 30, 6, 34, Surface.Asphalt, out _);
        s.PlaceFence(29, 31, 1, 33, FenceType.Palisade, out _);
        s.PlaceFence(36, 31, 1, 33, FenceType.Palisade, out _);
        s.PlaceFence(0, 31, 29, 1, FenceType.Palisade, out _);
        s.PlaceFence(37, 31, 27, 1, FenceType.Palisade, out _);
        s.PlaceFence(30, 31, 6, 1, FenceType.Palisade, out _);
        var gate = s.AddObject(ObjKind.SlidingGateLarge, 30, 31, 0, 0);
        var sim = new Simulation(s);
        var nav = new Nav(s);
        var entries = sim.Entries().ToHashSet();
        var bad = new List<string>();
        foreach (var start in new[] { (24, 23), (26, 20), (20, 28), (33, 22), (40, 25) })
        {
            var path = nav.FindOnFloor(new[] { start }, 0, (x, z) => entries.Contains((x, z)), NavMode.Truck);
            if (path == null) { bad.Add($"{start}: no route"); continue; }
            var lane = nav.CenterLane(path);
            for (var i = 0; i + 1 < lane.Count; i++)
                if (!nav.SegmentClear(lane[i].x, lane[i].z, lane[i + 1].x, lane[i + 1].z, 0.3))
                    bad.Add($"{start}: {lane[i].x:0.0},{lane[i].z:0.0} > {lane[i + 1].x:0.0},{lane[i + 1].z:0.0}");
        }
        foreach (var b in bad.Take(4)) Godot.GD.Print($"    off the paving: {b}");
        Check(gate != null && entries.Count > 0, "test layout: a fenced driveway with a large sliding gate");
        Check(bad.Count == 0, $"lanes from an open yard through a fenced gate stay on the paving ({bad.Count} bad legs)");
    }
}
