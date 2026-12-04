using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>A server generation (round Z2): a fictional brand and model, when it came out and how much power a rack of it draws (Gen 3 = 1).</summary>
public record ServerGenDef(int Gen, string Brand, string Model, int Year, int Month, double Factor)
{
    public DateTime Launch => new(Year, Month, 1);
    public string Name => $"{Brand} {Model}";
}

/// <summary>What the refurbish room does with servers that still work: sell them on, give them to schools, recycle them, or use them in the own cloud.</summary>
public enum RefurbUse { Resell, Donate, Recycle, Hosting }

/// <summary>Where a customer's server refresh stands.</summary>
public enum RefreshState { None, NoRoom, Underway }

/// <summary>One month of the e-waste report: servers in, what happened to them, disks, weight and money.</summary>
public class EwasteMonth
{
    public int Year { get; set; }
    public int Month { get; set; }
    public int In { get; set; }
    public int Resold { get; set; }
    public int Donated { get; set; }
    public int Recycled { get; set; }
    public int ToHosting { get; set; }
    /// <summary>Servers a contractor took away (no refurbish room).</summary>
    public int Contractor { get; set; }
    public int DisksShredded { get; set; }
    public int DisksWiped { get; set; }
    /// <summary>Disks that left the site whole with a contractor (no shredder): an audit finding.</summary>
    public int DisksOut { get; set; }
    public double Kg { get; set; }
    public double Euros { get; set; }
}

public static class ServerGens
{
    public static readonly ServerGenDef[] All =
    {
        new(1, "NordLink", "R5", 2017, 3, 0.8),
        new(2, "Brightrack", "BX2", 2020, 2, 0.9),
        new(3, "NordLink", "R7", 2023, 6, 1.0),
        new(4, "Kestrel", "K4", 2028, 4, 1.15),
        new(5, "Brightrack", "BX5", 2031, 9, 1.3),
    };

    public static ServerGenDef Get(int gen) => All[Math.Clamp(gen, 1, All.Length) - 1];

    /// <summary>The newest generation on sale at a date.</summary>
    public static ServerGenDef At(DateTime d) => All.LastOrDefault(g => g.Launch <= d) ?? All[0];

    /// <summary>Power of a rack of this generation against the 6 kW of a plain rack (no generation = 1).</summary>
    public static double Factor(int gen) => gen <= 0 ? 1 : Get(gen).Factor;

    /// <summary>Years a customer keeps its servers: 4 to 6, fixed per contract.</summary>
    public static int Life(int dealId) => 4 + (int)(HeatReuse.Hash("life" + dealId) % 3);

    /// <summary>Years old a customer's servers are when it moves in: 0 to 3, fixed per contract.</summary>
    public static int AgeAtStart(int dealId) => (int)(HeatReuse.Hash("age" + dealId) % 4);
}

public partial class Deal
{
    /// <summary>Round Z2: the generation of the customer's servers (0 = not known yet) and the day they were bought.</summary>
    public int Gen { get; set; }
    public double ServerDay { get; set; }
    public RefreshState Refresh { get; set; }
    /// <summary>Underway: the day the new servers are in. No room: the day the customer gives up and leaves.</summary>
    public double RefreshUntil { get; set; }
    public int RefreshTo { get; set; }
    /// <summary>The hall that is too small for the new generation (room id).</summary>
    public int RefreshHall { get; set; }
    public double RefreshKw { get; set; }
    public int Refreshes { get; set; }
    /// <summary>The customer refreshes early with the wave of a new generation.</summary>
    public bool RefreshEarly { get; set; }
}

public partial class HostingCompany
{
    /// <summary>Round Z2: refurbished servers the own cloud took from the refurbish room.</summary>
    public int Refurbished { get; set; }
}

/// <summary>
/// Round Z2, hardware lifecycle (sketch board 09). Every customer's servers have a generation and an age. After 4 to 6
/// years the customer refreshes them: a new generation draws more power per rack, so the hall must have room for it or
/// the customer leaves for a rival after 90 days. When a new generation comes out, customers with old kit refresh early:
/// a refresh wave you see as trucks at the dock. The old servers go to the refurbish room (tested, wiped, then sold, given
/// to schools, recycled or used in the own cloud), or with a contractor when there is none; disks go through the shredder.
/// Waste goes into the yellow e-waste container, which a hook-lift truck picks up. No micromanagement: one policy.
/// </summary>
public partial class GameState
{
    public const int ServersPerRack = 10, DisksPerServer = 4, BenchPerDay = 8;
    public const double KgPerServer = 18, EwasteBinKg = 6000;
    public const long ContractorPerServer = 20, PickupCost = 350;
    public const int NoRoomDays = 90;

    public RefurbUse RefurbPolicy { get; set; }
    /// <summary>Old servers waiting in the refurbish room (or at the dock without one).</summary>
    public int OldServers { get; set; }
    public List<EwasteMonth> Ewaste { get; set; } = new();
    /// <summary>Kilograms in the e-waste container and the game hour of the last pick-up (the truck is there for a while).</summary>
    public double EwasteKg { get; set; }
    public double PickupHour { get; set; } = -100;
    /// <summary>The newest server generation the market has heard of (news and the refresh wave).</summary>
    public int GenSeen { get; set; }

    [JsonIgnore] public ServerGenDef CurrentGen => ServerGens.At(Date);

    [JsonIgnore] public int RefurbBenches => Objects.Count(o => o.Kind == ObjKind.RefurbBench && o.Status == ObjStatus.Live && !IsPlanned(o)
        && RoomAt(o.X, o.Z, o.Floor) is { Type: RoomType.Refurbish, Stage: Stage.Done });
    [JsonIgnore] public int RefurbPerDay => RefurbBenches * BenchPerDay;
    [JsonIgnore] public bool HasEwasteBin => Objects.Any(o => o.Kind == ObjKind.EwasteBin && o.Status == ObjStatus.Live && !IsPlanned(o));
    [JsonIgnore] public bool HasShredder => Objects.Any(o => o.Kind == ObjKind.Shredder && o.Status == ObjStatus.Live && !IsPlanned(o));

    /// <summary>Deals whose servers have a lifecycle: rented racks of real customers (not per-U, not legacy, not geo copies).</summary>
    static bool HasLife(Deal d) => d.State == DealState.Active && !d.Legacy && !d.Mirror && d.Product != Product.PerU;

    public double ServerAge(Deal d) => (Day - d.ServerDay) / 365.0;
    public bool RefreshDue(Deal d) => HasLife(d) && d.Gen > 0 && d.Refresh == RefreshState.None && d.RackIds.Count > 0
        && (ServerAge(d) >= ServerGens.Life(d.Id) || d.RefreshEarly);

    /// <summary>A new customer moves in with servers that are 0 to 3 years old, of the generation on sale back then.</summary>
    void AssignGen(Deal d)
    {
        if (d.Gen > 0 || !HasLife(d)) return;
        var age = ServerGens.AgeAtStart(d.Id);
        var bought = Math.Max(Day - age * 365 - HeatReuse.Hash("buy" + d.Id) % 200, -9 * 365.0);
        d.ServerDay = bought;
        d.Gen = ServerGens.At(Epoch.AddDays(bought)).Gen;
    }

    /// <summary>Each rack carries the generation of the customer that rents it (0 for none), which sets its power.</summary>
    internal void SyncRackGens()
    {
        var gens = new Dictionary<int, int>();
        foreach (var d in Deals.Where(HasLife)) foreach (var id in d.RackIds) gens[id] = d.Gen;
        var changed = false;
        foreach (var o in Objects)
        {
            if (o.Kind != ObjKind.Rack) continue;
            var g = gens.TryGetValue(o.Id, out var v) ? v : 0;
            if (o.Gen != g) { o.Gen = g; changed = true; }
        }
        if (changed) { InvalidateInfra(); Touch(false); }
    }

    /// <summary>
    /// How much more power and cooling a refresh to a generation needs per hall, and the first hall that cannot give it
    /// (null when they all can). Creative limits off count as room enough.
    /// </summary>
    public (Room hall, double extraKw, double freeKw) RefreshFit(Deal d, int gen)
    {
        var step = Catalog.Objects[ObjKind.Rack].PowerKw * (ServerGens.Factor(gen) - ServerGens.Factor(d.Gen));
        if (step <= 0) return (null, 0, 0);
        var ids = d.RackIds.ToHashSet();
        foreach (var g in Objects.Where(o => ids.Contains(o.Id)).GroupBy(HallOf))
        {
            if (g.Key == null) continue;
            var extra = step * g.Count();
            var rep = HallReport.Build(this, g.Key);
            var power = Creative.NoPowerLimit ? double.MaxValue : rep.A.CapacityKw + rep.B.CapacityKw - rep.NeedKw;
            if (rep.A.Unlimited || rep.B.Unlimited) power = Math.Max(power, 0) + 1e9;
            var cool = Creative.NoCoolingLimit ? double.MaxValue : rep.CoolKw + rep.CduKw - rep.NeedKw;
            var free = Math.Min(power, cool);
            if (free < extra) return (g.Key, extra, Math.Max(0, free));
        }
        return (null, 0, 0);
    }

    /// <summary>The month line of the e-waste report for today.</summary>
    EwasteMonth EwasteNow()
    {
        var date = Date;
        var m = Ewaste.LastOrDefault();
        if (m == null || m.Year != date.Year || m.Month != date.Month)
        {
            m = new EwasteMonth { Year = date.Year, Month = date.Month };
            Ewaste.Add(m);
            if (Ewaste.Count > 24) Ewaste.RemoveAt(0);
        }
        return m;
    }

    /// <summary>Old servers processed in the last year (for the audit and the ESG line).</summary>
    [JsonIgnore] public int ServersOutYear => Ewaste.Where(m => (Date - new DateTime(m.Year, m.Month, 1)).TotalDays < 365).Sum(m => m.In);
    [JsonIgnore] public int DisksOutYear => Ewaste.Where(m => (Date - new DateTime(m.Year, m.Month, 1)).TotalDays < 365).Sum(m => m.DisksOut);

    /// <summary>A refresh starts: the new servers arrive in a few days, the trucks come and go.</summary>
    void StartRefresh(Deal d, int gen)
    {
        d.Refresh = RefreshState.Underway; d.RefreshTo = gen;
        d.RefreshUntil = Math.Floor(Day) + 2 + Math.Clamp(1 + d.RackIds.Count / 10, 1, 4);
        d.RefreshHall = 0; d.RefreshKw = 0; d.RefreshEarly = false;
        Notes.Add(("msg_refresh_start", DisplayArg(d) + "¦" + ServerGens.Get(gen).Name + "¦" + d.RackIds.Count));
    }

    /// <summary>One day of the hardware lifecycle: a new generation, refreshes, the refurbish room and the e-waste container.</summary>
    internal void LifecycleDay(int day)
    {
        var now = CurrentGen;
        if (GenSeen == 0) GenSeen = now.Gen;
        else if (now.Gen > GenSeen)
        {
            // a new generation: the market hears of it, and customers with servers of 3 years or more want it now
            GenSeen = now.Gen;
            if (!Branch) AddNews("news_gen_launch", now.Name, 1);
            var wave = 0;
            foreach (var d in Deals.Where(d => HasLife(d) && d.Gen > 0 && d.Gen < now.Gen && ServerAge(d) >= 3 && d.Refresh == RefreshState.None)) { d.RefreshEarly = true; wave++; }
            if (wave > 0) Notes.Add(("msg_refresh_wave", now.Name + "¦" + wave));
        }
        foreach (var d in Deals.Where(HasLife).ToList())
        {
            AssignGen(d);
            switch (d.Refresh)
            {
                case RefreshState.Underway when day >= d.RefreshUntil:
                {
                    var old = d.RackIds.Count * ServersPerRack;
                    OldServers += old;
                    d.Gen = d.RefreshTo; d.ServerDay = day; d.Refresh = RefreshState.None; d.Refreshes++;
                    d.Satisfaction = Math.Min(100, d.Satisfaction + 4);
                    Notes.Add(("msg_refresh_done", DisplayArg(d) + "¦" + ServerGens.Get(d.Gen).Name + "¦" + old));
                    break;
                }
                case RefreshState.NoRoom:
                {
                    var (hall, extra, free) = RefreshFit(d, d.RefreshTo);
                    if (hall == null) { StartRefresh(d, d.RefreshTo); break; }
                    d.RefreshHall = hall.Id; d.RefreshKw = extra - free;
                    if (day >= d.RefreshUntil)
                    {
                        // the customer gives up and moves to a rival that has room for its new servers
                        var rivals = Head.Rivals.Select(r => r.Name).ToList();
                        var rival = rivals.Count > 0 ? rivals[d.Id % rivals.Count] : Market.RivalNames[d.Id % Market.RivalNames.Length];
                        d.State = DealState.Ended; d.EndDay = day; d.RackIds.Clear(); d.Refresh = RefreshState.None;
                        Reputation = Math.Max(0, Reputation - 2);
                        Note("msg_refresh_left", DisplayArg(d) + "¦" + rival, NotePlace.Of(hall));
                    }
                    else if ((int)(d.RefreshUntil - day) == 30) Note("msg_refresh_soon", DisplayArg(d) + "¦" + HallCode(hall) + "¦30", NotePlace.Of(hall));
                    break;
                }
                case RefreshState.None when RefreshDue(d):
                {
                    var (hall, extra, free) = RefreshFit(d, now.Gen);
                    if (hall == null) StartRefresh(d, now.Gen);
                    else
                    {
                        d.Refresh = RefreshState.NoRoom; d.RefreshTo = now.Gen; d.RefreshUntil = day + NoRoomDays;
                        d.RefreshHall = hall.Id; d.RefreshKw = extra - free; d.RefreshEarly = false;
                        Note("msg_refresh_room", DisplayArg(d) + "¦" + HallCode(hall) + "¦" + Math.Ceiling(extra - free) + "¦" + ServerGens.Get(now.Gen).Name, NotePlace.Of(hall));
                    }
                    break;
                }
            }
        }
        SyncRackGens();
        RefurbDay();
        EwasteBinDay(day);
    }

    /// <summary>The refurbish room tests and wipes old servers and passes them on by the policy; without it a contractor takes them.</summary>
    internal void RefurbDay()
    {
        if (OldServers <= 0) return;
        var m = EwasteNow();
        var shredder = HasShredder;
        var bin = HasEwasteBin;
        var benches = RefurbPerDay;
        if (benches == 0)
        {
            // no refurbish room: a contractor collects everything, the disks shredded here if we can
            var n = OldServers; OldServers = 0;
            m.In += n; m.Contractor += n; m.Kg += n * KgPerServer;
            if (shredder) m.DisksShredded += n * DisksPerServer; else m.DisksOut += n * DisksPerServer;
            var fee = n * ContractorPerServer;
            m.Euros -= fee;
            if (!Creative.UnlimitedMoney) { Money -= fee; Book("cost_ewaste", -fee); }
            return;
        }
        var count = Math.Min(OldServers, benches);
        OldServers -= count;
        m.In += count;
        // about one in eight fails the test and is recycled; its disks go through the shredder
        var failed = (int)Math.Round(count * 0.12);
        var good = count - failed;
        var use = RefurbPolicy;
        if (use == RefurbUse.Hosting && !Head.Hosting.Started) use = RefurbUse.Resell;
        var money = 0.0;
        switch (use)
        {
            case RefurbUse.Resell:
                m.Resold += good; money += good * ResellPrice();
                break;
            case RefurbUse.Donate:
                m.Donated += good;
                Reputation = Math.Min(100, Reputation + Math.Min(0.6, good * 0.02));
                break;
            case RefurbUse.Recycle:
                m.Recycled += good; failed += good; good = 0;
                break;
            case RefurbUse.Hosting:
                m.ToHosting += good; Head.Hosting.Stock += good; Head.Hosting.Refurbished += good;
                break;
        }
        if (use != RefurbUse.Recycle) m.Recycled += failed;
        // wiped disks stay in the servers that go on; the rest is shredded (or leaves whole without a shredder)
        m.DisksWiped += good * DisksPerServer;
        if (shredder) m.DisksShredded += failed * DisksPerServer; else m.DisksOut += failed * DisksPerServer;
        var kg = failed * KgPerServer;
        m.Kg += kg;
        if (bin) EwasteKg += kg;
        else { var fee = failed * ContractorPerServer; money -= fee; }
        m.Euros += money;
        if (!Creative.UnlimitedMoney && Math.Abs(money) > 0.5) { Money += (long)Math.Round(money); Book(money >= 0 ? "inc_refurb" : "cost_ewaste", (long)Math.Round(money)); }
    }

    /// <summary>Resale price of a tested, wiped server of the generation that was just replaced.</summary>
    double ResellPrice() => 60 + 40 * Math.Max(0, GenSeen - 2);

    /// <summary>The hook-lift truck takes the container when it is nearly full, or once a month when there is something in it.</summary>
    internal void EwasteBinDay(int day)
    {
        if (!HasEwasteBin) return;
        var full = EwasteKg >= EwasteBinKg * 0.8;
        var month = EwasteKg > 0 && Hours - PickupHour >= 24 * 30;
        if (!full && !month) return;
        if (Epoch.AddDays(day).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return;
        PickupHour = day * 24.0 + 10;
        var m = EwasteNow();
        m.Euros -= PickupCost;
        if (!Creative.UnlimitedMoney) { Money -= PickupCost; Book("cost_ewaste", -PickupCost); }
        Notes.Add(("msg_ewaste_pickup", Math.Round(EwasteKg).ToString()));
        EwasteKg = 0;
    }

    /// <summary>The container is picked up (visual: the hook-lift truck stands there from 10:00 for an hour and a half).</summary>
    [JsonIgnore] public double PickupShare => Hours < PickupHour || Hours > PickupHour + 1.5 ? -1 : (Hours - PickupHour) / 1.5;

    /// <summary>Old saves: every customer gets a server generation and age; the market starts at today's generation.</summary>
    void MigrateLifecycle()
    {
        GenSeen = CurrentGen.Gen;
        foreach (var d in Deals) AssignGen(d);
        SyncRackGens();
    }
}
