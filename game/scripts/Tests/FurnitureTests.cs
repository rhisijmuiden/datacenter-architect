using System;
using System.Linq;
using DatacenterArchitect.Sim;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect.Tests;

/// <summary>Own furniture models (World/WorldView.Furniture.cs): the right piece per room, chairs pulled up, lighter versions for a distance.</summary>
public static partial class TestRunner
{
    static void FurnitureTests()
    {
        static ArrayMesh Made(string f) => Assets.Mesh("made/" + f + ".glb", Models.MadeMat);

        // every model is there and fits its footprint
        foreach (var k in new[] { ObjKind.Desk, ObjKind.Chair, ObjKind.Cabinet, ObjKind.Plant, ObjKind.MeetingTable, ObjKind.Sofa, ObjKind.Coffee, ObjKind.Microwave, ObjKind.Vending, ObjKind.Terminal, ObjKind.CrashCart, ObjKind.CameraDome, ObjKind.GlassLodge, ObjKind.LabBench })
        {
            Check(Models.HasMade(k), $"{k} has its own model");
            var box = Made(Models.MadeFile(k)).GetAabb();
            var d = Catalog.Objects[k];
            Check(box.Position.X > -d.W / 2f - 0.08f && box.End.X < d.W / 2f + 0.08f && box.Position.Z > -d.D / 2f - 0.08f && box.End.Z < d.D / 2f + 0.08f && box.Position.Y > -0.03f, $"{k} stays on its own cells ({box})");
        }
        foreach (var style in Enum.GetValues<InteriorStyle>())
            for (var v = 0; v < 4; v++)
            {
                var n = Models.Desk(style, v % 2 == 0 ? -0.5f : 0.5f, v);
                var parts = n.GetChildren().OfType<MeshInstance3D>().ToList();
                Check(parts.Count >= 4 && parts.All(p => p.Mesh != null), $"a {style} desk has its things ({parts.Count})");
                Check(parts.All(p => { var b = p.Transform * p.Mesh.GetAabb(); return b.Position.X > -1.06f && b.End.X < 1.06f && b.Position.Z > -0.52f && b.End.Z < 0.52f; }), $"the things on a {style} desk {v} stay on it");
                n.Free();
            }

        // the heights people touch, which the animation clips count on
        Check(Mathf.Abs(Made("desk_exec").GetAabb().End.Y - Models.DeskTop) < 0.01f, "the desk top is at 0.76 m");

        // demo office: what a room gets and how far the chairs are pulled up
        var s = Demo.Office();
        var chairs = s.Objects.Where(o => o.Kind == ObjKind.Chair).ToList();
        var atTable = chairs.Where(c => { var (dx, dz) = GameState.FrontDir(c.Rot); return s.ObjectAt(c.X + dx, c.Z + dz, c.Floor)?.Kind == ObjKind.MeetingTable; }).ToList();
        Check(atTable.Count > 0 && atTable.All(c => WorldView.ChairShift(s, c) is > 0.1f and < 0.45f), $"chairs are pulled up to the table ({atTable.Count})");
        foreach (var c in atTable)
        {
            // from the middle of the chair to the edge of the table top: within reach, and no seat inside the table
            var (dx, dz) = GameState.FrontDir(c.Rot);
            var t = s.ObjectAt(c.X + dx, c.Z + dz, c.Floor);
            var (w, d) = GameState.Footprint(t);
            var half = Made(WorldView.FurnitureFile(s, t)).GetAabb().Size / 2;
            var (hx, hz) = t.Rot % 2 == 0 ? (half.X, half.Z) : (half.Z, half.X);
            var gap = dx != 0 ? Mathf.Abs(c.X + 0.5f - (t.X + w / 2f)) - hx : Mathf.Abs(c.Z + 0.5f - (t.Z + d / 2f)) - hz;
            gap -= WorldView.ChairShift(s, c);
            Check(gap is > 0.3f and < 0.4f, $"chair {c.X},{c.Z} stands {gap:0.00} m from the table top");
        }
        Check(chairs.Where(c => s.RoomAt(c.X, c.Z, c.Floor)?.Type == RoomType.Canteen).All(c => WorldView.FurnitureFile(s, c) == "chair_canteen"), "canteen chairs in the canteen");
        Check(atTable.Where(c => s.RoomAt(c.X, c.Z, c.Floor)?.Type == RoomType.Meeting).All(c => WorldView.FurnitureFile(s, c) == "chair_meeting"), "meeting chairs at a meeting table");
        foreach (var desk in s.Objects.Where(o => o.Kind == ObjKind.Desk))
        {
            var side = WorldView.DeskSeat(s, desk);
            var (w, d) = GameState.Footprint(desk);
            var p = new Vector3(desk.X + w / 2f, 0, desk.Z + d / 2f) + Basis.Identity.Rotated(Vector3.Up, -Mathf.Pi / 2 * desk.Rot) * new Vector3(side, 0, 1);
            var seat = s.ObjectAt(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Z), desk.Floor);
            Check(seat?.Kind == ObjKind.Chair || !chairs.Any(c => { var (dx, dz) = GameState.FrontDir(c.Rot); return s.ObjectAt(c.X + dx, c.Z + dz, c.Floor) == desk && c.Rot % 4 != desk.Rot % 4; }), $"the laptop on desk {desk.Id} stands in front of its chair");
        }

        // a model of one mesh keeps the lighter versions Godot made on import, also through the batches and the shadow proxy
        foreach (var f in new[] { "chair", "cabinet", "vending", "crah", "generator" })
        {
            var m = Made(f);
            var full = Enumerable.Range(0, m.GetSurfaceCount()).Sum(i => m.SurfaceGetArrayIndexLen(i));
            var light = Enumerable.Range(0, m.GetSurfaceCount()).Sum(i => { var l = Assets.Lods(m, i); return l.Count == 0 ? m.SurfaceGetArrayIndexLen(i) : l.Values.Min(v => v.AsInt32Array().Length); });
            Check(light > 0 && light * 4 < full, $"{f} has a lighter version for a distance ({full / 3} -> {light / 3} triangles)");
        }

        // own look per material, and nothing that keeps the pieces out of the batches
        var mats = Enumerable.Range(0, Made("sofa").GetSurfaceCount()).Select(i => Made("sofa").SurfaceGetMaterial(i)).ToList();
        Check(mats.All(m => m is ShaderMaterial), "the sofa has drawn fabric and wood");
    }
}
