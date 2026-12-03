using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;

namespace DatacenterArchitect.Tests;

/// <summary>Multi-site phase M4: visible disasters (flood, lightning, hall fire), their countermeasures, failover and the DR test.</summary>
public static partial class TestRunner
{
    static void DisasterTests()
    {
        // ---- lightning: the highest roof takes the strike; rods make it harmless ----
        var s = Quiet();
        s.Objects.RemoveAll(o => o.Kind == ObjKind.WindTurbine);
        var dc = s.Buildings.First(b => b.Kind == BuildingKind.Datacenter && b.Stage == Stage.Done);
        dc.Floors = 4;
        var d = s.StartDisaster(DisasterKind.Lightning, new Random(1));
        Check(d.Building == dc.Id && !d.Mitigated && d.Findings.Contains("find_no_rods"), "lightning strikes the highest building; without rods it is not harmless");
        Check(d.RacksBroken > 0 && d.RacksBroken <= 12, $"overvoltage takes out one row of racks ({d.RacksBroken})");
        var brokenRow = s.Objects.Where(o => o.Kind == ObjKind.Rack && o.Broken).ToList();
        Check(brokenRow.Select(o => o.Z).Distinct().Count() == 1, "all in the same row");
        Check(d.Damage > 0 && s.Disasters.Contains(d), "the strike is recorded with its damage");
        foreach (var o in brokenRow) o.Broken = false;
        s.InvalidateInfra();
        var money = s.Money;
        Check(s.Protect(dc, true) == null && dc.LightningRods && s.Money == money - GameState.RodsCost(dc), "fit lightning rods on the datacenter");
        Check(s.CanProtect(dc, true) == "msg_max_level", "once is enough");
        d.Over = true;
        var d2 = s.StartDisaster(DisasterKind.Lightning, new Random(2));
        Check(d2.Mitigated && d2.RacksBroken == 0 && d2.DevicesBroken == 0 && d2.Findings.Contains("find_rods_held"), "with rods the strike goes to earth: nothing breaks");

        // ---- flood: wadis keep the water low, sills and barriers keep it out ----
        var f = Quiet();
        var fl = f.StartDisaster(DisasterKind.Flood, new Random(3));
        Check(fl.Depth > GameState.DoorSill && fl.Halls.Count > 0 && !fl.Mitigated, $"a flood without wadis or barriers runs into the ground-floor halls ({fl.Depth:0.00} m)");
        Check(fl.Halls.All(id => f.Suppressed(f.Rooms.First(r => r.Id == id))), "a flooded hall is out of service");
        Check(f.Infra.Down.Count > 0, "its racks go down");
        var g = Quiet();
        foreach (var b in g.Buildings.Where(b => b.Stage == Stage.Done)) { b.FloodGuard = true; }
        var gl = g.StartDisaster(DisasterKind.Flood, new Random(3));
        Check(gl.Mitigated && gl.Halls.Count == 0 && gl.Wet.Count == 0, "with sills and barriers at every door the water stays outside");
        var w = Quiet();
        for (var i = 0; i < 40; i++) w.Objects.Add(new PlacedObject { Id = w.NextId++, Kind = ObjKind.Wadi, X = 0, Z = 0, Status = ObjStatus.Live });
        Check(w.WadiCover >= 1, "enough wadis take all the run-off");
        var wl = w.StartDisaster(DisasterKind.Flood, new Random(3));
        Check(wl.Depth < GameState.DoorSill && wl.Halls.Count == 0 && wl.Findings.Contains("find_wadis_helped"), $"wadis keep the water below the door sills ({wl.Depth:0.00} m)");
        Check(f.GuardCost(f.Buildings.First()) > 0, "flood barriers cost money per door");

        // ---- fire in a hall: gas suppression or days without the hall ----
        var h = Quiet();
        var hall = h.Rooms.First(r => r.Type == RoomType.DataHall && r.Stage == Stage.Done);
        var fire = h.StartDisaster(DisasterKind.HallFire, new Random(4), hall);
        var ev = h.ActiveEvents.First(e => e.Kind == EventKind.FireAlarm && e.Target == hall.Id);
        Check(!fire.Mitigated && ev.EndHour - ev.StartHour >= 36 && fire.RacksBroken >= 2 && fire.Findings.Contains("find_no_gas"), "without gas: sprinklers and the fire brigade, the hall is out for days");
        var k = Quiet();
        var khall = k.Rooms.First(r => r.Type == RoomType.DataHall && r.Stage == Stage.Done);
        Check(k.CanGas(khall) == null && k.InstallGas(khall) == null && khall.Upgrade == 3, "order gas suppression for the hall");
        Check(k.CanGas(khall) == "msg_max_level", "not twice");
        k.UpdateInfra(GameState.GasHours + 1);
        Check(khall.GasSuppression && khall.Upgrade == 0, "the fitters finish the gas installation");
        var kf = k.StartDisaster(DisasterKind.HallFire, new Random(4), khall);
        var kev = k.ActiveEvents.First(e => e.Kind == EventKind.FireAlarm && e.Target == khall.Id);
        Check(kf.Mitigated && kev.EndHour - kev.StartHour <= 6 && kf.RacksBroken <= 2 && kf.Damage < fire.Damage, "with gas the fire is out in a minute: a few hours to vent, far less damage");
        var (fl2, _, _) = k.Readiness();
        Check(k.Readiness().fire > 0, $"readiness counts halls with gas ({fl2:0.00})");

        // ---- failover: a geo customer runs on at the partner campus ----
        var (c2, ams, mid) = TwoCampuses("middenmeer");
        if (!ams.Has(Exec.Network)) ams.Execs.Add(new ExecHire { Role = Exec.Network });
        ams.Options.Creative = true; ams.Options.CreativeOptions = new CreativeOptions { InstantBuild = true };
        ams.Researched.Add("net_dwdm"); ams.Researched.Add("net_darkfiber");
        ams.OrderLink(ams, mid, LinkKind.OwnRoute, 0, out _);
        ams.OrderLink(ams, mid, LinkKind.DarkFiber, 0, out _);
        ams.Options.Creative = false; ams.Options.CreativeOptions = new CreativeOptions();
        var bank = new Deal { Id = ams.NextId++, Name = "Bank", Type = CustomerType.Smb, Product = Product.Rack, Racks = 2, State = DealState.Lead, Months = 12, Monthly = 20_000, Geo = GeoKind.ActiveActive, ExpiresDay = ams.Day + 30 };
        ams.Deals.Add(bank);
        Check(ams.Sign(bank) == null && ams.GeoCarried(bank), "an active-active bank with its copy in Middenmeer");
        var rack = ams.Objects.First(o => o.Id == bank.RackIds[0]);
        var bankHall = ams.Rooms.First(r => r.Type == RoomType.DataHall && r.Floor == rack.Floor && r.Contains(rack.X, rack.Z));
        var af = ams.StartDisaster(DisasterKind.HallFire, new Random(5), bankHall);
        Check(af.AaCustomers == 1 && af.Partner == mid.CampusId && af.Gbps > 0, $"the fire moves the bank to the partner campus ({af.Gbps:0.#} Gbit/s)");
        Check(ams.ActiveDisaster == af && ams.NoPenalty(bank), "while it burns, the bank pays no SLA penalty");
        Check(af.PlainRacks >= 0 && (af.PlainRacks == 0 || af.Findings.Any(x => x.StartsWith("find_plain"))), "racks without a copy elsewhere are named in the report");
        ams.Hours = af.EndHour + 0.1; ams.UpdateInfra(0.1);
        Check(af.Over && ams.ActiveDisaster == null, "the incident is over when the fire brigade leaves");

        // ---- DR test: on a quiet Sunday the NOC moves a hall to the partner and back ----
        Check(GameState.DrillSunday(new DateTime(2027, 1, 3)) && !GameState.DrillSunday(new DateTime(2027, 1, 10)) && !GameState.DrillSunday(new DateTime(2027, 2, 7)), "the first Sunday of a quarter");
        ams.Staff.RemoveAll(e => e.Role == StaffRole.Noc);
        var downBefore = ams.Infra.Down.Count; var events = ams.ActiveEvents.Count;
        var drill = ams.StartDrill(true);
        Check(drill.Drill && drill.AaCustomers == 1 && drill.Partner == mid.CampusId && ams.LastDrill >= 0, "the DR test moves the bank's hall to Middenmeer");
        Check(drill.Findings.Contains("find_drill_no_noc") && !drill.Mitigated, "without a NOC team the report has a finding");
        ams.InvalidateInfra();
        Check(ams.Infra.Down.Count == downBefore && ams.ActiveEvents.Count == events, "a test takes nothing down");
        var single = Quiet();
        var sd = single.StartDrill(true);
        Check(sd.Findings.Contains("find_drill_no_partner") && sd.GeoRacks == 0, "one campus: nothing to fail over to");
        // customers with a standby site ask for a test when there was none for months
        var ask = Quiet();
        ask.Deals.Add(new Deal { Id = ask.NextId++, Name = "Gov", Type = CustomerType.Government, Product = Product.Rack, Racks = 1, State = DealState.Active, Geo = GeoKind.ActivePassive, Satisfaction = 80 });
        ask.Options.Disasters = true;
        ask.ClearNotes();
        typeof(GameState).GetMethod("DrillDay", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(ask, new object[] { 200 });
        Check(ask.Notes.Any(n => n.key == "msg_dr_ask") && ask.Deals.Last().Satisfaction < 80, "DR customers ask for a test when none was done");
        ask.SetDrills(true);
        Check(ask.DrDrills, "turn on the quarterly DR test");

        // ---- the daily roll only with disasters switched on ----
        var q = Quiet();
        for (var i = 0; i < 400; i++) q.Advance(24);
        Check(q.Disasters.Count == 0, "no disasters with the new-game switch off");

        // ---- save and load ----
        SaveSystem.Save(c2, "unit-test-disasters");
        var back = SaveSystem.LoadCompany("unit-test-disasters");
        Check(back != null && back.Hq.Disasters.Count == 2 && back.Hq.Disasters.Any(x => x.Drill) && back.Hq.LastDrill >= 0, "save and load keep the incident reports");
        SaveSystem.Delete("unit-test-disasters");
        var bs = Quiet(); var bb = bs.Buildings.First(); bb.LightningRods = true; bb.FloodGuard = true;
        bs.Rooms.First(r => r.Type == RoomType.DataHall).GasSuppression = true;
        SaveSystem.Save(bs, "unit-test-disasters2");
        var b2 = SaveSystem.Load("unit-test-disasters2");
        Check(b2.Buildings.First().LightningRods && b2.Buildings.First().FloodGuard && b2.Rooms.First(r => r.Type == RoomType.DataHall).GasSuppression, "rods, barriers and gas are saved");
        SaveSystem.Delete("unit-test-disasters2");
    }
}
