using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>How an office room is finished: paint, floor, art and how much tech is on the desks.</summary>
public enum InteriorStyle { Auto, Standard, Tech, Formal }

/// <summary>
/// Office interiors (playtest): when an office room is finished the interior designer furnishes it by itself
/// (desks, chairs, plants, cabinets, tables, sofas, coffee) and picks the paint, floor and art for its style:
/// a support or helpdesk office gets screens and a dark tech look, directors' offices are sleek and formal.
/// The player can switch the style or leave it on automatic. The office checklist shows which rooms the company
/// needs. No micromanagement: furnishing happens without the player placing a single chair.
/// </summary>
public partial class GameState
{
    /// <summary>Furnish office rooms automatically when they are finished (on by default).</summary>
    public bool AutoInterior { get; set; } = true;

    public static bool Furnishable(RoomType t) => t == RoomType.Reception || IsZone(t);

    /// <summary>The style a room shows: its own choice, or the automatic one for its type.</summary>
    public InteriorStyle StyleOf(Room r)
    {
        if (r.Style != InteriorStyle.Auto) return r.Style;
        return r.Type switch
        {
            RoomType.Executive => InteriorStyle.Formal,
            RoomType.Noc or RoomType.Soc or RoomType.Lab or RoomType.SupportFloor or RoomType.BurnIn or RoomType.Refurbish => InteriorStyle.Tech,
            // the first office becomes the support desk once there are support or helpdesk people
            RoomType.Office when Staff.Any(e => e.Role is StaffRole.Helpdesk or StaffRole.Support) &&
                Rooms.Where(x => x.Type == RoomType.Office && x.Stage == Stage.Done).OrderBy(x => x.Id).FirstOrDefault() == r => InteriorStyle.Tech,
            RoomType.Meeting when Rooms.Any(x => x.Type == RoomType.Executive && x.BuildingId == r.BuildingId && x.Floor == r.Floor) => InteriorStyle.Formal,
            _ => InteriorStyle.Standard,
        };
    }

    public void SetStyle(Room r, InteriorStyle s) { r.Style = s; Touch(); }

    /// <summary>Called when the builders finish a room.</summary>
    public void RoomFinished(Room r)
    {
        if (!AutoInterior || !Furnishable(r.Type) || IsPlanned(r)) return;
        // the lobby is laid out from its entrance: wait until the door to the outside is in (the door triggers it)
        if (r.Type == RoomType.Reception && !DoorsOf(r).Any(IsEntrance) && r.Floor == 0) return;
        AutoFurnish(r);
    }

    static readonly ObjKind[] Furniture = { ObjKind.Desk, ObjKind.Chair, ObjKind.Plant, ObjKind.Cabinet, ObjKind.MeetingTable, ObjKind.Vending, ObjKind.Microwave, ObjKind.Coffee, ObjKind.Sofa,
        ObjKind.ReceptionDesk, ObjKind.LogoWall, ObjKind.SpeedGate, ObjKind.CheckInKiosk, ObjKind.GuardPodium,
        ObjKind.NocWall, ObjKind.SecurityWall, ObjKind.GlassLodge, ObjKind.SocDesk, ObjKind.LabBench, ObjKind.Printer, ObjKind.Whiteboard, ObjKind.Armchair, ObjKind.Lockers };

    public int FurnitureIn(Room r) => Objects.Count(o => Furniture.Contains(o.Kind) && o.Floor == r.Floor && r.Contains(o.X, o.Z));

    /// <summary>
    /// Furnish an empty office room in a layout that suits its type, keeping the doorways and a walkway clear.
    /// Each piece is paid for as if the player placed it. Returns how many pieces were placed.
    /// </summary>
    public int AutoFurnish(Room r)
    {
        if (!Furnishable(r.Type) || r.Stage != Stage.Done || FurnitureIn(r) > 0) return 0;
        // keep the cells by each door free, and the cells next to those
        var keep = new HashSet<(int, int)>();
        foreach (var d in DoorsOf(r))
            foreach (var e in d.Edges())
                foreach (var c in e.dir == 0 ? new[] { (e.x - 1, e.z), (e.x, e.z) } : new[] { (e.x, e.z - 1), (e.x, e.z) })
                    if (r.Contains(c.Item1, c.Item2))
                        foreach (var (dx, dz) in new[] { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1) }) keep.Add((c.Item1 + dx, c.Item2 + dz));
        var placed = 0;
        switch (r.Type)
        {
            case RoomType.Reception:
                // the lobby at the main entrance: counter, logo wall, gates, kiosk, waiting corner (Sim/Lobby.cs)
                placed += FurnishLobby(r, keep);
                break;
            default:
                // every other office room is a zone laid out for its type and size (Sim/OfficeZones.cs)
                placed += FurnishZone(r, keep);
                break;
        }
        if (placed > 0) Log("ev_interior_done", Catalog.Rooms[r.Type].NameKey);
        return placed;
    }

    /// <summary>
    /// What the offices need, company-wide: (room name key, have, need). Need 0 means optional for now.
    /// </summary>
    [JsonIgnore]
    public List<(string key, int have, int need)> OfficeNeeds
    {
        get
        {
            int Done(RoomType t) => Rooms.Count(r => r.Type == t && r.Stage == Stage.Done);
            var people = Staff.Count + Execs.Count + SalesReps + TeamCount;
            return new()
            {
                ("room_reception", Done(RoomType.Reception), 1),
                ("need_workplaces", Workplaces, Math.Max(1, DeskNeed)),
                // only the board needs a director's office (Org.Board); other managers work at an office desk
                ("need_director_offices", Offices, Math.Max(1, BoardCount)),
                ("room_meeting", Done(RoomType.Meeting), people >= 6 ? 1 : 0),
                ("room_canteen", Done(RoomType.Canteen), people >= 10 ? 1 : 0),
                ("room_lounge", Done(RoomType.Lounge), people >= 25 ? 1 : 0),
            };
        }
    }
}
