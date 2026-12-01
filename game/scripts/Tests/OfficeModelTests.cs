using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;

namespace DatacenterArchitect.Tests;

/// <summary>Office model (Reinder): the CEO's own office, a shared directors' room, office teams per manager, desk staff at desks, lunch and meetings.</summary>
public static partial class TestRunner
{
    static void OfficeModelTests()
    {
        // ---------------- director's offices ----------------
        var s = Demo.Office();
        var execRooms = s.ExecRooms;
        Check(execRooms.Count == 2, $"the demo has two furnished director's offices ({execRooms.Count})");
        var shared = execRooms[1];
        var sharedDesks = s.Objects.Count(o => o.Kind == ObjKind.Desk && shared.Contains(o.X, o.Z));
        Check(sharedDesks >= 4, $"the designer puts a desk per board member in the directors' room ({sharedDesks})");
        Check(s.Offices == 1 + sharedDesks, "the CEO's office seats one, the directors' room one per desk");
        Check(s.BoardCount == 5 && s.Offices >= s.BoardCount, "the whole board fits in two rooms");
        var need = s.OfficeNeeds.First(x => x.key == "need_director_offices");
        Check(need.need == s.BoardCount, $"the checklist asks for director's desks for the board only, not for every manager ({need.need})");

        // ---------------- office teams ----------------
        Check(s.TeamCount == 5 && s.TeamSalaries > 0, "the office teams are on the payroll");
        var pay = s.SalariesPerMonth;
        s.Teams[Exec.Cfo] = 2;
        Check(s.SalariesPerMonth == pay + OfficeTeams.Defs[Exec.Cfo].salary, "a team member adds a salary");
        s.Teams[Exec.Cfo] = 1;
        Check(s.DeskNeed >= s.ManagerCount + s.SalesReps + s.TeamCount, "team members need an office desk");
        // teams grow with the company, one a day and only with a free desk
        var t = Quiet();
        t.Execs.Add(new ExecHire { Role = Exec.Cfo });
        Check(t.TeamTarget(Exec.Cfo) >= 1, $"with customers the CFO wants a finance clerk ({t.TeamTarget(Exec.Cfo)})");
        if (t.DeskNeed < t.Workplaces)
        {
            t.TeamsDay();
            Check(t.TeamOf(Exec.Cfo) == 1, "the CFO hires a finance clerk by himself");
        }
        var full = Quiet();
        full.Execs.Add(new ExecHire { Role = Exec.Cfo });
        full.SalesReps = Math.Max(0, full.Workplaces - full.DeskNeed + full.SalesReps);
        full.TeamsDay();
        Check(full.TeamOf(Exec.Cfo) == 0, "without a free desk the team waits");
        Check(full.TeamWaiting >= 1, "the waiting team member shows");
        t.DismissExec(Exec.Cfo);
        Check(t.TeamOf(Exec.Cfo) == 0, "a team leaves with its manager");
        Check(s.TeamTarget(Exec.Facility) == 0, "technical departments have their staff, not an office team");

        // ---------------- who sits where ----------------
        s.Hours = (new DateTime(2027, 6, 15, 8, 30, 0) - GameState.Epoch).TotalHours; // a Tuesday
        var sim = new Simulation(s);
        var people = sim.OfficePeople();
        var ceo = people.First(p => p.emp == Simulation.ExecEmpBase + (int)Exec.Ceo);
        var ceoDesk = s.Objects.First(o => o.Id == ceo.desk);
        Check(execRooms[0].Contains(ceoDesk.X, ceoDesk.Z), "the CEO sits in the first director's office");
        var board = people.Where(p => p.emp >= Simulation.ExecEmpBase && p.emp < Simulation.RepEmpBase && Org.IsBoard((Exec)(p.emp - Simulation.ExecEmpBase)) && p.emp != ceo.emp).ToList();
        Check(board.Count == 4 && board.All(p => s.Objects.First(o => o.Id == p.desk) is var d && shared.Contains(d.X, d.Z)), "the rest of the board shares the directors' room");
        Check(people.Count(p => p.emp >= Simulation.TeamEmpBase) == s.TeamCount, "every team member has an office desk");
        Check(people.Any(p => p.emp == 1), "the helpdesk colleague works at a desk too");
        Check(people.Select(p => p.desk).Distinct().Count() == people.Count, "nobody shares a desk on the same shift");

        // ---------------- a day at the office ----------------
        void Run(double hours) { for (var x = 0.0; x < hours; x += 0.05) { s.Hours += 0.05; sim.Tick(0.05); } }
        Run(0.2);
        var office = sim.Agents.Count(a => a.Desk != 0);
        Check(office >= 15, $"in the morning the office is full ({office} people)");
        var met = false;
        for (var i = 0; i < 80 && !met; i++) { Run(0.05); met = sim.Agents.Count(a => a.Desk != 0 && a.Phase is 3 or 4 && s.RoomAt(a.Goal.x, a.Goal.z, a.Floor)?.Type == RoomType.Meeting) >= 2; }
        Check(met, "colleagues meet in the meeting room");
        s.Hours = (new DateTime(2027, 6, 16, 11, 0, 0) - GameState.Epoch).TotalHours;
        sim = new Simulation(s);
        var lunch = 0;
        for (var i = 0; i < 60; i++) { Run(0.05); lunch = Math.Max(lunch, sim.Agents.Count(a => a.Desk != 0 && a.Phase == 4 && s.RoomAt((int)Math.Floor(a.X), (int)Math.Floor(a.Z), a.Floor)?.Type == RoomType.Canteen)); }
        Check(lunch >= 3, $"at lunch they sit in the canteen ({lunch})");

        // ---------------- day staff stay until the end of the afternoon ----------------
        var q = Quiet();
        var simq = new Simulation(q);
        var cleaner = new Employee { Id = 4242, Role = StaffRole.Cleaner, Shift = Shift.Day };
        q.Hours = (new DateTime(2027, 6, 15, 15, 30, 0) - GameState.Epoch).TotalHours;
        Check(simq.OnSite(cleaner), "day staff are still on site at half past three");
        q.Hours = (new DateTime(2027, 6, 15, 19, 0, 0) - GameState.Epoch).TotalHours;
        Check(!simq.OnSite(cleaner), "and gone in the evening");

        // ---------------- saves keep the teams ----------------
        SaveSystem.Save(s, "unit-test-office-model");
        var l = SaveSystem.Load("unit-test-office-model");
        Check(l != null && l.TeamCount == s.TeamCount && l.TeamOf(Exec.CustomerSuccess) == 1, "a save keeps the office teams");
    }
}
