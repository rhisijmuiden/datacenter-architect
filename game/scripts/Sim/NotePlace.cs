using System;

namespace DatacenterArchitect.Sim;

/// <summary>
/// Where a notification happened (a building, room, wall or device), so its toast can take the camera there.
/// Stored next to the message by <see cref="GameState.Note"/> and <see cref="Simulation"/>'s Say.
/// </summary>
public readonly record struct NotePlace(int X, int Z, int W, int D, int Floor, int ObjectId = 0)
{
    public static NotePlace Of(Building b) => new(b.X, b.Z, b.W, b.D, 0);
    public static NotePlace Of(Room r) => new(r.X, r.Z, Math.Max(1, r.W), Math.Max(1, r.D), r.Floor);
    public static NotePlace Of(Wall w) => w.Dir == 0 ? new(w.X, w.Z, 1, Math.Max(1, w.Len), w.Floor) : new(w.X, w.Z, Math.Max(1, w.Len), 1, w.Floor);

    public static NotePlace Of(PlacedObject o)
    {
        var (w, d) = GameState.Footprint(o);
        return new(o.X, o.Z, w, d, o.Floor, o.Id);
    }

    public static NotePlace? Of(Site s) => s == null ? null : s.B != null ? Of(s.B) : s.R != null ? Of(s.R) : s.W != null ? Of(s.W) : null;
}
