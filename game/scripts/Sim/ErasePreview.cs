using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>What a bulldozer drag would take away, for the red preview (playtest 2026-12-05: "you see a faint square but not
/// what goes, so you are working blind"). Mirrors <see cref="GameState.Erase(EraseKind, int, int, int, int, int, bool)"/>
/// without changing anything.</summary>
public sealed class EraseWhat
{
    public readonly List<PlacedObject> Objects = new();
    public readonly List<Door> Doors = new();
    public readonly List<(int x, int z, int dir)> Walls = new();
    /// <summary>Floor cells of rooms that go (the room as a whole).</summary>
    public readonly List<(int x, int z)> RoomCells = new();
    public readonly List<Building> Buildings = new();
    public readonly List<FiberDuct> Ducts = new();
    /// <summary>Ground cells that lose their paving or fence.</summary>
    public readonly List<(int x, int z)> Ground = new();
    public int Rooms;
    public bool Empty => Objects.Count == 0 && Doors.Count == 0 && Walls.Count == 0 && RoomCells.Count == 0 && Buildings.Count == 0 && Ducts.Count == 0 && Ground.Count == 0;
}

public partial class GameState
{
    public EraseWhat ErasePreview(EraseKind kind, int x0, int z0, int w, int d, int floor, bool roof = false)
    {
        var p = new EraseWhat();
        bool In(int x, int z) => x >= x0 && z >= z0 && x < x0 + w && z < z0 + d;
        void RoomGoes(Room r)
        {
            p.Rooms++;
            p.RoomCells.AddRange(r.CellList());
            var cells = r.CellList().ToHashSet();
            p.Objects.AddRange(Objects.Where(o => o.Floor == r.Floor && !Catalog.IsShaft(o.Kind) && cells.Contains((o.X, o.Z)) && !p.Objects.Contains(o)));
            if (r.Walled)
            {
                var edges = Perimeter(r.X, r.Z, r.W, r.D).ToHashSet();
                p.Walls.AddRange(edges.Where(e => !IsOuterEdge(e)));
                p.Doors.AddRange(Doors.Where(o => o.Floor == r.Floor && o.Edges().Any(edges.Contains) && !o.Edges().Any(IsOuterEdge) && !p.Doors.Contains(o)));
                return;
            }
            var others = Rooms.Where(o => o != r && o.Floor == r.Floor).ToList();
            foreach (var wl in Walls.Where(x => x.Floor == r.Floor))
                foreach (var e in wl.Edges())
                {
                    var (a, b) = Sides(e);
                    var mine = cells.Contains(a) || cells.Contains(b);
                    var other = cells.Contains(a) ? b : a;
                    if (mine && !others.Any(o => o.Contains(other.x, other.z)))
                    {
                        p.Walls.Add(e);
                        p.Doors.AddRange(Doors.Where(o => o.Floor == r.Floor && o.Edges().Contains(e) && !p.Doors.Contains(o)));
                    }
                }
        }
        switch (kind)
        {
            case EraseKind.Interior:
                p.Objects.AddRange(Objects.Where(o => (o.Floor == floor || (roof && o.Floor == RoofFloor)) && !Catalog.IsShaft(o.Kind) && Cells(o).Any(c => In(c.x, c.z))));
                return p;
            case EraseKind.Door:
                p.Doors.AddRange(Doors.Where(o => o.Floor == floor && o.Edges().Any(e => In(e.x, e.z))));
                return p;
            case EraseKind.Wall:
            {
                bool EdgeIn((int x, int z, int dir) e) => e.dir == 0 ? e.x >= x0 && e.x <= x0 + w && e.z >= z0 && e.z < z0 + d : e.z >= z0 && e.z <= z0 + d && e.x >= x0 && e.x < x0 + w;
                var edges = Walls.Where(x => x.Floor == floor).SelectMany(x => x.Edges()).Where(EdgeIn).ToHashSet();
                foreach (var r in Rooms.Where(r => r.Walled && r.Floor == floor))
                    foreach (var e in Perimeter(r.X, r.Z, r.W, r.D).Where(e => EdgeIn(e) && !IsOuterEdge(e))) edges.Add(e);
                p.Walls.AddRange(edges);
                p.Doors.AddRange(Doors.Where(o => o.Floor == floor && o.Edges().Any(edges.Contains)));
                return p;
            }
            case EraseKind.Room:
                foreach (var r in Rooms.Where(r => r.Floor == floor && r.CellList().Any(c => In(c.x, c.z)))) RoomGoes(r);
                return p;
        }
        // everything: the first layer that has something under the drag goes, like Erase
        p.Objects.AddRange(Objects.Where(o => (o.Floor == floor || (Catalog.IsShaft(o.Kind) && floor == 0) || (roof && o.Floor == RoofFloor)) && Cells(o).Any(c => In(c.x, c.z))));
        p.Doors.AddRange(Doors.Where(o => o.Floor == floor && In(o.X, o.Z)));
        if (floor == 0) p.Ducts.AddRange(Ducts.Where(dc => dc.Cells().Any(c => In(c.x, c.z))));
        if (!p.Empty) return p;
        p.Walls.AddRange(Walls.Where(x => x.Floor == floor).SelectMany(x => x.Edges()).Where(e => { var (a, b) = Sides(e); return In(a.x, a.z) && In(b.x, b.z); }));
        if (!p.Empty) return p;
        foreach (var r in Rooms.Where(r => r.Floor == floor && In(r.X, r.Z) && In(r.X + r.W - 1, r.Z + r.D - 1))) RoomGoes(r);
        if (!p.Empty) return p;
        if (floor == 0) p.Buildings.AddRange(Buildings.Where(b => In(b.X, b.Z) && In(b.X + b.W - 1, b.Z + b.D - 1)));
        if (!p.Empty) return p;
        if (floor == 0)
            for (var x = x0; x < x0 + w; x++)
                for (var z = z0; z < z0 + d; z++)
                    if (InPlot(x, z) && (Fences[Idx(x, z)] != 0 || Surfaces[Idx(x, z)] != 0)) p.Ground.Add((x, z));
        return p;
    }
}
