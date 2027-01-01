using System;
using System.Collections.Generic;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Natural movement of the people on site (view only, the simulation is untouched): corners of a walk are rounded,
/// people speed up and slow down, turn smoothly instead of snapping, step aside for each other (passing on the right),
/// face whoever they talk to, look around and at passers-by, sit on chairs, type at desks, sip coffee and badge in at
/// secure doors. Animation is levelled by distance and only done for figures the camera can see.
/// </summary>
public partial class WorldView
{
    /// <summary>The look of one walker between frames.</summary>
    sealed class Gait
    {
        public Vector3 Pos;
        public Vector2 Avoid;
        public float Yaw, Speed, HeadYaw, LookTimer, LookYaw, Badge, Pending, Hold;
        public PersonPose Pose;
        public bool Init;
        public int Floor;
    }

    readonly Dictionary<int, Gait> _gaits = new();
    /// <summary>Last frame's positions of people on the viewed floor, bucketed per metre cell, for avoidance and glances.</summary>
    readonly Dictionary<long, List<(int id, Vector3 pos, float yaw, bool moving)>> _crowd = new();
    readonly Dictionary<long, List<(int id, Vector3 pos, float yaw, bool moving)>> _crowdNext = new();

    static long CrowdKey(int x, int z, int f) => ((long)(x + 4096) << 32) | ((long)(z + 4096) << 8) | (long)(f & 0xff);

    /// <summary>Corner radius of a walk (metres): paths bend over this distance before and after a corner.</summary>
    const float CornerR = 0.45f;

    /// <summary>Speed (metres per second) of someone catching up with their place after lifting a load.</summary>
    const float CatchUp = 6.5f;

    /// <summary>How far a chair is pulled up to the desk it looks at (metres towards its front); 0 for any other chair.</summary>
    float ChairShift(PlacedObject chair)
    {
        var (dx, dz) = (chair.Rot & 3) switch { 0 => (0, 1), 1 => (-1, 0), 2 => (0, -1), _ => (1, 0) };
        return _state.ObjectAt(chair.X + dx, chair.Z + dz, chair.Floor)?.Kind == ObjKind.Desk ? 0.26f : 0;
    }

    /// <summary>
    /// Where a walker is shown on its way: on the simulation's line, but corners are rounded off with a curve that starts
    /// <see cref="CornerR"/> before the corner and ends as far after it (inside the two cells, so no wall is cut).
    /// </summary>
    static Vector2 Rounded(Agent a)
    {
        var p = new Vector2((float)a.X, (float)a.Z);
        if (!a.Moving || a.WayI >= a.Way.Count) return p;
        var w = a.Way;
        // coming up to the next corner
        var (nx, nz, nf) = w[a.WayI];
        if (nf == a.Floor && a.WayI + 1 < w.Count && w[a.WayI + 1].f == a.Floor)
        {
            var c = new Vector2((float)nx, (float)nz);
            var d = p.DistanceTo(c);
            var nxt = new Vector2((float)w[a.WayI + 1].x, (float)w[a.WayI + 1].z);
            var r = Mathf.Min(CornerR, c.DistanceTo(nxt) * 0.5f);
            if (d < r && r > 0.05f) return Bend(p, c, nxt, r, (r - d) / (2 * r));
        }
        // just round a corner
        if (a.WayI >= 1 && w[a.WayI - 1].f == a.Floor && nf == a.Floor)
        {
            var c = new Vector2((float)w[a.WayI - 1].x, (float)w[a.WayI - 1].z);
            var prev = a.WayI >= 2 && w[a.WayI - 2].f == a.Floor ? new Vector2((float)w[a.WayI - 2].x, (float)w[a.WayI - 2].z) : (Vector2?)null;
            if (prev is Vector2 pv)
            {
                var e = p.DistanceTo(c);
                var r = Mathf.Min(CornerR, Mathf.Min(pv.DistanceTo(c), c.DistanceTo(new Vector2((float)nx, (float)nz))) * 0.5f);
                if (e < r && r > 0.05f) return Bend(pv, c, new Vector2((float)nx, (float)nz), r, (r + e) / (2 * r));
            }
        }
        return p;
    }

    /// <summary>Point at <paramref name="t"/> (0..1) on the curve round corner <paramref name="c"/> from the side of <paramref name="from"/> towards <paramref name="to"/>.</summary>
    static Vector2 Bend(Vector2 from, Vector2 c, Vector2 to, float r, float t)
    {
        var din = (c - from).Normalized(); var dout = (to - c).Normalized();
        if (din.Dot(dout) > 0.995f) return c + (t < 0.5f ? -din * r * (1 - 2 * t) : dout * r * (2 * t - 1));
        var a = c - din * r; var b = c + dout * r;
        var u = 1 - t;
        return u * u * a + 2 * u * t * c + t * t * b;
    }

    /// <summary>Move, turn and animate one person; returns false when the figure is off screen and was not animated.</summary>
    void WalkPerson(Agent a, PersonFigure fig, float y, double delta, PersonPose pose, Camera3D cam)
    {
        var dt = (float)Math.Min(delta, 0.1);
        if (!_gaits.TryGetValue(a.Id, out var g)) _gaits[a.Id] = g = new Gait();
        var flat = Rounded(a);
        var target = new Vector3(flat.X, y, flat.Y);
        // lifting a crate takes a moment the simulation does not know: the figure stays, then hurries after its place
        var lifts = GameRate is > 0 and < 0.4 && fig.Visible && _camPos.DistanceSquaredTo(target) < 45 * 45;
        if (pose == PersonPose.Carry && g.Pose != PersonPose.Carry && g.Init && lifts) g.Hold = PersonFigure.LiftTime;
        g.Pose = pose;
        var late = g.Hold > 0 || g.Hold < 0;
        if (!g.Init || g.Pos.DistanceTo(target) > (late ? 9 : 3) || g.Floor != a.Floor)
        {
            g.Hold = 0; late = false;
            g.Pos = target; g.Yaw = (float)a.Heading; g.Avoid = Vector2.Zero; g.Speed = 0; g.Init = true;
        }
        g.Floor = a.Floor;
        var before = g.Pos;
        if (g.Hold > 0) { g.Hold -= dt; if (g.Hold <= 0) g.Hold = -1; }
        else if (late)
        {
            g.Pos = g.Pos.MoveToward(target, dt * CatchUp);
            if (g.Pos.DistanceSquaredTo(target) < 0.01f) g.Hold = 0;
        }
        else g.Pos = g.Pos.Lerp(target, Mathf.Min(1, dt * 14));
        var vel = dt > 0 ? (g.Pos - before) / dt : Vector3.Zero;
        vel.Y = 0;
        var sp = vel.Length();
        // speed eases in and out: people pick up speed and slow down over a step or two
        g.Speed = Mathf.Lerp(g.Speed, a.Moving || sp > 0.2f ? sp : 0, Mathf.Min(1, dt * (sp > g.Speed ? 5 : 7)));
        var seated = pose is PersonPose.Sit or PersonPose.Type;
        var moving = g.Speed > 0.25f;

        // who is around: the nearest person to talk to or glance at, and a push away from people too close
        var push = Vector2.Zero;
        Vector3? nearest = null; var nearD = 9f;
        int cx = Mathf.FloorToInt(g.Pos.X), cz = Mathf.FloorToInt(g.Pos.Z);
        for (var dz = -2; dz <= 2; dz++)
            for (var dx = -2; dx <= 2; dx++)
            {
                if (!_crowd.TryGetValue(CrowdKey(cx + dx, cz + dz, a.Floor), out var list)) continue;
                foreach (var o in list)
                {
                    if (o.id == a.Id) continue;
                    var off = new Vector2(g.Pos.X - o.pos.X, g.Pos.Z - o.pos.Z);
                    var d2 = off.LengthSquared();
                    if (d2 < nearD) { nearD = d2; nearest = o.pos; }
                    const float room = 0.62f;
                    if (seated || d2 > room * room) continue;
                    var d = Mathf.Sqrt(d2);
                    var away = d > 1e-3f ? off / d : new Vector2(Mathf.Sin(a.Id), Mathf.Cos(a.Id));
                    push += away * (room - d) / room;
                    // walking towards each other: both keep to the right
                    if (moving && o.moving && Mathf.Cos(o.yaw - g.Yaw) < -0.3f)
                        push += new Vector2(-Mathf.Cos(g.Yaw), Mathf.Sin(g.Yaw)) * 0.6f * (room - d) / room;
                }
            }
        var want = seated || pose == PersonPose.Ride ? Vector2.Zero : (push * 0.32f).LimitLength(0.3f);
        g.Avoid = g.Avoid.Lerp(want, Mathf.Min(1, dt * 4));
        var shown = g.Pos + new Vector3(g.Avoid.X, 0, g.Avoid.Y);
        // never step aside through a wall
        if (_sim != null && g.Avoid.LengthSquared() > 1e-4f)
        {
            int sx = Mathf.FloorToInt(shown.X), sz = Mathf.FloorToInt(shown.Z);
            if ((sx != cx || sz != cz) && !_sim.Nav.CanStep(cx, cz, sx, sz, a.Floor)) { g.Avoid = Vector2.Zero; shown = g.Pos; }
        }
        fig.Position = shown;

        // turning: towards where they walk, at a desk or seat the way the simulation faces them, in a chat towards the others
        var face = (float)a.Heading;
        if (moving && sp > 0.2f) face = Mathf.Atan2(vel.X, vel.Z);
        else if (pose is PersonPose.Talk or PersonPose.Sip or PersonPose.Idle && nearest is Vector3 np && nearD < 2.2f * 2.2f)
            face = Mathf.Atan2(np.X - g.Pos.X, np.Z - g.Pos.Z);
        var diff = Mathf.Wrap(face - g.Yaw, -Mathf.Pi, Mathf.Pi);
        var turn = Mathf.Clamp(diff * dt * 7, -dt * 6.5f, dt * 6.5f);
        g.Yaw = Mathf.Wrap(g.Yaw + turn, -Mathf.Pi, Mathf.Pi);
        fig.Rotation = new Vector3(0, g.Yaw, 0);

        // glances: at someone close by, otherwise now and then a look around while standing
        var look = 0f;
        if (nearest is Vector3 who && nearD < 3.5f * 3.5f && !seated)
            look = Mathf.Wrap(Mathf.Atan2(who.X - g.Pos.X, who.Z - g.Pos.Z) - g.Yaw, -Mathf.Pi, Mathf.Pi);
        else if (!moving && !seated)
        {
            g.LookTimer -= dt;
            if (g.LookTimer <= 0)
            {
                var h = (uint)(a.Id * 2654435761u + (uint)_animTick);
                g.LookYaw = (h % 3 == 0) ? 0 : ((h >> 4) % 100 / 100f - 0.5f) * 1.6f;
                g.LookTimer = 2.5f + (h >> 12) % 60 / 10f;
            }
            look = g.LookYaw;
        }
        if (Mathf.Abs(look) > 1.2f) look = 0;
        g.HeadYaw = Mathf.Lerp(g.HeadYaw, look, Mathf.Min(1, dt * 3));

        // a hand to the badge reader when walking up to a secure door that is still closed
        var badge = 0f;
        if (moving && fig.Visible && _camPos.DistanceSquaredTo(g.Pos) < 70 * 70)
            foreach (var dl in _doorLeaves)
            {
                if (!dl.Secure || dl.Floor != a.Floor) continue;
                var to = new Vector2(dl.At.X - g.Pos.X, dl.At.Z - g.Pos.Z);
                var d2 = to.LengthSquared();
                if (d2 > 1.6f * 1.6f || d2 < 0.3f * 0.3f) continue;
                if (to.Dot(new Vector2(vel.X, vel.Z)) <= 0) continue;
                if (dl.Open < 0.7f) { badge = 1; dl.Granted = Math.Max(dl.Granted, 0.8f); }
                break;
            }
        g.Badge = Mathf.MoveToward(g.Badge, badge, dt * 4);

        // remember for the others next frame
        if (fig.Visible)
        {
            var key = CrowdKey(Mathf.FloorToInt(shown.X), Mathf.FloorToInt(shown.Z), a.Floor);
            if (!_crowdNext.TryGetValue(key, out var bucket)) _crowdNext[key] = bucket = new();
            bucket.Add((a.Id, shown, g.Yaw, moving));
        }

        // animation level of detail: off screen nothing, far away every few frames, close by with head and hands
        g.Pending += dt;
        if (!fig.Visible) return;
        var onScreen = cam == null || cam.IsPositionInFrustum(shown + Vector3.Up) || cam.IsPositionInFrustum(shown);
        if (!onScreen) return;
        var dist2 = _camPos.DistanceSquaredTo(shown);
        var every = dist2 < 60 * 60 ? 1 : dist2 < 120 * 120 ? 2 : dist2 < 220 * 220 ? 4 : 8;
        if (pose == PersonPose.Idle && !moving && every < 3) every = Math.Max(every, dist2 < 25 * 25 ? 1 : 3);
        if ((_animTick + a.Id) % every != 0) return;
        var m = new Motion { Pose = pose, Speed = g.Speed, HeadYaw = g.HeadYaw, Badge = g.Badge, Detail = dist2 < 45 * 45, Lifts = lifts };
        if (pose == PersonPose.Type && _state.ObjectAt(cx, cz, a.Floor) is { Kind: ObjKind.Chair } seat) m.Scoot = ChairShift(seat);
        fig.Animate(Math.Min(g.Pending, 0.25f), m);
        g.Pending = 0;
    }

    /// <summary>Start of a frame of walkers: last frame's crowd becomes the one to look at.</summary>
    void CrowdFrame()
    {
        _crowd.Clear();
        foreach (var (k, v) in _crowdNext) _crowd[k] = v;
        _crowdNext.Clear();
    }

    /// <summary>The pose for what a person is doing at the spot they reached.</summary>
    PersonPose StillPose(Agent a, PersonPose pose)
    {
        if (_sim == null || pose is not (PersonPose.Idle or PersonPose.Work)) return pose;
        return _sim.ActivityOf(a) switch
        {
            Activity.Desk => PersonPose.Type,
            Activity.Seat => PersonPose.Sit,
            Activity.Coffee => PersonPose.Sip,
            Activity.Chat => PersonPose.Talk,
            _ => pose,
        };
    }
}
