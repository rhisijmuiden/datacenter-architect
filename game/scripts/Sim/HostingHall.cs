using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>What a rack in a hosting hall holds (hosting phase C). Saved nowhere: the hosting team works it out every day.</summary>
public enum HostRack { Node, Dedicated, Storage, Game, Gpu }

/// <summary>A hosting location template: racks for the hosting company, price, build time and the local team per month.</summary>
public record HostSiteDef(int Size, string Key, int Racks, long Cost, int Days, long StaffPerMonth);

/// <summary>
/// Hosting phase C (Reinder, 2026-12-03, sketch board 5): the own hosting hall and hosting locations.
/// Racks in own-cloud halls get a kind of their own (node, dedicated, storage, gameserver) that the hosting team picks by
/// itself from what the customers run. Around the hall come a burn-in room (new servers run a 48-hour test on shelves,
/// lights red until they pass), a DDoS scrubber in the meet-me room, the support floor with its ticket wall and the gong,
/// and the hosting wall in the NOC. A whole hosting location can be built elsewhere with the location system. No
/// micromanagement: the player draws the rooms, the team furnishes them, and the dashboards show what they bring.
/// </summary>
public static partial class HostingCatalog
{
    /// <summary>The rack kind a product's servers go in.</summary>
    public static HostRack RackFor(HostProduct p) => p switch
    {
        HostProduct.Vps or HostProduct.Web => HostRack.Node,
        HostProduct.Dedicated => HostRack.Dedicated,
        HostProduct.Gpu => HostRack.Gpu,
        HostProduct.Storage or HostProduct.Backup => HostRack.Storage,
        HostProduct.Game => HostRack.Game,
        _ => HostRack.Node,
    };

    /// <summary>The mix a brand-new hosting hall starts with before there are servers to go by.</summary>
    public static readonly double[] StartMix = { 0.5, 0.25, 0.15, 0.1 };

    /// <summary>A burn-in shelf holds 12 servers for a 48-hour test: 6 servers a day.</summary>
    public const int BurnInSlots = 12, BurnInHours = 48;
    public const double DoaShare = 0.03;
    /// <summary>One DDoS scrubber cleans this much attack traffic.</summary>
    public const double ScrubberGbps = 100;
    /// <summary>A customer milestone that rings the gong.</summary>
    public const int GongEvery = 1000;

    public static readonly HostSiteDef[] SiteSizes =
    {
        new(0, "hsite_small", 24, 3_500_000, 90, 9_000),
        new(1, "hsite_medium", 96, 11_000_000, 150, 24_000),
        new(2, "hsite_large", 240, 26_000_000, 210, 52_000),
    };
}

public partial class GameState
{
    // ---------------- rack kinds ----------------
    (int rev, int sig) _roleKey = (-1, 0);
    Dictionary<int, HostRack> _roles = new();

    /// <summary>Racks in own-cloud halls that a fitter has installed, in the order the team fills them: hall by hall, row by row.</summary>
    [JsonIgnore]
    public List<PlacedObject> HostRacks => Objects.Where(o => o.Kind == ObjKind.Rack && o.Status >= ObjStatus.Placed && HallOf(o)?.Zone == HallZone.OwnCloud)
        .OrderBy(o => HallOf(o).Id).ThenBy(o => o.Rot % 2 == 0 ? o.Z : o.X).ThenBy(o => o.Rot % 2 == 0 ? o.X : o.Z).ToList();

    /// <summary>Servers per rack kind (campus and locations together), from what the customers run.</summary>
    public int[] ServersByRack()
    {
        var n = new int[5];
        foreach (var d in HostingCatalog.Products) n[(int)HostingCatalog.RackFor(d.Product)] += Hosting.Count(Hosting.Servers, d.Product);
        n[(int)HostRack.Dedicated] += Hosting.BigDeals.Where(b => b.Signed).Sum(b => b.Delivered);
        return n;
    }

    /// <summary>
    /// The kind of every hosting rack: shares follow the servers per kind (largest remainder), handed out in blocks so a row
    /// shows one kind. Cached until the layout or the server mix changes.
    /// </summary>
    public Dictionary<int, HostRack> HostRackRoles()
    {
        var servers = ServersByRack();
        // the mix in steps of 5%, so a single server more does not repaint the hall
        var total = servers.Take(4).Sum();
        var mix = total == 0 ? HostingCatalog.StartMix : servers.Take(4).Select(v => v / (double)total).ToArray();
        // phase E: GPU racks are whole racks of GPU servers at the end of the hall, in the design the policy picked
        var gpu = servers[(int)HostRack.Gpu] == 0 ? 0 : GpuRacksNeeded;
        var sig = HashCode.Combine((int)(mix[0] * 20), (int)(mix[1] * 20), (int)(mix[2] * 20), (int)(mix[3] * 20), gpu);
        if (_roleKey == (LayoutRevision, sig)) return _roles;
        var all = HostRacks;
        gpu = Math.Min(gpu, all.Count);
        var racks = all.Take(all.Count - gpu).ToList();
        var want = new int[4];
        var rest = new (double frac, int i)[4];
        for (var i = 0; i < 4; i++) { var x = mix[i] * racks.Count; want[i] = (int)Math.Floor(x); rest[i] = (x - want[i], i); }
        foreach (var (_, i) in rest.OrderByDescending(r => r.frac).ThenBy(r => r.i).Take(racks.Count - want.Sum())) want[i]++;
        var map = new Dictionary<int, HostRack>();
        var k = 0;
        for (var i = 0; i < 4; i++)
            for (var j = 0; j < want[i] && k < racks.Count; j++) map[racks[k++].Id] = (HostRack)i;
        for (var j = all.Count - gpu; j < all.Count; j++) map[all[j].Id] = HostRack.Gpu;
        _roles = map; _roleKey = (LayoutRevision, sig);
        return map;
    }

    /// <summary>The kind of a hosting rack, or null when the rack is not in an own-cloud hall.</summary>
    public HostRack? HostRackOf(PlacedObject o) => o != null && HostRackRoles().TryGetValue(o.Id, out var r) ? r : null;

    /// <summary>Own-cloud halls are hosting halls and carry the code HH-01 instead of DH-01.</summary>
    public static bool IsHostingHall(Room r) => r is { Type: RoomType.DataHall, Zone: HallZone.OwnCloud };

    // ---------------- rooms around the hall ----------------
    bool LiveIn(PlacedObject o, params RoomType[] types) =>
        o.Status == ObjStatus.Live && RoomAt(o.X, o.Z, o.Floor) is { } r && types.Contains(r.Type) && r.Stage == Stage.Done;

    [JsonIgnore] public int BurnInRacks => Objects.Count(o => o.Kind == ObjKind.BurnInRack && LiveIn(o, RoomType.BurnIn, RoomType.Warehouse));
    /// <summary>Servers the burn-in room tests per day: 12 per shelf over 48 hours.</summary>
    [JsonIgnore] public int BurnInPerDay => BurnInRacks * HostingCatalog.BurnInSlots * 24 / HostingCatalog.BurnInHours;
    [JsonIgnore] public int Scrubbers => Objects.Count(o => o.Kind == ObjKind.DdosScrubber && LiveIn(o, RoomType.MeetMe));
    [JsonIgnore] public double ScrubberGbps => Scrubbers * HostingCatalog.ScrubberGbps;
    [JsonIgnore] public int HostingWalls => Objects.Count(o => o.Kind == ObjKind.HostingWall && LiveIn(o, RoomType.SupportFloor, RoomType.Noc));
    [JsonIgnore] public int Gongs => Objects.Count(o => o.Kind == ObjKind.Gong && LiveIn(o, RoomType.SupportFloor));
    [JsonIgnore] public int SupportDesks => Objects.Count(o => o.Kind == ObjKind.Desk && LiveIn(o, RoomType.SupportFloor));
    [JsonIgnore] public bool HasSupportFloor => Rooms.Any(r => r.Type == RoomType.SupportFloor && r.Stage == Stage.Done);

    /// <summary>The support floor lets the hosting engineers answer more: up to 20% when every engineer has a desk there.</summary>
    [JsonIgnore]
    public double SupportFloorBoost
    {
        get
        {
            if (!HasSupportFloor) return 1;
            var eng = Math.Max(1, CountOf(StaffRole.HostingEngineer));
            return 1 + 0.2 * Math.Min(1, SupportDesks / (double)eng) + (HostingWalls > 0 ? 0.05 : 0);
        }
    }

    /// <summary>What the rooms around the hosting hall add to the satisfaction the customers drift towards.</summary>
    /// <summary>What the rooms around the hall add to satisfaction today, with no dead servers at customers.</summary>
    [JsonIgnore] public double HostingHallBonus => HallSatisfaction(0);

    double HallSatisfaction(int doaInField)
    {
        var v = 0.0;
        if (BurnInRacks > 0) v += 2;
        if (HostingWalls > 0) v += 1.5;
        if (HasSupportFloor) v += 1.5;
        if (Scrubbers > 0 && Hosting.Count(Hosting.Customers, HostProduct.Game) > 0) v += 1;
        return v - Math.Min(6, doaInField * 1.5);
    }

    // ---------------- hosting locations ----------------
    [JsonIgnore] public IEnumerable<RemoteSite> HostingSites => Sites.Where(x => x.Kind == SiteKind.Hosting);
    /// <summary>Racks the hosting company has at its own hosting locations (built and online).</summary>
    [JsonIgnore] public int RemoteCloudRacks => HostingSites.Where(x => x.Built && Day >= x.OfflineUntil).Sum(x => x.Racks);

    public long HostSiteCost(string country, int size) => (long)Math.Round(HostingCatalog.SiteSizes[size].Cost * Countries.Get(country).Cost / 10000) * 10000;
    public double HostSiteDays(string country, int size) => HostingCatalog.SiteSizes[size].Days * (Countries.Get(country).GridDays / 120.0 * 0.4 + 0.6) * (Has(KeyRole.CountryManager) ? 0.7 : 1) * SupplyFactor;

    public string CanBuildHostSite(string country, int size)
    {
        if (!Hosting.Started) return "msg_needs_hosting";
        if (!CountryOpen(country)) return "msg_needs_country";
        if (size < 0 || size >= HostingCatalog.SiteSizes.Length) return "msg_nothing_changed";
        if (!CanAfford(HostSiteCost(country, size))) return "msg_no_money";
        return null;
    }

    /// <summary>Build a hosting location from the template: a hosting hall, burn-in room, NOC and support desk in one building, run by a local team.</summary>
    public string BuildHostSite(string country, int size)
    {
        var why = CanBuildHostSite(country, size);
        if (why != null) return why;
        var cost = HostSiteCost(country, size);
        if (!Creative.UnlimitedMoney) { Money -= cost; Book("cost_sites", -cost); }
        var def = Countries.Get(country);
        var city = def.Cities[Sites.Count(s => s.Country == country) % def.Cities.Length];
        Sites.Add(new RemoteSite
        {
            Id = NextId++, Name = $"{Hosting.Name} {city}", Country = country, City = city, Kind = SiteKind.Hosting, Size = size,
            Racks = HostingCatalog.SiteSizes[size].Racks, Built = Creative.InstantBuild, BuildDaysLeft = Creative.InstantBuild ? 0 : HostSiteDays(country, size), OpenedDay = Day,
        });
        Notes.Add(("msg_host_site_started", city));
        AddNews("news_you_host_site", $"{Hosting.Name}¦{city}", 3);
        Touch(false);
        return null;
    }

    public long UpgradeHostSiteCost(RemoteSite s) => s.Size >= HostingCatalog.SiteSizes.Length - 1 ? 0 : HostSiteCost(s.Country, s.Size + 1) - HostSiteCost(s.Country, s.Size);

    /// <summary>Money a hosting location costs per day: the local team, energy for the racks in use and upkeep.</summary>
    (double income, double cost) HostSiteDay(RemoteSite s)
    {
        if (!s.Built) return (0, 0);
        var c = Countries.Get(s.Country);
        var kwh = s.Occupied * RemoteRackKw * 1.3 * 24;
        var energy = kwh * 0.17 * c.Energy * EnergyIndex * (1 - EnergyDiscount);
        return (0, energy + HostingCatalog.SiteSizes[s.Size].StaffPerMonth / 30.0 + (s.Linked ? Countries.LinkMonthly / 30.0 : 0) + s.Racks * 3.0);
    }

    /// <summary>The hosting location fills as the company grows: racks in use there are the servers that did not fit on the campus.</summary>
    void HostSitesDay()
    {
        var campus = CloudRacks * HostingCatalog.ServersPerRack;
        var left = Math.Max(0, HostSlotsUsed - campus);
        foreach (var s in HostingSites.Where(x => x.Built && Day >= x.OfflineUntil).OrderBy(x => x.Id))
        {
            var racks = Math.Min(s.Racks, (int)Math.Ceiling(left / (double)HostingCatalog.ServersPerRack));
            s.Occupied = racks;
            left = Math.Max(0, left - racks * HostingCatalog.ServersPerRack);
        }
    }

    // ---------------- the daily part ----------------
    /// <summary>
    /// Burn-in, DDoS attacks and the gong, once a day after the installs. Has its own random stream, so the older parts of
    /// the hosting day draw the same numbers as before. Returns the satisfaction the hall adds.
    /// </summary>
    double HostingHallDay(int day, HostDayTally tally)
    {
        var h = Hosting;
        var rng = new Random(day * 9157 + 5);
        // burn-in: about 3% of new servers are dead on arrival; the burn-in room catches them before a customer does
        var doa = h.InstalledToday * HostingCatalog.DoaShare + h.DoaCarry;
        var n = (int)Math.Floor(doa); h.DoaCarry = doa - n;
        var share = h.InstalledToday == 0 ? 1 : Math.Min(1, BurnInPerDay / (double)h.InstalledToday);
        var caught = (int)Math.Round(n * share);
        h.DoaCaught += caught; h.DoaField += n - caught;
        // a server that dies at a customer means tickets
        if (n - caught > 0) { h.Backlog += (n - caught) * 3; Incident(day + 0.4, IncidentKind.Doa, 0, 0, (n - caught).ToString()); }
        // DDoS attacks: gamers attract them; a scrubber in the meet-me room cleans the traffic before it reaches the hall
        var gamers = h.Count(h.Customers, HostProduct.Game);
        var chance = Math.Min(0.035, 0.002 + gamers / 9000.0);
        if (h.TotalCustomers >= 50 && rng.NextDouble() < chance)
        {
            var gbps = Math.Round(15 + rng.NextDouble() * (40 + Math.Min(200, gamers / 10.0)));
            h.DdosSeen++; h.LastDdosGbps = gbps; h.LastDdosDay = day;
            var cleaned = Math.Min(1, ScrubberGbps / gbps);
            if (cleaned >= 1)
            {
                h.DdosScrubbed++;
                Notes.Add(("msg_host_ddos_scrubbed", gbps.ToString("0")));
                Incident(day + 0.85, IncidentKind.DdosScrubbed, 35, 0, gbps.ToString("0"));
            }
            else
            {
                // part of the attack gets through: the hall chokes for a while, gamers leave and everyone notices
                var hit = 1 - cleaned;
                h.Uptime = Math.Max(0, h.Uptime - 0.01 * hit);
                h.Satisfaction = Math.Max(0, h.Satisfaction - 6 * hit);
                var lose = Math.Min(gamers, (int)Math.Round(gamers * 0.02 * hit));
                h.Customers[HostProduct.Game] = gamers - lose; h.Churned += lose; tally.Churn[(int)ChurnReason.Outage] += lose;
                Notes.Add((Scrubbers > 0 ? "msg_host_ddos_partly" : "msg_host_ddos_down", gbps.ToString("0")));
                Incident(day + 0.85, IncidentKind.Ddos, (int)Math.Round(14 + 100 * hit), hit > 0.5 ? 2 : 1, gbps.ToString("0"));
            }
        }
        // the gong: a big contract signed, or another thousand customers
        var milestone = h.TotalCustomers / HostingCatalog.GongEvery;
        if (milestone > h.GongMilestone)
        {
            if (h.GongMilestone > 0 || milestone == 1) RingGong("gong_customers", (milestone * HostingCatalog.GongEvery).ToString());
            h.GongMilestone = milestone;
        }
        HostSitesDay();
        return HallSatisfaction(n - caught);
    }

    /// <summary>Someone on the support floor strikes the gong (only when there is one); the world view swings it.</summary>
    public void RingGong(string why, string arg)
    {
        if (Gongs == 0) return;
        Hosting.GongRings++; Hosting.GongWhy = why; Hosting.GongArg = arg;
        Notes.Add(("msg_host_gong_" + why.Substring(5), arg));
    }
}
