using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>Things that happen to the hosting company by themselves (hosting phase D). New kinds go at the end: saves store the number.</summary>
public enum HostEventKind { Viral, Miner, DnsIntern, Oops, BlackFriday, RivalDown }

/// <summary>What an entry on the status page is about. New kinds go at the end.</summary>
public enum IncidentKind { Outage, Ddos, DdosScrubbed, Dns, Miner, Viral, Blocklist, BlackFriday, Doa }

/// <summary>A review on Hostkeurder, the (made-up) review site for hosters. The text is picked by the screen: funny or plain.</summary>
public class HostReview
{
    public double Day { get; set; }
    public int Stars { get; set; }
    public HostProduct Product { get; set; }
    public string Customer { get; set; } = "";
    /// <summary>What the review is about: key part of <c>hrev_&lt;topic&gt;</c> (support_fast, outage, viral_ok, ...).</summary>
    public string Topic { get; set; } = "general";
    public int Variant { get; set; }
    /// <summary>Months the customer has been with us (for the line under the review).</summary>
    public int Months { get; set; }
}

/// <summary>An incident on the status page, with an honest post-mortem (<c>hpm_&lt;kind&gt;</c>, funny or plain).</summary>
public class HostIncident
{
    public double Day { get; set; }
    public IncidentKind Kind { get; set; }
    public int Minutes { get; set; }
    /// <summary>0 = no impact, 1 = minor, 2 = major.</summary>
    public int Impact { get; set; }
    public string Arg { get; set; }
}

/// <summary>An event running right now (one at a time), shown on the Hosting overview.</summary>
public class HostEvent
{
    public HostEventKind Kind { get; set; }
    public double Day { get; set; }
    public double Until { get; set; }
    public string Customer { get; set; } = "";
    public string Arg { get; set; }
    /// <summary>How it turned out: 1 good, 0 neutral, -1 bad (picks the line on the card).</summary>
    public int Outcome { get; set; }
}

public static partial class HostingCatalog
{
    /// <summary>Hostkeurder keeps the last reviews; the score is their average.</summary>
    public const int MaxReviews = 40, MaxIncidents = 40, ReviewVariants = 3, TicketVariants = 6;
    /// <summary>Chance per day of an event once there are enough customers, and the quiet days after one.</summary>
    public const double EventChance = 0.045;
    public const int EventGap = 14;
}

/// <summary>Hosting phase D: reviews on Hostkeurder, the status page with post-mortems, events and the rivals' small news.</summary>
public partial class GameState
{
    /// <summary>The Hostkeurder score (1-5 stars): average of the reviews of the last 180 days, or what the satisfaction suggests without any.</summary>
    [JsonIgnore]
    public double HostScore
    {
        get
        {
            var h = Hosting;
            var recent = h.Reviews.Where(r => r.Day > Day - 180).ToList();
            if (recent.Count == 0) return Math.Round(Math.Clamp(1 + h.Satisfaction / 25, 1, 5), 1);
            return Math.Round(recent.Average(r => (double)r.Stars), 1);
        }
    }

    /// <summary>Sign-ups follow the Hostkeurder score a little once there are a few reviews: 3 stars is neutral.</summary>
    [JsonIgnore]
    public double ReviewFactor => Hosting.Reviews.Count < 5 ? 1 : Math.Clamp(1 + (HostScore - 3.5) * 0.06, 0.88, 1.1);

    /// <summary>Days since the last incident with impact (or since the start).</summary>
    [JsonIgnore]
    public double DaysWithoutIncident
    {
        get
        {
            var h = Hosting;
            var last = h.Incidents.Where(i => i.Impact >= 1).Select(i => i.Day).DefaultIfEmpty(h.StartedDay).Max();
            return Math.Max(0, Day - Math.Max(last, h.StartedDay));
        }
    }

    /// <summary>Days since the last major incident (or since the start), for the "a year without an outage" achievement.</summary>
    [JsonIgnore]
    public double DaysWithoutMajor
    {
        get
        {
            var h = Hosting;
            if (!h.Started) return 0;
            var last = h.Incidents.Where(i => i.Impact >= 2).Select(i => i.Day).DefaultIfEmpty(h.StartedDay).Max();
            return Math.Max(0, Day - Math.Max(last, h.StartedDay));
        }
    }

    /// <summary>Put an incident on the status page (newest first).</summary>
    public void Incident(double day, IncidentKind kind, int minutes, int impact, string arg = null)
    {
        var h = Hosting;
        h.Incidents.Insert(0, new HostIncident { Day = day, Kind = kind, Minutes = minutes, Impact = impact, Arg = arg });
        if (h.Incidents.Count > HostingCatalog.MaxIncidents) h.Incidents.RemoveRange(HostingCatalog.MaxIncidents, h.Incidents.Count - HostingCatalog.MaxIncidents);
    }

    void Review(double day, int stars, string topic, Random rng, HostProduct? product = null, string customer = null)
    {
        var h = Hosting;
        var open = HostingCatalog.Products.Where(d => h.Count(h.Customers, d.Product) > 0 && !d.NoServers).Select(d => d.Product).ToList();
        var prod = product ?? (open.Count == 0 ? HostProduct.Vps : open[rng.Next(open.Count)]);
        h.Reviews.Insert(0, new HostReview
        {
            Day = day, Stars = Math.Clamp(stars, 1, 5), Topic = topic, Product = prod, Customer = customer ?? Org.Company(rng),
            Variant = rng.Next(HostingCatalog.ReviewVariants), Months = 1 + rng.Next(Math.Max(1, (int)((day - h.StartedDay) / 30) + 1)),
        });
        if (h.Reviews.Count > HostingCatalog.MaxReviews) h.Reviews.RemoveRange(HostingCatalog.MaxReviews, h.Reviews.Count - HostingCatalog.MaxReviews);
    }

    /// <summary>The last Friday of November: Black Friday.</summary>
    public static bool IsBlackFriday(DateTime d) => d.Month == 11 && d.DayOfWeek == DayOfWeek.Friday && d.Day >= 23;

    /// <summary>
    /// Once a day after the hall: incidents for the status page, reviews on Hostkeurder, now and then an event.
    /// Own random stream, so the older parts of the hosting day draw the same numbers. Returns the satisfaction it adds.
    /// </summary>
    double HostingLifeDay(int day, HostDayTally tally)
    {
        var h = Hosting;
        var rng = new Random(day * 6151 + 3);
        double sat = 0;
        h.Reviews ??= new(); h.Incidents ??= new();
        // an outage in our own datacenter shows on the status page
        if (h.Uptime < 0.99) Incident(day + 0.3 + rng.NextDouble() * 0.4, IncidentKind.Outage, (int)Math.Round((1 - h.Uptime) * 1440), 2);

        // ---- the event running now ----
        if (h.Event != null && day >= h.Event.Until) h.Event = null;
        var date = Epoch.AddDays(day);
        if (IsBlackFriday(date) && h.TotalCustomers >= 50 && h.Event?.Kind != HostEventKind.BlackFriday)
        {
            // every year again: webshops run overtime for three days; with room in the racks and the queue under control we hold
            var held = h.TotalServers < ServerCapacity * 0.95 && h.Backlog < 20 && h.Uptime >= 0.99;
            h.Event = new HostEvent { Kind = HostEventKind.BlackFriday, Day = day, Until = day + 3, Outcome = held ? 1 : -1, Arg = date.Year.ToString() };
            h.Backlog += TicketCustomers / 250.0 * 0.6;
            if (held) { h.BlackFridays++; Incident(day + 0.95, IncidentKind.BlackFriday, 0, 0); }
            else { sat -= 2; Incident(day + 0.6, IncidentKind.BlackFriday, 90, 1); }
            Notes.Add((held ? "msg_hev_black_friday_ok" : "msg_hev_black_friday_bad", null));
        }
        else if (h.Event == null && day >= h.NextEventDay && h.TotalCustomers >= 100 && rng.NextDouble() < HostingCatalog.EventChance)
        {
            sat += StartHostEvent(day, rng, tally);
            h.NextEventDay = day + HostingCatalog.EventGap + rng.Next(20);
        }

        // ---- reviews: a few a day for a big company, now and then for a small one ----
        var expect = Math.Min(2.5, 0.12 + h.TotalCustomers / 2500.0);
        var n = (int)Math.Floor(expect + rng.NextDouble());
        var recentIncident = h.Incidents.Any(i => i.Impact >= 1 && i.Day > day - 4);
        var fill = SharedFill();
        for (var i = 0; i < n; i++)
        {
            // stars follow how happy customers are, with a spread; an incident this week drags them down
            var mean = 1 + 4 * Math.Clamp((h.Satisfaction - 25) / 70, 0, 1) - (recentIncident ? 1.2 : 0) - (h.ResponseHours > 12 ? 0.6 : 0);
            var stars = (int)Math.Round(Math.Clamp(mean + (rng.NextDouble() - 0.5) * 2.2, 1, 5));
            string topic;
            if (stars >= 4)
                topic = h.ResponseHours < 1 && rng.NextDouble() < 0.5 ? "support_fast" : rng.Next(3) switch { 0 => "speed", 1 => "price", _ => "general" };
            else if (stars <= 2)
                topic = recentIncident ? "outage" : h.ResponseHours > 8 ? "support_slow" : fill > 0.85 ? "slow" : h.PriceLevel.Values.Any(v => v == 2) && rng.Next(2) == 0 ? "price_high" : "meh";
            else topic = "meh";
            Review(day + rng.NextDouble() * 0.99, stars, topic, rng);
        }
        return sat;
    }

    /// <summary>Pick and run one event. Each one is settled by the policies the player set; returns the satisfaction change.</summary>
    double StartHostEvent(int day, Random rng, HostDayTally tally, HostEventKind? force = null)
    {
        var h = Hosting;
        var web = h.Count(h.Customers, HostProduct.Web);
        var vps = h.Count(h.Customers, HostProduct.Vps);
        var options = new List<HostEventKind>();
        if (web > 0) options.Add(HostEventKind.Viral);
        if (vps > 0) options.Add(HostEventKind.Miner);
        if (h.TotalCustomers >= 300) options.Add(HostEventKind.DnsIntern);
        if (web + vps > 0) options.Add(HostEventKind.Oops);
        if (h.Rivals.Count > 0) options.Add(HostEventKind.RivalDown);
        if (force is HostEventKind f) options = new List<HostEventKind> { f };
        if (options.Count == 0) return 0;
        var kind = options[rng.Next(options.Count)];
        var who = Org.Company(rng);
        var ev = new HostEvent { Kind = kind, Day = day, Until = day + 2, Customer = who };
        h.Event = ev;
        double sat = 0;
        switch (kind)
        {
            case HostEventKind.Viral:
            {
                // a small customer's site goes viral: 40 times the traffic for an hour
                var scale = h.Pol(HostPolicy.Peak) == 1;
                ev.Outcome = scale ? 1 : -1;
                if (scale)
                {
                    // scaling up bills the extra traffic and earns a shiny review
                    var extra = 400 + rng.Next(1200);
                    if (!Creative.UnlimitedMoney) { Money += extra; Book("inc_hosting", extra); }
                    ev.Arg = extra.ToString();
                    Review(day + 0.8, 5, "viral_ok", rng, HostProduct.Web, who);
                    Incident(day + 0.5, IncidentKind.Viral, 60, 0, who);
                    sat += 1;
                }
                else
                {
                    Review(day + 0.8, 2, "viral_bad", rng, HostProduct.Web, who);
                    Incident(day + 0.5, IncidentKind.Viral, 60, 1, who);
                    sat -= 1;
                }
                Notes.Add((scale ? "msg_hev_viral_ok" : "msg_hev_viral_bad", who));
                break;
            }
            case HostEventKind.Miner:
            {
                // a VPS customer mines crypto at 100% CPU; the neighbours on that node notice
                var abuse = h.Pol(HostPolicy.Abuse);
                ev.Outcome = abuse == 2 ? 1 : abuse == 1 ? 0 : -1;
                ev.Until = day + (abuse == 2 ? 1 : abuse == 1 ? 2 : 4);
                if (abuse == 2)
                {
                    // found within the hour: the miner leaves, nobody else noticed
                    h.Customers[HostProduct.Vps] = Math.Max(0, vps - 1); h.Churned++; tally.Churn[(int)ChurnReason.Blocked]++;
                    Incident(day + 0.4, IncidentKind.Miner, 40, 0);
                }
                else
                {
                    var hours = abuse == 1 ? 6 : 50;
                    Incident(day + 0.4, IncidentKind.Miner, hours * 60, 1);
                    h.Backlog += abuse == 1 ? 4 : 12;
                    sat -= abuse == 1 ? 1 : 4;
                    Review(day + 0.9, abuse == 1 ? 3 : 2, "miner", rng, HostProduct.Vps);
                }
                Notes.Add(("msg_hev_miner_" + abuse, null));
                break;
            }
            case HostEventKind.DnsIntern:
            {
                // an internal mistake: for a quarter of an hour 300 domains point to the wrong server
                var domains = Math.Max(12, Math.Min(300, h.Count(h.Customers, HostProduct.Domain) / 4));
                ev.Arg = domains.ToString();
                ev.Until = day + 1;
                Incident(day + 0.45, IncidentKind.Dns, 14, 1, ev.Arg);
                h.Backlog += 3;
                sat -= 1;
                Notes.Add(("msg_hev_dns", ev.Arg));
                break;
            }
            case HostEventKind.Oops:
            {
                // a customer deletes their own website and calls in a panic: with backups on we are the hero
                var backup = h.Pol(HostPolicy.Backup) == 1;
                ev.Outcome = backup ? 1 : -1;
                ev.Until = day + 1;
                if (backup) { Review(day + 0.7, 5, "oops_hero", rng, HostProduct.Web, who); sat += 1; }
                else
                {
                    Review(day + 0.7, 2, "oops_sad", rng, HostProduct.Web, who);
                    // a lesson for everyone: more backups are sold
                    h.Customers[HostProduct.Backup] = h.Count(h.Customers, HostProduct.Backup) + 3 + rng.Next(6);
                }
                Notes.Add((backup ? "msg_hev_oops_ok" : "msg_hev_oops_bad", who));
                break;
            }
            case HostEventKind.RivalDown:
            {
                // a rival hoster is down for a day: their customers look around (a short wave of sign-ups)
                var rival = h.Rivals[rng.Next(h.Rivals.Count)];
                ev.Customer = rival.Name; ev.Until = day + 7; ev.Outcome = 1;
                if (h.RivalWave == 0) { h.RivalWave = 1; h.RivalUntil = day + 7; h.RivalName = rival.Name; }
                Notes.Add(("msg_hev_rival_down", rival.Name));
                AddNews("news_host_rival_outage", rival.Name, 2);
                break;
            }
        }
        return sat;
    }

    /// <summary>Start an event of this kind today (tests and screenshots); returns it.</summary>
    public HostEvent TriggerHostEvent(HostEventKind kind, int seed = 1)
    {
        var day = (int)Math.Floor(Day);
        Hosting.Satisfaction = Math.Clamp(Hosting.Satisfaction + StartHostEvent(day, new Random(seed), new HostDayTally(), kind), 0, 100);
        return Hosting.Event;
    }

    /// <summary>Hosting phase D in an older savegame: empty review and status lists, the next event a while away.</summary>
    void MigrateHostingLife()
    {
        Hosting ??= new();
        Hosting.Reviews ??= new(); Hosting.Incidents ??= new();
        if (Hosting.NextEventDay <= 0) Hosting.NextEventDay = Math.Floor(Day) + 10;
    }
}
