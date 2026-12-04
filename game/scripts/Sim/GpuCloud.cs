using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>
/// A GPU rack design the hosting team builds: power per rack, 8-GPU servers per rack, the share of the heat that leaves
/// through water, and whether that water needs a CDU in the hall (direct liquid cooling). The rear-door design puts a
/// water-cooled door on the rack: no CDU, but a third of the heat still goes into the hall air.
/// </summary>
public record GpuTier(string Key, double Kw, int Servers, double Liquid, bool Cdu)
{
    public int Gpus => Servers * HostingCatalog.GpuPerServer;
}

/// <summary>An AI start-up that wants a block of GPUs reserved for months, and wants them soon.</summary>
public class GpuDeal
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Gpus { get; set; }
    /// <summary>Price per GPU-hour on the contract (lower than on demand: they buy in bulk).</summary>
    public double PricePerHour { get; set; }
    public int Months { get; set; }
    /// <summary>Days they give you to deliver after signing ("for yesterday": not many).</summary>
    public int DeliverDays { get; set; }
    public double ExpiresDay { get; set; }
    public double DeadlineDay { get; set; }
    public double EndDay { get; set; }
    public bool Signed { get; set; }
    public int Delivered { get; set; }
    public bool Late { get; set; }
    /// <summary>Which of the quotes the start-up's founder sent along.</summary>
    public int Quote { get; set; }
    [JsonIgnore] public long Monthly => (long)Math.Round(Delivered * PricePerHour * 720);
}

/// <summary>One day of the GPU cloud for the occupancy chart.</summary>
public class GpuSample
{
    public int Day { get; set; }
    /// <summary>GPUs installed, and the ones that were online (their rack running).</summary>
    public int Gpus { get; set; }
    public int Online { get; set; }
    /// <summary>GPUs handed to reserved contracts, busy on demand on average, and asked for on demand.</summary>
    public int Reserved { get; set; }
    public float Busy { get; set; }
    public float Demand { get; set; }
    /// <summary>Revenue of the day (on demand + reserved), euro.</summary>
    public float Revenue { get; set; }
    [JsonIgnore] public double Utilisation => Online <= 0 ? 0 : Math.Min(1, (Reserved + Busy) / Online);
}

/// <summary>
/// Hosting phase E (Reinder, 2026-12-03, sketch board 8): the GPU and AI cloud. GPU servers (8 GPUs each) live in GPU racks
/// in the hosting hall, drawing 40 to 100 kW per rack; the denser designs need direct liquid cooling with CDUs in the hall.
/// On-demand customers rent GPU-hours; AI start-ups ask for blocks of reserved GPUs "for yesterday". The team installs and
/// orders GPU servers by itself; the player picks the rack design and how much of the cloud sales may reserve, signs the
/// big contracts and builds the power and cooling. No micromanagement.
/// </summary>
public static partial class HostingCatalog
{
    public const int GpuPerServer = 8;
    /// <summary>An 8-GPU server (game money), its lead time (GPUs are scarce) and how many a hosting engineer installs per day.</summary>
    public const long GpuServerCost = 180_000;
    public const int GpuLeadDays = 21, GpuInstallPerEngineer = 3;
    /// <summary>On demand: price per GPU-hour at the normal price level, GPUs an average customer keeps busy.</summary>
    public const double GpuHourPrice = 2.4, GpuPerCustomer = 6;
    /// <summary>Spare GPUs the team keeps for on-demand peaks per stock policy (tight, normal, ample).</summary>
    public static readonly double[] GpuHeadroom = { 0.0, 0.15, 0.35 };
    /// <summary>Share of the GPUs sales may reserve for contracts per policy (mostly on demand, balanced, mostly reserved).</summary>
    public static readonly double[] GpuReserveCap = { 0.3, 0.6, 0.9 };
    /// <summary>The rack designs: rear-door cooled 40 kW, direct liquid 70 kW, rack-scale liquid 100 kW.</summary>
    public static readonly GpuTier[] GpuTiers =
    {
        new("gpu_tier_reardoor", 40, 4, 0.7, false),
        new("gpu_tier_liquid", 70, 6, 0.8, true),
        new("gpu_tier_rackscale", 100, 9, 0.85, true),
    };
    /// <summary>Liquid heat one CDU (coolant distribution unit) carries to the facility water.</summary>
    public const double CduKw = 800;
    /// <summary>The fictional AI start-ups that call for GPUs.</summary>
    public static readonly string[] AiStartups =
    {
        "Promptly", "TensorTulip", "DeepDijk", "Hallucinate Labs", "Overfit & Co", "GradientPolder", "Tokenfabriek", "Synapsly",
        "Attention Inc", "Llamarama", "VectorVlieg", "Epoch Zero",
    };
    public const int GpuQuotes = 6, MaxGpuSamples = 400;
}

public partial class HostingCompany
{
    // ---- hosting phase E: the GPU cloud ----
    /// <summary>8-GPU servers delivered and waiting in the warehouse, and the ones on order.</summary>
    public int GpuStock { get; set; }
    public List<ServerOrder> GpuOrders { get; set; } = new();
    public List<GpuDeal> GpuDeals { get; set; } = new();
    public List<GpuSample> GpuLog { get; set; } = new();
    public double NextGpuDealDay { get; set; } = 20;
    /// <summary>GPU-hours sold since the start, and the on-demand value per month at today's use.</summary>
    public double GpuHoursSold { get; set; }
    public long GpuOnDemandMonthly { get; set; }
    /// <summary>Days on-demand customers found the cloud sold out.</summary>
    public int GpuSoldOutDays { get; set; }
}

public partial class GameState
{
    [JsonIgnore] public GpuTier GpuRackTier => HostingCatalog.GpuTiers[Math.Clamp(Hosting.Pol(HostPolicy.GpuRack), 0, HostingCatalog.GpuTiers.Length - 1)];
    [JsonIgnore] public int GpuServers => Hosting.Count(Hosting.Servers, HostProduct.Gpu);
    [JsonIgnore] public int GpuTotal => GpuServers * HostingCatalog.GpuPerServer;
    /// <summary>GPU racks the installed GPU servers fill (the last one may be part full).</summary>
    [JsonIgnore] public int GpuRacksNeeded => (int)Math.Ceiling(GpuServers / (double)GpuRackTier.Servers);
    /// <summary>Server places in use: a GPU rack takes a whole rack of places.</summary>
    [JsonIgnore] public int HostSlotsUsed => Hosting.TotalServers - GpuServers + GpuRacksNeeded * HostingCatalog.ServersPerRack;
    /// <summary>GPUs reserved by signed contracts (whether delivered yet or not).</summary>
    [JsonIgnore] public int GpuCommitted => Hosting.GpuDeals.Where(d => d.Signed).Sum(d => d.Gpus);
    [JsonIgnore] public int GpuReserved => Hosting.GpuDeals.Where(d => d.Signed).Sum(d => d.Delivered);
    [JsonIgnore] public long GpuReservedMonthly => Hosting.GpuDeals.Where(d => d.Signed).Sum(d => d.Monthly);
    [JsonIgnore] public double GpuHourPriceNow => HostingCatalog.GpuHourPrice * HostingCatalog.PriceFactor[Hosting.Level(HostProduct.Gpu)];

    /// <summary>Power a rack draws: a GPU rack in the hosting hall the power of its design, any other rack its normal 6 kW.</summary>
    public double RackKwOf(PlacedObject o, Dictionary<int, HostRack> roles) =>
        o.Kind == ObjKind.Rack && roles != null && roles.Count > 0 && roles.TryGetValue(o.Id, out var r) && r == HostRack.Gpu ? GpuRackTier.Kw : o.Def.PowerKw * (o.Kind == ObjKind.Rack ? ServerGens.Factor(o.Gen) : 1);
    public double RackKwOf(PlacedObject o) => RackKwOf(o, GpuServers > 0 ? HostRackRoles() : null);

    /// <summary>Roles only when there are GPU racks (the only kind that changes power or cooling), else null.</summary>
    public Dictionary<int, HostRack> GpuRoles() => GpuServers > 0 && Hosting.Started ? HostRackRoles() : null;

    /// <summary>Heat a rack sends into the water loop through a CDU (direct liquid cooling); 0 for air and rear-door racks.</summary>
    public double CduNeedOf(PlacedObject o, Dictionary<int, HostRack> roles)
    {
        var t = GpuRackTier;
        return t.Cdu && roles != null && roles.TryGetValue(o.Id, out var r) && r == HostRack.Gpu ? t.Kw * t.Liquid : 0;
    }

    /// <summary>Heat a rack leaves in the hall air: all of it for a normal rack, what the water does not take for a GPU rack.</summary>
    public double AirKwOf(PlacedObject o, Dictionary<int, HostRack> roles)
    {
        var kw = RackKwOf(o, roles);
        return roles != null && roles.TryGetValue(o.Id, out var r) && r == HostRack.Gpu ? kw * (1 - GpuRackTier.Liquid) : kw;
    }

    /// <summary>CDU capacity standing live in a hall.</summary>
    public double CduKwIn(Room hall) => Objects.Count(o => o.Kind == ObjKind.Cdu && o.Status == ObjStatus.Live && !o.Broken && o.Floor == hall.Floor && hall.Contains(o.X, o.Z)) * HostingCatalog.CduKw;

    /// <summary>GPU racks (hosting racks of the GPU kind) and how many of them run right now.</summary>
    [JsonIgnore] public List<PlacedObject> GpuRacks { get { var roles = GpuRoles(); return roles == null ? new() : HostRacks.Where(o => roles.TryGetValue(o.Id, out var r) && r == HostRack.Gpu).ToList(); } }

    /// <summary>GPUs whose rack is running and online.</summary>
    [JsonIgnore]
    public int GpuOnline
    {
        get
        {
            var racks = GpuRacks;
            if (racks.Count == 0) return 0;
            var working = WorkingRacks();
            var share = racks.Count(o => working.Contains(o.Id)) / (double)racks.Count;
            return (int)Math.Floor(GpuTotal * share + 1e-9);
        }
    }

    /// <summary>
    /// GPU servers the campus has room for: hosting racks the other products leave free (they spill to the hosting
    /// locations first), and only as many GPU racks as the hosting halls can power and cool. The team never turns a rack
    /// into a GPU rack that the hall cannot carry; what is short shows as <see cref="GpuLimit"/>.
    /// </summary>
    public int GpuServerRoom()
    {
        var t = GpuRackTier;
        var campus = CloudRacksBuilt;
        var others = Hosting.TotalServers - GpuServers;
        var otherRacks = Math.Max(0, (int)Math.Ceiling((others - RemoteCloudRacks * HostingCatalog.ServersPerRack) / (double)HostingCatalog.ServersPerRack));
        var byRacks = Math.Max(0, campus - otherRacks);
        var (extra, _) = GpuHeadroom();
        var have = GpuRacksNeeded;
        return Math.Min(byRacks, have + extra) * t.Servers;
    }

    /// <summary>What stops the next GPU rack: null, or "power", "cooling", "liquid", "pdu" or "racks".</summary>
    [JsonIgnore] public string GpuLimit => GpuHeadroom().limit;

    /// <summary>
    /// Extra GPU racks the hosting halls can carry on top of the GPU racks they have: every new one replaces a normal rack
    /// (6 kW) by a GPU rack of the chosen design. Power (the hall's PDUs/busbar and the site's IT power), air cooling and
    /// CDU capacity each set a limit; the smallest wins.
    /// </summary>
    public (int extra, string limit) GpuHeadroom()
    {
        var t = GpuRackTier;
        var inf = Infra;
        if (inf == null) return (0, "power");
        var c = Creative;
        var basic = Catalog.Objects[ObjKind.Rack].PowerKw;
        var site = c.NoPowerLimit ? double.MaxValue : inf.UsableItKw - inf.ItDemandKw;
        var dPower = t.Kw - basic;
        var dAir = t.Kw * (1 - t.Liquid) - basic;
        var dLiquid = t.Kw * t.Liquid;
        var total = 0; string limit = null; var best = int.MaxValue;
        foreach (var h in inf.Halls.Where(x => IsHostingHall(x.Room)))
        {
            // the biggest single feed must carry a whole GPU rack (a PDU 75 cannot)
            var feeds = inf.Tree?.SourcesIn(h.Room).Where(n => n.Connected).ToList() ?? new();
            if (!c.NoPowerLimit && !feeds.Any(n => n.CapacityKw >= t.Kw)) { Keep(0, "pdu"); continue; }
            var power = c.NoPowerLimit ? int.MaxValue : (int)Math.Floor(Math.Max(0, h.DistributionKw - h.ItKw) / dPower + 1e-9);
            var air = c.NoCoolingLimit || dAir <= 0 ? int.MaxValue : (int)Math.Floor(Math.Max(0, h.CoolKw - h.AirKw) / dAir + 1e-9);
            var liquid = c.NoCoolingLimit || !t.Cdu ? int.MaxValue : (int)Math.Floor(Math.Max(0, h.CduKw - h.CduNeedKw) / dLiquid + 1e-9);
            var n = Math.Min(10_000, Math.Min(power, Math.Min(air, liquid)));
            Keep(n, n == power ? "power" : n == liquid ? "liquid" : "cooling");
            total += n;
        }
        void Keep(int n, string why) { if (n < best) { best = n; limit = why; } }
        if (site < double.MaxValue) { var bySite = (int)Math.Floor(Math.Max(0, site) / dPower + 1e-9); if (bySite < total) { total = bySite; limit = "power"; } }
        if (total > 0) limit = null;
        return (total, limit);
    }

    /// <summary>Value per month of the GPU cloud: on demand at today's use plus the reserved contracts.</summary>
    [JsonIgnore] public long GpuMonthly => Hosting.GpuOnDemandMonthly + GpuReservedMonthly;

    public string SignGpuDeal(GpuDeal d)
    {
        var h = Hosting;
        if (d == null || d.Signed || !h.GpuDeals.Contains(d)) return "msg_nothing_changed";
        if (!ProductOpen(HostProduct.Gpu)) return "msg_needs_research";
        d.Signed = true; d.DeadlineDay = Math.Floor(Day) + d.DeliverDays; d.EndDay = d.DeadlineDay + d.Months * 30;
        Notes.Add(("msg_gpu_deal_signed", $"{d.Name}¦{d.Gpus}"));
        RingGong("gong_deal", d.Name);
        Touch(false);
        return null;
    }

    public void DeclineGpuDeal(GpuDeal d) { if (d != null && !d.Signed) { Hosting.GpuDeals.Remove(d); Touch(false); } }

    /// <summary>The GPU team orders servers by itself; this is where they are paid.</summary>
    void OrderGpuServers(int qty)
    {
        var cost = qty * HostingCatalog.GpuServerCost;
        if (!Creative.UnlimitedMoney) { Money -= cost; Book("cost_hosting", -cost); }
        var lead = Creative.InstantBuild ? 0 : HostingCatalog.GpuLeadDays * (SupplyCrunch && SupplyKind != 1 ? 2 : 1);
        Hosting.GpuOrders.Add(new ServerOrder { Qty = qty, ArriveDay = Math.Floor(Day) + lead, Brand = HostingCatalog.Brands[(Hosting.GpuOrders.Count + qty) % HostingCatalog.Brands.Length] });
    }

    /// <summary>GPU servers the team wants: reserved contracts plus on-demand use with the stock policy's headroom.</summary>
    [JsonIgnore]
    public int GpuServersWanted
    {
        get
        {
            var h = Hosting;
            var onDemand = h.Count(h.Customers, HostProduct.Gpu) * HostingCatalog.GpuPerCustomer * (1 + HostingCatalog.GpuHeadroom[h.Pol(HostPolicy.Stock)]);
            return (int)Math.Ceiling((GpuCommitted + onDemand) / HostingCatalog.GpuPerServer);
        }
    }

    /// <summary>
    /// One day of the GPU cloud, after the other products: deliveries, installs, reserved contracts first, on-demand use with
    /// what is left, re-ordering and new contract offers. Its own random stream keeps the older parts deterministic.
    /// </summary>
    void GpuCloudDay(int day, HostDayTally tally)
    {
        var h = Hosting;
        if (!ProductOpen(HostProduct.Gpu)) return;
        var rng = new Random(day * 4517 + 3);
        foreach (var o in h.GpuOrders.Where(o => day >= o.ArriveDay).ToList()) { h.GpuStock += o.Qty; h.GpuOrders.Remove(o); }
        // contracts: offers expire, finished ones end
        h.GpuDeals.RemoveAll(d => !d.Signed && day >= d.ExpiresDay);
        foreach (var d in h.GpuDeals.Where(d => d.Signed && day >= d.EndDay).ToList()) { h.GpuDeals.Remove(d); Notes.Add(("msg_gpu_deal_end", d.Name)); }
        // installs: hosting engineers put new GPU servers in the GPU racks as long as there is room on the campus
        var servers = GpuServers;
        var engineers = CountOf(StaffRole.HostingEngineer);
        var room = GpuServerRoom();
        var install = Math.Min(h.GpuStock, Math.Min(Math.Max(0, GpuServersWanted - servers), Math.Min(Math.Max(0, room - servers), engineers > 0 ? engineers * HostingCatalog.GpuInstallPerEngineer : 1)));
        if (install > 0) { h.GpuStock -= install; h.Servers[HostProduct.Gpu] = servers + install; h.InstalledToday += install; }
        // reserved contracts get their GPUs first, in the order they were signed
        var online = GpuOnline;
        var given = 0;
        foreach (var d in h.GpuDeals.Where(d => d.Signed).OrderBy(d => d.Id))
        {
            // GPUs already handed over stay theirs; new ones only from what is online and not given yet
            given += d.Delivered;
        }
        foreach (var d in h.GpuDeals.Where(d => d.Signed).OrderBy(d => d.Id))
        {
            var add = Math.Max(0, Math.Min(d.Gpus - d.Delivered, online - given));
            if (add > 0)
            {
                d.Delivered += add; given += add;
                if (d.Delivered >= d.Gpus) Notes.Add(("msg_gpu_deal_done", $"{d.Name}¦{d.Gpus}"));
            }
            if (!d.Late && d.Delivered < d.Gpus && day >= d.DeadlineDay)
            {
                // too late: a penalty on the missing part, and the start-up tells everyone
                d.Late = true;
                var penalty = (long)Math.Round((d.Gpus - d.Delivered) * d.PricePerHour * 720 * 0.5);
                Pay("cost_sla", penalty);
                Reputation = Math.Max(0, Reputation - 2);
                Notes.Add(("msg_gpu_deal_late", $"{d.Name}¦{d.Gpus - d.Delivered}"));
            }
        }
        // on demand: the teams use what is left; when it is sold out some go to a rival cloud
        var customers = h.Count(h.Customers, HostProduct.Gpu);
        var demand = customers * HostingCatalog.GpuPerCustomer * (0.8 + 0.4 * rng.NextDouble()) * (Epoch.AddDays(day).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 0.85 : 1);
        var free = Math.Max(0, online - given);
        var busy = Math.Min(demand, free);
        if (demand > free + 0.5 && customers > 0)
        {
            h.GpuSoldOutDays++;
            var unmet = (demand - free) / demand;
            var lose = Math.Min(customers, (int)Math.Floor(customers * 0.01 * unmet + rng.NextDouble() * unmet));
            if (lose > 0) { h.Customers[HostProduct.Gpu] = customers - lose; h.Churned += lose; tally.Churn[(int)ChurnReason.Waiting] += lose; }
        }
        var price = GpuHourPriceNow;
        h.GpuOnDemandMonthly = (long)Math.Round(busy * 24 * 30 * price);
        h.GpuHoursSold += (busy + given) * 24;
        // orders: the team keeps enough servers coming for the contracts and on-demand use, as far as the halls have room
        var owned = GpuServers + h.GpuStock + h.GpuOrders.Sum(o => o.Qty);
        var want = Math.Min(GpuServersWanted, GpuServerRoom());
        if (want > owned)
        {
            var qty = want - owned;
            if (CanAfford(qty * HostingCatalog.GpuServerCost)) OrderGpuServers(qty);
            else if (day % 7 == 0) Notes.Add(("msg_gpu_no_money", qty.ToString()));
        }
        else if (GpuServersWanted > owned && room <= GpuServers && day % 7 == 0) Notes.Add(("msg_gpu_no_room", null));
        // AI start-ups knock on the door
        if (day >= h.NextGpuDealDay && (customers >= 3 || GpuServers > 0))
        {
            h.NextGpuDealDay = day + 25 + rng.Next(30);
            var cap = (int)Math.Floor(Math.Max(GpuTotal, GpuServerRoom() * HostingCatalog.GpuPerServer) * HostingCatalog.GpuReserveCap[h.Pol(HostPolicy.GpuSales)]) - GpuCommitted;
            // now and then the classic: 512 GPUs, for yesterday
            var gpus = rng.Next(6) == 0 ? 512 : 64 * (1 + rng.Next(6));
            if (gpus > cap) gpus = cap / 64 * 64;
            if (gpus >= 64)
            {
                var name = HostingCatalog.AiStartups[rng.Next(HostingCatalog.AiStartups.Length)];
                h.GpuDeals.Add(new GpuDeal
                {
                    Id = NextId++, Name = name, Gpus = gpus, PricePerHour = Math.Round(1.5 + rng.NextDouble() * 0.6, 2), Months = new[] { 3, 6, 12, 24 }[rng.Next(4)],
                    DeliverDays = 7 + rng.Next(4) * 7, ExpiresDay = day + 10, Quote = rng.Next(HostingCatalog.GpuQuotes),
                });
                Notes.Add(("msg_gpu_deal_new", $"{name}¦{gpus}"));
            }
        }
        h.GpuLog.Add(new GpuSample
        {
            Day = day, Gpus = GpuTotal, Online = online, Reserved = given, Busy = (float)busy, Demand = (float)demand,
            Revenue = (float)(busy * 24 * price + h.GpuDeals.Where(d => d.Signed).Sum(d => d.Delivered * d.PricePerHour * 24)),
        });
        if (h.GpuLog.Count > HostingCatalog.MaxGpuSamples) h.GpuLog.RemoveRange(0, h.GpuLog.Count - HostingCatalog.MaxGpuSamples);
    }

    /// <summary>Average GPU utilisation over the last days (0..1), or null without GPUs.</summary>
    public double? GpuUtilisation(int days = 30)
    {
        var list = Hosting.GpuLog.Where(x => x.Day > Day - days && x.Online > 0).ToList();
        return list.Count == 0 ? null : list.Average(x => x.Utilisation);
    }

    /// <summary>
    /// Load and temperature of every GPU rack for the heat map: kW drawn now (idle GPUs still draw a third) and an estimate
    /// of the water/air leaving it. Racks that are off draw nothing.
    /// </summary>
    public List<(PlacedObject rack, double kw, double temp, bool on)> GpuRackHeat()
    {
        var list = new List<(PlacedObject, double, double, bool)>();
        var racks = GpuRacks;
        if (racks.Count == 0) return list;
        var t = GpuRackTier;
        var last = Hosting.GpuLog.LastOrDefault();
        var use = last?.Utilisation ?? 0;
        var working = WorkingRacks();
        var left = GpuServers;
        for (var i = 0; i < racks.Count; i++)
        {
            var o = racks[i];
            var fill = Math.Clamp(left / (double)t.Servers, 0, 1);
            left -= t.Servers;
            var on = working.Contains(o.Id);
            // small spread per rack so the map looks like a real one
            var spread = ((o.Id * 7919) % 17) / 100.0 - 0.08;
            var kw = on ? t.Kw * fill * Math.Clamp(0.33 + 0.67 * use + spread, 0.2, 1) : 0;
            var temp = on ? 24 + 22 * kw / Math.Max(1, t.Kw) * (t.Cdu ? 0.8 : 1) : 0;
            list.Add((o, kw, temp, on));
        }
        return list;
    }

    /// <summary>Hosting in an older savegame (format 17): the GPU servers stay (now 8 GPUs each), nobody waits for one any more.</summary>
    void MigrateGpuCloud()
    {
        Hosting ??= new();
        Hosting.GpuOrders ??= new(); Hosting.GpuDeals ??= new(); Hosting.GpuLog ??= new();
        Hosting.Waiting?.Remove(HostProduct.Gpu);
        if (Hosting.Started && ProductOpen(HostProduct.Gpu)) Notes.Add(("msg_gpu_cloud_open", null));
    }
}
