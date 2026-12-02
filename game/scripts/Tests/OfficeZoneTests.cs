using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;

namespace DatacenterArchitect.Tests;

/// <summary>Office zones: drag a zone, it puts its own door in on the corridor side and lays itself out for its size.</summary>
public static partial class TestRunner
{
    /// <summary>An office building 40 x 34 with a corridor right across it at z 18-19; zones go above (door at +z) or below (door at -z).</summary>
    static GameState ZoneSite()
    {
        var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
        g.Options.Events = false;
        g.AddBuilding(BuildingKind.Office, 2, 2, 40, 34, 2);
        g.AddRoom(RoomType.Corridor, 2, 18, 40, 2, 0);
        return g;
    }

    /// <summary>A zone dragged with its back to the outer wall and its front on the corridor (above it).</summary>
    static Room Zone(GameState g, RoomType t, int x, int w, int d)
    {
        var r = g.AddRoom(t, x, 18 - d, w, d, 0);
        g.PlaceZoneDoors(r);
        return g.Rooms.First(q => q.Id == r.Id);
    }

    static int Capacity(GameState g, Room r) => r.Type switch
    {
        RoomType.Meeting or RoomType.Canteen or RoomType.Executive => g.In(r, ObjKind.Chair).Count(),
        RoomType.Lounge => g.In(r, ObjKind.Sofa).Count() * 2 + g.In(r, ObjKind.Chair, ObjKind.Armchair).Count(),
        RoomType.Soc => g.In(r, ObjKind.SocDesk).Count(),
        RoomType.Lab => g.In(r, ObjKind.LabBench).Count(),
        _ => g.In(r, ObjKind.Desk).Count(),
    };

    static void OfficeZoneTests()
    {
        Loc.Load();
        // a team office puts its door on the corridor, a metre from the corner, and holds one island of four desks at 6 x 6
        var g = ZoneSite();
        var team = Zone(g, RoomType.Office, 4, 6, 6);
        var doors = g.DoorsOf(team).ToList();
        Check(doors.Count == 1 && doors[0].Type == DoorType.Single && doors[0].Dir == 1 && doors[0].Z == 18, $"the team office's door opens onto the corridor ({doors.Count})");
        Check(doors.Count == 1 && doors[0].X == 5, $"a metre from the corner ({doors.FirstOrDefault()?.X})");
        Check(g.In(team, ObjKind.Desk).Count() == 4 && g.In(team, ObjKind.Chair).Count() == 4, $"one island: four desks, four chairs ({g.In(team, ObjKind.Desk).Count()})");
        Check(g.Workplaces == 4, "the desks count as workplaces");
        var sim = new Simulation(g);
        foreach (var c in g.In(team, ObjKind.Chair))
            Check(sim.Nav.Find(new Pt(20, 19, 0), 0, (x, z) => x == c.X && z == c.Z, NavMode.Walk) != null, $"chair {c.X},{c.Z} can be reached from the corridor");

        // bigger zones hold more, every type, and get a fire door as well
        foreach (var t in new[] { RoomType.Office, RoomType.Executive, RoomType.Meeting, RoomType.Canteen, RoomType.Lounge, RoomType.Noc, RoomType.Soc, RoomType.Security, RoomType.Lab })
        {
            var sizes = t switch
            {
                RoomType.Office => new[] { (6, 6), (11, 11), (17, 12) },
                RoomType.Executive => new[] { (4, 4), (5, 6), (8, 7) },
                RoomType.Meeting => new[] { (4, 5), (6, 6), (10, 7) },
                RoomType.Canteen => new[] { (6, 6), (10, 10), (14, 13) },
                RoomType.Lounge => new[] { (5, 6), (10, 6), (14, 11) },
                RoomType.Soc => new[] { (6, 5), (9, 8), (13, 10) },
                RoomType.Security => new[] { (4, 4), (6, 5), (9, 7) },
                RoomType.Lab => new[] { (5, 6), (8, 8), (11, 11) },
                _ => new[] { (6, 5), (9, 8), (12, 11) },
            };
            var caps = new List<int>();
            foreach (var (w, d) in sizes)
            {
                var s = ZoneSite();
                var z = Zone(s, t, 4, w, d);
                var (dt, _) = GameState.ZoneDoor(t);
                var ds = s.DoorsOf(z).ToList();
                Check(ds.Any(x => x.Type == dt && x.Z == 18 && x.Dir == 1), $"{t} {w}x{d}: its own {dt} door on the corridor");
                Check(ds.Any(x => x.Type == DoorType.Fire) == GameState.NeedsFireDoor(z), $"{t} {w}x{d}: a fire door only when it is big ({ds.Count})");
                var cap = Capacity(s, z);
                Check(cap > 0, $"{t} {w}x{d} is laid out ({cap})");
                caps.Add(cap);
                var zs = new Simulation(s);
                foreach (var c in s.In(z, ObjKind.Chair))
                    Check(zs.Nav.Find(new Pt(20, 19, 0), 0, (x, q) => x == c.X && q == c.Z, NavMode.Walk) != null, $"{t} {w}x{d}: seat {c.X},{c.Z} reachable");
            }
            Check(caps[2] > caps[0] && caps[1] >= caps[0], $"{t}: a bigger zone holds more ({string.Join(" / ", caps)})");
        }

        // the layout turns with the door: a NOC below the corridor has its door at the top and its video walls at the bottom
        var n = ZoneSite();
        var noc = n.AddRoom(RoomType.Noc, 6, 20, 9, 8, 0);
        n.PlaceZoneDoors(noc);
        noc = n.Rooms.First(r => r.Id == noc.Id);
        Check(n.DoorsOf(noc).Any(d => d.Type == DoorType.Badge && d.Z == 20), "a NOC below the corridor opens upwards with a badge door");
        Check(n.In(noc, ObjKind.NocWall).Any() && n.In(noc, ObjKind.NocWall).All(o => o.Z == 27 && GameState.FrontDir(o.Rot) == (0, -1)), "its video walls stand against the far wall, facing the operators");
        Check(n.In(noc, ObjKind.Desk).All(o => GameState.FrontDir(o.Rot) == (0, 1) || o.Z < 27), "the operators sit between the door and the walls");

        // the CEO office and the shared directors' room
        var e = ZoneSite();
        var ceo = Zone(e, RoomType.Executive, 4, 5, 6);
        var board = Zone(e, RoomType.Executive, 12, 8, 6);
        Check(e.In(ceo, ObjKind.Desk).Count() == 1, "the first executive zone is the CEO's own office");
        Check(e.In(board, ObjKind.Desk).Count() >= 4, $"the next one is the directors' room, a desk each ({e.In(board, ObjKind.Desk).Count()})");
        Check(e.Offices == 1 + e.In(board, ObjKind.Desk).Count(), "both count as board seats");

        // no corridor or open floor next to it: no door, and the player hears about it
        var x = ZoneSite();
        x.AddRoom(RoomType.DataHall, 20, 4, 16, 14, 0);
        var shut = x.AddRoom(RoomType.Office, 24, 8, 6, 6, 0);
        Check(x.PlaceZoneDoors(shut).Count == 0 && !x.DoorsOf(shut).Any(), "a zone inside a data hall gets no door of its own");

        // switching a team office to Tech lays it out as a helpdesk: desks in rows facing the back wall
        var h = ZoneSite();
        var help = Zone(h, RoomType.Office, 4, 10, 8);
        var islands = h.In(help, ObjKind.Desk).Count();
        h.SetStyle(help, InteriorStyle.Tech);
        Check(h.Refurnish(help) > 0, "a zone can be laid out again");
        help = h.Rooms.First(r => r.Id == help.Id);
        var rows = h.In(help, ObjKind.Desk).ToList();
        Check(rows.Count > 0 && rows.All(o => GameState.FrontDir(o.Rot) == (0, 1)), $"the helpdesk sits in rows facing the back wall ({rows.Count} vs {islands} in islands)");

        // a zone whose size changed is laid out again
        var before = h.In(help, ObjKind.Desk).Count();
        help.AutoArea = 1;
        Check(h.RefurnishResized(0) == 1 && h.In(help, ObjKind.Desk).Count() == before, "a resized zone is laid out anew");
        Check(h.RefurnishResized(0) == 0, "and only once");

        OfficePieceTests();
        ZonePaintTests();
    }

    /// <summary>
    /// Bug 2026-12-02 (Reinder, v0.11.0): dragging an office zone with the default room tool (the paint brush) gave it
    /// neither walls nor a door. The brush on open floor now builds the zone with its own walls and door; painting a space
    /// that walls already close in stays painting; zones painted open in older saves can still get walls and a door.
    /// </summary>
    static void ZonePaintTests()
    {
        // the paint brush on open floor next to the corridor: walls and the door on the corridor side
        var g = ZoneSite();
        Check(g.ZoneWantsWalls(RoomType.Office, 4, 12, 6, 6, 0), "a zone painted on open floor wants its own walls");
        var r = g.DragZone(RoomType.Office, 4, 12, 6, 6, 0, out var why, out var doorless);
        Check(why == null && r != null && r.Walled && !doorless, $"the brush builds the zone with walls ({why})");
        Check(r != null && g.DoorsOf(r).Any(d => d.Z == 18 && d.Dir == 1), "and its own door on the corridor");
        Check(r != null && g.In(r, ObjKind.Desk).Count() == 4, "and lays it out");
        Check(!g.ZoneWantsWalls(RoomType.Meeting, 4, 12, 6, 6, 0), "painting over a zone changes its type, no new walls");
        Check(!g.ZoneWantsWalls(RoomType.DataHall, 12, 4, 6, 6, 0), "other room types keep the paint tool");
        Check(!g.ZoneWantsWalls(RoomType.Office, 50, 50, 4, 4, 0), "not outside a building");

        // no corridor at all: the door opens onto the open office floor
        var o = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
        o.Options.Events = false;
        o.AddBuilding(BuildingKind.Office, 2, 2, 30, 30, 1);
        var mid = o.DragZone(RoomType.Meeting, 12, 12, 6, 6, 0, out _, out var noDoor);
        Check(mid != null && mid.Walled && !noDoor && o.DoorsOf(mid).Any(), "a zone in the middle of an open floor opens onto that floor");

        // a space the player closed in with walls: painting it just gives it the type
        var c = ZoneSite();
        c.AddWalls(0, 4, 10, 10, 10);
        c.AddWalls(0, 4, 10, 4, 18);
        c.AddWalls(0, 10, 10, 10, 18);
        Check(!c.ZoneWantsWalls(RoomType.Office, 4, 10, 6, 8, 0), "a closed space is painted, not walled again");

        // an older save: a zone painted open on the floor gets its walls and door from the inspector
        var s = ZoneSite();
        Check(s.PaintRoom(RoomType.Office, 4, 12, 6, 6, 0) == null, "paint a zone the old way");
        var open = s.Rooms.First(q => q.Type == RoomType.Office);
        Check(!open.Walled && !s.DoorsOf(open).Any() && s.CanWallZone(open), "it lies open, without walls or a door");
        Check(s.WallZone(open) == null, "walls and door can be added");
        var walled = s.Rooms.First(q => q.Id == open.Id);
        Check(walled.Walled && walled.X == 4 && walled.Z == 12 && walled.W == 6 && walled.D == 6, "same room, now with walls");
        Check(s.DoorsOf(walled).Any(d => d.Z == 18 && d.Dir == 1), "with its own door on the corridor");
        Check(!s.CanWallZone(walled), "and the button goes away");
        Check(s.In(walled, ObjKind.Desk).Count() == 4, "laid out with the doorway clear");
        var sim = new Simulation(s);
        foreach (var ch in s.In(walled, ObjKind.Chair))
            Check(sim.Nav.Find(new Pt(20, 19, 0), 0, (x, q) => x == ch.X && q == ch.Z, NavMode.Walk) != null, $"chair {ch.X},{ch.Z} reachable after walling");

        // and a save keeps it all
        SaveSystem.Save(g, "unit-test-zone-paint");
        var l = SaveSystem.Load("unit-test-zone-paint");
        var lr = l?.Rooms.FirstOrDefault(q => q.Id == r?.Id);
        Check(lr != null && lr.Walled && l.DoorsOf(lr).Any(d => d.Z == 18) && !l.CanWallZone(lr), "a save keeps the zone's walls and door");
        SaveSystem.Delete("unit-test-zone-paint");
    }

    /// <summary>Last HD round: printers, whiteboards, armchairs and lockers in the zones, and glass fronts on the door side.</summary>
    static void OfficePieceTests()
    {
        var g = ZoneSite();
        var team = Zone(g, RoomType.Office, 4, 11, 11);
        Check(g.In(team, ObjKind.Printer).Count() == 1, "a team office gets a printer");
        Check(g.In(team, ObjKind.Whiteboard).Count() == 1, "and a whiteboard for the teams");
        var meet = Zone(g, RoomType.Meeting, 16, 6, 6);
        Check(g.In(meet, ObjKind.Whiteboard).Count() == 1, "a meeting room gets a whiteboard");
        var lounge = Zone(g, RoomType.Lounge, 23, 10, 6);
        Check(g.In(lounge, ObjKind.Armchair).Count() >= 2 && !g.In(lounge, ObjKind.Chair).Any(), "the lounge has armchairs, no office chairs");
        var sec = Zone(g, RoomType.Security, 34, 6, 5);
        Check(g.In(sec, ObjKind.Lockers).Any() && !g.In(sec, ObjKind.Cabinet).Any(), "the security room has staff lockers");
        foreach (var z in new[] { team, meet, lounge, sec })
        {
            var sim = new Simulation(g);
            foreach (var c in g.Objects.Where(o => Catalog.IsSeat(o.Kind) && o.Floor == z.Floor && z.Contains(o.X, o.Z)))
                Check(sim.Nav.Find(new Pt(20, 19, 0), 0, (x, q) => x == c.X && q == c.Z, NavMode.Walk) != null, $"{z.Type}: seat {c.X},{c.Z} still reachable");
        }
        Check(Catalog.IsSeat(ObjKind.Armchair) && !Catalog.Objects[ObjKind.Armchair].Blocks, "people sit in armchairs");

        // glass fronts: the whole door side of a team office or meeting room, never the CEO office, canteen or security room
        var front = g.GlassFront(team).ToList();
        Check(front.Count == team.W && front.All(e => e.dir == 1 && e.z == 18), $"the team office shows its corridor side as glass ({front.Count})");
        Check(g.GlassFront(meet).Count() == meet.W, "so does the meeting room");
        Check(!g.GlassFront(lounge).Any() && !g.GlassFront(sec).Any(), "the lounge and the security room keep solid walls");
        var e = ZoneSite();
        var ceo = Zone(e, RoomType.Executive, 4, 5, 6);
        var board = Zone(e, RoomType.Executive, 12, 8, 6);
        Check(!e.GlassFront(ceo).Any() && e.GlassFront(board).Count() == board.W, "the directors' room has a glass front, the CEO office not");
        var help = Zone(e, RoomType.Office, 22, 10, 8);
        e.SetStyle(help, InteriorStyle.Tech);
        Check(!e.GlassFront(help).Any(), "a helpdesk keeps solid walls");
    }
}
