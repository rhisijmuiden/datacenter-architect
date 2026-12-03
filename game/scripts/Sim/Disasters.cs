using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>Multi-site phase M4: the three disasters you see happen on a campus, and the disaster-recovery test.</summary>
public enum DisasterKind { Flood, Lightning, HallFire, Drill }

/// <summary>
/// One disaster (or DR test) on a campus: where it hit, what the countermeasures did, which customers failed over to the
/// partner campus, and what it cost. Kept after it is over as the incident report (the last <see cref="GameState.MaxDisasters"/>).
/// </summary>
public class Disaster
{
    public int Id { get; set; }
    public DisasterKind Kind { get; set; }
    public double StartHour { get; set; }
    /// <summary>When the visible part ends (water gone, fire brigade left, test done). Halls may stay down longer.</summary>
    public double EndHour { get; set; }
    public bool Over { get; set; }
    /// <summary>The hall hit by a fire, the test hall, or the first flooded hall (room id, 0 = none).</summary>
    public int Hall { get; set; }
    /// <summary>Building struck by lightning or on fire (0 = none, e.g. the wind turbine).</summary>
    public int Building { get; set; }
    /// <summary>Strike point (cell) for lightning, the hall centre otherwise.</summary>
    public int X { get; set; }
    public int Z { get; set; }
    /// <summary>Lightning: the struck point is this high above the ground (m), for the bolt.</summary>
    public double Height { get; set; }
    /// <summary>Flood: water depth at its peak on the open ground (m).</summary>
    public double Depth { get; set; }
    /// <summary>The countermeasure held: rods took the strike, the flood stayed outside, the gas put the fire out.</summary>
    public bool Mitigated { get; set; }
    /// <summary>Halls out of service (room ids) and buildings that took water.</summary>
    public List<int> Halls { get; set; } = new();
    public List<int> Wet { get; set; } = new();
    public int RacksBroken { get; set; }
    public int DevicesBroken { get; set; }
    /// <summary>Campus that took over (0 = none) and the traffic that moved there (Gbit/s).</summary>
    public int Partner { get; set; }
    public double Gbps { get; set; }
    public int AaCustomers { get; set; }
    public int ApCustomers { get; set; }
    public int BackupCustomers { get; set; }
    public double ApMinutes { get; set; }
    /// <summary>Racks without a copy elsewhere that went down, and racks that moved to the partner.</summary>
    public int PlainRacks { get; set; }
    public int GeoRacks { get; set; }
    public long Damage { get; set; }
    public long Payout { get; set; }
    public long Penalties { get; set; }
    /// <summary>What went wrong (text keys, an argument after ¦), for the report.</summary>
    public List<string> Findings { get; set; } = new();
    public double RepChange { get; set; }

    [JsonIgnore] public bool Drill => Kind == DisasterKind.Drill;
    public bool Running(double hours) => !Over && hours >= StartHour && hours < EndHour;
}

public partial class GameState
{
    public List<Disaster> Disasters { get; set; } = new();
    /// <summary>DR test every quarter (Infrastructure › Resilience): on a quiet Sunday night the NOC moves one hall to the partner campus.</summary>
    public bool DrDrills { get; set; }
    public double LastDrill { get; set; } = -1;
    public double DrAskDay { get; set; }

    public const int MaxDisasters = 12;
    public const long RodsBase = 9_000, RodsPerM = 140, GuardPerDoor = 6_500, GuardPump = 14_000, DrillCost = 6_000;
    public const double DoorSill = 0.15, DrillHours = 4, DrillDays = 120;
    /// <summary>Gas suppression for a data hall: cylinders, nozzles and VESDA aspirating detection.</summary>
    public static long GasCost(Room r) => 18_000 + 190L * r.Area;
    public const double GasHours = 20;
    /// <summary>A wadi (rain garden) takes the run-off of this many m² of roofs and paving.</summary>
    public const int WadiTakes = 1400;

    [JsonIgnore] public Disaster ActiveDisaster => Disasters.LastOrDefault(d => !d.Over && Hours >= d.StartHour);
    public Disaster DisasterById(int id) => Disasters.FirstOrDefault(d => d.Id == id);

    // ---------------- countermeasures ----------------
    public static long RodsCost(Building b) => RodsBase + RodsPerM * 2 * (b.W + b.D);
    public long GuardCost(Building b) => GuardPerDoor * Math.Max(1, OuterDoors(b)) + (b.Basement ? GuardPump : 0);
    int OuterDoors(Building b) => Doors.Count(d => d.Floor == 0 && OuterDoor(b, d));

    /// <summary>Ground-floor doors in the facade of a building (where sandbags and flood barriers go).</summary>
    public IEnumerable<Door> OuterDoorsOf(Building b) => Doors.Where(d => d.Floor == 0 && OuterDoor(b, d));

    bool OuterDoor(Building b, Door d)
    {
        // a door on the building's outline (the facade) leads outside
        var (x0, z0, x1, z1) = DoorCells(d);
        return b.Contains(x0, z0) != b.Contains(x1, z1);
    }

    static (int, int, int, int) DoorCells(Door d) => d.Dir == 0 ? (d.X - 1, d.Z, d.X, d.Z) : (d.X, d.Z - 1, d.X, d.Z);

    public string CanProtect(Building b, bool rods)
    {
        if (b.Stage != Stage.Done) return "msg_hall_not_ready";
        if (rods ? b.LightningRods : b.FloodGuard) return "msg_max_level";
        if (!CanAfford(rods ? RodsCost(b) : GuardCost(b))) return "msg_no_money";
        return null;
    }

    /// <summary>Lightning protection (rods on the roof, down conductors on the corners) or flood defences (sills, barrier slots, a sump pump).</summary>
    public string Protect(Building b, bool rods)
    {
        var why = CanProtect(b, rods);
        if (why != null) return why;
        Spend(rods ? RodsCost(b) : GuardCost(b));
        if (rods) b.LightningRods = true; else b.FloodGuard = true;
        Note(rods ? "msg_rods_done" : "msg_guard_done", null, NotePlace.Of(b));
        Touch();
        return null;
    }

    public string CanGas(Room r)
    {
        if (r.Type != RoomType.DataHall) return "msg_needs_hall";
        if (r.Stage != Stage.Done) return "msg_hall_not_ready";
        if (r.GasSuppression || r.Upgrade == 3 || r.UpgradeQueue.Contains(3)) return "msg_max_level";
        if (r.Upgrade != 0) return "msg_upgrade_busy";
        if (!CanAfford(GasCost(r))) return "msg_no_money";
        return null;
    }

    /// <summary>Install gas suppression in a hall (hall upgrade code 3, done by the fitters in <see cref="GasHours"/>).</summary>
    public string InstallGas(Room r)
    {
        var why = CanGas(r);
        if (why != null) return why;
        Spend(GasCost(r));
        r.Upgrade = 3; r.UpgradeLeft = GasHours;
        if (Creative.InstantBuild) FinishHallUpgrade(r);
        Touch();
        return null;
    }

    [JsonIgnore] public int Wadis => Objects.Count(o => o.Kind == ObjKind.Wadi && o.Status == ObjStatus.Live);
    /// <summary>Hard surface that sheds rain: roofs and paving (m²).</summary>
    [JsonIgnore] public int HardArea => Buildings.Sum(b => b.W * b.D) + (Surfaces?.Count(v => v != 0) ?? 0);
    /// <summary>Share of the run-off the wadis take (0..1).</summary>
    [JsonIgnore] public double WadiCover => HardArea <= 0 ? 1 : Math.Min(1, Wadis * (double)WadiTakes / HardArea);

    /// <summary>How well the campus is prepared, per disaster (0..1), for the resilience screen.</summary>
    public (double flood, double lightning, double fire) Readiness()
    {
        var bs = Buildings.Where(b => b.Stage == Stage.Done).ToList();
        var flood = bs.Count == 0 ? 0 : 0.5 * WadiCover + 0.5 * bs.Count(b => b.FloodGuard) / (double)bs.Count;
        var tall = TallestBuilding();
        var lightning = bs.Count == 0 ? 0 : 0.6 * (tall?.LightningRods == true ? 1 : 0) + 0.4 * bs.Count(b => b.LightningRods) / (double)bs.Count;
        var halls = Rooms.Where(r => r.Type == RoomType.DataHall && r.Stage == Stage.Done).ToList();
        var fire = halls.Count == 0 ? 0 : halls.Count(r => r.GasSuppression) / (double)halls.Count;
        return (flood, lightning, fire);
    }

    Building TallestBuilding() => Buildings.Where(b => b.Stage == Stage.Done)
        .OrderByDescending(b => b.Floors).ThenByDescending(b => b.W * b.D).ThenBy(b => b.Id).FirstOrDefault();

    // ---------------- the daily roll ----------------
    /// <summary>Runs on every campus once a day: maybe a disaster, the quarterly DR test, customers asking for one.</summary>
    void CampusDisasterDay(int day)
    {
        var rng = GrowthRng(day, 11);
        DrillDay(day);
        if (!Head.Options.Disasters || day < 45 || ActiveDisaster != null) return;
        var halls = Rooms.Count(r => r.Type == RoomType.DataHall && r.Stage == Stage.Done);
        if (halls == 0) return;
        if (rng.NextDouble() >= 1 / 300.0) return;
        var month = Date.Month;
        var storm = WeatherMatters && Weather.Kind == WeatherKind.Storm;
        var rain = WeatherMatters && Weather.Kind is WeatherKind.Rain or WeatherKind.Storm;
        var wet = City == null ? 0.3 : CityDef.CountryDef.Water;
        var wl = (month is >= 5 and <= 9 ? 3.0 : 1.0) + (storm ? 3 : 0);
        var wf = (month is >= 10 or <= 3 ? 2.0 : 1.0) * (1 + wet) + (rain ? 2 : 0);
        var wh = 1.5;
        var pick = rng.NextDouble() * (wl + wf + wh);
        StartDisaster(pick < wl ? DisasterKind.Lightning : pick < wl + wf ? DisasterKind.Flood : DisasterKind.HallFire, rng);
    }

    /// <summary>Start a disaster now. Public so tests, screenshots and the old risk roll can start one.</summary>
    public Disaster StartDisaster(DisasterKind kind, Random rng, Room hall = null)
    {
        if (kind == DisasterKind.Drill) return StartDrill(true);
        var d = new Disaster { Id = NextId++, Kind = kind, StartHour = Hours };
        var paidBefore = Head.PaidOutThisYear;
        switch (kind)
        {
            case DisasterKind.Flood: Flood(d, rng); break;
            case DisasterKind.Lightning: Lightning(d, rng); break;
            default: HallFire(d, rng, hall); break;
        }
        d.Payout = Head.PaidOutThisYear - paidBefore;
        Failover(d);
        d.RepChange = d.Mitigated ? 0 : -1;
        if (d.AaCustomers + d.ApCustomers > 0 && d.PlainRacks == 0) d.RepChange += 0.5;
        Reputation = Math.Clamp(Reputation + d.RepChange, 0, 100);
        Disasters.Add(d);
        while (Disasters.Count > MaxDisasters) Disasters.RemoveAt(0);
        var place = d.Hall != 0 && Rooms.FirstOrDefault(r => r.Id == d.Hall) is { } hr ? NotePlace.Of(hr)
            : Buildings.FirstOrDefault(b => b.Id == d.Building) is { } b ? NotePlace.Of(b) : new NotePlace(d.X, d.Z, 1, 1, 0);
        Note("msg_dis_" + Key(kind) + (d.Mitigated ? "_held" : ""), HallTitleOf(d), place);
        Log("ev_dis_" + Key(kind) + (d.Mitigated ? "_held" : ""), HallTitleOf(d));
        if (!d.Mitigated) Head.AddNews("news_dis_" + Key(kind), Head.Options.Company, 4);
        InvalidateInfra();
        Touch(false);
        return d;
    }

    public static string Key(DisasterKind k) => k switch
    {
        DisasterKind.Flood => "flood",
        DisasterKind.Lightning => "lightning",
        DisasterKind.HallFire => "fire",
        _ => "drill",
    };

    string HallTitleOf(Disaster d) => Rooms.FirstOrDefault(r => r.Id == d.Hall) is { } r ? HallCode(r) : CampusCode(this);

    /// <summary>Damage paid now; the insurer of the head office pays its part. Returns the payout.</summary>
    void Hit(Disaster d, long cost, long lostIncome = 0)
    {
        if (cost <= 0) return;
        d.Damage += cost;
        Damage(cost, lostIncome);
    }

    void BreakFor(Disaster d, PlacedObject o)
    {
        if (o.Broken || Creative.NoBreakdowns) return;
        Break(o);
        if (o.Kind == ObjKind.Rack) d.RacksBroken++; else d.DevicesBroken++;
        Hit(d, o.Kind == ObjKind.Rack ? 6_000 : o.Def.Cost / 4);
    }

    // ---------------- flood ----------------
    void Flood(Disaster d, Random rng)
    {
        var rain = WeatherMatters && Weather.Kind is WeatherKind.Rain or WeatherKind.Storm ? 1.15 : 1;
        d.Depth = Math.Round((0.22 + rng.NextDouble() * 0.18) * rain * (1 - 0.75 * WadiCover), 2);
        var hours = 10 + rng.Next(16);
        d.EndHour = Hours + hours;
        var mid = PlotSize / 2;
        d.X = mid; d.Z = mid;
        foreach (var b in Buildings.Where(b => b.Stage == Stage.Done).OrderBy(b => b.Id))
        {
            // the sills keep shallow water out; a basement takes run-off down the ramps and light wells unless the building is guarded
            var ground = d.Depth > DoorSill && !b.FloodGuard;
            var basement = b.Basement && d.Depth > 0.05 && !b.FloodGuard;
            if (!ground && !basement) continue;
            d.Wet.Add(b.Id);
            foreach (var r in Rooms.Where(r => r.BuildingId == b.Id && r.Stage == Stage.Done && (ground && r.Floor == 0 || basement && r.Floor == BasementFloor)).OrderBy(r => r.Id).ToList())
            {
                if (r.Type == RoomType.DataHall)
                {
                    StartEvent(EventKind.Flood, hours + 12 + rng.Next(24), r.Id);
                    d.Halls.Add(r.Id);
                    if (d.Hall == 0) { d.Hall = r.Id; d.X = r.X + r.W / 2; d.Z = r.Z + r.D / 2; }
                    Hit(d, 40_000 + r.Area * 110L);
                }
                else if (r.Floor == BasementFloor || r.Type is RoomType.UpsRoom or RoomType.Switchgear or RoomType.Battery or RoomType.Transformer)
                {
                    // electrical rooms under water: the equipment trips and needs repairs
                    foreach (var o in Objects.Where(o => o.Floor == r.Floor && r.Contains(o.X, o.Z) && o.Status == ObjStatus.Live
                        && o.Kind is ObjKind.Ups or ObjKind.Battery or ObjKind.Switchgear or ObjKind.Transformer or ObjKind.Pdu or ObjKind.Pdu75 or ObjKind.Pdu300).OrderBy(o => o.Id).Take(4).ToList())
                        BreakFor(d, o);
                }
            }
        }
        // pumps and sandbags are always hired in; the rest only when water got in
        Hit(d, 4_000 + (d.Wet.Count > 0 ? 25_000 : 0));
        d.Mitigated = d.Halls.Count == 0 && d.DevicesBroken == 0;
        if (d.Mitigated && WadiCover >= 0.5) d.Findings.Add("find_wadis_helped");
        if (d.Wet.Count > 0) d.Findings.Add("find_no_guard¦" + d.Wet.Count);
        if (WadiCover < 0.5) d.Findings.Add("find_few_wadis¦" + Wadis);
    }

    // ---------------- lightning ----------------
    void Lightning(Disaster d, Random rng)
    {
        d.EndHour = Hours + 1;
        var turbine = Objects.Where(o => o.Kind == ObjKind.WindTurbine && o.Status == ObjStatus.Live).OrderBy(o => o.Id).FirstOrDefault();
        var tall = TallestBuilding();
        if (turbine != null && (tall == null || rng.NextDouble() < 0.5))
        {
            // the turbine is the highest point; its own blade receptors take it, but the electronics in the nacelle may not
            d.X = turbine.X; d.Z = turbine.Z; d.Height = 62;
            if (rng.NextDouble() < 0.5) BreakFor(d, turbine);
            d.Mitigated = d.DevicesBroken == 0;
            return;
        }
        if (tall == null) { d.Mitigated = true; d.X = PlotSize / 2; d.Z = PlotSize / 2; return; }
        d.Building = tall.Id;
        // the strike finds a roof corner (rods stand there too)
        var corner = rng.Next(4);
        d.X = tall.X + (corner % 2 == 0 ? 0 : tall.W - 1); d.Z = tall.Z + (corner < 2 ? 0 : tall.D - 1);
        d.Height = tall.Floors * 3.6 + 0.6;
        if (tall.LightningRods) { d.Mitigated = true; d.Findings.Add("find_rods_held"); return; }
        // overvoltage through the building: one row of racks, and maybe the UPS
        var halls = Rooms.Where(r => r.BuildingId == tall.Id && r.Type == RoomType.DataHall && r.Stage == Stage.Done).OrderBy(r => r.Id).ToList();
        var racks = halls.SelectMany(h => Objects.Where(o => o.Kind == ObjKind.Rack && o.Status == ObjStatus.Live && !o.Broken && o.Floor == h.Floor && h.Contains(o.X, o.Z))
            .Select(o => (h, o))).ToList();
        if (racks.Count > 0)
        {
            var (hall, first) = racks[rng.Next(racks.Count)];
            d.Hall = hall.Id;
            foreach (var (_, o) in racks.Where(p => p.h == hall && p.o.Z == first.Z && p.o.Rot % 2 == first.Rot % 2).Take(12).ToList()) BreakFor(d, o);
            if (!d.Halls.Contains(hall.Id)) d.Halls.Add(hall.Id);
        }
        var ups = Objects.Where(o => o.Kind is ObjKind.Ups or ObjKind.Switchgear && o.Status == ObjStatus.Live && !o.Broken && tall.Contains(o.X, o.Z)).OrderBy(o => o.Id).ToList();
        if (ups.Count > 0 && rng.NextDouble() < 0.35) BreakFor(d, ups[rng.Next(ups.Count)]);
        Hit(d, 8_000);
        d.Findings.Add("find_no_rods");
    }

    // ---------------- fire in a hall ----------------
    void HallFire(Disaster d, Random rng, Room hall)
    {
        var halls = Rooms.Where(r => r.Type == RoomType.DataHall && r.Stage == Stage.Done).OrderBy(r => r.Id).ToList();
        hall ??= halls[rng.Next(halls.Count)];
        d.Hall = hall.Id; d.Building = hall.BuildingId; d.X = hall.X + hall.W / 2; d.Z = hall.Z + hall.D / 2;
        d.Halls.Add(hall.Id);
        d.EndHour = Hours + 3;
        var racks = Objects.Where(o => o.Kind == ObjKind.Rack && o.Status == ObjStatus.Live && !o.Broken && o.Floor == hall.Floor && hall.Contains(o.X, o.Z)).OrderBy(o => o.Id).ToList();
        if (hall.GasSuppression)
        {
            // VESDA smells it early, the gas floods the hall: the fire is out in a minute, the hall is vented and checked
            StartEvent(EventKind.FireAlarm, 6, hall.Id);
            foreach (var o in racks.OrderBy(_ => rng.Next()).Take(Math.Min(2, racks.Count)).ToList()) BreakFor(d, o);
            Hit(d, 22_000);
            d.Mitigated = true;
            d.Findings.Add("find_gas_held");
        }
        else
        {
            // sprinklers and the fire brigade: water and smoke everywhere, the hall is out for days
            StartEvent(EventKind.FireAlarm, 36 + rng.Next(24), hall.Id);
            var n = Math.Max(Math.Min(2, racks.Count), racks.Count / 4);
            foreach (var o in racks.OrderBy(_ => rng.Next()).Take(n).ToList()) BreakFor(d, o);
            var monthly = Deals.Where(x => x.State == DealState.Active).Sum(x => x.Monthly);
            Hit(d, 90_000 + hall.Area * 240L, (long)(monthly * 0.08));
            d.Findings.Add("find_no_gas");
        }
        if (!HasStaff(StaffRole.FireSafety)) d.Findings.Add("find_no_fire_safety");
    }

    // ---------------- failover to the partner campus ----------------
    /// <summary>Minutes an active-passive customer is down while the standby takes over.</summary>
    public double FailoverMinutes()
    {
        var m = CountOf(StaffRole.Noc) > 0 ? 4.0 : 12.0;
        if (LastDrill < 0 || Day - LastDrill > DrillDays) m += 6;
        else m -= 1;
        return Math.Max(2, m);
    }

    /// <summary>Is this geo contract carried by its second site (copy in place and a route to it)?</summary>
    public bool GeoCarried(Deal d)
    {
        if (d.Geo is not (GeoKind.ActivePassive or GeoKind.ActiveActive) || d.Mirror) return false;
        var site = CampusById(d.GeoCampus);
        return site?.MirrorFor(d, CampusId) != null && GeoRoute(site.CampusId) != null;
    }

    void Failover(Disaster d)
    {
        var hit = new HashSet<int>(Objects.Where(o => o.Kind == ObjKind.Rack && o.Status == ObjStatus.Live
            && (o.Broken || d.Halls.Any(id => Rooms.FirstOrDefault(r => r.Id == id) is { } h && h.Floor == o.Floor && h.Contains(o.X, o.Z) && Suppressed(h)))).Select(o => o.Id));
        var partners = new Dictionary<int, double>();
        d.ApMinutes = 0;
        foreach (var deal in Deals.Where(x => x.State == DealState.Active && !x.Mirror && x.Product != Product.PerU))
        {
            var n = deal.RackIds.Count(hit.Contains);
            if (n == 0) continue;
            if (GeoCarried(deal))
            {
                if (deal.Geo == GeoKind.ActiveActive) d.AaCustomers++;
                else { d.ApCustomers++; d.ApMinutes = FailoverMinutes(); }
                d.GeoRacks += n;
                partners[deal.GeoCampus] = partners.GetValueOrDefault(deal.GeoCampus) + n * 1.0;
            }
            else
            {
                if (deal.Geo == GeoKind.Backup) d.BackupCustomers++;
                d.PlainRacks += n;
            }
        }
        if (partners.Count > 0)
        {
            var best = partners.OrderByDescending(p => p.Value).First();
            d.Partner = best.Key; d.Gbps = Math.Round(partners.Values.Sum(), 1);
        }
        if (d.PlainRacks > 0 && !d.Drill) d.Findings.Add("find_plain¦" + d.PlainRacks);
    }

    /// <summary>A geo customer carried by the partner pays no SLA penalty (active-passive only for the switch-over minutes).</summary>
    internal bool NoPenalty(Deal d) => GeoCarried(d) && (d.Geo == GeoKind.ActiveActive || ActiveDisaster is not { } a || Hours - a.StartHour > a.ApMinutes / 60.0);

    /// <summary>SLA penalties paid during a disaster go into its report.</summary>
    internal void PenaltyDuring(long amount)
    {
        if (amount > 0 && ActiveDisaster is { Drill: false } a) a.Penalties += amount;
    }

    /// <summary>The visible part of a disaster ends with the clock (called with the hourly infra update).</summary>
    void DisasterTick()
    {
        foreach (var d in Disasters.Where(d => !d.Over && Hours >= d.EndHour).ToList())
        {
            d.Over = true;
            if (d.Hall != 0 && Rooms.FirstOrDefault(r => r.Id == d.Hall) is { } r) Note("msg_dis_over_" + Key(d.Kind), HallTitleOf(d), NotePlace.Of(r));
            else Notes.Add(("msg_dis_over_" + Key(d.Kind), HallTitleOf(d)));
            Touch(false);
        }
    }

    // ---------------- DR test ----------------
    /// <summary>The first Sunday of January, April, July and October.</summary>
    public static bool DrillSunday(DateTime date) => date.Month % 3 == 1 && date.DayOfWeek == DayOfWeek.Sunday && date.Day <= 7;

    [JsonIgnore] public bool HasGeoCustomers => Deals.Any(d => d.State == DealState.Active && !d.Mirror && d.Geo is GeoKind.ActivePassive or GeoKind.ActiveActive);

    void DrillDay(int day)
    {
        var date = Epoch.AddDays(day);
        if (DrDrills && DrillSunday(date) && ActiveDisaster == null) StartDrill(false, day * 24 + 3);
        // customers with a standby site expect a test every few months; without one they grumble once a month
        if (!HasGeoCustomers || DrDrills) return;
        if (LastDrill >= 0 && day - LastDrill <= DrillDays) return;
        if (day - DrAskDay < 30) return;
        DrAskDay = day;
        foreach (var d in Deals.Where(d => d.State == DealState.Active && !d.Mirror && d.Geo is GeoKind.ActivePassive or GeoKind.ActiveActive))
            d.Satisfaction = Math.Max(0, d.Satisfaction - 2);
        Notes.Add(("msg_dr_ask", null));
    }

    /// <summary>
    /// The NOC moves the hall with the most geo customers to the partner campus for a few hours and back. Nothing really goes
    /// down: it tests the copies, the route, the people. The report lists what went wrong; a clean test gives reputation.
    /// </summary>
    public Disaster StartDrill(bool now, double at = -1)
    {
        var halls = Rooms.Where(r => r.Type == RoomType.DataHall && r.Stage == Stage.Done).OrderBy(r => r.Id).ToList();
        if (halls.Count == 0) return null;
        var geo = Deals.Where(x => x.State == DealState.Active && !x.Mirror && x.Geo is GeoKind.ActivePassive or GeoKind.ActiveActive).ToList();
        Room HallOf(int rackId) => Objects.FirstOrDefault(o => o.Id == rackId) is { } o ? halls.FirstOrDefault(h => h.Floor == o.Floor && h.Contains(o.X, o.Z)) : null;
        var hall = geo.SelectMany(x => x.RackIds).Select(HallOf).Where(h => h != null).GroupBy(h => h.Id).OrderByDescending(g => g.Count()).Select(g => g.First()).FirstOrDefault()
            ?? halls.OrderByDescending(h => Objects.Count(o => o.Kind == ObjKind.Rack && o.Floor == h.Floor && h.Contains(o.X, o.Z))).First();
        var d = new Disaster { Id = NextId++, Kind = DisasterKind.Drill, StartHour = now || at < 0 ? Hours : at, Hall = hall.Id, Building = hall.BuildingId, X = hall.X + hall.W / 2, Z = hall.Z + hall.D / 2 };
        d.EndHour = d.StartHour + DrillHours;
        d.Halls.Add(hall.Id);
        var inHall = new HashSet<int>(Objects.Where(o => o.Kind == ObjKind.Rack && o.Status == ObjStatus.Live && o.Floor == hall.Floor && hall.Contains(o.X, o.Z)).Select(o => o.Id));
        var partners = new Dictionary<int, double>();
        int noCopy = 0, oneRoute = 0, copyDown = 0, backup = 0;
        var full = 0.0;
        d.ApMinutes = FailoverMinutes();
        foreach (var deal in Deals.Where(x => x.State == DealState.Active && !x.Mirror && x.Product != Product.PerU))
        {
            var n = deal.RackIds.Count(inHall.Contains);
            if (n == 0) continue;
            if (deal.Geo is GeoKind.ActivePassive or GeoKind.ActiveActive)
            {
                var site = CampusById(deal.GeoCampus);
                var mirror = site?.MirrorFor(deal, CampusId);
                var route = site == null ? null : GeoRoute(site.CampusId);
                if (mirror == null || route == null) { noCopy++; d.PlainRacks += n; continue; }
                if (mirror.Served < 0.99) copyDown++;
                if (deal.Geo == GeoKind.ActiveActive && SecondRoute(site.CampusId) == null) oneRoute++;
                if (deal.Geo == GeoKind.ActiveActive) d.AaCustomers++; else d.ApCustomers++;
                d.GeoRacks += n;
                partners[site.CampusId] = partners.GetValueOrDefault(site.CampusId) + n;
                var spare = route.Links.Min(l => l.Capacity - l.UsedGbps);
                full = Math.Max(full, partners[site.CampusId] - spare);
            }
            else if (deal.Geo == GeoKind.Backup) { backup++; d.BackupCustomers++; }
        }
        if (partners.Count > 0) { var best = partners.OrderByDescending(p => p.Value).First(); d.Partner = best.Key; d.Gbps = partners.Values.Sum(); }
        if (CountOf(StaffRole.Noc) == 0) d.Findings.Add("find_drill_no_noc");
        if (d.GeoRacks == 0) d.Findings.Add(AllCampuses.Count > 1 ? "find_drill_no_geo" : "find_drill_no_partner");
        if (noCopy > 0) d.Findings.Add("find_drill_no_copy¦" + noCopy);
        if (copyDown > 0) d.Findings.Add("find_drill_copy_down¦" + copyDown);
        if (oneRoute > 0) d.Findings.Add("find_drill_one_route¦" + oneRoute);
        if (full > 0.05) d.Findings.Add("find_drill_link_full¦" + Math.Ceiling(full).ToString(CultureInfo.InvariantCulture));
        if (backup > 0) d.Findings.Add("find_drill_backup¦" + backup);
        var clean = d.GeoRacks > 0 && noCopy == 0 && copyDown == 0 && oneRoute == 0 && full <= 0.05 && CountOf(StaffRole.Noc) > 0;
        d.Mitigated = clean;
        d.RepChange = d.GeoRacks == 0 ? 0 : clean ? 1.5 : 0.5;
        Reputation = Math.Clamp(Reputation + d.RepChange, 0, 100);
        foreach (var x in geo) x.Satisfaction = Math.Min(100, x.Satisfaction + (clean ? 5 : 2));
        Pay("cost_dr_drill", DrillCost);
        LastDrill = Math.Floor(d.StartHour / 24);
        Disasters.Add(d);
        while (Disasters.Count > MaxDisasters) Disasters.RemoveAt(0);
        Note(clean ? "msg_drill_clean" : "msg_drill_findings", HallCode(hall), NotePlace.Of(hall));
        Log("ev_drill", HallCode(hall));
        Touch(false);
        return d;
    }

    public void SetDrills(bool on) { DrDrills = on; Touch(false); }

    /// <summary>Text arguments of a finding ("key¦arg").</summary>
    public static (string key, string arg) Finding(string f)
    {
        var i = f.IndexOf('¦');
        return i < 0 ? (f, null) : (f[..i], f[(i + 1)..]);
    }
}
