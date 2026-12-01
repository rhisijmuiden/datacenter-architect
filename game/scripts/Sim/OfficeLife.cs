using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>
/// Office life (playtest): directors, managers and sales reps come to work on weekdays, each at their own desk. The board
/// sits in its director's offices, managers and reps at the desks in office rooms, and the desk staff (support engineers and
/// helpdesk) at the desks left over, on their own shifts. They arrive between about 7:45 and 9:00, work at the desk, get a
/// coffee, have lunch in the canteen around noon, meet in small groups in the meeting rooms, walk to a colleague (support
/// engineers do rounds through the data halls) and pack up between about 16:15 and 17:45. Purely visual: what they do for
/// the company runs in GameState.
/// </summary>
public partial class Simulation
{
    /// <summary>At most this many office figures at once, however big the company, to keep the game light.</summary>
    public const int MaxOfficeAgents = 30;
    public const int ExecEmpBase = 700000, RepEmpBase = 710000, TeamEmpBase = 720000;

    static uint Mix(int id, uint salt) => (uint)(id * 2654435761u ^ salt) * 2246822519u >> 7;

    /// <summary>Whether this office worker is at work now: weekdays, with own arrival and leaving times.</summary>
    public bool OfficeHours(int empId)
    {
        var d = S.Date;
        if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return false;
        var h = d.Hour + d.Minute / 60.0;
        // they set off early: the drive and the walk from the car park to the desk take a while in game time
        var arrive = 6.5 + Mix(empId, 0x9e37) % 100 / 100.0 * 1.25;
        var leave = 16.25 + Mix(empId, 0x7f4a) % 100 / 100.0 * 1.5;
        return h >= arrive && h < leave;
    }

    List<PlacedObject> DesksIn(Room r) => S.Objects.Where(o => o.Kind == ObjKind.Desk && o.Floor == r.Floor && r.Contains(o.X, o.Z) && o.Status == ObjStatus.Live)
        .OrderBy(o => o.Id).ToList();

    bool RoomReady(Room r) => r.Stage == Stage.Done && S.BuildingOf(r)?.Stage == Stage.Done && !S.IsPlanned(r);

    /// <summary>
    /// Who works at which desk: the CEO in the first director's office, the rest of the board at the desks of the other
    /// executive rooms, then managers, sales reps and the office teams at office desks, and the desk staff at what is left.
    /// </summary>
    public List<(int emp, int desk)> OfficePeople()
    {
        var list = new List<(int, int)>();
        var execRooms = S.Rooms.Where(r => r.Type == RoomType.Executive && RoomReady(r)).OrderBy(r => r.Id)
            .Select(DesksIn).Where(d => d.Count > 0).ToList();
        var seats = execRooms.Select((d, i) => i == 0 ? d.Take(1) : d).SelectMany(d => d).ToList();
        var board = S.Execs.Where(x => Org.IsBoard(x.Role)).OrderBy(x => x.Role).ToList();
        // the CEO always takes the first seat, the director's office of their own
        for (var i = 0; i < board.Count && i < seats.Count; i++) list.Add((ExecEmpBase + (int)board[i].Role, seats[i].Id));
        var desks = S.Rooms.Where(r => r.Type == RoomType.Office && RoomReady(r)).OrderBy(r => r.Id).SelectMany(DesksIn).ToList();
        var di = 0;
        foreach (var e in S.Execs.Where(x => !Org.IsBoard(x.Role)).OrderBy(x => x.Role))
            if (di < desks.Count) list.Add((ExecEmpBase + (int)e.Role, desks[di++].Id));
        for (var i = 0; i < S.SalesReps && di < desks.Count; i++) list.Add((RepEmpBase + i, desks[di++].Id));
        foreach (var e in Org.Chart)
            for (var i = 0; i < S.TeamOf(e) && di < desks.Count; i++) list.Add((TeamEmpBase + (int)e * 10 + i, desks[di++].Id));
        // support engineers and helpdesk work at the desks left over; colleagues on other shifts share a desk
        var deskStaff = S.Staff.Where(e => e.Def.Desk).OrderBy(e => e.Role).ThenBy(e => e.Id).ToList();
        var free = desks.Count - di;
        if (free > 0)
            for (var i = 0; i < deskStaff.Count; i++)
            {
                var e = deskStaff[i];
                list.Add((e.Id, desks[di + DeskSlot(deskStaff, i) % free].Id));
            }
        return list;
    }

    /// <summary>
    /// Desk index for desk staff member i: people on the same shift get their own desk, people on other shifts reuse the
    /// desks of the earlier shift (hot desking), so a 24/7 support team of three needs one desk per shift position.
    /// </summary>
    static int DeskSlot(List<Employee> staff, int i)
    {
        var e = staff[i];
        return staff.Take(i).Count(x => x.Shift == e.Shift);
    }

    /// <summary>Whether this office person is at work now: office hours for the board, managers and reps; the shift for desk staff (not while on a repair).</summary>
    public bool AtWork(int empId)
    {
        if (empId >= ExecEmpBase) return OfficeHours(empId);
        var e = S.Staff.FirstOrDefault(x => x.Id == empId);
        return e != null && OnSite(e) && e.Busy == 0;
    }

    void SyncOffice(List<(int emp, int desk)> people)
    {
        var want = people.Where(p => AtWork(p.emp)).Take(MaxOfficeAgents).ToDictionary(p => p.emp, p => p.desk);
        var present = Agents.Where(a => a.Role == Role.Staff && a.Desk != 0).ToList();
        foreach (var a in present)
        {
            if (Leaving(a)) continue;
            // a support engineer called out for a repair walks straight from the desk to the broken rack
            if (a.EmpId < ExecEmpBase && !Arriving(a) && S.Staff.FirstOrDefault(x => x.Id == a.EmpId) is { Busy: > 0 } busy && OnSite(busy))
            { a.Desk = 0; a.Target = busy.Busy; a.Phase = 0; a.Timer = 0; a.Working = false; continue; }
            if (!want.TryGetValue(a.EmpId, out var desk)) { a.Phase = 7; a.Timer = _rng.NextDouble() * 0.3; a.Working = false; continue; }
            if (desk != a.Desk) { a.Desk = desk; if (!Arriving(a)) { a.Phase = 0; a.Timer = 0; } }
        }
        var have = present.Where(a => !Leaving(a)).Select(a => a.EmpId).ToHashSet();
        var started = 0;
        foreach (var (id, deskId) in want)
        {
            if (have.Contains(id)) continue;
            if (_settled && started >= ArrivalsPerTick) break;
            var desk = S.Objects.FirstOrDefault(o => o.Id == deskId);
            if (desk == null) continue;
            var start = ArrivalCell(id);
            var role = id < ExecEmpBase ? S.Staff.FirstOrDefault(x => x.Id == id)?.Role ?? StaffRole.Helpdesk : StaffRole.Helpdesk;
            var ag = new Agent { Id = _nextAgent++, Role = Role.Staff, EmpId = id, Staff = role, Desk = deskId, X = start.x + 0.5, Z = start.z + 0.5 };
            var spot = DeskSpot(desk) ?? (desk.X, desk.Z);
            if (!_settled)
            {
                Settle(ag, spot, desk.Floor);
                if (ag.Floor == desk.Floor && (int)Math.Floor(ag.X) == spot.x && (int)Math.Floor(ag.Z) == spot.z) { ag.Phase = 2; ag.Timer = 0.5 + _rng.NextDouble() * 2; }
            }
            else SendToWork(ag, spot);
            Agents.Add(ag);
            started++;
        }
        PlanMeeting();
    }

    /// <summary>Where someone stands to work at a desk: next to it, on the chair's cell when there is one.</summary>
    (int x, int z)? DeskSpot(PlacedObject desk)
    {
        var cells = GameState.Cells(desk).ToHashSet();
        var around = new List<(int x, int z)>();
        foreach (var (x, z) in cells)
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var c = (x + dx, z + dz);
                if (!cells.Contains(c) && Nav.Walkable(c.Item1, c.Item2, desk.Floor) && !around.Contains(c)) around.Add(c);
            }
        if (around.Count == 0) return null;
        var chair = around.FirstOrDefault(c => S.ObjectAt(c.x, c.z, desk.Floor)?.Kind == ObjKind.Chair);
        return chair != default ? chair : around[0];
    }

    readonly List<(int x, int z, int f)> _breakSpots = new();
    int _breakRev = -1;

    /// <summary>Places to walk to for a moment: meeting rooms, the canteen, lounges, reception and other offices.</summary>
    List<(int x, int z, int f)> BreakSpots()
    {
        if (_breakRev == S.LayoutRevision) return _breakSpots;
        _breakRev = S.LayoutRevision;
        _breakSpots.Clear();
        foreach (var r in S.Rooms.Where(r => r.Type is RoomType.Meeting or RoomType.Canteen or RoomType.Lounge or RoomType.Office or RoomType.Reception && RoomReady(r)))
            for (var z = r.Z; z < r.Z + r.D; z++)
                for (var x = r.X; x < r.X + r.W; x++)
                    if (Nav.Walkable(x, z, r.Floor) && S.ObjectAt(x, z, r.Floor) == null) _breakSpots.Add((x, z, r.Floor));
        if (_breakSpots.Count > 300)
        {
            var keep = _breakSpots.OrderBy(c => (c.x * 7919 + c.z * 104729 + c.f) % 1009).Take(300).ToList();
            _breakSpots.Clear(); _breakSpots.AddRange(keep);
        }
        return _breakSpots;
    }

    readonly Dictionary<RoomType, List<(int x, int z, int f, double heading)>> _seats = new();
    int _seatRev = -1;

    /// <summary>Chairs to sit at in rooms of a type (canteen tables, meeting tables), facing the table next to them.</summary>
    List<(int x, int z, int f, double heading)> Seats(RoomType t)
    {
        if (_seatRev != S.LayoutRevision) { _seats.Clear(); _seatRev = S.LayoutRevision; }
        if (_seats.TryGetValue(t, out var list)) return list;
        list = new();
        foreach (var r in S.Rooms.Where(r => r.Type == t && RoomReady(r)))
            foreach (var c in S.Objects.Where(o => o.Kind == ObjKind.Chair && o.Floor == r.Floor && r.Contains(o.X, o.Z) && Nav.Walkable(o.X, o.Z, o.Floor)))
            {
                var heading = 0.0;
                foreach (var (dx, dz) in new[] { (0, 1), (0, -1), (1, 0), (-1, 0) })
                    if (S.ObjectAt(c.X + dx, c.Z + dz, c.Floor)?.Kind is ObjKind.MeetingTable) { heading = Math.Atan2(dx, dz); break; }
                list.Add((c.X, c.Z, c.Floor, heading));
            }
        _seats[t] = list;
        return list;
    }

    readonly List<(int x, int z, int f, double heading)> _coffee = new();
    int _coffeeRev = -1;

    /// <summary>Where people stand to get a coffee: next to coffee machines and vending machines in the offices.</summary>
    List<(int x, int z, int f, double heading)> CoffeeSpots()
    {
        if (_coffeeRev == S.LayoutRevision) return _coffee;
        _coffeeRev = S.LayoutRevision;
        _coffee.Clear();
        foreach (var o in S.Objects.Where(o => o.Kind is ObjKind.Coffee or ObjKind.Vending && o.Status == ObjStatus.Live))
        {
            var r = S.RoomAt(o.X, o.Z, o.Floor);
            if (r == null || !RoomReady(r)) continue;
            foreach (var (dx, dz) in new[] { (0, 1), (0, -1), (1, 0), (-1, 0) })
                if (Nav.Walkable(o.X + dx, o.Z + dz, o.Floor) && S.ObjectAt(o.X + dx, o.Z + dz, o.Floor) == null)
                    _coffee.Add((o.X + dx, o.Z + dz, o.Floor, Math.Atan2(-dx, -dz)));
        }
        return _coffee;
    }

    /// <summary>Lunch time for this person: they get up for lunch somewhere between 11:30 and 13:30 (walking takes a while in game time).</summary>
    bool LunchDue(Agent a)
    {
        var d = S.Date;
        var h = d.Hour + d.Minute / 60.0;
        var start = LunchStart(a);
        return a.LunchDay != (int)S.Day && h >= start && h < start + 1.0 && Seats(RoomType.Canteen).Count > 0;
    }

    double LunchStart(Agent a) => 11.5 + Mix(a.EmpId, 0x1a2b) % 100 / 100.0 * 1.0;

    /// <summary>Lunch comes within the hour: stay at the desk instead of wandering off.</summary>
    bool LunchSoon(Agent a)
    {
        var d = S.Date;
        var h = d.Hour + d.Minute / 60.0;
        return a.LunchDay != (int)S.Day && h >= LunchStart(a) - 1.2 && h < LunchStart(a) && Seats(RoomType.Canteen).Count > 0;
    }

    /// <summary>Goes for lunch when it is time: to a free chair at a canteen table for half an hour or so.</summary>
    bool TryLunch(Agent a)
    {
        if (!LunchDue(a)) return false;
        a.LunchDay = (int)S.Day;
        var taken = Agents.Where(x => x != a && x.Desk != 0 && x.Phase is 3 or 4).Select(x => x.Goal).ToHashSet();
        var open = Seats(RoomType.Canteen).Where(c => !taken.Contains((c.x, c.z))).ToList();
        return open.Count > 0 && SendTo(a, open[_rng.Next(open.Count)], 0.35 + _rng.NextDouble() * 0.2);
    }

    /// <summary>Sends an office person to a spot for a while: a seat, a coffee machine or just a place in another room.</summary>
    bool SendTo(Agent a, (int x, int z, int f, double heading) spot, double stay)
    {
        if (!GoTo(a, spot.f, spot.x, spot.z, NavMode.Walk)) return false;
        a.Working = false; a.Phase = 3; a.Stay = stay; a.Goal = (spot.x, spot.z);
        _faceAt[a.Id] = spot.heading;
        return true;
    }

    readonly Dictionary<int, double> _faceAt = new();
    double _nextMeeting = -1;

    /// <summary>
    /// Now and then on a weekday a few colleagues at their desks get up together for a meeting: three to five of them walk to
    /// the chairs around a meeting table and stay half an hour to an hour.
    /// </summary>
    void PlanMeeting()
    {
        var d = S.Date;
        // no meetings over lunch
        if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || d.Hour < 9 || d.Hour >= 16 || d.Hour is >= 11 and < 14) return;
        if (_nextMeeting < 0) _nextMeeting = S.Hours + 0.5 + _rng.NextDouble();
        if (S.Hours < _nextMeeting) return;
        _nextMeeting = S.Hours + 0.75 + _rng.NextDouble() * 1.25;
        var rooms = S.Rooms.Where(r => r.Type == RoomType.Meeting && RoomReady(r)).ToList();
        if (rooms.Count == 0) return;
        var room = rooms[_rng.Next(rooms.Count)];
        var seats = Seats(RoomType.Meeting).Where(c => c.f == room.Floor && room.Contains(c.x, c.z)).ToList();
        // nobody else is in this meeting room already
        if (seats.Count < 3 || Agents.Any(a => a.Desk != 0 && a.Phase is 3 or 4 && room.Contains(a.Goal.x, a.Goal.z) && a.Floor == room.Floor)) return;
        var free = Agents.Where(a => a.Role == Role.Staff && a.Desk != 0 && a.Phase == 2 && !Leaving(a) && !LunchSoon(a)).OrderBy(_ => _rng.Next()).ToList();
        var n = Math.Min(Math.Min(seats.Count, free.Count), 3 + _rng.Next(3));
        if (n < 2) return;
        var stay = 0.5 + _rng.NextDouble() * 0.5;
        var order = seats.OrderBy(_ => _rng.Next()).ToList();
        for (var i = 0; i < n; i++) SendTo(free[i], order[i], stay);
    }

    /// <summary>0 to the desk, 1 walking there, 2 working, 3 walking to a break spot, 4 there for a moment.</summary>
    void OfficeWalk(Agent a, double dt)
    {
        if (Commuting(a, dt)) return;
        a.Working = false;
        var desk = S.Objects.FirstOrDefault(o => o.Id == a.Desk);
        if (desk == null) { a.Phase = 7; a.Timer = 0; return; }
        switch (a.Phase)
        {
            case 0:
                a.Timer -= dt;
                if (a.Timer > 0) return;
                a.Timer = 0.5;
                if (TryLunch(a)) return;
                if (DeskSpot(desk) is not { } spot || !GoTo(a, desk.Floor, spot.x, spot.z, NavMode.Walk)) { a.Timer = 1; return; }
                a.Phase = 1;
                return;
            case 1:
                if (!Move(a, dt, WalkSpeed)) return;
                a.Phase = 2; a.Timer = 1.0 + _rng.NextDouble() * 1.5;
                return;
            case 2:
                a.Working = true;
                var (w, d) = GameState.Footprint(desk);
                a.Heading = Math.Atan2(desk.X + w / 2.0 - a.X, desk.Z + d / 2.0 - a.Z);
                // lunch in the canteen around noon
                if (TryLunch(a)) return;
                a.Timer -= dt;
                if (a.Timer > 0 || LunchSoon(a)) return;
                var roll = _rng.NextDouble();
                // support engineers walk a round through the data halls
                if (a.Staff == StaffRole.Support && roll < 0.45 && Area(StaffRole.Support) is { Count: > 0 } halls)
                {
                    var h = halls[_rng.Next(halls.Count)];
                    if (SendTo(a, (h.x, h.z, h.f, _rng.NextDouble() * Math.PI * 2), 0.2 + _rng.NextDouble() * 0.4)) return;
                }
                // a coffee
                if (roll < 0.35 && CoffeeSpots() is { Count: > 0 } coffee && SendTo(a, coffee[_rng.Next(coffee.Count)], 0.08 + _rng.NextDouble() * 0.12)) return;
                // a chat with a colleague who is already standing somewhere
                if (roll < 0.6 && JoinColleague(a)) return;
                // a walk to a colleague, the meeting room or the reception
                var spots = BreakSpots();
                if (spots.Count == 0) { a.Timer = 1; return; }
                var c = spots[_rng.Next(spots.Count)];
                if (!SendTo(a, (c.x, c.z, c.f, _rng.NextDouble() * Math.PI * 2), 0.1 + _rng.NextDouble() * 0.3)) { a.Timer = 0.5; return; }
                return;
            case 3:
                if (!Move(a, dt, WalkSpeed)) return;
                a.Phase = 4; a.Timer = a.Stay > 0 ? a.Stay : 0.15 + _rng.NextDouble() * 0.35;
                if (_faceAt.TryGetValue(a.Id, out var face)) a.Heading = face;
                return;
            case 4:
                if (_faceAt.TryGetValue(a.Id, out var f2)) a.Heading = f2;
                a.Timer -= dt;
                if (a.Timer <= 0) { a.Phase = 0; a.Timer = 0; a.Stay = 0; _faceAt.Remove(a.Id); }
                return;
        }
    }
}
