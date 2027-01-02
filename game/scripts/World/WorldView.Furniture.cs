using System;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Office furniture (own models, tools/models/blender/furniture.py): which chair, table and plant a room gets, what stands
/// on a desk, and how far a chair is pulled up to what it faces. Looks only; the simulation knows just the object kinds.
/// </summary>
public partial class WorldView
{
    /// <summary>From the middle of a chair to the edge of the table or desk it stands at (metres).</summary>
    const float KneeRoom = 0.34f;

    /// <summary>Half length and half depth of the tables in metres, by model.</summary>
    static (float x, float z) TableHalf(string file) => file == "table_canteen" ? (1.45f, 0.75f) : (1.5f, 0.775f);

    /// <summary>A well mixed number from an id: rooms place their pieces in fixed groups, so the ids alone would repeat.</summary>
    static int Mix(int id) => (int)(((uint)id * 2654435761u) >> 20);

    static RoomType? RoomTypeAt(GameState s, PlacedObject o) => s.RoomAt(o.X, o.Z, o.Floor)?.Type;

    /// <summary>What a chair looks at: the object in the cell in front of it.</summary>
    static PlacedObject Faces(GameState s, PlacedObject chair)
    {
        var (dx, dz) = GameState.FrontDir(chair.Rot);
        return s.ObjectAt(chair.X + dx, chair.Z + dz, chair.Floor);
    }

    /// <summary>Model file of a piece of furniture that differs per room or piece; null for everything else.</summary>
    public static string FurnitureFile(GameState s, PlacedObject o)
    {
        switch (o.Kind)
        {
            case ObjKind.Chair:
                var room = RoomTypeAt(s, o);
                if (room is RoomType.Canteen or RoomType.Lounge) return "chair_canteen";
                if (room == RoomType.Meeting) return "chair_meeting";
                // at a table anywhere else, and for visitors across the director's desk
                var at = Faces(s, o);
                return at?.Kind == ObjKind.MeetingTable || (at?.Kind == ObjKind.Desk && at.Rot % 4 == o.Rot % 4) ? "chair_meeting" : "chair";
            case ObjKind.MeetingTable: return RoomTypeAt(s, o) == RoomType.Canteen ? "table_canteen" : "table_meeting";
            case ObjKind.Plant: return (Mix(o.Id) % 3) switch { 0 => "plant_ficus", 1 => "plant_palm", _ => "plant_sansevieria" };
            default: return null;
        }
    }

    /// <summary>How far a chair is pulled up to the desk, table or bench it faces (metres towards its front); 0 for any other chair.</summary>
    public static float ChairShift(GameState s, PlacedObject chair)
    {
        var at = Faces(s, chair);
        if (at == null) return 0;
        if (at.Kind is ObjKind.Desk or ObjKind.LabBench) return 0.26f;
        if (at.Kind != ObjKind.MeetingTable) return 0;
        // the chair stands half a metre from the table's footprint; the top ends a little inside that
        var (hx, hz) = TableHalf(FurnitureFile(s, at));
        var head = (chair.Rot - at.Rot) % 2 != 0;
        return 0.5f + (head ? at.Def.W / 2f - hx : at.Def.D / 2f - hz) - KneeRoom;
    }

    /// <summary>Where the person at a desk sits: -0.5 or 0.5 m from the middle, by the chair in front of it.</summary>
    public static float DeskSeat(GameState s, PlacedObject desk)
    {
        var (w, d) = GameState.Footprint(desk);
        var centre = new Vector3(desk.X + w / 2f, 0, desk.Z + d / 2f);
        var basis = Basis.Identity.Rotated(Vector3.Up, -Mathf.Pi / 2 * desk.Rot);
        foreach (var side in new[] { -0.5f, 0.5f })
        {
            var p = centre + basis * new Vector3(side, 0, 1);
            if (s.ObjectAt(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Z), desk.Floor) is { Kind: ObjKind.Chair } c && Faces(s, c) == desk) return side;
        }
        return -0.5f;
    }

    InteriorStyle DeskStyle(PlacedObject desk) => _state.RoomAt(desk.X, desk.Z, desk.Floor) is { } r ? _state.StyleOf(r) : InteriorStyle.Standard;

    /// <summary>The node of a piece of furniture that depends on its room, or null (then the kind's own model is used).</summary>
    Node3D Furniture(PlacedObject o, bool trophies)
    {
        if (o.Kind == ObjKind.Desk)
        {
            var seat = DeskSeat(_state, o);
            // the award statuettes stand on the left of the desk, where the lamp would be
            return Models.Desk(DeskStyle(o), seat, Mix(o.Id), !(trophies && seat > 0));
        }
        if (FurnitureFile(_state, o) is not { } file) return null;
        var n = new Node3D();
        return Assets.Mount(n, "made/" + file + ".glb", Models.MadeMat) ? n : null;
    }

    /// <summary>What shapes a piece of furniture besides its own place: the room and the piece it stands at (for the kept nodes).</summary>
    int FurnitureSig(PlacedObject o) => o.Kind switch
    {
        ObjKind.Desk => HashCode.Combine(DeskSeat(_state, o), (int)DeskStyle(o)),
        ObjKind.Chair => HashCode.Combine(ChairShift(_state, o), FurnitureFile(_state, o)),
        ObjKind.MeetingTable => HashCode.Combine(FurnitureFile(_state, o)),
        _ => 0,
    };
}
