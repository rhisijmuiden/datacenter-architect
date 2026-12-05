using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Overhead cabling in data halls and meet-me rooms, from the 1 m segment models of tools/models/blender/cabling.py:
/// fibre trays with fibre falling into every live rack, power cable ladders or busbar trunking with tap-off boxes,
/// trapeze hangers, and a yellow FiberRunner over the meet-me room frames. Segments are drawn as MultiMeshes per
/// 16 x 16 m chunk: close by the detailed models, further away plain boxes (visibility ranges, so the switch costs no
/// C# per frame). How far the detail reaches follows Options › Graphics › Detail (<see cref="CableNear"/>).
/// </summary>
public partial class WorldView
{
    /// <summary>Distance up to which the detailed cabling is drawn, per detail level (low, normal, ultra).</summary>
    static readonly float[] CableNear = { 22f, 36f, 64f };
    const int CableChunk = 16;
    readonly List<(MultiMeshInstance3D mi, bool near)> _cabling = new();

    float CableRange => CableNear[Math.Clamp(_detail, 0, 2)];

    sealed class CableRuns
    {
        // model file -> chunk -> transforms
        public readonly Dictionary<string, Dictionary<(int, int), List<Transform3D>>> Near = new(), Far = new();

        public void Add(bool near, string model, int x, int z, Transform3D xf)
        {
            var map = near ? Near : Far;
            if (!map.TryGetValue(model, out var chunks)) map[model] = chunks = new();
            var key = (x >> 4, z >> 4);
            if (!chunks.TryGetValue(key, out var list)) chunks[key] = list = new();
            list.Add(xf);
        }
    }

    /// <summary>Turns a cabling segment the way the cabinet under it faces (the models face +Z, rack rot 0).</summary>
    static Basis CableBasis(int rot) => Basis.Identity.Rotated(Vector3.Up, -(rot % 4) * Mathf.Pi / 2);

    /// <summary>Collects the cabling over the racks of one data hall.</summary>
    static void HallCabling(CableRuns runs, Room hall, IEnumerable<PlacedObject> racks, List<RackRun> rows, float y, ISet<(int, int, RouteKind)> routed)
    {
        foreach (var o in racks)
        {
            var xf = new Transform3D(CableBasis(o.Rot), new Vector3(o.X + 0.5f, y, o.Z + 0.5f));
            var live = o.Status == ObjStatus.Live;
            var hang = (o.X + o.Z) % 2 == 0;
            runs.Add(true, "cable_tray_fiber", o.X, o.Z, xf);
            runs.Add(false, "cable_tray_fiber_far", o.X, o.Z, xf);
            if (live) runs.Add(true, "cable_tray_fiber_drop", o.X, o.Z, xf);
            if (hang) runs.Add(true, "cable_hanger_fiber", o.X, o.Z, xf);
            if (hall.Busbar)
            {
                runs.Add(true, "busbar_a", o.X, o.Z, xf);
                runs.Add(true, "busbar_b", o.X, o.Z, xf);
                runs.Add(true, "busbar_tap", o.X, o.Z, xf);
                runs.Add(false, "busbar_far", o.X, o.Z, xf);
            }
            else
            {
                runs.Add(true, "cable_ladder", o.X, o.Z, xf);
                runs.Add(false, "cable_ladder_far", o.X, o.Z, xf);
                if (live) runs.Add(true, "cable_ladder_drop", o.X, o.Z, xf);
                if (hang) runs.Add(true, "cable_hanger_ladder", o.X, o.Z, xf);
            }
        }
        // short gaps in a row: the runs carry on over them, without drops
        foreach (var run in rows)
            foreach (var a in run.Gaps)
            {
                var (x, z) = run.Cell(a);
                var xf = new Transform3D(CableBasis(run.Rot), new Vector3(x + 0.5f, y, z + 0.5f));
                var hang = (x + z) % 2 == 0;
                runs.Add(true, "cable_tray_fiber", x, z, xf);
                runs.Add(false, "cable_tray_fiber_far", x, z, xf);
                if (hang) runs.Add(true, "cable_hanger_fiber", x, z, xf);
                if (hall.Busbar)
                {
                    runs.Add(true, "busbar_a", x, z, xf);
                    runs.Add(true, "busbar_b", x, z, xf);
                    runs.Add(false, "busbar_far", x, z, xf);
                }
                else
                {
                    runs.Add(true, "cable_ladder", x, z, xf);
                    runs.Add(false, "cable_ladder_far", x, z, xf);
                    if (hang) runs.Add(true, "cable_hanger_ladder", x, z, xf);
                }
            }
        RowEndCaps(runs, hall, rows, y, routed);
    }

    /// <summary>
    /// End caps where a row run stops and no route carries on from that end (playtest 2026-12-05: open ends looked
    /// like cut-off cables): a moulded cap on the fibre tray, an end closure on each busbar, a closed ladder end.
    /// <paramref name="routed"/> holds the cells past a row end where a route leaves (<see cref="RouteMap.Ends"/>).
    /// </summary>
    static void RowEndCaps(CableRuns runs, Room hall, List<RackRun> rows, float y, ISet<(int, int, RouteKind)> routed)
    {
        foreach (var run in rows)
            foreach (var up in new[] { true, false })
            {
                var (x, z) = run.Cell(up ? run.To : run.From);
                var past = run.Cell(up ? run.To + 1 : run.From - 1);
                // the model's +X end points up the run for rot 0/1 and down it for rot 2/3
                var tag = up == (run.Rot % 4 < 2) ? "_end" : "_start";
                var xf = new Transform3D(CableBasis(run.Rot), new Vector3(x + 0.5f, y, z + 0.5f));
                if (!routed.Contains((past.x, past.z, RouteKind.Fiber))) runs.Add(true, "cable_tray_fiber" + tag, x, z, xf);
                if (routed.Contains((past.x, past.z, RouteKind.Power))) continue;
                runs.Add(true, (hall.Busbar ? "busbar" : "cable_ladder") + tag, x, z, xf);
            }
    }

    /// <summary>The yellow FiberRunner over the frames of a meet-me room, with a drop into each frame.</summary>
    static void MmrCabling(CableRuns runs, IEnumerable<PlacedObject> frames, float y)
    {
        var list = frames.ToList();
        var at = list.Select(o => (o.X, o.Z, o.Rot % 4)).ToHashSet();
        foreach (var o in list)
        {
            var xf = new Transform3D(CableBasis(o.Rot), new Vector3(o.X + 0.5f, y, o.Z + 0.5f));
            runs.Add(true, "cable_tray_mmr", o.X, o.Z, xf);
            runs.Add(false, "cable_tray_mmr_far", o.X, o.Z, xf);
            runs.Add(true, "cable_tray_mmr_drop", o.X, o.Z, xf);
            runs.Add(true, "cable_hanger_mmr", o.X, o.Z, xf);
            // an end cap where the row of frames stops
            var (dx, dz) = o.Rot % 2 == 0 ? (1, 0) : (0, 1);
            foreach (var up in new[] { true, false })
            {
                var s = up ? 1 : -1;
                if (at.Contains((o.X + s * dx, o.Z + s * dz, o.Rot % 4))) continue;
                runs.Add(true, "cable_tray_mmr" + (up == (o.Rot % 4 < 2) ? "_end" : "_start"), o.X, o.Z, xf);
            }
        }
    }

    /// <summary>
    /// Cabling chunks that are already in the world, by model, near/far and 16 m chunk, with a hash of their segments.
    /// They live under their own node so a rebuild of the objects (placing one rack) only replaces the chunks whose
    /// segments changed instead of recreating every tray in every hall.
    /// </summary>
    readonly Dictionary<(string model, bool near, (int, int) chunk), (MultiMeshInstance3D mi, int hash)> _cableChunks = new();
    Node3D _cablingRoot;

    void DrawCabling(CableRuns runs)
    {
        if (_cablingRoot == null || !IsInstanceValid(_cablingRoot)) { _cablingRoot = new Node3D { Name = "Cabling" }; AddChild(_cablingRoot); _cableChunks.Clear(); }
        var keep = new HashSet<(string, bool, (int, int))>();
        foreach (var (near, map) in new[] { (true, runs.Near), (false, runs.Far) })
            foreach (var (model, chunks) in map)
            {
                Mesh mesh = null;
                // drops, taps and hangers are thin: no shadows. Trays, ladders and busbars cast them close by.
                var shadow = near && !model.EndsWith("_drop") && !model.Contains("hanger") && model != "busbar_tap" && !model.Contains("sleeve") && !model.Contains("feed");
                foreach (var (chunk, xf) in chunks)
                {
                    var key = (model, near, chunk);
                    var h = new HashCode();
                    h.Add(xf.Count);
                    foreach (var t in xf) h.Add(t);
                    var hash = h.ToHashCode();
                    if (_cableChunks.TryGetValue(key, out var old) && old.hash == hash && IsInstanceValid(old.mi)) { keep.Add(key); continue; }
                    if (old.mi != null && IsInstanceValid(old.mi)) old.mi.QueueFree();
                    _cableChunks.Remove(key);
                    mesh ??= Assets.Mesh("made/" + model + ".glb", Models.MadeMat);
                    if (mesh == null) break;
                    var mi = Assets.Many(_cablingRoot, mesh, xf, null, shadow);
                    if (mi == null) continue;
                    CableLod(mi, near);
                    _cableChunks[key] = (mi, hash);
                    keep.Add(key);
                }
            }
        foreach (var key in _cableChunks.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            if (IsInstanceValid(_cableChunks[key].mi)) _cableChunks[key].mi.QueueFree();
            _cableChunks.Remove(key);
        }
        _cabling.Clear();
        foreach (var (key, c) in _cableChunks) _cabling.Add((c.mi, key.near));
    }

    void CableLod(MultiMeshInstance3D mi, bool near)
    {
        var r = CableRange;
        mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled;
        if (near) { mi.VisibilityRangeBegin = 0; mi.VisibilityRangeEnd = r; }
        else { mi.VisibilityRangeBegin = r; mi.VisibilityRangeEnd = 0; }
    }

    /// <summary>Applies a new detail level to the cabling that is already in the world.</summary>
    void CablingQuality()
    {
        _cabling.RemoveAll(c => !IsInstanceValid(c.mi));
        foreach (var (mi, near) in _cabling) CableLod(mi, near);
    }
}
