using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Sim;

namespace DatacenterArchitect.Tests;

/// <summary>People pass: walkers cut straight across open floor but never through a wall, keep an own pace, and the office shows what they do.</summary>
public static partial class TestRunner
{
    static void NaturalWalkTests()
    {
        var s = Demo.Office();
        s.Options.Events = false;
        s.Hours = (new DateTime(2027, 6, 15, 8, 30, 0) - GameState.Epoch).TotalHours; // a Tuesday
        var sim = new Simulation(s);
        var last = new Dictionary<int, (double x, double z, int f)>();
        int steps = 0, through = 0, diagonal = 0;
        var seen = new HashSet<Activity>();
        for (var i = 0; i < 160; i++)
        {
            s.Hours += 0.05; sim.Tick(0.05);
            foreach (var a in sim.Agents)
            {
                if (a.Role == Role.Truck || a.Car || a.Ride) { last.Remove(a.Id); continue; }
                seen.Add(sim.ActivityOf(a));
                if (last.TryGetValue(a.Id, out var p) && p.f == a.Floor)
                {
                    var len = Math.Sqrt((a.X - p.x) * (a.X - p.x) + (a.Z - p.z) * (a.Z - p.z));
                    if (len < 1e-6 || len > 12) { last[a.Id] = (a.X, a.Z, a.Floor); continue; }
                    steps++;
                    if (Math.Abs(a.X - p.x) > 0.05 && Math.Abs(a.Z - p.z) > 0.05) diagonal++;
                    // every cell boundary on the way must be a step a walker may take (no wall without a door)
                    int cx = (int)Math.Floor(p.x), cz = (int)Math.Floor(p.z);
                    var n = (int)Math.Ceiling(len / 0.05);
                    for (var k = 1; k <= n; k++)
                    {
                        var t = k / (double)n;
                        int nx = (int)Math.Floor(p.x + (a.X - p.x) * t), nz = (int)Math.Floor(p.z + (a.Z - p.z) * t);
                        if (nx == cx && nz == cz) continue;
                        if (!sim.Nav.CanStep(cx, cz, nx, nz, a.Floor))
                        {
                            if (through++ == 0) Godot.GD.Print($"    through a wall: agent {a.Id} {cx},{cz} -> {nx},{nz} floor {a.Floor}");
                        }
                        cx = nx; cz = nz;
                    }
                }
                last[a.Id] = (a.X, a.Z, a.Floor);
            }
        }
        Check(steps > 100, $"people walk around the office ({steps} steps)");
        Check(through == 0, $"walkers never cut through a wall ({through})");
        Check(diagonal > 0, $"walkers cut straight across open floor instead of zigzagging ({diagonal} diagonal steps)");
        Check(seen.Contains(Activity.Desk), "office people sit and type at their desks");

        // fixed posts: the guard mans the booth, the receptionist sits at the reception desk
        var q = Quiet();
        q.Hours = (new DateTime(2027, 6, 15, 9, 0, 0) - GameState.Epoch).TotalHours; // a Tuesday
        foreach (var e in q.Staff.Where(e => e.Role is StaffRole.Guard or StaffRole.Receptionist).ToList()) q.Staff.Remove(e);
        q.Staff.Add(new Employee { Id = 801, Name = "Guard A", Role = StaffRole.Guard, Shift = q.CurrentShift });
        q.Staff.Add(new Employee { Id = 802, Name = "Guard B", Role = StaffRole.Guard, Shift = q.CurrentShift });
        q.Staff.Add(new Employee { Id = 803, Name = "Reception", Role = StaffRole.Receptionist, Shift = q.CurrentShift });
        q.AddObject(ObjKind.Desk, 43, 23, 0, 0).Status = ObjStatus.Live;
        q.AddObject(ObjKind.Chair, 43, 24, 0, 0).Status = ObjStatus.Live;
        var qs = new Simulation(q);
        Check(qs.Posts(StaffRole.Guard).Count >= 1, $"the guard booth is a post ({qs.Posts(StaffRole.Guard).Count})");
        Check(qs.Posts(StaffRole.Receptionist).Count >= 1, $"the reception desk is a post ({qs.Posts(StaffRole.Receptionist).Count})");
        int samples = 0, guardAt = 0, otherGuardAt = 0, receptionAt = 0, guardOut = 0;
        for (var i = 0; i < 100; i++)
        {
            q.Hours += 0.05; qs.Tick(0.05);
            if (i < 20) continue;
            samples++;
            foreach (var a in qs.Agents.Where(a => a.Role == Role.Staff && !a.Escort))
            {
                var at = a.AtPost && !a.Moving;
                if (a.EmpId == 801) { if (at) guardAt++; else guardOut++; }
                if (a.EmpId == 802 && at) otherGuardAt++;
                if (a.EmpId == 803 && at) receptionAt++;
            }
        }
        Check(guardAt > samples * 0.5, $"the guard is at his post most of the shift ({guardAt} of {samples})");
        Check(guardOut > 0, $"and leaves it for a patrol now and then ({guardOut})");
        Check(qs.Posts(StaffRole.Guard).Count > 1 || otherGuardAt == 0, "a second guard without a post of his own patrols");
        Check(receptionAt > samples * 0.5, $"the receptionist is at the desk most of the day ({receptionAt} of {samples})");

        // own pace: everyone a little different, office life calmer than the crews
        var paces = Enumerable.Range(1, 200).Select(i => Simulation.Pace(new Agent { Id = i, Role = Role.Visitor })).ToList();
        Check(paces.Min() >= 0.9 && paces.Max() <= 1.1 && paces.Distinct().Count() > 10, $"visitors walk at their own pace ({paces.Min():0.00}-{paces.Max():0.00})");
        Check(Simulation.Pace(new Agent { Id = 3, Role = Role.Builder }) == 1, "crews keep the set speed");
        Check(Simulation.Pace(new Agent { Id = 3, Role = Role.Staff, Desk = 5, Phase = 1 }) < 0.7, "office people stroll");
        Check(Simulation.Pace(new Agent { Id = 3, Role = Role.Staff, Desk = 5, Phase = 30 }) > 0.85, "the walk in from the car park stays brisk");

        // the same day twice gives the same walks (the simulation stays deterministic)
        string Run()
        {
            var g = Demo.Office(); g.Options.Events = false;
            g.Hours = (new DateTime(2027, 6, 15, 9, 0, 0) - GameState.Epoch).TotalHours;
            var m = new Simulation(g);
            for (var i = 0; i < 60; i++) { g.Hours += 0.05; m.Tick(0.05); }
            return string.Join(";", m.Agents.Select(a => $"{a.Id}:{a.X:0.000},{a.Z:0.000}"));
        }
        Check(Run() == Run(), "walks are deterministic");
    }
}
