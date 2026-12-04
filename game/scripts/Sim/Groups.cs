using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>People who come by for an audit or a tour (round Z1), told apart by their employee id range.</summary>
public enum GuestKind { Inspector, Compliance, Guide, Pupil, Teacher, Vip, Press, Carrier, Grower }

/// <summary>A stop of a group's route: where the leader stands, which way to look, how long, and the audit stop it checks.</summary>
public readonly record struct GroupStop(int X, int Z, int F, double Face, double Hours, int VisitStop, bool Glass = false, bool Drink = false);

/// <summary>
/// A group that walks a route together (round Z1: "groep loopt een route"): the inspector with a compliance officer, or a
/// guide with a school class, journalists, a customer's people or a carrier. The leader walks from stop to stop; the
/// others follow his track (never through a wall) and fan out round him at a stop, or line up along the glass of a
/// viewing gallery. Purely visual like all figures: what an audit finds and what a tour brings is decided in GameState.
/// </summary>
public sealed class Group
{
    public int Id;
    public Agent Lead;
    public readonly List<Agent> Members = new();
    public readonly List<GroupStop> Stops = new();
    public int Next;
    /// <summary>0 arriving, 1 checking in at the lobby, 2 walking to a stop, 3 at a stop, 4 leaving, 9 gone.</summary>
    public int Phase;
    public double Timer;
    public AuditVisit Visit;
    public Tour Tour;
    /// <summary>Where the leader has walked since the lobby (dense points, with the floor), for the others to follow.</summary>
    public readonly List<(double x, double z, int f)> Trail = new();
    /// <summary>Per member: the trail point reached, and the spot at the current stop (if any).</summary>
    public readonly Dictionary<int, (int trail, (double x, double z)? slot)> Follow = new();
    public (int x, int z, int f) Lobby;
    public (int x, int z) Exit;
}

public partial class Simulation
{
    public const int GuestEmpBase = 800000;
    public static int GuestId(GuestKind k, int serial) => GuestEmpBase + (int)k * 10000 + Math.Abs(serial) % 10000;
    public static bool IsGuest(int empId) => empId >= GuestEmpBase;
    public static GuestKind GuestKindOf(int empId) => (GuestKind)Math.Clamp((empId - GuestEmpBase) / 10000, 0, (int)GuestKind.Grower);

    /// <summary>Groups walk a little slower than people on their own; followers catch up a little faster.</summary>
    public const double GroupPace = 0.8, FollowPace = 1.05;

    readonly List<Group> _groups = new();
    readonly HashSet<string> _grouped = new();
    int _nextGroup = 1;
    public IReadOnlyList<Group> Groups => _groups;

    /// <summary>Start groups for a visit or tour that begins now, and move the ones on site.</summary>
    void GroupsStep(double dt)
    {
        if (S.ActiveVisit is { } v && _grouped.Add("a" + v.Id))
        {
            if (S.Hours > v.Hour + 1 || !StartAuditGroup(v)) S.FinishVisit(v);
        }
        foreach (var t in S.Tours)
            if (t.Applied && !t.Done && t.Result != "tour_cancelled" && S.Hours < t.Hour + 0.5 && _grouped.Add("t" + t.Id))
                StartTourGroup(t);
        // round Z2: the grower next door brings a crate of tomatoes for the canteen once a year
        if (S.GrowerHour > 0 && S.Hours >= S.GrowerHour && S.Hours < S.GrowerHour + 1 && _grouped.Add("g" + (int)S.GrowerHour)) StartGrowerGroup();
        for (var i = 0; i < _groups.Count; i++) RunGroup(_groups[i], dt);
        _groups.RemoveAll(g => g.Phase == 9);
    }

    Agent Guest(GuestKind k, int serial, double x, double z, int f)
    {
        var a = new Agent { Id = _nextAgent++, Role = Role.Guest, EmpId = GuestId(k, serial), X = x, Z = z, Floor = f };
        Agents.Add(a);
        return a;
    }

    // ---------------- places ----------------

    /// <summary>A free walkable cell in a room, nearest its middle (an aisle in a hall), or null.</summary>
    (int x, int z)? CellIn(Room r)
    {
        double mx = r.X + r.W / 2.0, mz = r.Z + r.D / 2.0;
        foreach (var (x, z) in r.CellList().OrderBy(c => Math.Abs(c.x + 0.5 - mx) + Math.Abs(c.z + 0.5 - mz)))
            if (Nav.Walkable(x, z, r.Floor) && S.ObjectAt(x, z, r.Floor) == null) return (x, z);
        return null;
    }

    /// <summary>A free walkable cell beside a device (its front first), or null.</summary>
    (int x, int z)? CellBy(PlacedObject o)
    {
        var (w, d) = GameState.Footprint(o);
        var cells = new List<(int, int)>();
        for (var x = o.X - 1; x <= o.X + w; x++) { cells.Add((x, o.Z - 1)); cells.Add((x, o.Z + d)); }
        for (var z = o.Z; z < o.Z + d; z++) { cells.Add((o.X - 1, z)); cells.Add((o.X + w, z)); }
        var (fx, fz) = GameState.FrontDir(o.Rot);
        double cx = o.X + w / 2.0 + fx * 2, cz = o.Z + d / 2.0 + fz * 2;
        foreach (var (x, z) in cells.OrderBy(c => Math.Abs(c.Item1 + 0.5 - cx) + Math.Abs(c.Item2 + 0.5 - cz)))
            if (Nav.Walkable(x, z, o.Floor) && S.ObjectAt(x, z, o.Floor) == null) return (x, z);
        return null;
    }

    static double FaceTo(int x, int z, double tx, double tz) => Math.Atan2(tx - (x + 0.5), tz - (z + 0.5));

    GroupStop? RoomStop(Room r, double hours, int visitStop = -1, bool drink = false)
    {
        if (r == null || CellIn(r) is not { } c) return null;
        return new GroupStop(c.x, c.z, r.Floor, FaceTo(c.x, c.z, r.X + r.W / 2.0, r.Z + r.D / 2.0), hours, visitStop, false, drink);
    }

    GroupStop? ObjStop(PlacedObject o, double hours, int visitStop = -1)
    {
        if (o == null || CellBy(o) is not { } c) return null;
        var (w, d) = GameState.Footprint(o);
        return new GroupStop(c.x, c.z, o.Floor, FaceTo(c.x, c.z, o.X + w / 2.0, o.Z + d / 2.0), hours, visitStop);
    }

    /// <summary>The lobby spot where a group meets: a check-in spot, else the middle of the lobby; none without a lobby.</summary>
    (int x, int z, int f)? LobbySpot()
    {
        var lobby = S.Lobbies.FirstOrDefault(l => S.BuildingOf(l)?.Stage == Stage.Done);
        if (lobby == null) return null;
        var spot = CheckInSpots(lobby).FirstOrDefault();
        if (spot != default) return (spot.x, spot.z, spot.f);
        return CellIn(lobby) is { } c ? (c.x, c.z, lobby.Floor) : null;
    }

    /// <summary>Where a coach drops a group: a few metres outside the lobby's entrance (the road when there is no free spot).</summary>
    (int x, int z) DropOff()
    {
        var lobby = S.Lobbies.FirstOrDefault();
        var door = lobby == null ? null : S.DoorsOf(lobby).FirstOrDefault(S.IsEntrance);
        if (door == null) return RoadEdge();
        var e = door.Edges().First();
        var (a, b) = GameState.Sides(e);
        var outside = lobby.Contains(a.x, a.z) ? b : a;
        var inside = outside == a ? b : a;
        int dx = outside.x - inside.x, dz = outside.z - inside.z;
        var best = outside;
        for (var i = 1; i <= 4; i++)
        {
            var c = (x: outside.x + dx * i, z: outside.z + dz * i);
            if (!Nav.Walkable(c.x, c.z, 0) || S.ObjectAt(c.x, c.z, 0) != null) break;
            best = c;
        }
        return Nav.Walkable(best.x, best.z, 0) ? best : RoadEdge();
    }

    (int x, int z) ParkingCell()
    {
        var park = Enumerable.Range(0, S.PlotSize * S.PlotSize).Select(i => (x: i % S.PlotSize, z: i / S.PlotSize))
            .Where(c => S.SurfaceAt(c.x, c.z) == Surface.Parking && Nav.Walkable(c.x, c.z, 0)).ToList();
        return park.Count > 0 ? park[_rng.Next(park.Count)] : RoadEdge();
    }

    // ---------------- starting ----------------

    /// <summary>The inspector drives in (grey car), a compliance officer waits in the lobby; the route goes along the visit's stops.</summary>
    bool StartAuditGroup(AuditVisit v)
    {
        var lobby = LobbySpot();
        var g = new Group { Id = _nextGroup++, Visit = v };
        for (var i = 0; i < v.Stops.Count; i++)
        {
            var s = v.Stops[i];
            var o = s.Obj != 0 ? S.Objects.FirstOrDefault(x => x.Id == s.Obj) : null;
            var r = s.Room != 0 ? S.Rooms.FirstOrDefault(x => x.Id == s.Room) : null;
            // the lobby: the check-in spot where the officer waits
            if (i == 0 && lobby is { } lb && r != null && r.Type == RoomType.Reception) { g.Stops.Add(new GroupStop(lb.x, lb.z, lb.f, 0, 0.12, 0)); continue; }
            var stop = o != null ? ObjStop(o, 0.22, i) : RoomStop(r, i == 0 ? 0.12 : 0.25, i);
            if (stop is { } st) g.Stops.Add(st);
        }
        if (g.Stops.Count == 0) return false;
        var first = g.Stops[0];
        g.Lobby = lobby ?? (first.X, first.Z, first.F);
        g.Exit = RoadEdge();
        var lead = Guest(GuestKind.Inspector, v.Id, g.Exit.x + 0.5, g.Exit.z + 0.5, 0);
        g.Lead = lead;
        // by car to a bay when there is a road and a free bay, else on foot from the street
        if (!StartDrive(lead, (g.Lobby.x, g.Lobby.z)) && !GoTo(lead, g.Lobby.f, g.Lobby.x, g.Lobby.z, NavMode.Walk))
        {
            lead.Gone = true; return false;
        }
        if (!lead.Car) lead.Phase = 1;
        var officer = Guest(GuestKind.Compliance, v.Id * 3 + 1, g.Lobby.x + 0.5, g.Lobby.z + 0.5, g.Lobby.f);
        g.Members.Add(officer);
        _groups.Add(g);
        return true;
    }

    /// <summary>A guide waits in the lobby; the visitors come from the bus stop (school, press) or the car park and gather there.</summary>
    bool StartTourGroup(Tour t)
    {
        if (LobbySpot() is not { } lobby) return false;
        var g = new Group { Id = _nextGroup++, Tour = t, Lobby = lobby };
        g.Stops.Add(new GroupStop(lobby.x, lobby.z, lobby.f, 0, 0.15, -1));
        // the gallery: the guide at the middle of the glass
        var gallery = S.Galleries.FirstOrDefault();
        if (gallery != null && t.Kind is TourKind.School or TourKind.Press or TourKind.Carrier)
        {
            var spots = S.GallerySpots(gallery).Where(s => Nav.Walkable(s.x, s.z, gallery.Floor)).ToList();
            var halls = spots.Where(s => s.seen.Type == RoomType.DataHall).ToList();
            if (halls.Count > 0) spots = halls;
            if (spots.Count > 0)
            {
                var mid = spots[spots.Count / 2];
                g.Stops.Add(new GroupStop(mid.x, mid.z, gallery.Floor, mid.face, t.Kind == TourKind.School ? 0.45 : 0.35, -1, true));
            }
        }
        switch (t.Kind)
        {
            case TourKind.Vip:
            {
                var deal = S.Deals.FirstOrDefault(d => d.Id == t.Deal);
                var rack = deal?.RackIds.Select(id => S.Objects.FirstOrDefault(o => o.Id == id)).FirstOrDefault(o => o != null);
                if (ObjStop(rack, 0.35) is { } rs) g.Stops.Add(rs);
                if (RoomStop(S.Rooms.FirstOrDefault(r => r.Type == RoomType.Meeting && r.Stage == Stage.Done), 0.3) is { } ms) g.Stops.Add(ms);
                break;
            }
            case TourKind.Carrier:
                if (RoomStop(S.Rooms.FirstOrDefault(r => r.Type == RoomType.MeetMe && r.Stage == Stage.Done), 0.35) is { } mmr) g.Stops.Add(mmr);
                break;
        }
        if (t.Kind is TourKind.School or TourKind.Press && NocWindow() is { } noc) g.Stops.Add(noc);
        if (t.Kind == TourKind.Press && RoomStop(S.ExecRooms.FirstOrDefault(), 0.3) is { } ceo) g.Stops.Add(ceo);
        if (t.Kind != TourKind.Carrier && RoomStop(S.Rooms.FirstOrDefault(r => r.Type == RoomType.Canteen && r.Stage == Stage.Done), 0.3, -1, true) is { } canteen) g.Stops.Add(canteen);
        var guide = Guest(GuestKind.Guide, t.Id, lobby.x + 0.5, lobby.z + 0.5, lobby.f);
        g.Lead = guide;
        var from = t.Kind is TourKind.School or TourKind.Press ? DropOff() : ParkingCell();
        g.Exit = from;
        for (var i = 0; i < t.Size; i++)
        {
            var kind = t.Kind switch
            {
                TourKind.School => i == 0 ? GuestKind.Teacher : GuestKind.Pupil,
                TourKind.Press => GuestKind.Press,
                TourKind.Vip => GuestKind.Vip,
                _ => GuestKind.Carrier,
            };
            var m = Guest(kind, t.Id * 20 + i, from.x + 0.5 + (i % 3) * 0.35, from.z + 0.5 - (i / 3) * 0.4, 0);
            if (!GoTo(m, lobby.f, lobby.x, lobby.z, NavMode.Walk)) { m.Gone = true; continue; }
            g.Members.Add(m);
        }
        if (g.Members.Count == 0) { guide.Gone = true; return false; }
        _groups.Add(g);
        return true;
    }

    /// <summary>The grower walks in from the car park with a crate of tomatoes; a colleague takes him from the lobby to the canteen.</summary>
    bool StartGrowerGroup()
    {
        if (LobbySpot() is not { } lobby) return false;
        var canteen = RoomStop(S.Rooms.FirstOrDefault(r => r.Type == RoomType.Canteen && r.Stage == Stage.Done), 0.5, -1, true);
        if (canteen == null) return false;
        var g = new Group { Id = _nextGroup++, Lobby = lobby };
        g.Stops.Add(new GroupStop(lobby.x, lobby.z, lobby.f, 0, 0.1, -1));
        g.Stops.Add(canteen.Value);
        var host = Guest(GuestKind.Compliance, (int)S.GrowerHour, lobby.x + 0.5, lobby.z + 0.5, lobby.f);
        g.Lead = host;
        var from = ParkingCell();
        g.Exit = from;
        var grower = Guest(GuestKind.Grower, (int)S.GrowerHour, from.x + 0.5, from.z + 0.5, 0);
        if (!GoTo(grower, lobby.f, lobby.x, lobby.z, NavMode.Walk)) { grower.Gone = true; host.Gone = true; return false; }
        g.Members.Add(grower);
        _groups.Add(g);
        return true;
    }

    /// <summary>Outside the NOC's glass front, looking in at the video walls.</summary>
    GroupStop? NocWindow()
    {
        var noc = S.Rooms.FirstOrDefault(r => r.Type == RoomType.Noc && S.HasGlassFront(r));
        if (noc == null) return null;
        var edges = S.GlassFront(noc).ToList();
        foreach (var e in edges.Skip(edges.Count / 2).Concat(edges.Take(edges.Count / 2)))
        {
            var (a, b) = GameState.Sides(e);
            var outside = noc.Contains(a.x, a.z) ? b : a;
            var inside = outside == a ? b : a;
            if (!Nav.Walkable(outside.x, outside.z, noc.Floor) || S.ObjectAt(outside.x, outside.z, noc.Floor) != null) continue;
            return new GroupStop(outside.x, outside.z, noc.Floor, Math.Atan2(inside.x - outside.x, inside.z - outside.z), 0.2, -1, true);
        }
        return null;
    }

    // ---------------- walking ----------------

    void RunGroup(Group g, double dt)
    {
        var lead = g.Lead;
        if (lead == null || lead.Gone) { End(g); return; }
        var pace = WalkSpeed * GroupPace * (lead.Floor == 0 ? S.TravelFactor : 1);
        switch (g.Phase)
        {
            case 0: // arriving: the inspector by car, the visitors walking in to the lobby
                if (lead.Car || lead.Phase is 30) { Commuting(lead, dt); if (lead.Car) return; }
                if (lead.Phase == 0 && g.Visit != null)
                {
                    // parked: walk to the lobby
                    if (!GoTo(lead, g.Lobby.f, g.Lobby.x, g.Lobby.z, NavMode.Walk)) { End(g); return; }
                    lead.Phase = 1;
                }
                if (lead.Moving) Move(lead, dt, WalkSpeed * 0.9);
                var waiting = true;
                foreach (var m in g.Members)
                {
                    if (m.Moving) { Move(m, dt, WalkSpeed * 0.85 * (m.Floor == 0 ? S.TravelFactor : 1)); waiting &= false; }
                }
                g.Timer += dt;
                if (!lead.Moving && (waiting || g.Timer > 0.5))
                {
                    g.Phase = 1; g.Timer = g.Stops[0].Hours;
                    foreach (var m in g.Members) { m.Way.Clear(); m.WayI = 0; }
                    Arrive(g, g.Stops[0]);
                }
                else if (!lead.Moving) LineUp(g, new GroupStop(g.Lobby.x, g.Lobby.z, g.Lobby.f, 0, 0, -1), dt);
                return;
            case 1: // checking in: the visitor passes
            case 3: // at a stop
                g.Timer -= dt;
                lead.Working = true;
                LineUp(g, g.Stops[g.Next], dt);
                if (g.Timer > 0) return;
                lead.Working = false;
                foreach (var m in g.Members) m.Stay = 0;
                if (g.Visit != null && g.Stops[g.Next].VisitStop >= 0) S.ReachStop(g.Visit, g.Stops[g.Next].VisitStop);
                g.Next++;
                if (g.Next >= g.Stops.Count) { Leave(g); return; }
                var s = g.Stops[g.Next];
                if (!GoTo(lead, s.F, s.X, s.Z, NavMode.Walk)) { g.Phase = 3; g.Timer = 0; return; }
                // members step back onto the track before they follow
                foreach (var m in g.Members) if (g.Follow.TryGetValue(m.Id, out var f)) g.Follow[m.Id] = (f.trail, null);
                g.Phase = 2;
                return;
            case 2:
                if (Move(lead, dt, pace)) { g.Timer = g.Stops[g.Next].Hours; g.Phase = 3; Arrive(g, g.Stops[g.Next]); }
                Track(g);
                Follow(g, dt, true);
                return;
            case 4: // leaving
                if (g.Visit != null)
                {
                    // the inspector walks to his car and drives off (or leaves on foot), the officer back to the lobby
                    if (!Commuting(lead, dt)) lead.Gone = true;
                    foreach (var m in g.Members) if (!m.Moving || Move(m, dt, WalkSpeed)) m.Gone = true;
                    if (lead.Gone) End(g);
                    return;
                }
                var home = Move(lead, dt, pace);
                Track(g);
                Follow(g, dt, false);
                if (home) End(g);
                return;
        }
    }

    void Arrive(Group g, GroupStop s)
    {
        g.Lead.Heading = s.Face;
        g.Lead.Stay = s.Drink ? 1 : 0;
        foreach (var m in g.Members) m.Stay = s.Drink ? 1 : 0;
        Track(g);
    }

    void Leave(Group g)
    {
        g.Phase = 4;
        var lead = g.Lead;
        if (g.Visit != null)
        {
            S.FinishVisit(g.Visit);
            lead.Phase = 8; lead.Working = false;
            foreach (var m in g.Members) if (!GoTo(m, g.Lobby.f, g.Lobby.x, g.Lobby.z, NavMode.Walk)) m.Gone = true;
            return;
        }
        foreach (var m in g.Members) if (g.Follow.TryGetValue(m.Id, out var f)) g.Follow[m.Id] = (f.trail, null);
        if (!GoTo(lead, 0, g.Exit.x, g.Exit.z, NavMode.Walk)) End(g);
    }

    void End(Group g)
    {
        g.Phase = 9;
        if (g.Lead != null && !(g.Lead.Car || g.Lead.Phase is 31 or 33)) g.Lead.Gone = true;
        foreach (var m in g.Members) m.Gone = true;
    }

    /// <summary>Drop a trail point where the leader is when he has moved on a bit (or changed floor).</summary>
    static void Track(Group g)
    {
        var l = g.Lead;
        if (g.Trail.Count > 0)
        {
            var p = g.Trail[^1];
            if (p.f == l.Floor && (p.x - l.X) * (p.x - l.X) + (p.z - l.Z) * (p.z - l.Z) < 0.16) return;
        }
        g.Trail.Add((l.X, l.Z, l.Floor));
    }

    /// <summary>
    /// Followers walk the leader's trail up to a spacing behind him (a column, a step apart). Walking only from trail point
    /// to trail point keeps them out of walls; at a stop they step off it to their spot.
    /// </summary>
    void Follow(Group g, double dt, bool stopAtSpacing)
    {
        if (g.Trail.Count == 0) return;
        // cumulative distance back from the leader along the trail
        var back = new double[g.Trail.Count];
        double acc = Math.Sqrt(Sq(g.Trail[^1].x - g.Lead.X) + Sq(g.Trail[^1].z - g.Lead.Z));
        back[^1] = acc;
        for (var i = g.Trail.Count - 2; i >= 0; i--)
        {
            acc += g.Trail[i].f != g.Trail[i + 1].f ? 0 : Math.Sqrt(Sq(g.Trail[i].x - g.Trail[i + 1].x) + Sq(g.Trail[i].z - g.Trail[i + 1].z));
            back[i] = acc;
        }
        for (var k = 0; k < g.Members.Count; k++)
        {
            var m = g.Members[k];
            if (!g.Follow.TryGetValue(m.Id, out var f)) { f = (0, null); g.Follow[m.Id] = f; }
            var keep = stopAtSpacing ? 0.9 + k * 0.55 : 0.6 + k * 0.35;
            var limit = f.trail;
            while (limit + 1 < g.Trail.Count && back[limit + 1] >= keep) limit++;
            WalkTrail(g, m, ref f, limit, dt);
            g.Follow[m.Id] = f;
        }
    }

    static double Sq(double v) => v * v;

    /// <summary>Move a follower along the trail up to point <paramref name="limit"/>; false when it is there.</summary>
    bool WalkTrail(Group g, Agent m, ref (int trail, (double x, double z)? slot) f, int limit, double dt)
    {
        var budget = dt * WalkSpeed * FollowPace * Pace(m) * (m.Floor == 0 ? S.TravelFactor : 1);
        var moved = false;
        while (budget > 1e-9 && f.trail <= limit && f.trail < g.Trail.Count)
        {
            var (tx, tz, tf) = g.Trail[f.trail];
            if (tf != m.Floor) { m.Floor = tf; m.X = tx; m.Z = tz; f.trail++; continue; }
            double dx = tx - m.X, dz = tz - m.Z, d = Math.Sqrt(dx * dx + dz * dz);
            if (d > 1e-6) m.Heading = Math.Atan2(dx, dz);
            if (d <= budget) { m.X = tx; m.Z = tz; budget -= d; moved |= d > 1e-4; if (f.trail < limit) f.trail++; else break; }
            else { m.X += dx / d * budget; m.Z += dz / d * budget; budget = 0; moved = true; }
        }
        SetMoving(m, moved);
        return !moved;
    }

    static void SetMoving(Agent m, bool moving)
    {
        m.Way.Clear(); m.WayI = 0;
        if (moving) m.Way.Add((m.X, m.Z, m.Floor));
    }

    /// <summary>
    /// At a stop the followers first catch up along the trail, then step to their spot: in rows behind and beside the
    /// leader looking where he looks, or shoulder to shoulder along the glass of a gallery or NOC.
    /// </summary>
    void LineUp(Group g, GroupStop s, double dt)
    {
        var slots = Slots(g, s);
        for (var k = 0; k < g.Members.Count; k++)
        {
            var m = g.Members[k];
            if (!g.Follow.TryGetValue(m.Id, out var f)) f = (Math.Max(0, g.Trail.Count - 1), null);
            // still on the way: follow the trail to its end first
            if (g.Trail.Count > 0 && f.trail < g.Trail.Count - 1 && f.slot == null)
            {
                WalkTrail(g, m, ref f, g.Trail.Count - 1, dt);
                g.Follow[m.Id] = f;
                if (f.trail < g.Trail.Count - 1) continue;
            }
            if (m.Moving && g.Phase == 0) continue;
            var slot = k < slots.Count ? slots[k] : ((double x, double z)?)null;
            f.slot = slot;
            g.Follow[m.Id] = f;
            if (slot is not { } p) { SetMoving(m, false); continue; }
            double dx = p.x - m.X, dz = p.z - m.Z, d = Math.Sqrt(dx * dx + dz * dz);
            var step = dt * WalkSpeed * 0.6;
            if (d > 0.05)
            {
                m.Heading = Math.Atan2(dx, dz);
                if (d <= step) { m.X = p.x; m.Z = p.z; } else { m.X += dx / d * step; m.Z += dz / d * step; }
                SetMoving(m, d > step);
            }
            else
            {
                SetMoving(m, false);
                // at the glass everyone looks in; otherwise towards the leader, now and then where he points
                m.Heading = s.Glass ? s.Face : Math.Atan2(g.Lead.X - m.X, g.Lead.Z - m.Z) * 0.6 + s.Face * 0.4;
            }
        }
    }

    readonly Dictionary<(int group, int stop), List<(double x, double z)>> _slots = new();

    /// <summary>Spots for the followers at a stop, worked out once per group and stop.</summary>
    List<(double x, double z)> Slots(Group g, GroupStop s)
    {
        var key = (g.Id, g.Phase == 0 ? -1 : g.Next);
        if (_slots.TryGetValue(key, out var list)) return list;
        list = new List<(double, double)>();
        var room = S.RoomAt(s.X, s.Z, s.F);
        double fx = Math.Sin(s.Face), fz = Math.Cos(s.Face), rx = Math.Cos(s.Face), rz = -Math.Sin(s.Face);
        double cx = s.X + 0.5, cz = s.Z + 0.5;
        var taken = new HashSet<(int, int)> { (s.X, s.Z) };
        bool Ok(double x, double z)
        {
            int ix = (int)Math.Floor(x), iz = (int)Math.Floor(z);
            if (!Nav.Walkable(ix, iz, s.F) || S.ObjectAt(ix, iz, s.F) != null || S.RoomAt(ix, iz, s.F) != room) return false;
            return Straight(s.F, cx, cz, x, z);
        }
        var n = g.Members.Count;
        if (s.Glass)
        {
            // along the glass: the cells right behind it, nearest the leader first, then a second row a step back
            var line = new List<(double, double)>();
            for (var i = 1; i <= 8 && line.Count < n; i++)
                foreach (var side in new[] { 1, -1 })
                {
                    var x = cx + rx * side * i * 0.75; var z = cz + rz * side * i * 0.75;
                    if (Ok(x, z)) line.Add((x, z));
                }
            for (var i = 0; i <= 8 && line.Count < n; i++)
                foreach (var side in i == 0 ? new[] { 1 } : new[] { 1, -1 })
                {
                    var x = cx + rx * side * i * 0.75 - fx * 0.9; var z = cz + rz * side * i * 0.75 - fz * 0.9;
                    if (Ok(x, z)) line.Add((x, z));
                }
            list.AddRange(line);
        }
        // rows behind the leader, five wide, a little apart
        for (var row = 0; list.Count < n && row < 6; row++)
            for (var col = 0; col < 5 && list.Count < n; col++)
            {
                var off = (col % 2 == 0 ? 1 : -1) * ((col + 1) / 2) * 0.65;
                var x = cx - fx * (1.0 + row * 0.7) + rx * off; var z = cz - fz * (1.0 + row * 0.7) + rz * off;
                if (Ok(x, z) && list.All(p => Sq(p.x - x) + Sq(p.z - z) > 0.2)) list.Add((x, z));
            }
        _slots[key] = list;
        return list;
    }
}
