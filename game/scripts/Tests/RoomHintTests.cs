using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;

namespace DatacenterArchitect.Tests;

/// <summary>Build-bar help (2026-12-01): the build bar marks what a room still needs, from the room's own checklist.</summary>
public static partial class TestRunner
{
    static void RoomHintTests()
    {
        Loc.Load();
        // every checklist line points at items that really sit in the build bar
        foreach (var (type, mins) in GameState.RoomMinimum)
        {
            var r = new Room { Type = type };
            foreach (var (key, _, _) in mins)
            {
                var items = RoomHints.Items(r, key);
                Check(items.Length > 0 && items.All(i => Hud.CategoryOf(i) != null), $"{type} {key}: the items are in the build bar");
            }
            Check(new[] { "need_door", "need_closed" }.All(k => RoomHints.Items(r, k).All(i => Hud.CategoryOf(i) != null) && RoomHints.Items(r, k).Length > 0), $"{type}: doors and walls are in the build bar");
        }
        Check(RoomHints.Items(new Room { Type = RoomType.DataHall }, "obj_rack").Single().Mode == Mode.Row, "racks are marked as the row tool");
        Check(RoomHints.Items(new Room { Type = RoomType.DataHall }, "need_door").All(i => i.Mode == Mode.Door && Catalog.Doors[(DoorType)i.Arg].Secure), "a hall door hint points at badge doors");

        // a painted hall with racks and a CRAH: PDU and hall switch still missing
        var s = GameState.New(new NewGameOptions { Difficulty = 0, AiCompetitors = false, Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
        s.AddBuilding(BuildingKind.Datacenter, 4, 4, 24, 14, 1);
        s.AddWalls(0, 16, 4, 16, 18);
        s.PaintRoom(RoomType.DataHall, 4, 4, 12, 14, 0, fill: true);
        s.PaintRoom(RoomType.UpsRoom, 16, 4, 12, 14, 0, fill: true);
        s.AddDoor(DoorType.BadgeDouble, 8, 18, 1, 0);
        s.AddDoor(DoorType.Single, 16, 7, 0, 0);
        s.Touch(); s.RefreshRooms();
        var hall = s.Rooms.First(r => r.Type == RoomType.DataHall);
        var ups = s.Rooms.First(r => r.Type == RoomType.UpsRoom);
        s.AddObject(ObjKind.Rack, 8, 8, 0, 0); s.AddObject(ObjKind.Crah, 5, 16, 0, 0);
        var hints = RoomHints.For(s, hall);
        Check(hints.Select(h => h.Key).OrderBy(k => k).SequenceEqual(new[] { "need_hall_switch", "need_pdu" }), "the hall still needs a PDU and a hall switch: " + string.Join(",", hints.Select(h => h.Key)));
        var map = RoomHints.ByItem(hints);
        Check(map.ContainsKey(new BuildItem(Mode.Object, (int)ObjKind.Pdu)) && map.ContainsKey(new BuildItem(Mode.Object, (int)ObjKind.EdgeSwitch48)), "PDU and switch cards are marked");
        Check(!map.ContainsKey(new BuildItem(Mode.Object, (int)ObjKind.Crah)), "what is already there is not marked");
        var upsHints = RoomHints.For(s, ups);
        Check(upsHints.Count == 2 && upsHints.All(h => h.Have == 0 && h.Need == 1), "the empty UPS room needs a UPS and a battery");
        s.AddObject(ObjKind.Pdu, 6, 10, 0, 0); s.AddObject(ObjKind.EdgeSwitch48, 12, 10, 0, 0);
        Check(RoomHints.For(s, hall).Count == 0, "with PDU and switch the hall is complete: no marks");
        Check(s.RoomComplete(hall), "and its checklist agrees");

        // a room without a door points at doors first
        var unwalled = new Room { Type = RoomType.Noc, Walled = true };
        Check(RoomHints.Items(unwalled, "need_door").Contains(new BuildItem(Mode.Door, (int)DoorType.Single)), "an ordinary room is pointed at a normal door");
        Check(RoomHints.Items(new Room { Type = RoomType.LoadingDock }, "need_door").Single() == new BuildItem(Mode.Door, (int)DoorType.RollUp), "a loading dock is pointed at a roll-up door");

        // texts in both languages
        var en = Loc.Table["en"]; var nl = Loc.Table["nl"];
        var keys = new[] { "hud_need_badge", "hud_need_tip", "hud_needs_here", "hud_needs_elsewhere", "hud_needs_tab", "hud_needs_one", "hud_needs_many", "msg_room_has_all" };
        Check(keys.All(k => en.ContainsKey(k) && nl.ContainsKey(k)), "build-bar help texts exist in English and Dutch");
    }
}
