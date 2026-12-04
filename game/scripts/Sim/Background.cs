using System;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>
/// A campus that is not in view (multi-site phase M1). Power, cooling, customers, faults and money run as always in
/// <see cref="Advance"/>; what builders, fitters, engineers and trucks do on site is done here without people or vehicles:
/// the same crews work the same queue at an average pace, so a campus keeps growing while you look at another one.
/// </summary>
public partial class GameState
{
    /// <summary>Share of their time crews spend on the job itself (the rest is walking, carrying and waiting for trucks).</summary>
    public const double BackgroundPace = 0.5;
    /// <summary>Hours an equipment delivery takes from the order to the dock, and per item for fitters and engineers.</summary>
    public const double BackgroundDelivery = 2, BackgroundFit = 0.35, BackgroundConnect = 0.45;

    [JsonIgnore] double _bgFit, _bgConnect, _bgDeliver, _bgNoted;

    /// <summary>One slice of background work for <paramref name="hours"/> game hours.</summary>
    public void BackgroundTick(double hours)
    {
        if (hours <= 0 || Head.Bankrupt) return;
        if (Creative.InstantBuild) { FinishInBackground(); return; }
        var changed = BuildInBackground(hours);
        changed |= InstallInBackground(hours);
        if (changed) Touch();
    }

    bool HasYard()
    {
        for (var i = 0; i < Surfaces.Length; i++) if (Surfaces[i] == (byte)Surface.Yard) return true;
        return false;
    }

    bool HasDock() => Rooms.Any(r => r.Type == RoomType.LoadingDock && r.Stage == Stage.Done && r.Floor == 0 && BuildingOf(r)?.Stage == Stage.Done);

    /// <summary>Once a game day at most: a campus without a yard or a dock tells you why nothing happens there.</summary>
    void BackgroundSay(string key)
    {
        if (Hours - _bgNoted < 24) return;
        _bgNoted = Hours;
        Notes.Add((key, null));
    }

    /// <summary>Builders work through buildings, rooms and walls in order of priority, as on site.</summary>
    bool BuildInBackground(double hours)
    {
        var budget = Builders * hours * BackgroundPace * WorkSpeed;
        if (budget <= 0) return false;
        var sites = new System.Collections.Generic.List<Site>();
        foreach (var b in Buildings.Where(b => b.Stage != Stage.Done && !IsPlanned(b))) sites.Add(new Site { B = b });
        foreach (var r in Rooms.Where(r => r.Walled && r.Stage != Stage.Done && !IsPlanned(r)))
            if (BuildingOf(r)?.Stage == Stage.Done) sites.Add(new Site { R = r });
        foreach (var w in Walls.Where(w => w.Stage != Stage.Done && !IsPlanned(w.Id)))
            if (Buildings.FirstOrDefault(b => b.Id == w.BuildingId)?.Stage == Stage.Done) sites.Add(new Site { W = w });
        if (sites.Count == 0) return false;
        // building material comes by truck to the yard: no yard, no work
        if (!HasYard()) { BackgroundSay("msg_need_yard"); return false; }
        var changed = false;
        foreach (var s in sites.OrderByDescending(s => s.Priority).ThenBy(s => s.Id))
        {
            while (budget > 1e-9)
            {
                var need = s.WorkNeed - s.Work;
                var add = Math.Min(budget, Math.Max(0, need));
                budget -= add;
                s.Work += add;
                if (s.Work < s.WorkNeed - 1e-9) break;
                changed = true;
                if (!CompleteInBackground(s)) break;
            }
            if (budget <= 1e-9) break;
        }
        return changed;
    }

    /// <summary>Finish the current stage; true while the same site has another stage to work on.</summary>
    bool CompleteInBackground(Site s)
    {
        if (s.B != null)
        {
            var b = s.B;
            b.Material = 0; b.Work = 0; b.Stage++;
            if (b.Stage != Stage.Done) return true;
            Note("msg_building_done", Catalog.Buildings[b.Kind].NameKey, NotePlace.Of(b));
            return false;
        }
        if (s.W != null)
        {
            s.W.Material = 0; s.W.Work = 0; s.W.Stage = Stage.Done;
            return false;
        }
        var r = s.R;
        r.Material = 0; r.Work = 0; r.Stage = Stage.Done;
        RoomFinished(r);
        Note("msg_room_done", Catalog.Rooms[r.Type].NameKey, NotePlace.Of(r));
        return false;
    }

    bool HallReadyFor(PlacedObject o)
    {
        var r = RoomAt(o.X, o.Z, o.Floor);
        return r != null && r.Stage == Stage.Done && BuildingOf(r)?.Stage == Stage.Done;
    }

    /// <summary>Equipment comes by truck to a loading dock; fitters set it up and engineers connect power and fiber.</summary>
    bool InstallInBackground(double hours)
    {
        var changed = false;
        // deliveries: trucks bring up to a load per bay every couple of hours
        var waiting = Objects.Where(o => o.Status == ObjStatus.Ordered && !IsPlanned(o) && HallReadyFor(o) && !SupplyHeld(o)).OrderBy(o => o.Id).ToList();
        if (waiting.Count > 0)
        {
            if (!HasDock()) BackgroundSay("msg_need_dock");
            else
            {
                _bgDeliver += hours / BackgroundDelivery * Simulation.TruckItems;
                foreach (var o in waiting)
                {
                    if (_bgDeliver < 1) break;
                    _bgDeliver -= 1; o.Status = ObjStatus.Delivered; changed = true;
                }
            }
        }
        else _bgDeliver = 0;
        // fitters
        var delivered = Objects.Where(o => o.Status == ObjStatus.Delivered && HallReadyFor(o)).OrderBy(o => o.Id).ToList();
        if (delivered.Count > 0)
        {
            _bgFit += Fitters * hours * BackgroundPace * BuildSpeed / BackgroundFit;
            foreach (var o in delivered)
            {
                if (_bgFit < 1) break;
                _bgFit -= 1; o.Status = ObjStatus.Placed; changed = true;
            }
        }
        else _bgFit = 0;
        // engineers: power first, then fiber where the device needs it; cross-connects in the meet-me room
        var connect = Objects.Where(o => o.Status is ObjStatus.Placed or ObjStatus.Powered).OrderByDescending(o => o.Status).ThenBy(o => o.Id).ToList();
        if (connect.Count > 0 || XcPending > 0)
        {
            _bgConnect += Engineers * hours * BackgroundPace / BackgroundConnect;
            foreach (var o in connect)
            {
                if (_bgConnect < 1) break;
                _bgConnect -= 1;
                o.Status = o.Status == ObjStatus.Placed && o.Def.NeedsFiber ? ObjStatus.Powered : ObjStatus.Live;
                changed = true;
            }
            while (_bgConnect >= 1 && XcPending > 0 && FreeOdfPorts() > 0) { _bgConnect -= 1; CompleteCrossConnect(); changed = true; }
        }
        else _bgConnect = 0;
        return changed;
    }

    /// <summary>Creative instant build in the background: everything not planned is done at once.</summary>
    void FinishInBackground()
    {
        var changed = false;
        foreach (var b in Buildings.Where(b => b.Stage != Stage.Done && !IsPlanned(b))) { b.Stage = Stage.Done; b.Material = 0; b.Work = 0; changed = true; }
        foreach (var r in Rooms.Where(r => r.Walled && r.Stage != Stage.Done && !IsPlanned(r)).ToList()) { r.Stage = Stage.Done; r.Material = 0; r.Work = 0; changed = true; RoomFinished(r); }
        foreach (var w in Walls.Where(w => w.Stage != Stage.Done && !IsPlanned(w.Id))) { w.Stage = Stage.Done; w.Material = 0; w.Work = 0; changed = true; }
        foreach (var o in Objects.Where(o => o.Status != ObjStatus.Live && !IsPlanned(o))) { o.Status = ObjStatus.Live; changed = true; }
        if (changed) Touch();
    }
}
