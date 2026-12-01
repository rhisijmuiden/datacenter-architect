using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>
/// The lobby at the main entrance (Reinder, 2026-12-01: "a reception is not an office, usually a counter at the main
/// entrance"). The reception room type is now the lobby: you paint or drag it at an outer door, in the office or in the
/// datacenter building, and the interior designer furnishes it by itself: a two-tier counter facing the entrance with a
/// chair per receptionist behind it, the company logo wall behind the counter, speed gates in front of the doors that
/// lead further into the building with a guard podium next to them, a check-in kiosk near the entrance, a waiting
/// corner with sofas and a coffee machine, plants. Every piece is checked so the doors and the counter stay reachable.
/// Visitors check in here before they walk on to their rack (<see cref="Simulation"/>), the receptionists and a guard
/// have their fixed posts here, and the lobby adds to the support review and to access security.
/// </summary>
public partial class GameState
{
    public static readonly ObjKind[] LobbyKinds = { ObjKind.ReceptionDesk, ObjKind.LogoWall, ObjKind.SpeedGate, ObjKind.CheckInKiosk, ObjKind.GuardPodium };

    /// <summary>Finished lobbies (reception rooms), oldest first.</summary>
    public IEnumerable<Room> Lobbies => Rooms.Where(r => r.Type == RoomType.Reception && r.Stage == Stage.Done && !IsPlanned(r)).OrderBy(r => r.Id);

    /// <summary>Objects of a kind inside a room.</summary>
    public IEnumerable<PlacedObject> In(Room r, params ObjKind[] kinds) =>
        Objects.Where(o => o.Floor == r.Floor && kinds.Contains(o.Kind) && r.Contains(o.X, o.Z) && !IsPlanned(o));

    /// <summary>Whether a door edge is a way in from outside (not a roll-up loading door).</summary>
    public bool IsEntrance(Door d) => d.Floor == 0 && d.Type != DoorType.RollUp && d.Edges().Any(IsOuterEdge);

    /// <summary>For each door of the room: the door, the cell just inside the room and the direction into the room.</summary>
    public List<(Door door, (int x, int z) cell, (int dx, int dz) dir)> DoorCells(Room r)
    {
        var list = new List<(Door, (int, int), (int, int))>();
        foreach (var d in DoorsOf(r))
            foreach (var e in d.Edges())
            {
                (int x, int z) a = e.dir == 0 ? (e.x - 1, e.z) : (e.x, e.z - 1), b = (e.x, e.z);
                if (r.Contains(b.x, b.z) && !r.Contains(a.x, a.z)) { list.Add((d, b, (b.x - a.x, b.z - a.z))); break; }
                if (r.Contains(a.x, a.z) && !r.Contains(b.x, b.z)) { list.Add((d, a, (a.x - b.x, a.z - b.z))); break; }
            }
        return list;
    }

    /// <summary>Points for the support review: a lobby with a receptionist, the logo wall, a check-in kiosk and a waiting corner (max 8).</summary>
    public int LobbyPoints()
    {
        var lobbies = Lobbies.ToList();
        var pts = HasStaff(StaffRole.Receptionist) ? 4 : 0;
        if (lobbies.Count == 0) return pts;
        if (lobbies.Any(l => In(l, ObjKind.LogoWall).Any())) pts += 2;
        if (lobbies.Any(l => In(l, ObjKind.CheckInKiosk).Any())) pts += 1;
        if (lobbies.Any(l => In(l, ObjKind.Sofa).Any())) pts += 1;
        return pts;
    }

    /// <summary>Whether people pass speed gates on the way in (access security).</summary>
    public bool HasSpeedGates => Lobbies.Any(l => In(l, ObjKind.SpeedGate).Any());

    /// <summary>
    /// Furnish a lobby. The entrance is the first outer door (else any door); the counter stands a few metres in,
    /// facing it, with the logo wall behind; gates go in front of every other door. Returns the pieces placed.
    /// </summary>
    int FurnishLobby(Room r, HashSet<(int, int)> keep)
    {
        var cells = r.CellList().ToHashSet();
        if (cells.Count < 6) return 0;
        var doors = DoorCells(r);
        var entry = doors.FirstOrDefault(d => IsEntrance(d.door));
        if (entry.door == null) entry = doors.FirstOrDefault();
        (int x, int z) e; (int dx, int dz) inward;
        if (entry.door != null) { e = entry.cell; inward = entry.dir; }
        else
        {
            // no door yet: pretend the entrance is in the middle of the +z side
            var maxZ = cells.Max(c => c.z);
            var row = cells.Where(c => c.z == maxZ).OrderBy(c => c.x).ToList();
            e = row[row.Count / 2]; inward = (0, -1);
        }
        var side = (dx: -inward.dz, dz: inward.dx); // lateral direction
        var placed = 0;
        var mine = new List<PlacedObject>();
        // cells that must stay reachable: every door's inside cell
        var reach = doors.Select(d => d.cell).Append(e).Distinct().ToList();
        // the walking lanes from the entrance to each other door, straight through its speed gates: to a door in the far
        // wall step sideways just inside the entrance and then walk straight in; to a door in a side wall walk in to its
        // row and then sideways. Nothing that blocks may stand on them, so people walk straight through the lobby.
        var lane = new HashSet<(int x, int z)>();
        foreach (var d in doors.Where(d => d.door != entry.door))
        {
            var along = (d.cell.x - e.x) * inward.dx + (d.cell.z - e.z) * inward.dz;
            var across = (d.cell.x - e.x) * side.dx + (d.cell.z - e.z) * side.dz;
            var far = d.dir == (-inward.dx, -inward.dz);
            var turn = far ? Math.Min(1, along) : along;
            for (var i = 0; i <= turn; i++) lane.Add(At(i, 0));
            for (var j = 0; j <= Math.Abs(across); j++) lane.Add(At(turn, j * Math.Sign(across)));
            for (var i = turn; i <= along; i++) lane.Add(At(i, across));
        }
        bool Free((int x, int z) c) => cells.Contains(c) && ObjectAt(c.x, c.z, r.Floor) == null;
        bool Put(ObjKind k, int x, int z, int rot, params (int x, int z)[] alsoReach)
        {
            var o = new PlacedObject { Kind = k, X = x, Z = z, Rot = rot, Floor = r.Floor };
            if (Cells(o).Any(c => keep.Contains(c) || !cells.Contains(c) || (o.Def.Blocks && lane.Contains(c)))) return false;
            var added = AddObject(k, x, z, rot, r.Floor);
            if (added == null) return false;
            if (!Reachable(r, cells, reach.Concat(alsoReach)))
            {
                Objects.Remove(added); Refund(added.Def.Cost); Touch();
                return false;
            }
            mine.Add(added);
            placed++;
            return true;
        }
        int RotFacing((int dx, int dz) f) { for (var i = 0; i < 4; i++) if (FrontDir(i) == f) return i; return 0; }
        // the corner (X, Z) of a 3-wide object centred on c with rotation rot
        (int x, int z) Origin3((int x, int z) c, int rot) => rot % 2 == 0 ? (c.x - 1, c.z) : (c.x, c.z - 1);
        (int x, int z) At(int along, int across) => (e.x + inward.dx * along + side.dx * across, e.z + inward.dz * along + side.dz * across);

        // 1. the counter: the receptionist (the counter's front) faces into the room, visitors stand on the entrance side
        var deskRot = RotFacing(inward);
        var depth = 0;
        while (cells.Contains(At(depth + 1, 0))) depth++;
        var width = cells.Count(c => (c.x - e.x) * inward.dx + (c.z - e.z) * inward.dz == Math.Min(3, depth));
        var counters = width >= 11 ? 2 : 1;
        var target = Math.Clamp((int)Math.Round(depth * 0.5), 2, 5);
        var deskCentres = new List<(int x, int z)>();
        // keep the way from the entrance to the doors further in clear: the counter goes beside that line, not on it
        var lanes = doors.Where(d => d.door != entry.door).Select(d => (d.cell.x - e.x) * side.dx + (d.cell.z - e.z) * side.dz).Append(0).ToList();
        var tries = new List<(int along, int across, double score)>();
        for (var along = 2; along < depth; along++)
            for (var across = -5; across <= 5; across++)
            {
                var span = counters == 2 ? 4 : 1;
                // the counter itself must stay off the lanes; right next to one is a little less nice than further away
                var nearLane = lanes.Any(l => l >= across - span - 1 && l <= across + span + 1);
                tries.Add((along, across, Math.Abs(along - target) + (nearLane ? 1.5 : 0) + Math.Abs(across) * 0.4));
            }
        bool PutCounter((int x, int z) c) =>
            Free((c.x + inward.dx, c.z + inward.dz)) && Free((c.x - inward.dx, c.z - inward.dz)) && !keep.Contains((c.x + inward.dx, c.z + inward.dz))
            && Put(ObjKind.ReceptionDesk, Origin3(c, deskRot).x, Origin3(c, deskRot).z, deskRot, (c.x - inward.dx, c.z - inward.dz), (c.x + inward.dx, c.z + inward.dz));
        // two counters go side by side (6 m), so try the pair first; one counter is the fallback
        for (var want = counters; want >= 1 && deskCentres.Count == 0; want--)
            foreach (var t in tries.OrderBy(t => t.score).ThenBy(t => t.across))
            {
                var c = At(t.along, t.across);
                if (!PutCounter(c)) continue;
                deskCentres.Add(c);
                if (want == 1) break;
                // the second one on the side away from the lanes through the lobby
                foreach (var sd in new[] { 3, -3 }.OrderByDescending(sd => lanes.Min(l => Math.Abs(t.across + sd - l))))
                {
                    var c2 = (x: c.x + side.dx * sd, z: c.z + side.dz * sd);
                    if (PutCounter(c2)) { deskCentres.Add(c2); break; }
                }
                if (deskCentres.Count == 2) break;
                // no room for the pair here: take the first counter back and look further
                var first = mine[^1];
                Objects.Remove(first); Refund(first.Def.Cost); Touch(); mine.Remove(first); placed--;
                deskCentres.Clear();
            }
        // a chair behind every counter (the receptionist's post)
        foreach (var c in deskCentres) Put(ObjKind.Chair, c.x + inward.dx, c.z + inward.dz, (deskRot + 2) % 4);
        // 2. the logo wall: against the wall behind the counter, facing the entrance
        if (deskCentres.Count > 0)
        {
            var mid = deskCentres.Count == 2 ? (x: (deskCentres[0].x + deskCentres[1].x) / 2, z: (deskCentres[0].z + deskCentres[1].z) / 2) : deskCentres[0];
            var k = 3;
            while (cells.Contains((mid.x + inward.dx * k, mid.z + inward.dz * k))) k++;
            k--;
            if (k >= 3)
            {
                var w = (x: mid.x + inward.dx * k, z: mid.z + inward.dz * k);
                var rot = RotFacing((-inward.dx, -inward.dz));
                foreach (var s in new[] { 0, 1, -1 })
                {
                    var c = (w.x + side.dx * s, w.z + side.dz * s);
                    var o = Origin3(c, rot);
                    if (Put(ObjKind.LogoWall, o.x, o.z, rot)) break;
                }
            }
        }
        // 3. speed gates two metres in front of every other door, a guard podium beside the first row
        var podium = false;
        // (not in front of a door to a customer lounge or meeting room: those are part of the public side)
        foreach (var d in doors.Where(d => d.door != entry.door && !IsEntrance(d.door)
                                           && RoomAt(d.cell.x - d.dir.dx, d.cell.z - d.dir.dz, r.Floor)?.Type is not (RoomType.Lounge or RoomType.Meeting)))
        {
            var dir = d.dir;
            var across = (dx: -dir.dz, dz: dir.dx);
            var row = (x: d.cell.x + dir.dx * 2, z: d.cell.z + dir.dz * 2);
            var gateRot = RotFacing(dir);
            var gates = 0;
            foreach (var s in new[] { 0, 1, -1 })
            {
                var c = (row.x + across.dx * s, row.z + across.dz * s);
                if (!cells.Contains(c) || ObjectAt(c.Item1, c.Item2, r.Floor) != null) continue;
                // gates do not block, but keep them off the doorway cells themselves
                if (AddObject(ObjKind.SpeedGate, c.Item1, c.Item2, gateRot, r.Floor) is { } g) { mine.Add(g); placed++; gates++; }
            }
            if (gates == 0 || podium) continue;
            foreach (var s in new[] { 2, -2, 3, -3 })
            {
                var c = (x: row.x + across.dx * s, z: row.z + across.dz * s);
                var stand = (c.x - dir.dx, c.z - dir.dz);
                if (!Free(stand)) continue;
                if (Put(ObjKind.GuardPodium, c.x, c.z, RotFacing((-dir.dx, -dir.dz)), stand)) { podium = true; break; }
            }
        }
        // 4. a check-in kiosk near the entrance, off the straight line to the counter
        foreach (var (along, across) in new[] { (2, 2), (2, -2), (1, 2), (1, -2), (3, 2), (3, -2), (2, 3), (2, -3) })
        {
            var c = At(along, across);
            var stand = (c.x - side.dx * Math.Sign(across), c.z - side.dz * Math.Sign(across));
            if (Free(c) && Free(stand) && Put(ObjKind.CheckInKiosk, c.x, c.z, RotFacing((-side.dx * Math.Sign(across), -side.dz * Math.Sign(across))), stand)) break;
        }
        // 5. the waiting corner: sofas against a side wall, facing into the room, and a coffee machine
        var sofas = cells.Count >= 100 ? 3 : cells.Count >= 36 ? 2 : 1;
        var spots = new List<(int x, int z, int rot)>();
        foreach (var c in cells)
            foreach (var f in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                // the sofa's back against the wall: the cell behind it is outside the room
                if (cells.Contains((c.x - f.Item1, c.z - f.Item2))) continue;
                var rot = RotFacing(f);
                spots.Add((c.x, c.z, rot));
            }
        foreach (var s in spots.OrderBy(s => -Dist((s.x, s.z), deskCentres.Count > 0 ? deskCentres[0] : e) * 0.5 + Dist((s.x, s.z), e) * 0.3).ThenBy(s => s.x).ThenBy(s => s.z))
        {
            if (sofas == 0) break;
            // a sofa is 2 x 1; at rotation 1 or 3 it runs along z
            if (Put(ObjKind.Sofa, s.x, s.z, s.rot)) sofas--;
        }
        var sofa = mine.FirstOrDefault(o => o.Kind == ObjKind.Sofa);
        if (sofa != null)
            foreach (var c in Cells(sofa).SelectMany(c => new[] { (c.Item1 + 1, c.Item2), (c.Item1 - 1, c.Item2), (c.Item1, c.Item2 + 1), (c.Item1, c.Item2 - 1) }))
                if (Free(c) && WallCell(cells, c) && Put(ObjKind.Coffee, c.Item1, c.Item2, sofa.Rot)) break;
        // 6. plants in the corners
        foreach (var c in cells.Where(c => cells.Count(n => Math.Abs(n.x - c.x) + Math.Abs(n.z - c.z) == 1) == 2).OrderBy(c => c.x).ThenBy(c => c.z))
            if (Free(c)) Put(ObjKind.Plant, c.x, c.z, 0);
        return placed;
    }

    static double Dist((int x, int z) a, (int x, int z) b) => Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));

    static bool WallCell(HashSet<(int x, int z)> cells, (int x, int z) c) =>
        !cells.Contains((c.x + 1, c.z)) || !cells.Contains((c.x - 1, c.z)) || !cells.Contains((c.x, c.z + 1)) || !cells.Contains((c.x, c.z - 1));

    /// <summary>Whether all the given cells of the room can still be reached from the first, around blocking objects.</summary>
    bool Reachable(Room r, HashSet<(int x, int z)> cells, IEnumerable<(int x, int z)> must)
    {
        var goals = must.Where(cells.Contains).Distinct().ToList();
        if (goals.Count < 2) return true;
        bool Open((int x, int z) c) => cells.Contains(c) && ObjectAt(c.x, c.z, r.Floor) is not { Def.Blocks: true };
        if (goals.Any(g => !Open(g))) return false;
        var seen = new HashSet<(int, int)> { goals[0] };
        var q = new Queue<(int x, int z)>();
        q.Enqueue(goals[0]);
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            foreach (var n in new[] { (c.x + 1, c.z), (c.x - 1, c.z), (c.x, c.z + 1), (c.x, c.z - 1) })
                if (Open(n) && seen.Add(n)) q.Enqueue(n);
        }
        return goals.All(g => seen.Contains(g));
    }
}
