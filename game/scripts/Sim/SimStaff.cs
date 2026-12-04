using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>
/// Staff on site (step 7): technicians walk to broken equipment and work on it while the repair runs,
/// contractors come in from the road, and a limited number of other people on duty go about their work
/// (guards patrol, cleaners walk the halls, gardeners tend the green). Purely visual: repairs run in GameState.
/// </summary>
public partial class Simulation
{
    /// <summary>At most this many staff figures walk around, however big the team, to keep the game light.</summary>
    public const int MaxStaffAgents = 24;
    double _staffClock;
    readonly Dictionary<StaffRole, List<(int x, int z, int f)>> _areas = new();
    int _areaRev = -1;

    void SyncStaff(double dt)
    {
        _staffClock -= dt;
        if (_staffClock > 0) return;
        _staffClock = 0.25;
        var want = new Dictionary<int, (StaffRole role, int target)>();
        foreach (var o in S.Objects.Where(o => o.Broken && o.Noticed))
        {
            if (o.RepairBy > 0 && S.Staff.FirstOrDefault(e => e.Id == o.RepairBy) is { } e) want[e.Id] = (e.Role, o.Id);
            else if (o.RepairBy == -1 && S.Hours - o.ContractorHour >= Staffing.ContractorDelay - 0.5) want[-o.Id] = (Staffing.RepairRole(o.Kind) ?? StaffRole.Electrical, o.Id);
        }
        // desk staff (support, helpdesk) with a desk of their own are handled by the office life
        var people = OfficePeople();
        var deskOf = people.ToDictionary(p => p.emp, p => p.desk);
        foreach (var e in S.Staff.Where(e => OnSite(e) && e.Busy == 0 && !deskOf.ContainsKey(e.Id)).OrderBy(e => e.Id))
        {
            if (want.Count >= MaxStaffAgents) break;
            if (Area(e.Role).Count > 0) want[e.Id] = (e.Role, 0);
        }
        var present = Agents.Where(a => a.Role == Role.Staff && !a.Escort && a.Desk == 0).ToList();
        foreach (var a in present)
        {
            if (Leaving(a)) continue;
            // back from a repair: a support engineer walks back to the desk
            if (!want.ContainsKey(a.EmpId) && deskOf.TryGetValue(a.EmpId, out var own) && AtWork(a.EmpId) && !Arriving(a))
            { a.Desk = own; a.Target = 0; a.Phase = 0; a.Timer = 0; a.Working = false; continue; }
            // off duty: finish up and go home a little later, not all at the same moment
            if (!want.TryGetValue(a.EmpId, out var w)) { a.Phase = 7; a.Timer = _rng.NextDouble() * 0.6; a.Working = false; continue; }
            if (w.target != a.Target && !Arriving(a)) { a.Target = w.target; a.Phase = 0; a.Working = false; }
        }
        var have = present.Where(a => !Leaving(a)).Select(a => a.EmpId).ToHashSet();
        var started = 0;
        foreach (var (id, (role, target)) in want)
        {
            if (have.Contains(id) || present.Count(a => !Leaving(a)) + started >= MaxStaffAgents + 4) continue;
            // people come in a few at a time (urgent repairs straight away)
            if (_settled && target == 0 && started >= ArrivalsPerTick) continue;
            var start = id < 0 ? SpawnCell() : ArrivalCell(id);
            var ag = new Agent { Id = _nextAgent++, Role = Role.Staff, EmpId = id, Staff = role, Target = target, X = start.x + 0.5, Z = start.z + 0.5 };
            if (target == 0)
            {
                var area = Area(role);
                var dest = area.Count > 0 ? area[Math.Abs(id) % area.Count] : (start.x, start.z, 0);
                // people with a post start the shift there
                var posts = Posts(role);
                var rank = Agents.Count(o => o.Role == Role.Staff && o.Staff == role && !o.Escort && o.Desk == 0 && o.EmpId > 0 && o.EmpId < id && !Leaving(o));
                if (id > 0 && rank < posts.Count) dest = (posts[rank].x, posts[rank].z, posts[rank].f);
                if (!_settled) Settle(ag, (dest.Item1, dest.Item2), dest.Item3);
                else SendToWork(ag, (dest.Item1, dest.Item2));
            }
            Agents.Add(ag);
            started++;
        }
        SyncOffice(people);
        _settled = true;
    }

    /// <summary>
    /// Whether someone is on site now. Round-the-clock roles follow their shift; day staff (cleaners, reception, logistics,
    /// the lab and so on) work office hours on weekdays, each with their own arrival and leaving time, so the site does not
    /// empty at three in the afternoon. Only the figures: repairs and the work itself run on the shifts in GameState.
    /// </summary>
    public bool OnSite(Employee e)
    {
        if (e.TrainingDaysLeft > 0) return false;
        if (e.Def.AllDay) return S.OnDuty(e);
        var d = S.Date;
        if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return false;
        var h = d.Hour + d.Minute / 60.0;
        var arrive = 6.75 + Mix(e.Id, 0x51ed) % 100 / 100.0 * 1.0;
        var leave = 16.0 + Mix(e.Id, 0x2c1b) % 100 / 100.0 * 1.5;
        return h >= arrive && h < leave;
    }

    (int x, int z) StaffEntry() => StaffEntryCar();

    (int x, int z) StaffEntryCar()
    {
        var park = Enumerable.Range(0, S.PlotSize * S.PlotSize).Select(i => (x: i % S.PlotSize, z: i / S.PlotSize))
            .Where(c => S.SurfaceAt(c.x, c.z) == Surface.Parking && Nav.Walkable(c.x, c.z, 0)).ToList();
        return park.Count > 0 ? park[_rng.Next(park.Count)] : SpawnCell();
    }

    /// <summary>Where a role goes about its work when it has no repair to do.</summary>
    public List<(int x, int z, int f)> Area(StaffRole r)
    {
        if (_areaRev != S.LayoutRevision) { _areas.Clear(); _areaRev = S.LayoutRevision; }
        if (_areas.TryGetValue(r, out var list)) return list;
        list = new List<(int, int, int)>();
        RoomType[] rooms = r switch
        {
            StaffRole.Cleaner or StaffRole.Support or StaffRole.RemoteHands or StaffRole.Cooling or StaffRole.FireSafety => new[] { RoomType.DataHall },
            StaffRole.Electrical => new[] { RoomType.UpsRoom, RoomType.Switchgear, RoomType.Transformer, RoomType.Battery, RoomType.DataHall },
            StaffRole.NetworkEng => new[] { RoomType.MeetMe, RoomType.DataHall },
            StaffRole.Noc => new[] { RoomType.Noc },
            StaffRole.Receptionist => new[] { RoomType.Reception },
            StaffRole.Canteen => new[] { RoomType.Canteen },
            StaffRole.Helpdesk => new[] { RoomType.Office },
            StaffRole.Logistics => new[] { RoomType.LoadingDock, RoomType.Storage, RoomType.Warehouse, RoomType.BurnIn, RoomType.Refurbish },
            StaffRole.SocAnalyst => new[] { RoomType.Soc },
            StaffRole.HostingEngineer => HostingAreas(),
            StaffRole.Researcher => new[] { RoomType.Lab },
            _ => Array.Empty<RoomType>(),
        };
        foreach (var room in S.Rooms.Where(x => rooms.Contains(x.Type) && x.Stage == Stage.Done && S.BuildingOf(x)?.Stage == Stage.Done && (r != StaffRole.HostingEngineer || x.Type != RoomType.DataHall || x.Zone == HallZone.OwnCloud)))
            for (var z = room.Z; z < room.Z + room.D; z++)
                for (var x = room.X; x < room.X + room.W; x++)
                    if (room.Contains(x, z) && Nav.Walkable(x, z, room.Floor)) list.Add((x, z, room.Floor));
        if (r is StaffRole.Guard or StaffRole.Gardener or StaffRole.GeneratorTech)
            for (var z = 0; z < S.PlotSize; z++)
                for (var x = 0; x < S.PlotSize; x++)
                {
                    if (S.BuildingAt(x, z) != null || !Nav.Walkable(x, z, 0)) continue;
                    var surf = S.SurfaceAt(x, z);
                    var ok = r == StaffRole.Gardener ? surf == Surface.Grass && (x + z) % 3 == 0 : surf is Surface.Footpath or Surface.Asphalt or Surface.Parking;
                    if (ok) list.Add((x, z, 0));
                }
        // a sample is plenty to wander between
        if (list.Count > 300) list = list.OrderBy(c => (c.Item1 * 7919 + c.Item2 * 104729 + c.Item3) % 1009).Take(300).ToList();
        _areas[r] = list;
        return list;
    }

    /// <summary>Hosting engineers walk between the warehouse workbenches, where servers are prepared, and the own-cloud halls where they install them.</summary>
    RoomType[] HostingAreas() => new[] { RoomType.Warehouse, RoomType.Storage, RoomType.DataHall, RoomType.BurnIn, RoomType.SupportFloor };

    void StaffWalk(Agent a, double dt)
    {
        if (Commuting(a, dt)) return;
        a.Working = false;
        switch (a.Phase)
        {
            case 0: // decide
                a.Timer -= dt;
                if (a.Timer > 0) return;
                a.Timer = 0.5;
                if (a.Target != 0)
                {
                    var o = S.Objects.FirstOrDefault(x => x.Id == a.Target);
                    if (o == null || !o.Broken) { a.Target = 0; return; }
                    var cells = GameState.Cells(o).ToHashSet();
                    bool Next(int x, int z) => Nav.Walkable(x, z, o.Floor) && !cells.Contains((x, z)) &&
                        (cells.Contains((x + 1, z)) || cells.Contains((x - 1, z)) || cells.Contains((x, z + 1)) || cells.Contains((x, z - 1)));
                    if (!Go(a, o.Floor, Next, NavMode.Walk)) { a.Timer = 2; return; }
                }
                else if (a.Rounds <= 0 && PostOf(a) is { } post)
                {
                    // back to the post: the guard's desk or camera wall, the reception desk, the NOC/SOC console
                    if (!GoTo(a, post.f, post.x, post.z, NavMode.Walk)) { a.Timer = 1; return; }
                    a.AtPost = true;
                }
                else
                {
                    var area = a.Rounds > 0 && PostOf(a) is { } home ? RoundArea(a, home) : Area(a.Staff);
                    if (a.Rounds > 0) a.Rounds--;
                    if (area.Count == 0) { a.Phase = 8; return; }
                    var c = area[_rng.Next(area.Count)];
                    if (!GoTo(a, c.f, c.x, c.z, NavMode.Walk)) { a.Timer = 1; return; }
                }
                a.Phase = 1;
                return;
            case 1:
                if (!Move(a, dt, WalkSpeed * (a.Staff == StaffRole.Guard ? 0.6 : 0.85))) return;
                a.Phase = 2; a.Timer = a.Target != 0 ? 0 : a.AtPost ? PostHours(a) : PostOf(a) != null ? 0.05 + _rng.NextDouble() * (a.Staff == StaffRole.Guard ? 0.1 : 0.2) : 0.3 + _rng.NextDouble() * (a.Staff is StaffRole.Noc or StaffRole.Receptionist or StaffRole.Helpdesk or StaffRole.Researcher or StaffRole.SocAnalyst ? 3 : 0.8);
                return;
            case 2:
                if (a.Target != 0)
                {
                    var o = S.Objects.FirstOrDefault(x => x.Id == a.Target);
                    if (o == null || !o.Broken) { a.Target = 0; a.Phase = a.EmpId < 0 ? 8 : 0; return; }
                    a.Working = true;
                    a.Heading = Math.Atan2(o.X + 0.5 - a.X, o.Z + 0.5 - a.Z);
                    return;
                }
                if (a.AtPost)
                {
                    // at the post: facing the desk or screens; sitting and working when there is a chair
                    if (PostOf(a) is not { } here || here.x != (int)Math.Floor(a.X) || here.z != (int)Math.Floor(a.Z) || here.f != a.Floor) { a.AtPost = false; a.Phase = 0; return; }
                    a.Heading = here.heading;
                    a.Working = S.ObjectAt(here.x, here.z, here.f)?.Kind == ObjKind.Chair;
                    a.Timer -= dt;
                    if (a.Timer <= 0) { LeavePost(a); a.Phase = 0; }
                    return;
                }
                a.Working = a.Staff is StaffRole.Cleaner or StaffRole.Gardener or StaffRole.Noc or StaffRole.Helpdesk or StaffRole.Researcher or StaffRole.SocAnalyst or StaffRole.HostingEngineer or StaffRole.Logistics;
                a.Timer -= dt;
                if (a.Timer <= 0) a.Phase = 0;
                return;
        }
    }

    // ---------------- escorts (step 8) ----------------
    /// <summary>With the escort policy on, a guard walks in with the customer, waits at the rack and walks out again.</summary>
    void StartEscort(Agent visitor, PlacedObject rack)
    {
        if (Agents.Count(a => a.Escort) >= 6) return;
        var g = new Agent { Id = _nextAgent++, Role = Role.Staff, Staff = StaffRole.Guard, EmpId = -900000 - visitor.Id, Escort = true, Target = visitor.Id, X = visitor.X + 0.3, Z = visitor.Z + 0.3 };
        var vx = visitor.Way.Count > 0 ? visitor.Way[^1] : (visitor.X, visitor.Z, rack.Floor);
        if (!Go(g, rack.Floor, (x, z) => Math.Abs(x - rack.X) + Math.Abs(z - rack.Z) <= 2 && !(x == (int)vx.Item1 && z == (int)vx.Item2) && Nav.Walkable(x, z, rack.Floor), NavMode.Walk)) return;
        g.Phase = 1;
        Agents.Add(g);
    }

    void EscortWalk(Agent a, double dt)
    {
        a.Working = false;
        var v = Agents.FirstOrDefault(x => x.Id == a.Target && x.Role == Role.Visitor);
        switch (a.Phase)
        {
            case 1:
                if (!Move(a, dt, WalkSpeed * 0.8)) return;
                a.Phase = 2;
                return;
            case 2: // wait with the customer until the work is done
                if (v != null && v.Phase is 1 or 2) { if (v.Phase == 2) a.Heading = Math.Atan2(v.X - a.X, v.Z - a.Z); return; }
                a.Phase = 8;
                return;
            case 8:
                var (hx, hz) = StaffEntry();
                if (!GoTo(a, 0, hx, hz, NavMode.Walk)) { a.Gone = true; return; }
                a.Phase = 9;
                return;
            default:
                if (Move(a, dt, WalkSpeed)) a.Gone = true;
                return;
        }
    }
}
