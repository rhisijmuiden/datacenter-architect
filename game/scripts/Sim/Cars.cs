using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>A car standing in a parking bay: whose it is, where, which way it points and whether it is electric.</summary>
public readonly record struct ParkedCar(int Emp, double X, double Z, double Heading, bool Electric);

/// <summary>
/// Commuting by car (playtest): staff drive in from the street, take a free bay (EV bays for electric cars), get out and
/// walk to work. At the end of their shift or office day they walk back and drive off. The car park so fills and empties
/// with the day instead of being full from the start. Purely visual, like the rest of the figures.
/// </summary>
public partial class Simulation
{
    public const double CarSpeed = 70; // cells per game hour
    /// <summary>At most this many people set off for work per staff update (every quarter of a game hour).</summary>
    public const int ArrivalsPerTick = 3;

    /// <summary>False until the first staff update: whoever is at work when a game is loaded is already there, car parked.</summary>
    bool _settled;

    List<ParkingLayout.Bay> _bays = new();
    int _baysRev = -1;

    /// <summary>Cars in the bays, by bay key (<see cref="BayKey"/>).</summary>
    public readonly Dictionary<int, ParkedCar> Parked = new();

    public static int BayKey(ParkingLayout.Bay b) => (int)Math.Round(b.X * 2) * 10000 + (int)Math.Round(b.Z * 2);

    /// <summary>The painted bays of the site; when the layout changes, cars in bays that are gone disappear.</summary>
    public List<ParkingLayout.Bay> Bays
    {
        get
        {
            if (_baysRev == S.LayoutRevision) return _bays;
            _baysRev = S.LayoutRevision;
            _bays = ParkingLayout.SiteBays(S);
            var keys = _bays.Select(BayKey).ToHashSet();
            foreach (var k in Parked.Keys.Where(k => !keys.Contains(k)).ToList()) Parked.Remove(k);
            return _bays;
        }
    }

    /// <summary>Send everyone on site home at once and forget the parked cars (time jumps in screenshots and tests).</summary>
    public void ResetCommute()
    {
        Agents.RemoveAll(a => a.Role == Role.Staff && !a.Escort);
        Parked.Clear();
        _settled = false;
    }

    static bool Leaving(Agent a) => a.Phase is 7 or 8 or 9 or 22 or 31 or 33;
    static bool Arriving(Agent a) => a.Phase is 20 or 30;

    static (int x, int z) CellOf(ParkingLayout.Bay b) => ((int)Math.Floor(b.X), (int)Math.Floor(b.Z));

    /// <summary>A free bay near where the person works (an EV bay for an electric car if there is one).</summary>
    ParkingLayout.Bay? FreeBay(bool electric, (int x, int z) near)
    {
        var taken = Parked.Keys.ToHashSet();
        foreach (var a in Agents.Where(a => a.Car && a.Bay != 0)) taken.Add(a.Bay);
        // a bay a car fits in: nothing standing in it from front to back
        bool Fits(ParkingLayout.Bay b) => Nav.Drivable(b.X, b.Z) && Nav.Drivable(b.X + Math.Sin(b.Yaw) * 1.6, b.Z + Math.Cos(b.Yaw) * 1.6) && Nav.Drivable(b.X - Math.Sin(b.Yaw) * 1.6, b.Z - Math.Cos(b.Yaw) * 1.6);
        var free = Bays.Where(b => !taken.Contains(BayKey(b)) && Nav.TruckCell(CellOf(b).x, CellOf(b).z) && Fits(b)).ToList();
        if (free.Count == 0) return null;
        var pref = free.Where(b => b.Ev == electric).ToList();
        if (pref.Count == 0) pref = free;
        // the nearest few, then one of those so not everyone fights over the same bay
        var near3 = pref.OrderBy(b => Math.Abs(b.X - near.x) + Math.Abs(b.Z - near.z)).Take(3).ToList();
        return near3[_rng.Next(near3.Count)];
    }

    /// <summary>Sends a person on their way in: by bike, by car to a bay, or (no road or no bay) on foot from the car park as before.</summary>
    void SendToWork(Agent a, (int x, int z) dest)
    {
        if (a.EmpId <= 0) return;
        if (ModeOf(a.EmpId) == CommuteMode.Bike) { StartRide(a); return; }
        StartDrive(a, dest);
    }

    /// <summary>Puts someone straight at work (a loaded game): their car is already in a bay.</summary>
    void Settle(Agent a, (int x, int z) dest, int floor)
    {
        if (a.EmpId > 0 && ModeOf(a.EmpId) != CommuteMode.Bike && FreeBay(ModeOf(a.EmpId) == CommuteMode.ElectricCar, dest) is { } bay)
        {
            var h = bay.Yaw + ((bay.Hash / 7) % 2 == 0 ? 0 : Math.PI);
            Parked[BayKey(bay)] = new ParkedCar(a.EmpId, bay.X, bay.Z, h, ModeOf(a.EmpId) == CommuteMode.ElectricCar);
        }
        if (Nav.Walkable(dest.x, dest.z, floor)) { a.X = dest.x + 0.5; a.Z = dest.z + 0.5; a.Floor = floor; }
    }

    /// <summary>Drives in from the street along the road to a free bay. False when there is no bay or no way to it.</summary>
    bool StartDrive(Agent a, (int x, int z) dest)
    {
        var electric = ModeOf(a.EmpId) == CommuteMode.ElectricCar;
        if (FreeBay(electric, dest) is not { } bay) return false;
        var (cx, cz) = CellOf(bay);
        var entries = Entries();
        if (entries.Count == 0) return false;
        // drive to the aisle in front of the bay, then steer in
        var mouth = BayMouth(bay);
        var (gx, gz) = mouth is { } mo ? ((int)Math.Floor(mo.x), (int)Math.Floor(mo.z)) : (cx, cz);
        var path = Nav.FindOnFloor(entries, 0, (x, z) => x == gx && z == gz, NavMode.Truck);
        if (path == null)
        {
            // a car park that no road leads to: the car is just there, and its driver walks from it
            var h = bay.Yaw + ((bay.Hash / 7) % 2 == 0 ? 0 : Math.PI);
            Parked[BayKey(bay)] = new ParkedCar(a.EmpId, bay.X, bay.Z, h, electric);
            a.X = bay.X; a.Z = bay.Z; a.Floor = 0;
            return true;
        }
        var first = path.Count > 0 ? path[0] : new Pt(cx, cz, 0);
        var entry = entries.OrderBy(e => Math.Abs(e.x - first.X) + Math.Abs(e.z - first.Z)).First();
        var lane = S.PlotSize + 3.2;
        var lanePath = Nav.CenterLane(path);
        var ex0 = lanePath.Count > 0 && Math.Abs(lanePath[0].x - (entry.x + 0.5)) <= 4 ? lanePath[0].x : entry.x + 0.5;
        a.Way.Clear(); a.WayI = 0; a.ReverseFrom = -1;
        // join the street behind any car still on its way in there, never on top of it
        var queue = Agents.Where(o => o.Car && o.Phase == 30 && o.WayI == 0).Select(o => o.X).DefaultIfEmpty(-14).Min();
        a.X = Math.Min(-20, queue - 7) - _rng.NextDouble() * 3; a.Z = lane; a.Floor = 0; a.Heading = Math.PI / 2; a.Speed = -1;
        var pts = new List<(double x, double z)> { (a.X, a.Z), (ex0, lane), (ex0, S.PlotSize + 0.5), (ex0, entry.z + 0.5) };
        // stay on the lane until the bay's own cell, then steer into the bay
        pts.AddRange(lanePath);
        // turn in where the aisle passes the bay: cut the lane off at the point level with the bay, then steer in
        double ux = Math.Sin(bay.Yaw), uz = Math.Cos(bay.Yaw);
        for (var j = pts.Count - 2; j >= Math.Max(3, pts.Count - 5); j--)
        {
            double ex = pts[j + 1].x - pts[j].x, ez = pts[j + 1].z - pts[j].z; var el = Math.Sqrt(ex * ex + ez * ez);
            if (el < 1e-6) continue;
            ex /= el; ez /= el;
            if (Math.Abs(ex * ux + ez * uz) > 0.3) continue;
            var k = (bay.X - pts[j].x) * ex + (bay.Z - pts[j].z) * ez;
            (double x, double z) level = (pts[j].x + ex * k, pts[j].z + ez * k);
            if (k < 0.5 || k > el + 2.5 || !Nav.SegmentClear(pts[j].x, pts[j].z, level.x, level.z, CarMargin * 0.6)) continue;
            pts.RemoveRange(j + 1, pts.Count - j - 1);
            pts.Add(level);
            break;
        }
        pts.Add((bay.X, bay.Z));
        a.Way.AddRange(Smooth(pts, false).Skip(1));
        a.Route = new List<Pt> { new(entry.x, entry.z, 0) };
        a.Route.AddRange(path);
        a.Car = true; a.Bay = BayKey(bay); a.Phase = 30; a.Goal = (cx, cz); a.ReverseTo = 0;
        return true;
    }

    /// <summary>Parked: the car stays in the bay (pointing along it) and the driver gets out beside it.</summary>
    void ArriveByCar(Agent a)
    {
        var bay = Bays.FirstOrDefault(b => BayKey(b) == a.Bay);
        a.Car = false;
        if (bay == default) { a.Bay = 0; return; }
        var h = a.Heading;
        var d0 = Math.Abs(Math.IEEERemainder(h - bay.Yaw, 2 * Math.PI));
        var heading = d0 <= Math.PI / 2 ? bay.Yaw : bay.Yaw + Math.PI;
        Parked[a.Bay] = new ParkedCar(a.EmpId, bay.X, bay.Z, heading, ModeOf(a.EmpId) == CommuteMode.ElectricCar);
        // the driver's door: on the left of the car
        double sx = -Math.Cos(heading), sz = Math.Sin(heading);
        var ox = bay.X + sx * 1.1; var oz = bay.Z + sz * 1.1;
        if (Nav.Walkable((int)Math.Floor(ox), (int)Math.Floor(oz), 0)) { a.X = ox; a.Z = oz; }
        else { a.X = bay.X; a.Z = bay.Z; }
        a.Way.Clear(); a.WayI = 0; a.Route = null;
    }

    /// <summary>Walk back to the parked car; false when this person has no car on the site.</summary>
    bool LeaveByCar(Agent a)
    {
        foreach (var (key, car) in Parked)
        {
            if (car.Emp != a.EmpId) continue;
            var (cx, cz) = ((int)Math.Floor(car.X), (int)Math.Floor(car.Z));
            if (!GoTo(a, 0, cx, cz, NavMode.Walk)) return false;
            a.Bay = key; a.Phase = 31; a.Timer = 0;
            return true;
        }
        return false;
    }

    /// <summary>At the car: get in and drive off the site and away down the street.</summary>
    void DriveOff(Agent a)
    {
        if (!Parked.TryGetValue(a.Bay, out var car)) { a.Gone = true; return; }
        Parked.Remove(a.Bay);
        var cell = ((int)Math.Floor(car.X), (int)Math.Floor(car.Z));
        var entries = Entries().ToHashSet();
        var path = entries.Count == 0 ? null : Nav.FindOnFloor(new[] { cell }, 0, (x, z) => entries.Contains((x, z)), NavMode.Truck);
        if (path == null) { a.Gone = true; return; }
        a.Car = true; a.X = car.X; a.Z = car.Z; a.Floor = 0; a.Heading = car.Heading;
        a.Way.Clear(); a.WayI = 0; a.ReverseFrom = -1;
        // parked nose out (towards the aisle), or no aisle found: just drive off forwards
        var mouth = Bays.FirstOrDefault(b => BayKey(b) == a.Bay) is var bay && bay != default ? BayMouth(bay) : null;
        if (mouth is not { } m || (m.dx * Math.Sin(car.Heading) + m.dz * Math.Cos(car.Heading)) > 0)
        {
            a.ReverseTo = 0; a.Way.AddRange(WayOut(a, false)); a.Phase = 33; return;
        }
        // nose in: back out in a curve onto the aisle, so the car ends up pointing towards the way out
        var exitPath = Nav.FindOnFloor(new[] { ((int)Math.Floor(m.x), (int)Math.Floor(m.z)) }, 0, (x, z) => entries.Contains((x, z)), NavMode.Truck);
        var lane = exitPath == null ? null : Nav.CenterLane(exitPath);
        // the aisle runs across the bay: which way along it leads out
        double px = -m.dz, pz = m.dx;
        var far = lane?.Skip(1).FirstOrDefault(p => Math.Abs(p.x - m.x) + Math.Abs(p.z - m.z) > 3) ?? default;
        var sgn = far == default || (far.x - m.x) * px + (far.z - m.z) * pz >= 0 ? 1 : -1;
        var backed = false;
        foreach (var dir in new[] { sgn, -sgn })
        {
            double ex = px * dir, ez = pz * dir;
            (double x, double z) end = (m.x - ex * 3.6, m.z - ez * 3.6);
            for (var r = 3.4; r >= 1.6 && !backed; r -= 0.3)
            {
                var arc = Nav.Arc((car.X, car.Z), (m.x, m.z), end, r);
                if (arc == null || !arc.All(p => Nav.Clear(p.x, p.z, p.hx, p.hz, CarMargin * 0.6)) || !Nav.SegmentClear(arc[^1].x, arc[^1].z, end.x, end.z, CarMargin * 0.6)) continue;
                foreach (var p in arc) a.Way.Add((p.x, p.z, 0));
                a.Way.Add((end.x, end.z, 0));
                a.ReverseTo = a.Way.Count;
                a.Way.AddRange(WayOut(new Agent { X = end.x, Z = end.z, Heading = Math.Atan2(ex, ez), Role = Role.Staff }, false));
                backed = true;
            }
            if (backed) break;
        }
        if (!backed)
        {
            a.Way.Add((m.x, m.z, 0));
            a.ReverseTo = 1;
            a.Way.AddRange(WayOut(new Agent { X = m.x, Z = m.z, Heading = Math.Atan2(px * sgn, pz * sgn), Role = Role.Staff }, false));
        }
        a.Phase = 33;
    }

    /// <summary>
    /// The coming and going shared by all staff figures. Returns true when it handled this step.
    /// 7 finishing up, 8 walking out, 9 on the way off the site, 20 cycling in, 22 at the bike, 30 driving in, 31 walking to the car, 33 driving off.
    /// </summary>
    bool Commuting(Agent a, double dt)
    {
        switch (a.Phase)
        {
            case 7:
                a.Working = false;
                a.Timer -= dt;
                if (a.Timer <= 0) a.Phase = 8;
                return true;
            case 8:
                a.Working = false; a.Ride = false;
                if (a.EmpId > 0 && LeaveByCar(a)) return true;
                var (hx, hz) = a.EmpId < 0 ? SpawnCell() : ArrivalCell(a.EmpId);
                if (!GoTo(a, 0, hx, hz, NavMode.Walk)) { a.Gone = true; return true; }
                a.Phase = a.EmpId > 0 && ModeOf(a.EmpId) == CommuteMode.Bike ? 22 : 9;
                return true;
            case 20: // riding in from the road
                if (!Move(a, dt, RideSpeed * (a.Floor == 0 ? S.TravelFactor : 1))) return true;
                a.Ride = false; a.Phase = 0; a.Timer = 0.15;
                return true;
            case 22: // at the bike: get on and ride home
                if (!Move(a, dt, WalkSpeed)) return true;
                var (ex, ez) = RoadEdge();
                if (!GoTo(a, 0, ex, ez, NavMode.Walk)) { a.Gone = true; return true; }
                a.Ride = true; a.Phase = 9;
                return true;
            case 30: // driving in to the bay
                if (!Drive(a, dt, CarSpeed)) return true;
                ArriveByCar(a);
                a.Phase = 0; a.Timer = 0.1;
                return true;
            case 31: // walking to the car
                if (!Move(a, dt, WalkSpeed)) return true;
                // at the car: wait for a gap in the traffic along the aisle before backing out (not for ever)
                if (Parked.TryGetValue(a.Bay, out var mine) && a.Timer < 0.6 &&
                    Agents.Any(o => (o.Car || o.Role == Role.Truck) && Math.Abs(o.X - mine.X) + Math.Abs(o.Z - mine.Z) < 9))
                { a.Timer += dt; return true; }
                a.Timer = 0;
                DriveOff(a);
                return true;
            case 33:
                if (Drive(a, dt, CarSpeed)) a.Gone = true;
                return true;
            case 9:
                if (Move(a, dt, a.Ride ? RideSpeed : WalkSpeed)) a.Gone = true;
                return true;
        }
        return false;
    }
}
