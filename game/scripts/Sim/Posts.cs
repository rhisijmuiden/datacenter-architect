using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>
/// Fixed posts (Reinder, 2026-12-01: "de bewaker zit nooit op zijn plek"): staff whose job is a workstation spend their
/// shift there. Guards sit at the desk or stand at the camera wall of the security room, or man a guard booth, and only
/// leave it for a patrol round now and then; the receptionist sits at the reception desk, NOC and SOC operators at their
/// consoles, researchers at a lab bench, each getting up only for a short stretch. One person per post, in employee
/// order; colleagues of the same role without a free post go about as before (extra guards patrol). Purely visual.
/// </summary>
public partial class Simulation
{
    readonly Dictionary<StaffRole, List<(int x, int z, int f, double heading)>> _posts = new();
    int _postRev = -1;

    /// <summary>The workstations of a role, best first: where to stand or sit and which way to face.</summary>
    public List<(int x, int z, int f, double heading)> Posts(StaffRole r)
    {
        if (_postRev != S.LayoutRevision) { _posts.Clear(); _postRev = S.LayoutRevision; }
        if (_posts.TryGetValue(r, out var list)) return list;
        list = new();
        var taken = new HashSet<(int, int, int)>();
        void Add(PlacedObject o, bool seat)
        {
            (int x, int z)? spot = seat ? DeskSpot(o) : Front(o);
            if (spot is not { } c || !taken.Add((c.x, c.z, o.Floor))) return;
            var (w, d) = GameState.Footprint(o);
            list.Add((c.x, c.z, o.Floor, Math.Atan2(o.X + w / 2.0 - (c.x + 0.5), o.Z + d / 2.0 - (c.z + 0.5))));
        }
        void AddAt(PlacedObject o, (int x, int z) c)
        {
            if (!Nav.Walkable(c.x, c.z, o.Floor) || !taken.Add((c.x, c.z, o.Floor))) return;
            var (w, d) = GameState.Footprint(o);
            list.Add((c.x, c.z, o.Floor, Math.Atan2(o.X + w / 2.0 - (c.x + 0.5), o.Z + d / 2.0 - (c.z + 0.5))));
        }
        IEnumerable<PlacedObject> In(RoomType t, params ObjKind[] kinds) =>
            S.Objects.Where(o => kinds.Contains(o.Kind) && o.Status == ObjStatus.Live && S.RoomAt(o.X, o.Z, o.Floor) is { } room && room.Type == t && RoomReady(room)).OrderBy(o => o.Id);
        switch (r)
        {
            case StaffRole.Guard:
                foreach (var o in In(RoomType.Security, ObjKind.Desk)) Add(o, true);
                foreach (var o in In(RoomType.Security, ObjKind.SecurityWall)) Add(o, false);
                // the podium by the speed gates in the lobby: the guard stands behind it, facing the gates
                foreach (var o in In(RoomType.Reception, ObjKind.GuardPodium)) AddAt(o, (o.X + GameState.FrontDir(o.Rot).dx, o.Z + GameState.FrontDir(o.Rot).dz));
                foreach (var o in S.Objects.Where(o => o.Kind == ObjKind.GuardBooth && o.Status == ObjStatus.Live).OrderBy(o => o.Id)) Add(o, false);
                break;
            case StaffRole.Receptionist: foreach (var o in In(RoomType.Reception, ObjKind.ReceptionDesk, ObjKind.Desk)) Add(o, true); break;
            case StaffRole.Noc: foreach (var o in In(RoomType.Noc, ObjKind.Desk)) Add(o, true); break;
            case StaffRole.SocAnalyst: foreach (var o in In(RoomType.Soc, ObjKind.SocDesk, ObjKind.Desk)) Add(o, true); break;
            case StaffRole.Researcher: foreach (var o in In(RoomType.Lab, ObjKind.LabBench)) Add(o, false); break;
            // hosting phase C: the hosting engineers answer tickets at the desks of the support floor
            case StaffRole.HostingEngineer: foreach (var o in In(RoomType.SupportFloor, ObjKind.Desk)) Add(o, true); break;
        }
        _posts[r] = list;
        return list;
    }

    /// <summary>A free walkable cell next to an object to stand at (in front of a wall screen, at a booth window).</summary>
    (int x, int z)? Front(PlacedObject o)
    {
        var cells = GameState.Cells(o).ToHashSet();
        foreach (var (x, z) in cells)
            foreach (var (dx, dz) in new[] { (0, 1), (0, -1), (1, 0), (-1, 0) })
            {
                var c = (x + dx, z + dz);
                if (!cells.Contains(c) && Nav.Walkable(c.Item1, c.Item2, o.Floor) && S.ObjectAt(c.Item1, c.Item2, o.Floor) is null or { Kind: ObjKind.Chair }) return c;
            }
        return null;
    }

    /// <summary>The post of this person: the n-th workstation of their role for the n-th colleague on site (null when there is none free).</summary>
    public (int x, int z, int f, double heading)? PostOf(Agent a)
    {
        if (a.Role != Role.Staff || a.Escort || a.Desk != 0 || a.EmpId <= 0) return null;
        var posts = Posts(a.Staff);
        if (posts.Count == 0) return null;
        var rank = Agents.Count(o => o.Role == Role.Staff && o.Staff == a.Staff && !o.Escort && o.Desk == 0 && o.EmpId > 0 && o.EmpId < a.EmpId && !Leaving(o));
        return rank < posts.Count ? posts[rank] : null;
    }

    /// <summary>Where someone with a post walks on a round or a stretch: places of their area within 12 m of the post.</summary>
    public List<(int x, int z, int f)> RoundArea(Agent a, (int x, int z, int f, double heading) post)
    {
        var near = Area(a.Staff).Where(c => c.f == post.f && Math.Abs(c.x - post.x) + Math.Abs(c.z - post.z) is > 3 and <= 12).ToList();
        return near.Count > 0 ? near : Area(a.Staff);
    }

    /// <summary>How long someone stays at the post before a round or a stretch (game hours).</summary>
    double PostHours(Agent a) => a.Staff == StaffRole.Guard ? 2.5 + _rng.NextDouble() * 1.5 : 1.8 + _rng.NextDouble() * 2.2;

    /// <summary>Leaving the post: a guard walks a short patrol of one or two points near the post (pausing briefly at each), the others a single short stretch.</summary>
    void LeavePost(Agent a)
    {
        a.AtPost = false;
        a.Rounds = a.Staff == StaffRole.Guard ? 1 + _rng.Next(2) : 1;
    }
}
