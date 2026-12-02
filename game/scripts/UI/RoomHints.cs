using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;

namespace DatacenterArchitect.UI;

/// <summary>
/// Build-bar help (Reinder, 2026-12-01): when you made or picked a room, the tray cards of what it still needs get a
/// frame and a count. Comes from the same checklist as the room inspector (<see cref="GameState.RoomChecklist"/>),
/// so the two never disagree; a line that is done drops out, and with nothing left the frames go away.
/// </summary>
public static class RoomHints
{
    /// <summary>A missing checklist line: its text key, have/need, and the build items that fill it.</summary>
    public record Hint(string Key, int Have, int Need, BuildItem[] Items);

    /// <summary>Rooms whose door should be a badge door (the doors the inspector advises badge readers on).</summary>
    static bool SecureRoom(RoomType t) => t is RoomType.DataHall or RoomType.MeetMe;

    /// <summary>The open lines of the room's checklist with the items that fill them. Empty when the room is complete.</summary>
    public static List<Hint> For(GameState s, Room r)
    {
        var list = new List<Hint>();
        if (s == null || r == null) return list;
        foreach (var n in s.RoomChecklist(r))
        {
            if (n.Ok) continue;
            var items = Items(r, n.Key);
            if (items.Length > 0) list.Add(new Hint(n.Key, n.Have, n.Need, items));
        }
        return list;
    }

    /// <summary>Which build-bar items fill a checklist line of this room.</summary>
    public static BuildItem[] Items(Room r, string key)
    {
        switch (key)
        {
            case "need_closed": return new[] { new BuildItem(Mode.Wall, 0), new BuildItem(Mode.Wall, 1) };
            case "door_rollup": return new[] { new BuildItem(Mode.Door, (int)DoorType.RollUp) };
            case "need_entrance": return new[] { new BuildItem(Mode.Door, (int)DoorType.Double), new BuildItem(Mode.Door, (int)DoorType.Single) };
            case "need_door":
                if (r.Type == RoomType.LoadingDock) return new[] { new BuildItem(Mode.Door, (int)DoorType.RollUp) };
                return SecureRoom(r.Type)
                    ? new[] { new BuildItem(Mode.Door, (int)DoorType.BadgeDouble), new BuildItem(Mode.Door, (int)DoorType.Badge) }
                    : new[] { new BuildItem(Mode.Door, (int)DoorType.Single), new BuildItem(Mode.Door, (int)DoorType.Double) };
        }
        if (!GameState.RoomMinimum.TryGetValue(r.Type, out var mins)) return System.Array.Empty<BuildItem>();
        var line = mins.FirstOrDefault(m => m.key == key);
        if (line.kinds == null) return System.Array.Empty<BuildItem>();
        // racks are placed as rows, everything else as a single object
        return line.kinds.Select(k => k == ObjKind.Rack ? new BuildItem(Mode.Row, (int)k) : new BuildItem(Mode.Object, (int)k)).ToArray();
    }

    /// <summary>Per build item the line it helps with (first one wins), for the tray cards.</summary>
    public static Dictionary<BuildItem, Hint> ByItem(IEnumerable<Hint> hints)
    {
        var map = new Dictionary<BuildItem, Hint>();
        foreach (var h in hints)
            foreach (var it in h.Items) map.TryAdd(it, h);
        return map;
    }

    /// <summary>Short name of the room for the tray line: the hall code for data halls, otherwise the room type.</summary>
    public static string RoomName(GameState s, Room r) => r.Type == RoomType.DataHall ? s.HallTitle(r) : Loc.T(Catalog.Rooms[r.Type].NameKey);
}
