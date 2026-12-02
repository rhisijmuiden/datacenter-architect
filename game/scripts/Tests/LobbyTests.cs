using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;

namespace DatacenterArchitect.Tests;

/// <summary>The lobby at the main entrance: it furnishes itself from the entrance, keeps the doors reachable, has posts for the
/// receptionists and the guard, visitors check in before their rack, and it counts for reviews and security.</summary>
public static partial class TestRunner
{
    static GameState LobbySite(out Room lobby, int w = 14, int d = 8)
    {
        var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
        g.Options.Events = false;
        g.AddBuilding(BuildingKind.Office, 4, 4, 22, 14, 1);
        g.AddRoom(RoomType.Corridor, 4, 8, 22, 2, 0);
        g.AddRoom(RoomType.Reception, 4, 10, w, d, 0);
        g.AddDoor(DoorType.BadgeDouble, 12, 10, 1, 0);
        lobby = g.Rooms.First(r => r.Type == RoomType.Reception);
        return g;
    }

    static void LobbyTests()
    {
        Loc.Load();
        // the lobby waits for its entrance door: then it furnishes itself
        var g = LobbySite(out var lobby);
        Check(g.In(lobby, GameState.LobbyKinds).Count() == 0, "a lobby without a door to the outside waits for one before furnishing");
        Check(g.RoomChecklist(lobby).Any(n => n.Key == "need_entrance" && !n.Ok), "its checklist asks for an entrance");
        g.AddDoor(DoorType.Double, 8, 18, 1, 0);
        lobby = g.Rooms.First(r => r.Type == RoomType.Reception);
        var desks = g.In(lobby, ObjKind.ReceptionDesk).ToList();
        Check(desks.Count >= 1, $"the entrance door brings the counter ({desks.Count})");
        Check(desks.All(o => GameState.FrontDir(o.Rot) == (0, -1)), "the receptionist side faces into the building, visitors come from the entrance");
        Check(g.In(lobby, ObjKind.LogoWall).Count() == 1, "a logo wall behind the counter");
        Check(g.In(lobby, ObjKind.SpeedGate).Count() >= 2, $"speed gates in front of the door to the corridor ({g.In(lobby, ObjKind.SpeedGate).Count()})");
        Check(g.In(lobby, ObjKind.SpeedGate).All(o => o.Z == 12), "the gates stand two metres in from that door");
        Check(g.In(lobby, ObjKind.GuardPodium).Count() == 1 && g.In(lobby, ObjKind.CheckInKiosk).Count() == 1, "a guard podium and a check-in kiosk");
        Check(g.In(lobby, ObjKind.Sofa).Any(), "a waiting corner");
        Check(desks.All(o => !GameState.Cells(o).Any(c => c.Item1 >= 11 && c.Item1 <= 13)), "the counter keeps the lane from the entrance to the gates free");
        Check(g.RoomComplete(lobby), "the furnished lobby ticks every line of its checklist: " + string.Join(", ", g.RoomChecklist(lobby).Where(n => !n.Ok).Select(n => n.Key)));
        // every door and every check-in spot can be reached
        var sim = new Simulation(g);
        var spots = sim.CheckInSpots(lobby);
        Check(spots.Count(s => s.desk) >= 3 && spots.Any(s => !s.desk), $"visitors check in at the counter and the kiosk ({spots.Count})");
        foreach (var sp in spots)
            Check(sim.Nav.Find(new Pt(9, 19, 0), 0, (x, z) => x == sp.x && z == sp.z, NavMode.Walk) != null, $"check-in spot {sp.x},{sp.z} can be reached from outside");
        Check(sim.Nav.Find(new Pt(9, 19, 0), 0, (x, z) => x == 12 && z == 9, NavMode.Walk) != null, "the corridor behind the gates can be reached");
        // posts: receptionists behind the counter on its chair, a guard at the podium
        var rp = sim.Posts(StaffRole.Receptionist);
        Check(rp.Count == desks.Count && rp.All(p => g.ObjectAt(p.x, p.z, 0)?.Kind == ObjKind.Chair), $"a receptionist post on the chair behind every counter ({rp.Count})");
        var gp = sim.Posts(StaffRole.Guard);
        Check(gp.Count == 1, $"the guard stands at the podium ({gp.Count})");
        // reviews and security
        var before = g.LobbyPoints();
        Check(before >= 4, $"logo wall, kiosk and waiting corner count for the support review ({before})");
        g.Staff.Add(new Employee { Id = 1, Name = "R", Role = StaffRole.Receptionist, Shift = g.CurrentShift });
        Check(g.LobbyPoints() == before + 4 && g.LobbyPoints() <= 8, "a receptionist adds to it");
        Check(g.HasSpeedGates, "the speed gates count as an access layer");

        // a big lobby gets two counters side by side
        var big = LobbySite(out var bigLobby, 18, 8);
        big.AddDoor(DoorType.Double, 8, 18, 1, 0);
        bigLobby = big.Rooms.First(r => r.Type == RoomType.Reception);
        Check(big.In(bigLobby, ObjKind.ReceptionDesk).Count() == 2, "a lobby 18 m wide has two counters");

        // a lobby in a datacenter building works the same way
        var dc = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
        dc.AddBuilding(BuildingKind.Datacenter, 4, 4, 20, 16, 1);
        dc.AddRoom(RoomType.Reception, 4, 13, 10, 7, 0);
        dc.AddRoom(RoomType.DataHall, 4, 4, 20, 9, 0);
        dc.AddDoor(DoorType.BadgeDouble, 8, 13, 1, 0);
        dc.AddDoor(DoorType.Double, 6, 20, 1, 0);
        var dl = dc.Rooms.First(r => r.Type == RoomType.Reception);
        Check(dc.In(dl, ObjKind.ReceptionDesk).Any() && dc.In(dl, ObjKind.SpeedGate).Any(), "a lobby in the datacenter building has a counter and gates in front of the hall door");

        // visitors check in at the lobby before they go to their rack
        var q = Quiet();
        var ql = q.Lobbies.FirstOrDefault();
        Check(ql != null && q.In(ql, ObjKind.ReceptionDesk).Any(), "the demo office has a furnished lobby");
        var qs = new Simulation(q);
        var rack = q.Objects.First(o => o.Kind == ObjKind.Rack && o.Status == ObjStatus.Live);
        int checkedIn = 0, started = 0;
        for (var i = 0; i < 30; i++)
        {
            var v = qs.StartVisit(rack);
            if (v == null) continue;
            started++;
            if (v.Phase == 4) checkedIn++;
        }
        Check(started > 0 && checkedIn > started / 2 && checkedIn < started, $"most visitors check in first, some have their own badge ({checkedIn} of {started})");
        var one = qs.Agents.First(a => a.Role == Role.Visitor && a.Phase == 4);
        var reached = false;
        for (var i = 0; i < 400 && one.Phase != 2 && !one.Gone; i++)
        {
            q.Hours += 0.02; qs.Tick(0.02);
            if (one.Phase == 5) reached = true;
        }
        Check(reached, "the visitor stood at the check-in spot");
        Check(one.Phase is 1 or 2, $"after checking in the visitor walks on to the rack (phase {one.Phase})");
    }
}
