using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>What an auditor can write down (round Z1). Only things the game already knows about.</summary>
public enum FindingKind
{
    // redundancy (Tier III / IV)
    UpsN1, GenN1, HallAB, Carriers, Ups2N, Gen2N, Hall2N, HallCooling, Entries, NoTier3,
    // security (ISO, PCI, government)
    SecurityLow, NoSecurityMgr, NoIdCheck, NoEscort, NoMantrap, NoOfficeHours, NoIso, BadgeDoors, NoCamera,
    // housekeeping: minor findings that do not fail the audit but cost part of the reward
    Aged, Worn, Broken, NoGenTest, FireCheck, PortsFull,
    // green labels
    Green,
    // round Z2: old disks left the site whole (no shredder)
    DataWipe,
}

/// <summary>What the "Fix" button of a finding does.</summary>
public enum FindingFix { None, Place, Replace, Doors, Staff, Security, PowerTree, Network, Certs, Energy }

/// <summary>One finding of an auditor: what, where (room and/or device), major or minor, and whether it is fixed since.</summary>
public class Finding
{
    public FindingKind Kind { get; set; }
    /// <summary>Major findings fail the audit when they are still open at the end; minor ones only cost reputation.</summary>
    public bool Major { get; set; }
    /// <summary>Argument for the text (hall code, device name key, number).</summary>
    public string Arg { get; set; } = "";
    public int Room { get; set; }
    public int Obj { get; set; }
    /// <summary>The stop of the inspector's route where it is written down.</summary>
    public int Stop { get; set; }
    /// <summary>The inspector has been at its stop: the red flag stands in the world.</summary>
    public bool Seen { get; set; }
    public bool Fixed { get; set; }
    public double FixedDay { get; set; }
    [JsonIgnore] public string Id => $"{Kind}:{Room}:{Obj}";
    [JsonIgnore] public string Key => "find_" + Kind.ToString().ToLowerInvariant();
}

/// <summary>A point of the inspector's route: a room to walk into or a device to stand next to.</summary>
public class AuditStop
{
    public int Room { get; set; }
    public int Obj { get; set; }
}

/// <summary>
/// The day the inspector comes by (sketch board 08): he arrives in a grey car, checks in at the lobby, gets a visitor pass
/// and walks a route along the rooms of the certificate with a compliance officer of yours. Every stop he writes on his
/// clipboard; what he finds gets a red flag in the world. The findings are known from the start (they come from the state
/// of the site), the walk only shows them one by one.
/// </summary>
public class AuditVisit
{
    public int Id { get; set; }
    public CertKind Cert { get; set; }
    /// <summary>Game hour the inspector arrives.</summary>
    public double Hour { get; set; }
    /// <summary>The yearly surveillance check rather than the (first or renewal) audit.</summary>
    public bool Surveillance { get; set; }
    public bool Done { get; set; }
    public double DoneHour { get; set; }
    public List<AuditStop> Stops { get; set; } = new();
    public List<Finding> Findings { get; set; } = new();
    /// <summary>Stops the inspector has checked.</summary>
    public int Reached { get; set; }
    [JsonIgnore] public int Open => Findings.Count(f => !f.Fixed);
    [JsonIgnore] public int OpenMajor => Findings.Count(f => !f.Fixed && f.Major);
}

public partial class GameState
{
    /// <summary>Inspector visits, newest last; the last <see cref="MaxVisits"/> are kept as reports.</summary>
    public List<AuditVisit> Audits { get; set; } = new();
    public int NextAuditId { get; set; } = 1;
    public const int MaxVisits = 10;
    /// <summary>At most this long (game hours) for a visit; then it is written up even when the walk did not finish.</summary>
    public const double VisitHours = 6;
    /// <summary>Share of a certificate's reputation each open minor finding costs at the end of an audit (at most 60%).</summary>
    public const double MinorCost = 0.15;

    /// <summary>The newest visit for a certificate.</summary>
    public AuditVisit LastVisit(CertKind k) => Audits.LastOrDefault(v => v.Cert == k);
    /// <summary>The visit that is going on now (inspector on site), if any.</summary>
    [JsonIgnore] public AuditVisit ActiveVisit => Audits.FirstOrDefault(v => !v.Done && Hours >= v.Hour);

    /// <summary>
    /// Plan the inspector's day during an audit: the first weekday at 09:30 at least two days from now that still lies
    /// two days before the audit ends (short audits: the next morning). Nothing when the audit is instant.
    /// </summary>
    void ScheduleVisit(Certificate c, double endDay)
    {
        c.VisitHour = 0;
        if (endDay - Day < 1.5) return;
        var day = Math.Floor(Day) + (endDay - Day >= 5 ? 2 : 1);
        for (var i = 0; i < 7; i++)
        {
            var d = Epoch.AddDays(day);
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && day + 0.4 < endDay) break;
            day++;
        }
        c.VisitHour = day * 24 + 9.5;
    }

    /// <summary>Visits that start, walks that run too long, every hour of game time (cheap: a few lists).</summary>
    void VisitsTick()
    {
        foreach (var c in Certs)
            if (c.VisitHour > 0 && Hours >= c.VisitHour)
            {
                var surveillance = c.AuditEnds <= 0;
                c.VisitHour = 0;
                StartVisit(c.Kind, surveillance);
            }
        foreach (var v in Audits.Where(v => !v.Done && Hours >= v.Hour + VisitHours).ToList()) FinishVisit(v);
        ToursTick();
    }

    /// <summary>The inspector arrives: the findings are fixed now, and the route through the site.</summary>
    public AuditVisit StartVisit(CertKind k, bool surveillance = false)
    {
        var v = new AuditVisit { Id = NextAuditId++, Cert = k, Hour = Hours, Surveillance = surveillance };
        v.Findings = AuditFindings(k);
        v.Stops = AuditRoute(k, v.Findings);
        Audits.Add(v);
        while (Audits.Count > MaxVisits) Audits.RemoveAt(0);
        var lobby = Lobbies.FirstOrDefault();
        if (lobby != null) Note("msg_inspector_arrives", CertCatalog.Defs[k].Key, NotePlace.Of(lobby));
        else Notes.Add(("msg_inspector_arrives", CertCatalog.Defs[k].Key));
        // a campus nobody looks at has no people walking: the findings are all there at once
        if (Company != null && Company.Current != this) FinishVisit(v);
        Touch(false);
        return v;
    }

    /// <summary>The walk is over (or took too long): every finding is on paper and the report goes out.</summary>
    public void FinishVisit(AuditVisit v)
    {
        if (v.Done) return;
        v.Done = true; v.DoneHour = Hours;
        v.Reached = v.Stops.Count;
        foreach (var f in v.Findings) f.Seen = true;
        var key = CertCatalog.Defs[v.Cert].Key;
        if (v.Findings.Count == 0) Notes.Add(("msg_audit_clean", key));
        else Notes.Add((v.OpenMajor > 0 ? "msg_audit_findings_major" : "msg_audit_findings", $"{key}¦{v.Findings.Count}¦{v.OpenMajor}"));
        Log("ev_audit_visit", key);
        Touch(false);
    }

    /// <summary>The inspector checked the next stop of his route (called by the walk in the simulation).</summary>
    public void ReachStop(AuditVisit v, int stop)
    {
        if (v.Done) return;
        v.Reached = Math.Max(v.Reached, stop + 1);
        foreach (var f in v.Findings.Where(f => f.Stop == stop)) f.Seen = true;
    }

    /// <summary>Once a day: findings whose cause is gone are fixed; the flag comes down.</summary>
    public void RefreshFindings()
    {
        foreach (var k in Audits.Select(v => v.Cert).Distinct().ToList())
        {
            var v = LastVisit(k);
            if (v == null || v.Findings.All(f => f.Fixed)) continue;
            var now = AuditFindings(k).Select(f => f.Id).ToHashSet();
            foreach (var f in v.Findings.Where(f => !f.Fixed && !now.Contains(f.Id)))
            {
                f.Fixed = true; f.FixedDay = Day;
                if (f.Seen) Notes.Add(("msg_finding_fixed", $"{f.Key}¦{f.Arg}"));
            }
        }
    }

    /// <summary>Reputation an audit earns: the certificate's reward, less a share per open minor finding of the last visit.</summary>
    public double AuditReward(CertKind k)
    {
        var def = CertCatalog.Defs[k];
        var v = LastVisit(k);
        var open = v == null ? 0 : v.Findings.Count(f => !f.Fixed && !f.Major);
        return def.Reputation * Math.Max(0.4, 1 - MinorCost * open);
    }

    // ---------------- what the inspector finds ----------------

    PlacedObject FirstLive(params ObjKind[] kinds) => Objects.Where(o => kinds.Contains(o.Kind) && o.Status == ObjStatus.Live && !IsPlanned(o)).OrderBy(o => o.Id).FirstOrDefault();
    Room FirstRoom(params RoomType[] types) => Rooms.Where(r => types.Contains(r.Type) && r.Stage == Stage.Done && !IsPlanned(r)).OrderBy(r => r.Id).FirstOrDefault();

    static Finding Find(FindingKind k, bool major, string arg = "", Room room = null, PlacedObject obj = null) =>
        new() { Kind = k, Major = major, Arg = arg ?? "", Room = room?.Id ?? 0, Obj = obj?.Id ?? 0 };

    /// <summary>
    /// Everything an auditor of this certificate would write down now. Major findings are the failing checks of
    /// <see cref="CertChecks"/>, pinned to a place where possible (per hall, per door); minor findings are housekeeping:
    /// aged or worn equipment, broken devices, no generator test runs, no fire safety rounds, halls with nearly full ports.
    /// </summary>
    public List<Finding> AuditFindings(CertKind k)
    {
        var list = new List<Finding>();
        var checks = CertChecks(k);
        bool Fails(string key) => checks.Any(r => r.Key == key && r.Status == ReqStatus.Fail);
        var secRoom = FirstRoom(RoomType.Security) ?? Lobbies.FirstOrDefault();
        var mmr = FirstRoom(RoomType.MeetMe);
        switch (k)
        {
            case CertKind.TierIII:
            case CertKind.TierIV:
            {
                var inf = Infra;
                var t4 = k == CertKind.TierIV;
                if (t4 && Fails("cert_req_tier3")) list.Add(Find(FindingKind.NoTier3, true));
                if (Fails("cert_req_ups")) list.Add(Find(t4 ? FindingKind.Ups2N : FindingKind.UpsN1, true, inf.Link(PowerLink.Ups).Redundancy, FirstRoom(RoomType.UpsRoom), FirstLive(ObjKind.Ups)));
                if (Fails("cert_req_gen")) list.Add(Find(t4 ? FindingKind.Gen2N : FindingKind.GenN1, true, inf.GenRedundancy, null, FirstLive(ObjKind.Generator)));
                if (!Creative.NoPowerLimit)
                    foreach (var h in inf.Halls.Where(h => h.LiveRacks > 0 && h.Room != null))
                    {
                        if (!h.AB) list.Add(Find(FindingKind.HallAB, true, HallCode(h.Room), h.Room));
                        else if (t4 && h.Redundancy != "2N") list.Add(Find(FindingKind.Hall2N, true, HallCode(h.Room), h.Room));
                    }
                if (t4)
                    foreach (var h in inf.Halls.Where(h => h.LiveRacks > 0 && h.Room != null))
                        if (HallReport.Build(this, h.Room).CoolLevel is not (HallLevel.NPlus1 or HallLevel.TwoN))
                            list.Add(Find(FindingKind.HallCooling, true, HallCode(h.Room), h.Room));
                if (Fails("cert_req_carriers")) list.Add(Find(FindingKind.Carriers, true, Net.Carriers.Count(c => c.Up && !c.Def.Ix).ToString(), mmr));
                if (t4 && Fails("cert_req_entries")) list.Add(Find(FindingKind.Entries, true, "", mmr, FirstLive(ObjKind.FiberPit)));
                Housekeeping(list, true);
                break;
            }
            case CertKind.Iso27001:
            case CertKind.Pci:
            case CertKind.Government:
            {
                if (Fails("cert_req_security")) list.Add(Find(FindingKind.SecurityLow, true, SecurityLevel.ToString(), secRoom));
                if (Fails("cert_req_security_mgr")) list.Add(Find(FindingKind.NoSecurityMgr, true));
                if (Fails("cert_req_id_check")) list.Add(Find(FindingKind.NoIdCheck, true, "", Lobbies.FirstOrDefault()));
                if (Fails("cert_req_escort")) list.Add(Find(FindingKind.NoEscort, true, "", Lobbies.FirstOrDefault()));
                if (Fails("cert_req_iso")) list.Add(Find(FindingKind.NoIso, true));
                if (Fails("cert_req_mantrap")) list.Add(Find(FindingKind.NoMantrap, true, "", Lobbies.FirstOrDefault()));
                if (Fails("cert_req_office_hours")) list.Add(Find(FindingKind.NoOfficeHours, true));
                // per hall and MMR: badge readers on every door (major for PCI and government), a dome camera (minor)
                foreach (var r in SecureRooms.OrderBy(r => r.Id))
                {
                    var name = r.Type == RoomType.DataHall ? HallCode(r) : "MMR";
                    var ds = DoorsOf(r).ToList();
                    if (ds.Count > 0 && !ds.All(d => Secure(d.Type))) list.Add(Find(FindingKind.BadgeDoors, k != CertKind.Iso27001, name, r));
                    if (!Objects.Any(o => o.Kind == ObjKind.CameraDome && o.Floor == r.Floor && r.Contains(o.X, o.Z))) list.Add(Find(FindingKind.NoCamera, false, name, r));
                }
                Housekeeping(list, false);
                break;
            }
            case CertKind.Green:
            case CertKind.GreenGold:
                foreach (var r in checks.Where(r => r.Status == ReqStatus.Fail))
                    list.Add(Find(FindingKind.Green, true, r.Key, null, FirstLive(ObjKind.SolarPanel, ObjKind.WindTurbine, ObjKind.BatteryContainer)));
                foreach (var o in Objects.Where(o => o.Broken && o.Kind is ObjKind.SolarPanel or ObjKind.WindTurbine or ObjKind.BatteryContainer).Take(3))
                    list.Add(Find(FindingKind.Broken, false, o.Def.NameKey, RoomAt(o.X, o.Z, o.Floor), o));
                break;
        }
        // one finding per kind and place
        return list.GroupBy(f => f.Id).Select(g => g.First()).ToList();
    }

    /// <summary>Minor findings: aged, worn or broken power and cooling kit, untested generators, no fire safety rounds, ports nearly full.</summary>
    void Housekeeping(List<Finding> list, bool tier)
    {
        if (tier)
        {
            var kit = Objects.Where(o => o.Status == ObjStatus.Live && !IsPlanned(o) && Staffing.WearRate(o.Kind) > 0
                                         && o.Kind is not (ObjKind.Rack or ObjKind.SolarPanel or ObjKind.WindTurbine)).OrderBy(o => o.Id).ToList();
            foreach (var o in kit.Where(o => o.Broken).Take(3)) list.Add(Find(FindingKind.Broken, false, o.Def.NameKey, RoomAt(o.X, o.Z, o.Floor), o));
            foreach (var o in kit.Where(o => !o.Broken && Aged(o)).Take(3)) list.Add(Find(FindingKind.Aged, false, o.Def.NameKey, RoomAt(o.X, o.Z, o.Floor), o));
            foreach (var o in kit.Where(o => !o.Broken && !Aged(o) && o.Wear >= 60).OrderByDescending(o => o.Wear).Take(3))
                list.Add(Find(FindingKind.Worn, false, o.Def.NameKey, RoomAt(o.X, o.Z, o.Floor), o));
            var gen = FirstLive(ObjKind.Generator);
            if (gen != null && CountOf(StaffRole.GeneratorTech) == 0 && CountOf(StaffRole.Electrical) == 0) list.Add(Find(FindingKind.NoGenTest, false, "", null, gen));
            foreach (var h in Infra.Halls.Where(h => h.LiveRacks > 0 && h.Room != null))
            {
                var rep = HallReport.Build(this, h.Room);
                if (rep.Ports > 0 && rep.Racks >= rep.Ports * 0.9) list.Add(Find(FindingKind.PortsFull, false, $"{HallCode(h.Room)} · {Math.Min(100, Math.Round(100.0 * rep.Racks / rep.Ports))}%", h.Room));
            }
        }
        var halls = Rooms.Count(r => r.Type == RoomType.DataHall && r.Stage == Stage.Done);
        if (halls > 0 && CountOf(StaffRole.FireSafety) == 0) list.Add(Find(FindingKind.FireCheck, false, "", FirstRoom(RoomType.DataHall)));
        // round Z2: disks of old servers that left the site in one piece in the last year
        if (DisksOutYear > 0 && !HasShredder) list.Add(Find(FindingKind.DataWipe, false, DisksOutYear.ToString(), FirstRoom(RoomType.Refurbish) ?? FirstRoom(RoomType.Warehouse) ?? FirstRoom(RoomType.LoadingDock)));
    }

    /// <summary>What the Fix button of a finding does, and for Place what to put where.</summary>
    public static (FindingFix fix, ObjKind place) FixOf(Finding f) => f.Kind switch
    {
        FindingKind.UpsN1 or FindingKind.Ups2N => (FindingFix.Place, ObjKind.Ups),
        FindingKind.GenN1 or FindingKind.Gen2N => (FindingFix.Place, ObjKind.Generator),
        FindingKind.HallAB or FindingKind.Hall2N => (FindingFix.PowerTree, default),
        FindingKind.HallCooling => (FindingFix.Place, ObjKind.Crah),
        FindingKind.Carriers or FindingKind.Entries => (FindingFix.Network, default),
        FindingKind.NoCamera => (FindingFix.Place, ObjKind.CameraDome),
        FindingKind.BadgeDoors => (FindingFix.Doors, default),
        FindingKind.SecurityLow or FindingKind.NoIdCheck or FindingKind.NoEscort or FindingKind.NoOfficeHours => (FindingFix.Security, default),
        FindingKind.NoMantrap => (FindingFix.Security, default),
        FindingKind.NoSecurityMgr or FindingKind.NoGenTest or FindingKind.FireCheck => (FindingFix.Staff, default),
        FindingKind.NoIso or FindingKind.NoTier3 => (FindingFix.Certs, default),
        FindingKind.Aged or FindingKind.Worn or FindingKind.Broken => (FindingFix.Replace, default),
        FindingKind.PortsFull => (FindingFix.Place, ObjKind.EdgeSwitch48),
        FindingKind.Green => (FindingFix.Energy, default),
        FindingKind.DataWipe => (FindingFix.Place, ObjKind.Shredder),
        _ => (FindingFix.None, default),
    };

    // ---------------- the route ----------------

    /// <summary>
    /// The inspector's route: the lobby first, then the rooms and devices of the certificate (Tier: UPS, batteries,
    /// switchgear, generators, cooling, halls, MMR; security: security room, halls, MMR, NOC and SOC; green: own
    /// generation), plus any place of a finding not on it yet; ordered nearest first, ground floor and outside first.
    /// Every finding gets the stop where it is written down.
    /// </summary>
    public List<AuditStop> AuditRoute(CertKind k, List<Finding> findings)
    {
        var stops = new List<AuditStop>();
        void AddRoom(Room r) { if (r != null && !stops.Any(s => s.Room == r.Id && s.Obj == 0)) stops.Add(new AuditStop { Room = r.Id }); }
        void AddObj(PlacedObject o) { if (o != null && !stops.Any(s => s.Obj == o.Id)) stops.Add(new AuditStop { Obj = o.Id }); }
        var halls = Rooms.Where(r => r.Type == RoomType.DataHall && r.Stage == Stage.Done && !IsPlanned(r)).OrderBy(r => r.Id).Take(3).ToList();
        switch (k)
        {
            case CertKind.TierIII or CertKind.TierIV:
                AddRoom(FirstRoom(RoomType.UpsRoom)); AddRoom(FirstRoom(RoomType.Battery)); AddRoom(FirstRoom(RoomType.Switchgear));
                AddObj(FirstLive(ObjKind.Generator)); AddObj(FirstLive(ObjKind.Chiller, ObjKind.DryCooler, ObjKind.CoolingTower));
                foreach (var h in halls) AddRoom(h);
                AddRoom(FirstRoom(RoomType.MeetMe));
                break;
            case CertKind.Green or CertKind.GreenGold:
                AddObj(FirstLive(ObjKind.SolarPanel)); AddObj(FirstLive(ObjKind.WindTurbine)); AddObj(FirstLive(ObjKind.BatteryContainer));
                AddObj(FirstLive(ObjKind.Chiller, ObjKind.DryCooler, ObjKind.CoolingTower)); AddRoom(FirstRoom(RoomType.UpsRoom));
                break;
            default:
                AddRoom(FirstRoom(RoomType.Security));
                foreach (var h in halls) AddRoom(h);
                AddRoom(FirstRoom(RoomType.MeetMe)); AddRoom(FirstRoom(RoomType.Noc)); AddRoom(FirstRoom(RoomType.Soc));
                break;
        }
        // places of findings that the route does not pass yet
        foreach (var f in findings)
        {
            if (f.Obj != 0 && Objects.FirstOrDefault(o => o.Id == f.Obj) is { } o && !stops.Any(s => s.Obj == o.Id || (s.Room != 0 && s.Room == f.Room))) AddObj(o);
            else if (f.Obj == 0 && f.Room != 0 && Rooms.FirstOrDefault(r => r.Id == f.Room) is { } r) AddRoom(r);
        }
        // nearest first from the lobby; the ground floor and the yard before the upper floors and the basement
        var lobby = Lobbies.FirstOrDefault();
        var ordered = new List<AuditStop>();
        if (lobby != null) ordered.Add(new AuditStop { Room = lobby.Id });
        var at = lobby != null ? (x: lobby.X + lobby.W / 2.0, z: lobby.Z + lobby.D / 2.0, f: lobby.Floor) : (x: PlotSize / 2.0, z: PlotSize - 1.0, f: 0);
        var left = stops.Where(s => lobby == null || s.Room != lobby.Id).ToList();
        while (left.Count > 0 && ordered.Count < 10)
        {
            var next = left.OrderBy(s => { var p = StopPlace(s); return Math.Abs(p.x - at.x) + Math.Abs(p.z - at.z) + (p.f != at.f ? 40 + 20 * Math.Abs(Level(p.f) - Level(at.f)) : 0); }).First();
            left.Remove(next);
            ordered.Add(next);
            at = StopPlace(next);
        }
        // every finding to the stop of its room or device (the lobby or the last stop when it has no place)
        foreach (var f in findings)
        {
            var i = ordered.FindIndex(s => (f.Obj != 0 && s.Obj == f.Obj) || (f.Room != 0 && s.Room == f.Room && s.Obj == 0));
            if (i < 0 && f.Obj != 0 && Objects.FirstOrDefault(o => o.Id == f.Obj) is { } o) i = ordered.FindIndex(s => s.Room != 0 && Rooms.FirstOrDefault(r => r.Id == s.Room) is { } r && r.Floor == o.Floor && r.Contains(o.X, o.Z));
            f.Stop = i >= 0 ? i : f.Kind is FindingKind.NoIdCheck or FindingKind.NoEscort or FindingKind.NoMantrap ? 0 : Math.Max(0, ordered.Count - 1);
        }
        return ordered;
    }

    /// <summary>Middle of a stop's room or device, with its floor.</summary>
    public (double x, double z, int f) StopPlace(AuditStop s)
    {
        if (s.Obj != 0 && Objects.FirstOrDefault(o => o.Id == s.Obj) is { } o)
        {
            var (w, d) = Footprint(o);
            return (o.X + w / 2.0, o.Z + d / 2.0, o.Floor);
        }
        if (Rooms.FirstOrDefault(r => r.Id == s.Room) is { } r) return (r.X + r.W / 2.0, r.Z + r.D / 2.0, r.Floor);
        return (PlotSize / 2.0, PlotSize / 2.0, 0);
    }

    /// <summary>Where a finding's red flag stands: next to its device, else in its room (at a door for badge findings), else none.</summary>
    public (double x, double z, int f)? FlagPlace(Finding f)
    {
        if (f.Obj != 0 && Objects.FirstOrDefault(o => o.Id == f.Obj) is { } o)
        {
            var (w, d) = Footprint(o);
            // a free cell round the device, its front first; else on top of it
            var (fx, fz) = FrontDir(o.Rot);
            double ox = o.X + w / 2.0 + fx * 2, oz = o.Z + d / 2.0 + fz * 2;
            var around = new List<(int x, int z)>();
            for (var x = o.X - 1; x <= o.X + w; x++) { around.Add((x, o.Z - 1)); around.Add((x, o.Z + d)); }
            for (var z = o.Z; z < o.Z + d; z++) { around.Add((o.X - 1, z)); around.Add((o.X + w, z)); }
            var room = RoomAt(o.X, o.Z, o.Floor);
            foreach (var (x, z) in around.OrderBy(c => Math.Abs(c.x + 0.5 - ox) + Math.Abs(c.z + 0.5 - oz)))
                if (ObjectAt(x, z, o.Floor) == null && (room == null ? BuildingAt(x, z) == null : room.Contains(x, z)))
                    return (x + 0.5 + (x < o.X ? 0.3 : x >= o.X + w ? -0.3 : 0), z + 0.5 + (z < o.Z ? 0.3 : z >= o.Z + d ? -0.3 : 0), o.Floor);
            return (o.X + w / 2.0, o.Z + d / 2.0, o.Floor);
        }
        if (f.Room == 0 || Rooms.FirstOrDefault(r => r.Id == f.Room) is not { } r) return null;
        if (f.Kind == FindingKind.BadgeDoors && DoorsOf(r).FirstOrDefault(d => !Secure(d.Type)) is { } door)
        {
            var e = door.Edges().First();
            // just inside the room, beside the door
            var (ix, iz) = e.dir == 0 ? (r.Contains(e.x, e.z) ? e.x + 0.5 : e.x - 0.5, e.z + 0.5) : (e.x + 0.5, r.Contains(e.x, e.z) ? e.z + 0.5 : e.z - 0.5);
            return (ix + (e.dir == 1 ? -0.6 : 0), iz + (e.dir == 0 ? -0.6 : 0), r.Floor);
        }
        // a free cell near the middle of the room, so the flag does not stand in a rack
        var cx = r.X + r.W / 2; var cz = r.Z + r.D / 2;
        for (var rad = 0; rad < 6; rad++)
            for (var dz = -rad; dz <= rad; dz++)
                for (var dx = -rad; dx <= rad; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != rad) continue;
                    int x = cx + dx, z = cz + dz;
                    if (r.Contains(x, z) && ObjectAt(x, z, r.Floor) == null) return (x + 0.5, z + 0.5, r.Floor);
                }
        return (r.X + r.W / 2.0, r.Z + r.D / 2.0, r.Floor);
    }
}
