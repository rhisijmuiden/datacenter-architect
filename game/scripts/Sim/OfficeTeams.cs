using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>
/// Office teams (Reinder, office model): every director or manager in the office builds up a small team of their own as
/// the company grows: finance clerks for the CFO, HR advisors, account managers for customer success, a lawyer, buyers,
/// planners and so on. No micromanagement: the manager hires one person a day while the team is below its target and a
/// desk is free, and lets people go when the company shrinks. Team members cost a salary, work at an office desk and walk
/// around the office like everyone else. The technical departments already have their staff (see Staffing).
/// </summary>
public static class OfficeTeams
{
    /// <summary>Team member per manager: text key (singular title) and monthly salary.</summary>
    public static readonly Dictionary<Exec, (string key, long salary)> Defs = new()
    {
        [Exec.Ceo] = ("team_ceo", 3600),
        [Exec.Cfo] = ("team_cfo", 4000),
        [Exec.Hr] = ("team_hr", 3900),
        [Exec.Sales] = ("team_sales", 3700),
        [Exec.Legal] = ("team_legal", 5200),
        [Exec.CustomerSuccess] = ("team_cs", 4100),
        [Exec.Procurement] = ("team_procurement", 4200),
        [Exec.Operations] = ("team_ops", 4300),
        [Exec.ProjectManager] = ("team_pm", 4500),
        [Exec.Marketing] = ("team_marketing", 3900),
        [Exec.Compliance] = ("team_compliance", 4600),
        [Exec.OfficeManager] = ("team_office", 3200),
        [Exec.International] = ("team_international", 4800),
        [Exec.Sustainability] = ("team_sustainability", 4200),
    };

    public const int MaxPerTeam = 4;
}

public partial class GameState
{
    /// <summary>Team size per manager (only managers that are hired; grandfathered roles have no team).</summary>
    public Dictionary<Exec, int> Teams { get; set; } = new();

    public int TeamOf(Exec e) => Teams != null && Teams.TryGetValue(e, out var n) ? n : 0;
    [JsonIgnore] public int TeamCount => Teams?.Values.Sum() ?? 0;
    [JsonIgnore] public long TeamSalaries => Teams?.Sum(t => OfficeTeams.Defs.TryGetValue(t.Key, out var d) ? d.salary * t.Value : 0) ?? 0;

    /// <summary>The team size a manager aims for, from the size of the company.</summary>
    public int TeamTarget(Exec e)
    {
        if (Hire(e) == null || !OfficeTeams.Defs.ContainsKey(e)) return 0;
        var active = Deals.Count(d => d.State == DealState.Active);
        var people = Staff.Count + Execs.Count + SalesReps + TeamCount;
        var racks = LiveRacks;
        static int Steps(double v, params double[] at) => at.Count(x => v >= x);
        var n = e switch
        {
            Exec.Ceo => Steps(people, 20),
            Exec.Cfo => Steps(active, 3, 12, 35),
            Exec.Hr => Steps(Staff.Count, 10, 30, 60),
            Exec.Sales => Steps(active, 8, 25),
            Exec.Legal => Steps(active, 10, 40),
            Exec.CustomerSuccess => Steps(active, 5, 15, 30, 50),
            Exec.Procurement => Steps(racks, 150, 600),
            Exec.Operations => Steps(racks, 100, 400),
            Exec.ProjectManager => Steps(racks, 60, 300),
            Exec.Marketing => Steps(active, 5, 25),
            Exec.Compliance => Steps(active, 10, 30),
            Exec.OfficeManager => Steps(people, 30, 70),
            Exec.International => Steps(racks, 200, 800),
            Exec.Sustainability => Steps(racks, 150),
            _ => 0,
        };
        return Math.Min(n, OfficeTeams.MaxPerTeam);
    }

    /// <summary>Once a day each manager hires one team member while below target and a desk is free, or lets one go when above.</summary>
    public void TeamsDay()
    {
        Teams ??= new();
        foreach (var k in Teams.Keys.Where(k => Hire(k) == null).ToList()) Teams.Remove(k);
        foreach (var e in Org.Chart)
        {
            if (!OfficeTeams.Defs.ContainsKey(e)) continue;
            var have = TeamOf(e);
            var want = TeamTarget(e);
            if (have > want) { Teams[e] = have - 1; if (Teams[e] == 0) Teams.Remove(e); continue; }
            if (have < want && DeskNeed < Workplaces)
            {
                Teams[e] = have + 1;
                Log("ev_team_hired", OfficeTeams.Defs[e].key);
            }
        }
    }

    /// <summary>Team members still waiting for a desk (the managers' targets that are not reached).</summary>
    [JsonIgnore] public int TeamWaiting => Org.Chart.Sum(e => Math.Max(0, TeamTarget(e) - TeamOf(e)));
}
