using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>
/// Visitors and the lobby: a customer who comes to work on their rack first walks to the lobby and checks in, at the
/// counter (quick when a receptionist is on duty) or at the kiosk (slower), then walks on through the speed gates.
/// With the escort policy the guard joins them once they are checked in. Some customers carry their own badge and
/// walk straight through. Without a lobby they walk to the rack as before. Visitor phases: 4 = to the check-in spot,
/// 5 = checking in.
/// </summary>
public partial class Simulation
{
    /// <summary>Share of visitors with their own badge, who skip the check-in.</summary>
    public const double OwnBadgeShare = 0.2;
    /// <summary>Check-in time in game hours: at a staffed counter, and at the kiosk (or an unstaffed counter).</summary>
    public const double CheckInDesk = 0.12, CheckInKiosk = 0.25;

    /// <summary>Where visitors stand to check in: the cells on the entrance side of every counter and in front of each kiosk, with the way to face.</summary>
    public List<(int x, int z, int f, double heading, bool desk)> CheckInSpots(Room lobby)
    {
        var list = new List<(int, int, int, double, bool)>();
        foreach (var o in S.In(lobby, ObjKind.ReceptionDesk, ObjKind.CheckInKiosk).OrderBy(o => o.Id))
        {
            var (fx, fz) = GameState.FrontDir(o.Rot);
            var desk = o.Kind == ObjKind.ReceptionDesk;
            // the counter's front is the receptionist's side, so visitors stand behind it; the kiosk is used from its front
            int sx = desk ? -fx : fx, sz = desk ? -fz : fz;
            foreach (var (x, z) in GameState.Cells(o))
            {
                int cx = x + sx, cz = z + sz;
                if (!lobby.Contains(cx, cz) || !Nav.Walkable(cx, cz, o.Floor) || S.ObjectAt(cx, cz, o.Floor) != null) continue;
                list.Add((cx, cz, o.Floor, Math.Atan2(-sx, -sz), desk));
            }
        }
        return list;
    }

    /// <summary>The lobby a visitor to this rack checks in at: one in the rack's building first, else the oldest.</summary>
    Room LobbyFor(PlacedObject rack)
    {
        var b = S.BuildingAt(rack.X, rack.Z);
        var all = S.Lobbies.Where(l => S.BuildingOf(l)?.Stage == Stage.Done).ToList();
        return all.FirstOrDefault(l => b != null && l.BuildingId == b.Id) ?? all.FirstOrDefault();
    }

    /// <summary>Send a fresh visitor to check in at the lobby first. False when there is no lobby to check in at (or they have their own badge).</summary>
    bool SendToCheckIn(Agent a, PlacedObject rack)
    {
        var lobby = LobbyFor(rack);
        if (lobby == null || _rng.NextDouble() < OwnBadgeShare) return false;
        var taken = Agents.Where(o => o.Role == Role.Visitor && o.Phase is 4 or 5).Select(o => (o.Goal.x, o.Goal.z)).ToHashSet();
        var all = CheckInSpots(lobby);
        if (all.Count == 0) return false;
        // a busy moment: when every spot is taken they queue up at one anyway (the view keeps people apart)
        var spots = all.Where(s => !taken.Contains((s.x, s.z))).ToList();
        if (spots.Count == 0) spots = all;
        // prefer the counter while a receptionist is on duty, the kiosk otherwise
        var staffed = S.Working(StaffRole.Receptionist).Any();
        var pick = spots.Where(s => s.desk == staffed).DefaultIfEmpty(spots[0]).ElementAt(0);
        var pool = spots.Where(s => s.desk == pick.desk).ToList();
        pick = pool[_rng.Next(pool.Count)];
        if (!GoTo(a, pick.f, pick.x, pick.z, NavMode.Walk)) return false;
        a.Stay = pick.heading;
        a.Phase = 4;
        return true;
    }

    /// <summary>The check-in phases of a visitor (4 and 5).</summary>
    void CheckingIn(Agent a, double dt)
    {
        if (a.Phase == 4)
        {
            if (!Move(a, dt, WalkSpeed * 0.8 * (a.Floor == 0 ? S.TravelFactor : 1))) return;
            a.Phase = 5;
            a.Heading = a.Stay;
            var (x, z) = Cell(a);
            // the heading points at the counter or kiosk
            var atDesk = S.ObjectAt(x + (int)Math.Round(Math.Sin(a.Stay)), z + (int)Math.Round(Math.Cos(a.Stay)), a.Floor)?.Kind == ObjKind.ReceptionDesk;
            a.Timer = atDesk && S.Working(StaffRole.Receptionist).Any() ? CheckInDesk : CheckInKiosk;
            return;
        }
        a.Timer -= dt;
        if (a.Timer > 0) return;
        var rack = S.Objects.FirstOrDefault(o => o.Id == a.Target);
        if (rack == null || !Go(a, rack.Floor, (x, z) => Math.Abs(x - rack.X) + Math.Abs(z - rack.Z) == 1, NavMode.Walk)) { a.Phase = 0; return; }
        a.Phase = 1;
        if (S.PolicyEscort && S.Working(StaffRole.Guard).Any()) StartEscort(a, rack);
    }
}
