using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect;

/// <summary>
/// Performance benchmark: godot --path game -- --bench 5000 [--bench-seconds 10] [--bench-out file.json].
/// Builds one very large data hall full of live racks, runs the game at normal speed with the roof off
/// and reports frames per second and how long the simulation and the 3D world take per frame.
/// </summary>
public static class Bench
{
    /// <summary>Visible meshes under the world grouped by their named parents (or by mesh name): [nodes, surfaces] (a rough draw call count).</summary>
    public static string Census(Godot.Node world, bool shadows = false, bool byMesh = false)
    {
        var groups = new System.Collections.Generic.Dictionary<string, (int n, int surf)>();
        void Walk(Godot.Node n, string key, int depth)
        {
            if (n is Godot.Node3D n3 && !n3.Visible) return;
            var name = n.Name.ToString();
            if (depth <= 3) key = key + "/" + (name.StartsWith("@") ? (name.Trim('@').Split('@')[0] is { Length: > 0 } nm ? nm : n.GetClass()) : name);
            if (n is Godot.GeometryInstance3D g && Seen(g))
            {
                var surf = g switch
                {
                    Godot.MeshInstance3D mi when mi.Mesh != null => mi.Mesh.GetSurfaceCount(),
                    Godot.MultiMeshInstance3D mm when mm.Multimesh?.Mesh != null && mm.Multimesh.VisibleInstanceCount != 0 && mm.Multimesh.InstanceCount > 0 => mm.Multimesh.Mesh.GetSurfaceCount(),
                    _ => 0,
                };
                var gk = key;
                if (byMesh)
                {
                    var mesh = g switch { Godot.MeshInstance3D mi => mi.Mesh, Godot.MultiMeshInstance3D mm => mm.Multimesh?.Mesh, _ => null };
                    gk = mesh == null ? g.GetClass() : string.IsNullOrEmpty(mesh.ResourceName) ? mesh.GetClass() + (mesh is Godot.PrimitiveMesh ? "" : "?") : mesh.ResourceName;
                }
                var (c, sc) = groups.TryGetValue(gk, out var v) ? v : (0, 0);
                groups[gk] = (c + 1, sc + surf);
            }
            foreach (var ch in n.GetChildren()) Walk(ch, key, depth + 1);
        }
        var cam = world.GetViewport().GetCamera3D();
        var planes = cam?.GetFrustum();
        bool InView(Godot.GeometryInstance3D g)
        {
            if (cam == null) return true;
            var box = g.GlobalTransform * g.GetAabb();
            var centre = box.GetCenter();
            var d = cam.GlobalPosition.DistanceTo(centre);
            if (g.VisibilityRangeEnd > 0 && d > g.VisibilityRangeEnd + g.VisibilityRangeEndMargin) return false;
            if (g.VisibilityRangeBegin > 0 && d < g.VisibilityRangeBegin) return false;
            foreach (var pl in planes)
            {
                // the box is outside when its most positive corner along the plane normal is still in front of it
                var far = new Godot.Vector3(pl.Normal.X < 0 ? box.Position.X : box.End.X, pl.Normal.Y < 0 ? box.Position.Y : box.End.Y, pl.Normal.Z < 0 ? box.Position.Z : box.End.Z);
                var near = new Godot.Vector3(pl.Normal.X < 0 ? box.End.X : box.Position.X, pl.Normal.Y < 0 ? box.End.Y : box.Position.Y, pl.Normal.Z < 0 ? box.End.Z : box.Position.Z);
                if (pl.DistanceTo(near) > 0) return false;
            }
            return true;
        }
        bool Seen(Godot.GeometryInstance3D g)
        {
            if (!shadows) return InView(g);
            if (cam == null || g.CastShadow == Godot.GeometryInstance3D.ShadowCastingSetting.Off) return false;
            var box = g.GlobalTransform * g.GetAabb();
            var d = cam.GlobalPosition.DistanceTo(box.GetCenter());
            if (g.VisibilityRangeEnd > 0 && d > g.VisibilityRangeEnd + g.VisibilityRangeEndMargin) return false;
            if (g.VisibilityRangeBegin > 0 && d < g.VisibilityRangeBegin) return false;
            return d - box.Size.Length() / 2 < 160;
        }
        Walk(world, "", 0);
        return "{" + string.Join(", ", System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(groups, kv => kv.Value.surf), 40)
            .Select(kv => $"\"{kv.Key}\": [{kv.Value.n}, {kv.Value.surf}]")) + "}";
    }

    public static GameState Build(int racks)
    {
        const int rowLen = 60;
        var rows = (racks + rowLen - 1) / rowLen;
        // pairs of rows facing each other across a 1 m cold aisle, 2 m hot aisles between the pairs: five cells per pair
        var depth = (rows + 1) / 2 * 5 + 2;
        var o = new NewGameOptions { Company = "Bench", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } };
        var s = GameState.New(o);
        s.PlotSize = Math.Max(Math.Max(64, rowLen + 24), depth + 24);
        s.EnsureGrids();
        var w = rowLen + 6;
        s.AddBuilding(BuildingKind.Datacenter, 4, 4, w, depth, 1);
        var hall = s.AddRoom(RoomType.DataHall, 4, 4, w, depth, 0);
        var placed = 0;
        for (var r = 0; r < rows && placed < racks; r++)
        {
            var z = 5 + r / 2 * 5 + r % 2 * 2;
            var rot = r % 2 == 0 ? 0 : 2;
            for (var x = 7; x < 7 + rowLen && placed < racks; x++)
                if (s.AddObject(ObjKind.Rack, x, z, rot, 0) != null) placed++;
        }
        for (var z = 6; z < 4 + depth; z += 4) s.AddObject(ObjKind.Crah, 4, z, 1, 0);
        if (hall != null) { hall.Containment = Containment.HotCold; hall.Busbar = true; hall.Stage = Stage.Done; hall.Temp = 23; }
        foreach (var b in s.Buildings) b.Stage = Stage.Done;
        foreach (var x in s.Objects) x.Status = ObjStatus.Live;
        // play on as a normal game would: nothing is finished instantly any more
        o.CreativeOptions.InstantBuild = false;
        s.Touch();
        return s;
    }

    public sealed class Sample
    {
        public readonly List<double> Frame = new(), Sim = new(), World = new(), Cpu = new();
        ulong _last;
        public void Add(double frame, double sim, double world)
        {
            var now = Time.GetTicksUsec();
            if (_last != 0) { Frame.Add((now - _last) / 1e6); Cpu.Add(Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000); }
            _last = now; Sim.Add(sim); World.Add(world);
        }
        static double P(List<double> l, double p) { if (l.Count == 0) return 0; var o = l.OrderBy(v => v).ToList(); return o[Math.Min(o.Count - 1, (int)(o.Count * p))]; }
        public string Report(string name) =>
            $"\"{name}\": {{\"frames\": {Frame.Count}, \"fps_avg\": {F(Frame.Count / Math.Max(1e-6, Frame.Sum()))}, \"frame_ms_p50\": {F(P(Frame, 0.5) * 1000)}, \"frame_ms_p95\": {F(P(Frame, 0.95) * 1000)}, " +
            $"\"process_ms_avg\": {F(Cpu.DefaultIfEmpty().Average())}, \"process_ms_p95\": {F(P(Cpu, 0.95))}, \"sim_ms_avg\": {F(Sim.DefaultIfEmpty().Average())}, \"sim_ms_p95\": {F(P(Sim, 0.95))}, \"world_ms_avg\": {F(World.DefaultIfEmpty().Average())}, \"world_ms_p95\": {F(P(World, 0.95))}}}";
        static string F(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    public static double Ms(Stopwatch sw) => sw.Elapsed.TotalMilliseconds;
}
