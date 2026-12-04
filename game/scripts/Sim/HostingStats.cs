using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>Why a hosting customer left. Kept per day so the Customers dashboard can show what drives churn.</summary>
/// <summary>Why a hosting customer left (new reasons at the end). Blocked: wrongly blocked by a strict abuse policy (phase B).</summary>
public enum ChurnReason { Natural, Cheaper, Slow, Outage, Support, Waiting, Blocked }

/// <summary>What a support ticket is about. Each kind has a real cause in the simulation.</summary>
public enum TicketKind { Question, Slow, Outage, Abuse, Billing }

/// <summary>One day of the hosting company (hosting phase A): what the Hosting dashboards draw.</summary>
public class HostSample
{
    public const int Products = 8, Reasons = 7, Kinds = 5, Steps = 3;
    public int Day;
    /// <summary>Customers and monthly revenue per product (big contracts count as dedicated).</summary>
    public int[] Customers = new int[Products];
    public long[] Revenue = new long[Products];
    public int[] Signups = new int[Products];
    public int[] Churn = new int[Reasons];
    /// <summary>New tickets per kind that day, open tickets at the end of the day and the average first answer in hours.</summary>
    public float[] Tickets = new float[Kinds];
    public float Backlog, ResponseH;
    /// <summary>Traffic out of the hosting company in Gbit/s: day average, busiest hour, 95th percentile of the last 30 days; traffic in (average).</summary>
    public float OutAvg, OutPeak, P95, InAvg;
    public float Satisfaction, Uptime;
    public int Servers, Capacity, Stock;
    /// <summary>Internal settlement per month at that day: rack rent and bandwidth the hosting company pays your datacenter.</summary>
    public long RackRent, Bandwidth;
    /// <summary>Customers that moved up the ladder that day: web → VPS, VPS → dedicated, dedicated → colocation.</summary>
    public int[] Ladder = new int[Steps];

    public int TotalCustomers => Customers.Sum();
    public long TotalRevenue => Revenue.Sum();
    public int TotalSignups => Signups.Sum();
    public int TotalChurn => Churn.Sum();
    public float TotalTickets => Tickets.Sum();
}

/// <summary>A ticket that came in, for the ticker on the Support tab. The text is picked by the screen (funny or plain).</summary>
public class HostTicket
{
    public double Day { get; set; }
    public TicketKind Kind { get; set; }
    public HostProduct Product { get; set; }
    public string Customer { get; set; } = "";
    /// <summary>Which of the funny lines of this kind (0..2).</summary>
    public int Variant { get; set; }
}

/// <summary>What happened in one hosting day, filled by <c>HostingDay</c> and turned into a <see cref="HostSample"/>.</summary>
public class HostDayTally
{
    public readonly int[] Signups = new int[HostSample.Products];
    public readonly int[] Churn = new int[HostSample.Reasons];
    public int[] Ladder = new int[HostSample.Steps];
}

/// <summary>Traffic per hosting product: how much a customer sends, when in the day, and how much comes in.</summary>
public static class HostingTraffic
{
    /// <summary>Average Mbit/s out per customer (per server for big contracts), and inbound relative to outbound.</summary>
    public static readonly double[] MbpsPerCustomer = { 1.5, 40, 25, 0.8, 1.2, 0.3, 6, 0 };
    public static readonly double[] InShare = { 0.35, 0.3, 0.6, 0.9, 2.5, 0.25, 0.5, 0 };
    public const double BigDealMbps = 30;

    /// <summary>Shape of a day per product (not normalised): web and VPS peak in the evening, dedicated in office hours, backups at night.</summary>
    static double Shape(HostProduct p, double h) => p switch
    {
        HostProduct.Vps => 0.42 + 0.22 * Math.Sin((h - 9) / 24 * 2 * Math.PI) + 0.38 * Math.Exp(-Math.Pow((h - 21) / 2.4, 2)),
        HostProduct.Dedicated => 0.75 + 0.25 * Math.Sin((h - 8) / 24 * 2 * Math.PI),
        HostProduct.Gpu => 0.95 + 0.05 * Math.Sin((h - 12) / 24 * 2 * Math.PI),
        HostProduct.Storage => 0.7 + 0.3 * Math.Sin((h - 14) / 24 * 2 * Math.PI),
        HostProduct.Backup => 0.3 + 2.2 * Math.Exp(-Math.Pow((h - 3) / 1.6, 2)),
        // webshops and club sites: office hours with a small evening bump
        HostProduct.Web => 0.35 + 0.6 * Math.Exp(-Math.Pow((h - 13) / 4, 2)) + 0.25 * Math.Exp(-Math.Pow((h - 20) / 2, 2)),
        // gamers: after school and late in the evening
        HostProduct.Game => 0.2 + 1.3 * Math.Exp(-Math.Pow((h - 21.5) / 2.4, 2)) + 0.35 * Math.Exp(-Math.Pow((h - 16) / 2.5, 2)),
        _ => 1,
    };

    static readonly double[] Mean = Enum.GetValues<HostProduct>().Select(p => Enumerable.Range(0, 96).Average(i => Shape(p, i / 4.0))).ToArray();

    /// <summary>The day profile of a product, 1 on average over the day.</summary>
    public static double Profile(HostProduct p, double hours)
    {
        var h = ((hours % 24) + 24) % 24;
        return Shape(p, h) / Mean[(int)p];
    }

    /// <summary>A small, repeatable wobble per day and hour (about ±6%) so the charts look alive.</summary>
    public static double Wobble(int day, int hour)
    {
        var x = (uint)(day * 7919 + hour * 104729 + 17);
        x ^= x >> 13; x *= 0x5bd1e995; x ^= x >> 15;
        return 1 + 0.06 * ((x % 2001) / 1000.0 - 1);
    }
}

/// <summary>Hosting phase A: statistics of the hosting company, churn reasons, tickets, traffic and the internal settlement.</summary>
public partial class GameState
{
    /// <summary>What the hosting company pays your datacenter: list price per rack per month, and per Mbit (95th percentile) per month.</summary>
    public const double InternalMbitPrice = 0.25;
    public static long InternalRackPrice => Org.PriceRack16;
    public const int MaxHostSamples = 800;

    /// <summary>Gbit/s out of the hosting company at this moment of the day (all cloud racks up).</summary>
    public double HostingGbpsAt(double hours)
    {
        var h = Hosting;
        if (h == null || !h.Started) return 0;
        double mbps = 0;
        foreach (var d in HostingCatalog.Products)
            mbps += h.Count(h.Customers, d.Product) * HostingTraffic.MbpsPerCustomer[(int)d.Product] * PeakProfile(d.Product, hours);
        mbps += h.BigDeals.Where(b => b.Signed).Sum(b => b.Delivered) * HostingTraffic.BigDealMbps * PeakProfile(HostProduct.Dedicated, hours);
        return mbps / 1000;
    }

    /// <summary>Gbit/s of one product at this moment of the day (big contracts count as dedicated).</summary>
    public double ProductGbpsAt(HostProduct p, double hours)
    {
        var h = Hosting;
        if (h == null || !h.Started) return 0;
        var n = h.Count(h.Customers, p) * HostingTraffic.MbpsPerCustomer[(int)p];
        if (p == HostProduct.Dedicated) n += h.BigDeals.Where(b => b.Signed).Sum(b => b.Delivered) * HostingTraffic.BigDealMbps;
        return n * PeakProfile(p, hours) / 1000;
    }

    /// <summary>Gbit/s into the hosting company at this moment (uploads, backups coming in).</summary>
    public double HostingInGbpsAt(double hours) =>
        HostingCatalog.Products.Sum(d => ProductGbpsAt(d.Product, hours) * HostingTraffic.InShare[(int)d.Product]);

    /// <summary>Monthly value per product right now: customers times price, with the uptime discount (big contracts under dedicated).</summary>
    public long ProductMonthly(HostProduct p)
    {
        var h = Hosting;
        if (!h.Started) return 0;
        double v = p == HostProduct.Gpu ? GpuMonthly : h.Count(h.Customers, p) * HostPrice(p) * BurstFactor(p);
        if (p == HostProduct.Dedicated) v += h.BigDeals.Where(b => b.Signed).Sum(b => b.Servers <= 0 ? 0 : b.Monthly * b.Delivered / b.Servers);
        return (long)Math.Round(v * h.Uptime);
    }

    /// <summary>Internal rack rent per month: every live rack in an own-cloud hall at the list price.</summary>
    [JsonIgnore] public long InternalRackRent => Hosting.Started ? CloudRacksBuilt * InternalRackPrice + GpuRackRentExtra : 0;
    /// <summary>Phase E: a GPU rack pays for its power like a 16 A rack does for 3.7 kW.</summary>
    [JsonIgnore] long GpuRackRentExtra => GpuServers == 0 ? 0 : (long)Math.Round(GpuRacks.Count(o => o.Status == ObjStatus.Live) * InternalRackPrice * (GpuRackTier.Kw / 3.7 - 1));

    /// <summary>Internal bandwidth per month: the 95th percentile of the last 30 days in Mbit times the internal price.</summary>
    [JsonIgnore] public long InternalBandwidth => Hosting.Started ? (long)Math.Round(HostingP95 * 1000 * InternalMbitPrice) : 0;

    /// <summary>95th percentile of the hourly hosting traffic over the last 30 days, Gbit/s.</summary>
    [JsonIgnore] public double HostingP95 => Network.P95(Hosting.HourGbps);

    /// <summary>Result of the hosting company per month after paying your datacenter.</summary>
    [JsonIgnore] public long HostingResult => HostingMonthly - HostingCostMonthly - InternalRackRent - InternalBandwidth;

    /// <summary>Called at the end of <c>HostingDay</c>: tickets, traffic and one statistics sample.</summary>
    void HostingStatsDay(int day, HostDayTally t)
    {
        var h = Hosting;
        // ---- tickets by kind; the hosting engineers answer them ----
        // customers weighted by how chatty their product is (web customers ask a lot, storage customers hardly)
        var cust = TicketCustomers;
        var nodeFill = SharedFill();
        var vps = h.Count(h.Customers, HostProduct.Vps);
        // VPS neighbours notice an oversubscribed node more; throttling at a peak makes everyone a bit slower
        var vpsShare = vps / Math.Max(1.0, h.TotalCustomers);
        var slow = 1 + (HostingCatalog.OversubSlow[h.Pol(HostPolicy.Oversub)] - 1) * vpsShare + (h.Pol(HostPolicy.Peak) == 0 ? 0.2 : 0);
        var tk = new float[HostSample.Kinds];
        tk[(int)TicketKind.Question] = (float)(cust / 250.0 * 0.45);
        tk[(int)TicketKind.Billing] = (float)(cust / 250.0 * 0.15);
        tk[(int)TicketKind.Abuse] = (float)((vps + 0.4 * h.Count(h.Customers, HostProduct.Web) + 0.3 * h.Count(h.Customers, HostProduct.Game)) / 250.0 * 0.25 * HostingCatalog.AbuseTickets[h.Pol(HostPolicy.Abuse)]);
        tk[(int)TicketKind.Slow] = (float)(cust / 250.0 * (0.15 + Math.Max(0, nodeFill - 0.7) * 1.5) * slow);
        tk[(int)TicketKind.Outage] = (float)(h.Uptime < 0.99 ? 20 : cust / 250.0 * 0.03);
        var answered = TicketsAnswered;
        var newTickets = tk.Sum();
        h.Backlog = Math.Max(0, h.Backlog + newTickets - answered);
        // first answer: set by the support level, plus the queue in front of you
        var baseH = BaseAnswerHours;
        h.ResponseHours = answered <= 0 ? (newTickets > 0 ? 48 : 0) : Math.Min(72, baseH + h.Backlog / (answered / 24.0));
        AddTickets(day, tk);

        // ---- traffic: 24 hourly values of today, 30 days kept for the 95th percentile ----
        double sum = 0, peak = 0, inSum = 0;
        for (var hr = 0; hr < 24; hr++)
        {
            var g = HostingGbpsAt(hr) * HostingTraffic.Wobble(day, hr) * h.Uptime;
            sum += g; peak = Math.Max(peak, g);
            inSum += HostingInGbpsAt(hr) * HostingTraffic.Wobble(day + 7, hr) * h.Uptime;
            h.HourGbps.Add((float)Math.Round(g, 3));
        }
        if (h.HourGbps.Count > 720) h.HourGbps.RemoveRange(0, h.HourGbps.Count - 720);

        // ---- the internal settlement is paid daily (see GrowthMoney) ----
        var sample = new HostSample
        {
            Day = day, Backlog = (float)h.Backlog, ResponseH = (float)h.ResponseHours,
            OutAvg = (float)(sum / 24), OutPeak = (float)peak, InAvg = (float)(inSum / 24), P95 = (float)HostingP95,
            Satisfaction = (float)h.Satisfaction, Uptime = (float)h.Uptime,
            Servers = h.TotalServers, Capacity = ServerCapacity, Stock = h.Stock,
            RackRent = InternalRackRent, Bandwidth = InternalBandwidth,
        };
        for (var i = 0; i < HostSample.Products; i++)
        {
            var p = (HostProduct)i;
            sample.Customers[i] = h.Count(h.Customers, p);
            sample.Revenue[i] = ProductMonthly(p);
            sample.Signups[i] = t.Signups[i];
        }
        Array.Copy(t.Churn, sample.Churn, HostSample.Reasons);
        Array.Copy(tk, sample.Tickets, HostSample.Kinds);
        Array.Copy(t.Ladder, sample.Ladder, HostSample.Steps);
        for (var i = 0; i < HostSample.Reasons; i++) if (t.Churn[i] > 0) h.ChurnBy[(ChurnReason)i] = h.ChurnBy.GetValueOrDefault((ChurnReason)i) + t.Churn[i];
        h.Samples.RemoveAll(x => x.Day == day);
        h.Samples.Add(sample);
        ThinSamples(h.Samples);
    }

    /// <summary>How full the servers of the shared products are on average (customers per server against what fits).</summary>
    public double SharedFill()
    {
        var h = Hosting;
        double used = 0, room = 0;
        foreach (var d in HostingCatalog.Products.Where(Shared))
        {
            used += h.Count(h.Customers, d.Product);
            room += h.Count(h.Servers, d.Product) * PerServer(d.Product);
        }
        return room <= 0 ? 0 : used / room;
    }

    /// <summary>A few of today's tickets go into the ticker, with a customer name and a line picked by the screen.</summary>
    void AddTickets(int day, float[] tk)
    {
        var h = Hosting;
        var total = tk.Sum();
        if (total < 0.5) return;
        var rng = new Random(day * 977 + 31);
        var n = Math.Min(3, (int)Math.Ceiling(total / 4));
        for (var i = 0; i < n; i++)
        {
            var pick = rng.NextDouble() * total;
            var kind = TicketKind.Question;
            for (var k = 0; k < tk.Length; k++) { pick -= tk[k]; if (pick <= 0) { kind = (TicketKind)k; break; } }
            var open = HostingCatalog.Products.Where(d => h.Count(h.Customers, d.Product) > 0).Select(d => d.Product).ToList();
            var prod = kind == TicketKind.Abuse || open.Count == 0 ? HostProduct.Vps : open[rng.Next(open.Count)];
            h.Recent.Insert(0, new HostTicket { Day = day + rng.NextDouble() * 0.99, Kind = kind, Product = prod, Customer = Org.Company(rng), Variant = rng.Next(HostingCatalog.TicketVariants) });
        }
        if (h.Recent.Count > 14) h.Recent.RemoveRange(14, h.Recent.Count - 14);
    }

    /// <summary>Spreads the customers that left today over the reasons, in proportion to what drove them out.</summary>
    static void AttributeChurn(HostDayTally t, int lost, int level, double satisfaction, double uptime, double fill, bool rivalCheaper = false)
    {
        if (lost <= 0) return;
        var w = new double[HostSample.Reasons];
        var cf = HostingCatalog.ChurnFactor[level];
        w[(int)ChurnReason.Natural] = 0.7;
        w[(int)ChurnReason.Cheaper] = Math.Max(0.02, cf - 0.7) + (rivalCheaper ? 0.5 : 0);
        w[(int)ChurnReason.Support] = satisfaction < 50 ? 1.5 * cf : Math.Max(0, (85 - satisfaction) / 85 * 0.3);
        w[(int)ChurnReason.Outage] = uptime < 0.99 ? cf * (satisfaction < 50 ? 2.5 : 1) : 0;
        w[(int)ChurnReason.Slow] = fill > 0.9 ? 0.4 : fill > 0.8 ? 0.15 : 0;
        var sum = w.Sum();
        // largest remainder so the parts add up to the customers lost
        var parts = w.Select(x => lost * x / sum).ToArray();
        var whole = parts.Select(x => (int)Math.Floor(x)).ToArray();
        var left = lost - whole.Sum();
        foreach (var i in Enumerable.Range(0, parts.Length).OrderByDescending(i => parts[i] - whole[i]).ThenBy(i => i).Take(left)) whole[i]++;
        for (var i = 0; i < whole.Length; i++) t.Churn[i] += whole[i];
    }

    /// <summary>Daily for the last 400 days, weekly before that, never more than <see cref="MaxHostSamples"/>.</summary>
    public static void ThinSamples(List<HostSample> list)
    {
        if (list.Count <= MaxHostSamples) return;
        var last = list[^1].Day;
        list.RemoveAll(x => x.Day < last - 400 && x.Day % 7 != 0);
        if (list.Count <= MaxHostSamples) return;
        list.RemoveAll(x => x.Day < last - 400 - 7 * 200 && x.Day % 28 != 0);
        while (list.Count > MaxHostSamples) list.RemoveAt(0);
    }

    /// <summary>Hosting samples of the last <paramref name="days"/> days (0 = all).</summary>
    public List<HostSample> HostSamplesSince(int days)
    {
        var all = Hosting.Samples;
        if (all.Count == 0) return all;
        var from = days <= 0 ? int.MinValue : all[^1].Day - days;
        return all.Where(x => x.Day > from).ToList();
    }

    /// <summary>
    /// Days until something runs full at the current pace, from the trend of the last 30 days: <paramref name="used"/> against <paramref name="room"/>.
    /// Null when it is not growing (or there is too little history).
    /// </summary>
    public static double? FullInDays(IReadOnlyList<(double day, double v)> history, double room)
    {
        if (history.Count < 5) return null;
        var n = history.Count;
        double mx = history.Average(p => p.day), my = history.Average(p => p.v);
        double num = 0, den = 0;
        foreach (var (x, y) in history) { num += (x - mx) * (y - my); den += (x - mx) * (x - mx); }
        if (den <= 0) return null;
        var slope = num / den;
        var now = history[^1].v;
        if (now >= room) return 0;
        if (slope <= 0.01) return null;
        return (room - now) / slope;
    }

    /// <summary>When the cloud racks are full of servers at the pace of the last 30 days.</summary>
    [JsonIgnore]
    public double? RacksFullInDays
    {
        get
        {
            var st = HostSamplesSince(30);
            return st.Count == 0 ? null : FullInDays(st.Select(x => ((double)x.Day, (double)x.Servers)).ToList(), ServerCapacity);
        }
    }

    /// <summary>When the servers in use for a shared product are full of customers if no server is added (pace of the last 30 days).</summary>
    public double? NodesFullInDays(HostProduct p)
    {
        var d = HostingCatalog.Def(p);
        var st = HostSamplesSince(30);
        if (st.Count == 0) return null;
        if (d.NoServers) return null;
        var room = d.Dedicated ? Hosting.Count(Hosting.Servers, p) : Hosting.Count(Hosting.Servers, p) * PerServer(p);
        if (room <= 0) return null;
        return FullInDays(st.Select(x => ((double)x.Day, (double)x.Customers[(int)p])).ToList(), room);
    }

    /// <summary>Days of stock left at the install pace of the last 30 days, or null when nothing is being installed.</summary>
    [JsonIgnore]
    public double? StockDaysLeft
    {
        get
        {
            var st = HostSamplesSince(30);
            if (st.Count < 5) return null;
            var installed = st[^1].Servers - st[0].Servers;
            if (installed <= 0) return null;
            return Hosting.Stock / (installed / (double)Math.Max(1, st[^1].Day - st[0].Day));
        }
    }

    /// <summary>The hosting director's one-line advice for the overview, with its arguments. Null when all is well.</summary>
    public (string key, object[] args)? HostingAdvice()
    {
        var h = Hosting;
        if (!h.Started) return null;
        if (ServerCapacity == 0) return ("hd_adv_no_racks", Array.Empty<object>());
        var full = RacksFullInDays;
        if (h.TotalServers >= ServerCapacity) return ("hd_adv_racks_full", Array.Empty<object>());
        if (full is double f && f < 45) return ("hd_adv_racks_soon", new object[] { Math.Ceiling(f) });
        if (h.Uptime < 0.99) return ("hd_adv_outage", new object[] { (h.Uptime * 100).ToString("0.0", CultureInfo.InvariantCulture) });
        if (h.Backlog > 20) return ("hd_adv_backlog", new object[] { Math.Round(h.Backlog) });
        if (h.Stock == 0 && h.Waiting.Values.Sum() > 0) return ("hd_adv_stock_out", new object[] { h.Waiting.Values.Sum() });
        if (StockDaysLeft is double sd && sd < 10 && h.Stock > 0) return ("hd_adv_stock", new object[] { Math.Ceiling(sd) });
        if (SharedFill() > 0.85) return ("hd_adv_nodes", new object[] { Math.Round(SharedFill() * 100) });
        if (h.Samples.Count >= 30 && HostingResult < 0) return ("hd_adv_loss", Array.Empty<object>());
        return null;
    }

    static readonly CultureInfo HInv = CultureInfo.InvariantCulture;

    public static string EncodeHostSamples(List<HostSample> list)
    {
        if (list == null || list.Count == 0) return "";
        var sb = new StringBuilder();
        static string J<T>(T[] a) => string.Join("/", a.Select(x => Convert.ToString(x, HInv)));
        static string F(float[] a) => string.Join("/", a.Select(x => x.ToString("0.##", HInv)));
        foreach (var s in list)
        {
            sb.Append(HInv, $"{s.Day},{J(s.Customers)},{J(s.Revenue)},{J(s.Signups)},{J(s.Churn)},{F(s.Tickets)},{s.Backlog:0.#},{s.ResponseH:0.##},");
            sb.Append(HInv, $"{s.OutAvg:0.###},{s.OutPeak:0.###},{s.P95:0.###},{s.InAvg:0.###},{s.Satisfaction:0.#},{s.Uptime:0.#####},{s.Servers},{s.Capacity},{s.Stock},{s.RackRent},{s.Bandwidth},{J(s.Ladder)};");
        }
        return sb.ToString();
    }

    public static List<HostSample> DecodeHostSamples(string text)
    {
        var list = new List<HostSample>();
        if (string.IsNullOrEmpty(text)) return list;
        static T[] A<T>(string v, int n, Func<string, T> parse)
        {
            var parts = v.Split('/');
            var a = new T[n];
            for (var i = 0; i < Math.Min(n, parts.Length); i++) a[i] = parse(parts[i]);
            return a;
        }
        foreach (var row in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = row.Split(',');
            if (p.Length < 19) continue;
            try
            {
                list.Add(new HostSample
                {
                    Day = int.Parse(p[0], HInv),
                    Customers = A(p[1], HostSample.Products, x => int.Parse(x, HInv)),
                    Revenue = A(p[2], HostSample.Products, x => long.Parse(x, HInv)),
                    Signups = A(p[3], HostSample.Products, x => int.Parse(x, HInv)),
                    Churn = A(p[4], HostSample.Reasons, x => int.Parse(x, HInv)),
                    Tickets = A(p[5], HostSample.Kinds, x => float.Parse(x, HInv)),
                    Backlog = float.Parse(p[6], HInv), ResponseH = float.Parse(p[7], HInv),
                    OutAvg = float.Parse(p[8], HInv), OutPeak = float.Parse(p[9], HInv), P95 = float.Parse(p[10], HInv), InAvg = float.Parse(p[11], HInv),
                    Satisfaction = float.Parse(p[12], HInv), Uptime = float.Parse(p[13], HInv),
                    Servers = int.Parse(p[14], HInv), Capacity = int.Parse(p[15], HInv), Stock = int.Parse(p[16], HInv),
                    RackRent = long.Parse(p[17], HInv), Bandwidth = long.Parse(p[18], HInv),
                    Ladder = p.Length > 19 ? A(p[19], HostSample.Steps, x => int.Parse(x, HInv)) : new int[HostSample.Steps],
                });
            }
            catch (FormatException) { }
            catch (OverflowException) { }
        }
        return list;
    }

    /// <summary>Hosting statistics in an older savegame (format 15): churn so far counts as natural, no history yet.</summary>
    void MigrateHostingStats()
    {
        Hosting ??= new();
        Hosting.HourGbps ??= new(); Hosting.ChurnBy ??= new(); Hosting.Recent ??= new();
        if (Hosting.ChurnBy.Count == 0 && Hosting.Churned > 0) Hosting.ChurnBy[ChurnReason.Natural] = Hosting.Churned;
    }
}
