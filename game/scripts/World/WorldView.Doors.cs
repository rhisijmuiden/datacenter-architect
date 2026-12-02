using System;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>Doors that open for people passing, and badge readers the first-person walker can use: secure doors (badge
/// reader, mantrap) stay shut until the walker holds their pass to the reader (E), which always lets them through.</summary>
public partial class WorldView
{
    /// <summary>The first-person walker while walking, so doors open for them too.</summary>
    public FirstPerson Walker;
    const float BadgeReach = 1.9f;

    void AnimateDoors(double delta)
    {
        if (_doorLeaves.Count == 0 || _sim == null) return;
        var dt = (float)Math.Min(delta, 0.1);
        var step = dt * 3.5f;
        var me = Walker != null && Walker.Camera.Current ? Walker.Feet : (Vector3?)null;
        foreach (var dl in _doorLeaves)
        {
            var near = false;
            var reach = dl.Roll ? 4.5f : 1.7f;
            foreach (var a in _sim.Agents)
            {
                if (a.Floor != dl.Floor) continue;
                float dx = (float)a.X - dl.At.X, dz = (float)a.Z - dl.At.Z;
                if (dx * dx + dz * dz < reach * reach) { near = true; break; }
            }
            if (me is { } p && Walker.Floor == dl.Floor)
            {
                float dx = p.X - dl.At.X, dz = p.Z - dl.At.Z;
                var close = dx * dx + dz * dz < reach * reach;
                // a secure door only opens for the walker after a badge; while they stay close it stays open
                // standing in the doorway (or inside a mantrap booth): the door never closes on the walker
                float perp = dl.Dir == 0 ? Math.Abs(dx) : Math.Abs(dz), along = dl.Dir == 0 ? Math.Abs(dz) : Math.Abs(dx);
                if (dl.Door != null && perp < FirstPerson.Radius * 0.9f && along < Catalog.Doors[dl.Door.Type].Width / 2f + FirstPerson.Radius)
                    dl.Granted = Math.Max(dl.Granted, 1.5f);
                if (close && dl.Secure && dl.Granted > 0) dl.Granted = Math.Max(dl.Granted, 1.5f);
                if (close && (!dl.Secure || dl.Granted > 0)) near = true;
            }
            if (dl.Granted > 0) dl.Granted = Math.Max(0, dl.Granted - dt);
            // the reader shows green while the door is open (staff badge in too)
            var ok = dl.Granted > 0 || dl.Open > 0.05f;
            if (ok != dl.LedOk && dl.Leds.Count > 0)
            {
                dl.LedOk = ok;
                foreach (var led in dl.Leds) if (IsInstanceValid(led)) led.MaterialOverride = ok ? ReaderOk : ReaderIdle;
            }
            var target = near ? 1f : 0f;
            if (Mathf.IsEqualApprox(dl.Open, target)) continue;
            dl.Open = Mathf.MoveToward(dl.Open, target, step * (dl.Roll ? 0.5f : 1f));
            var e = dl.Open * dl.Open * (3 - 2 * dl.Open);
            foreach (var (hinge, sign) in dl.Hinges) hinge.RotationDegrees = new Vector3(0, sign * 88 * e, 0);
            if (dl.Curtain != null)
            {
                var hh = Mathf.Max(0.15f, dl.Height * (1 - 0.92f * e));
                dl.Curtain.Scale = new Vector3(1, hh, 1);
                dl.Curtain.Position = new Vector3(0, dl.Height - hh / 2, 0);
            }
        }
    }

    /// <summary>The closest secure door the walker can badge at, or null.</summary>
    DoorLeaf ReaderNear(Vector3 p, int floor) => _doorLeaves
        .Where(dl => dl.Secure && dl.Floor == floor && (p - dl.At).With(y: 0).Length() < BadgeReach)
        .OrderBy(dl => (p - dl.At).With(y: 0).LengthSquared()).FirstOrDefault();

    /// <summary>Walker stands at a closed secure door: show the "E: badge in" hint.</summary>
    public bool CanBadge(Vector3 p, int floor) => ReaderNear(p, floor) is { } dl && dl.Granted <= 0 && dl.Open < 0.5f;

    /// <summary>Hold the pass to the nearest reader: it beeps, turns green and the door opens. Always accepted.</summary>
    public bool Badge(Vector3 p, int floor)
    {
        if (ReaderNear(p, floor) is not { } dl) return false;
        dl.Granted = 4f;
        UiSounds.Instance?.Beep();
        return true;
    }

    /// <summary>A door between two cells that is still (mostly) closed: the walker cannot pass through its leaves.</summary>
    public bool DoorShut(int cx, int cz, int tx, int tz, int floor)
    {
        if (_doorLeaves.Count == 0) return false;
        foreach (var dl in _doorLeaves)
        {
            if (dl.Floor != floor || dl.Door == null || dl.Open > 0.7f || Catalog.Doors[dl.Door.Type].Width == 0) continue;
            foreach (var (ex, ez, dir) in dl.Door.Edges())
            {
                if (dir == 0 && tx != cx && Math.Max(cx, tx) == ex && (cz == ez || tz == ez)) return true;
                if (dir == 1 && tz != cz && Math.Max(cz, tz) == ez && (cx == ex || tx == ex)) return true;
            }
        }
        return false;
    }
}

static class VecExt
{
    public static Vector3 With(this Vector3 v, float y) => new(v.X, y, v.Z);
}
