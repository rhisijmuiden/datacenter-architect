using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;

namespace DatacenterArchitect.Tests;

/// <summary>Round Z1: the inspector's visit (route, findings, flags, fixes, reward), Tier IV, the viewing gallery and tours.</summary>
public static partial class TestRunner
{
    static void AuditTourTests()
    {
        // ---- every finding has a text in both languages and a way to fix it ----
        foreach (var k in Enum.GetValues<FindingKind>())
        {
            var f = new Finding { Kind = k };
            Check(Loc.Has(f.Key), $"finding {k} has a text ({f.Key})");
            Check(GameState.FixOf(f).fix != FindingFix.None, $"finding {k} has a fix");
        }

        // ---- Tier IV: needs Tier III first and 2N everywhere ----
        var s = Quiet();
        Check(CertCatalog.Defs.ContainsKey(CertKind.TierIV), "there is a Tier IV certificate");
        var t4 = s.CertChecks(CertKind.TierIV);
        Check(t4.Any(r => r.Key == "cert_req_tier3" && r.Status == ReqStatus.Fail), "Tier IV asks for Tier III first");
        Check(t4.Any(r => r.Key == "cert_req_2n") && t4.Any(r => r.Key == "cert_req_entries") && t4.Any(r => r.Key == "cert_req_cool_n1"), "and for 2N halls, N+1 cooling and two fibre entries");

        // ---- the visit: route from the lobby, findings written down per stop ----
        if (!s.Has(Exec.Compliance)) s.Execs.Add(new ExecHire { Role = Exec.Compliance });
        s.Money = 10_000_000;
        Check(s.RequestAudit(CertKind.TierIII) == null, "ask for a Tier III audit");
        var cert = s.Cert(CertKind.TierIII);
        Check(cert.VisitHour > s.Hours, "the inspector's visit is planned");
        var when = GameState.Epoch.AddHours(cert.VisitHour);
        Check(when.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && Math.Abs(when.TimeOfDay.TotalHours - 9.5) < 0.01, $"on a weekday at 09:30 ({when:ddd HH:mm})");
        Check(cert.VisitHour / 24 < cert.AuditEnds, "before the audit ends");
        cert.VisitHour = 0;
        // make sure there is something to find: a worn UPS
        var ups = s.Objects.First(o => o.Kind == ObjKind.Ups && o.Status == ObjStatus.Live);
        ups.Wear = 75;
        var v = s.StartVisit(CertKind.TierIII);
        Check(s.ActiveVisit == v && !v.Done, "the inspector is on site");
        var lobby = s.Lobbies.First();
        Check(v.Stops.Count > 1 && v.Stops[0].Room == lobby.Id, "the route starts at the lobby");
        Check(v.Stops.Count <= 10, $"and has at most ten stops ({v.Stops.Count})");
        Check(v.Findings.All(f => f.Stop >= 0 && f.Stop < v.Stops.Count), "every finding belongs to a stop of the route");
        var worn = v.Findings.FirstOrDefault(f => f.Kind == FindingKind.Worn && f.Obj == ups.Id);
        Check(worn != null && !worn.Major, "a worn UPS is a minor finding");
        Check(v.Findings.All(f => !f.Seen), "nothing is written down before he gets there");
        s.ReachStop(v, worn.Stop);
        Check(worn.Seen && s.FlagPlace(worn) is { } fp && fp.f == ups.Floor, "at its stop the finding is written down and gets a flag beside the UPS");
        s.FinishVisit(v);
        Check(v.Done && v.Findings.All(f => f.Seen) && s.ActiveVisit == null, "the report covers everything");
        var reward = s.AuditReward(CertKind.TierIII);
        Check(reward < CertCatalog.Defs[CertKind.TierIII].Reputation, $"open minor findings cost reputation ({reward:0.0})");
        // fixing it: the flag comes down the next day
        ups.Wear = 0;
        s.RefreshFindings();
        Check(worn.Fixed && s.Notes.Any(n => n.key == "msg_finding_fixed"), "a serviced UPS closes the finding");
        Check(s.AuditReward(CertKind.TierIII) > reward, "a closed finding gives the reputation back");

        // ---- the viewing gallery: glass onto the hall, visitors never inside ----
        var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
        g.Options.Events = false; g.Options.Disasters = false;
        g.AddBuilding(BuildingKind.Datacenter, 4, 4, 24, 20, 1);
        g.AddRoom(RoomType.DataHall, 4, 4, 24, 10, 0);
        g.AddRoom(RoomType.Gallery, 4, 14, 24, 2, 0);
        g.AddRoom(RoomType.Reception, 4, 16, 12, 8, 0);
        g.AddDoor(DoorType.Double, 8, 24, 1, 0);
        g.AddDoor(DoorType.Double, 10, 16, 1, 0);
        var gal = g.Rooms.First(r => r.Type == RoomType.Gallery);
        var hall = g.Rooms.First(r => r.Type == RoomType.DataHall);
        Check(gal.Stage == Stage.Done && g.Galleries.Contains(gal), "the gallery is built");
        var glass = g.GalleryGlass(gal);
        Check(glass.Count == 24 && glass.All(e => e.seen == hall), $"its whole wall onto the hall is glass ({glass.Count} m)");
        Check(g.GallerySpots(gal).Count > 10, "with places to stand and look");
        Check(g.In(gal, ObjKind.InfoStand).Any(), "it furnishes itself with an info stand");
        Check(g.CanTour(TourKind.School) == null && g.CanTour(TourKind.Carrier) == "tour_need_mmr", "school classes can come; carriers need an MMR");
        g.SetToursOff(true);
        Check(g.CanTour(TourKind.School) == "tour_off" && g.ToursPerWeek(TourKind.School) == 0, "closed for tours: nobody comes");
        g.SetToursOff(false);
        Check(g.ToursPerWeek(TourKind.School) >= 1, "at least one class a week");

        // a class walks the tour: lobby, gallery, out again, never in the hall
        var rep = g.Reputation;
        var start = Math.Floor(g.Hours / 24) * 24 + 34;   // tomorrow 10:00
        g.Hours = start - 0.5;
        g.Tours.Add(new Tour { Id = g.NextTourId++, Kind = TourKind.School, Hour = start, Size = 12, Who = "De Regenboog" });
        var sim = new Simulation(g);
        bool inGallery = false, inHall = false, grouped = false;
        for (var tt = 0.0; tt < GameState.TourHours + 1.5; tt += 0.05)
        {
            g.Advance(0.05); sim.Tick(0.05);
            if (sim.Groups.Count > 0) grouped = true;
            if (sim.Groups.Count > 0 && System.Environment.GetEnvironmentVariable("DCA_DEBUG") != null) Godot.GD.Print($"{tt:0.00} phase {sim.Groups[0].Phase} next {sim.Groups[0].Next} lead {sim.Groups[0].Lead.X:0.0},{sim.Groups[0].Lead.Z:0.0}");
            foreach (var a in sim.Agents.Where(a => a.Role == Role.Guest))
            {
                var (cx, cz) = ((int)Math.Floor(a.X), (int)Math.Floor(a.Z));
                if (a.Floor == 0 && gal.Contains(cx, cz)) inGallery = true;
                if (a.Floor == 0 && hall.Contains(cx, cz)) inHall = true;
            }
        }
        Check(grouped, "the class arrives as a group with a guide");
        Check(inGallery, "they look into the hall from the gallery");
        Check(!inHall, "and never set foot in the hall");
        Check(sim.Groups.Count == 0 && !sim.Agents.Any(a => a.Role == Role.Guest), "after the tour everybody has gone home: " +
            string.Join(" ", sim.Groups.Select(x => $"phase {x.Phase} next {x.Next}/{x.Stops.Count} lead {x.Lead.X:0.0},{x.Lead.Z:0.0} moving {x.Lead.Moving} exit {x.Exit} way {x.Lead.WayI}/{x.Lead.Way.Count} {string.Join(";", x.Lead.Way.Select(p => p.ToString()))} speed {x.Lead.Speed}")) + " | " + string.Join(" ", sim.Agents.Where(a => a.Role == Role.Guest).Take(5).Select(a => $"{a.X:0.0},{a.Z:0.0} ph{a.Phase}")));
        var done = g.Tours.Last();
        Check(done.Applied && done.Done && g.Reputation > rep, $"the tour brought reputation ({done.Result} {done.ResultArg})");

        // ---- the weekly plan uses its own random stream: same week, same plan ----
        var p1 = Quiet(); var p2 = Quiet();
        Check(p1.Tours.Count == p2.Tours.Count, "tours are planned deterministically");
    }
}
