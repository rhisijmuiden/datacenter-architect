using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>Who comes on a tour (sketch board 10).</summary>
public enum TourKind { School, Vip, Press, Carrier }

/// <summary>A planned or finished tour: who, when, how many, for which customer, and how well it went.</summary>
public class Tour
{
    public int Id { get; set; }
    public TourKind Kind { get; set; }
    /// <summary>Game hour the group arrives.</summary>
    public double Hour { get; set; }
    public int Size { get; set; }
    /// <summary>The customer of a VIP round.</summary>
    public int Deal { get; set; }
    /// <summary>Name argument shown in the list: a school, a newspaper, a carrier or the customer.</summary>
    public string Who { get; set; } = "";
    /// <summary>0..1: how much the group liked it (gallery onto running racks, NOC, canteen, lobby, certificates).</summary>
    public double Score { get; set; }
    /// <summary>The effect has been booked (reputation, satisfaction, a lead).</summary>
    public bool Applied { get; set; }
    public bool Done { get; set; }
    /// <summary>What it brought, as a text key with an argument.</summary>
    public string Result { get; set; } = "";
    public string ResultArg { get; set; } = "";
}

/// <summary>
/// Visitors and tours (round Z1). A viewing gallery is a corridor zone along a data hall whose walls onto the hall are
/// glass: visitors never enter the hall. The guide walks by himself: lobby, gallery, the NOC's glass front and the
/// canteen. School classes, journalists, VIP customers (to their own racks) and carriers come by; nothing to set,
/// only a switch to close the site for tours. Tours give reputation and extra sales leads.
/// </summary>
public partial class GameState
{
    public List<Tour> Tours { get; set; } = new();
    public int NextTourId { get; set; } = 1;
    /// <summary>The player closed the site for tours.</summary>
    public bool ToursOff { get; set; }
    public const double TourHours = 4.5;
    public const int MaxTours = 24;

    static readonly string[] Schools = { "De Regenboog", "Het Kompas", "Sint Jozef", "De Wereldwijzer", "Montessori Noord", "De Fontein", "Het Startpunt", "De Klimop" };
    static readonly string[] Papers = { "Het Dagblad", "Tech Weekly", "Datacenter Today", "De Regiokrant", "Bits & Bytes", "Cloud Magazine" };
    static readonly string[] CarrierNames = { "NordFiber", "Atlantic Wave", "Polder Telecom", "EuroLink", "Delta Glas", "Hanze Net" };

    /// <summary>Finished viewing galleries.</summary>
    [JsonIgnore] public IEnumerable<Room> Galleries => Rooms.Where(r => r.Type == RoomType.Gallery && r.Stage == Stage.Done && !IsPlanned(r)).OrderBy(r => r.Id);

    /// <summary>What can be seen from a gallery: rooms on the other side of its walls (data halls, NOC, MMR).</summary>
    static bool Viewable(RoomType t) => t is RoomType.DataHall or RoomType.Noc or RoomType.MeetMe;

    /// <summary>The glass edges of a gallery: every wall edge with a data hall, NOC or MMR on the other side, with that room.</summary>
    public List<(int x, int z, int dir, Room seen)> GalleryGlass(Room g)
    {
        var list = new List<(int, int, int, Room)>();
        if (g == null || g.Type != RoomType.Gallery) return list;
        foreach (var e in Boundary(g))
        {
            var (a, b) = Sides(e);
            var other = g.Contains(a.x, a.z) ? b : a;
            var r = RoomAt(other.x, other.z, g.Floor);
            if (r != null && r != g && Viewable(r.Type) && r.Stage == Stage.Done) list.Add((e.x, e.z, e.dir, r));
        }
        return list;
    }

    /// <summary>Cells inside a gallery right behind the glass, facing it (heading towards the hall), with the room seen.</summary>
    public List<(int x, int z, double face, Room seen)> GallerySpots(Room g)
    {
        var list = new List<(int, int, double, Room)>();
        foreach (var (x, z, dir, seen) in GalleryGlass(g))
        {
            var (a, b) = Sides((x, z, dir));
            var inside = g.Contains(a.x, a.z) ? a : b;
            var outside = inside == a ? b : a;
            if (ObjectAt(inside.x, inside.z, g.Floor) != null) continue;
            list.Add((inside.x, inside.z, Math.Atan2(outside.x - inside.x, outside.z - inside.z), seen));
        }
        return list;
    }

    /// <summary>A gallery that looks onto a hall with racks running: the heart of a tour.</summary>
    [JsonIgnore] public bool HasGalleryView => Galleries.Any(g => GalleryGlass(g).Any(e => e.seen.Type == RoomType.DataHall && Objects.Any(o => o.Kind == ObjKind.Rack && o.Status == ObjStatus.Live && o.Floor == e.seen.Floor && e.seen.Contains(o.X, o.Z))));

    /// <summary>What a kind of tour needs: a lobby, and a gallery (school, press), a big customer (VIP) or an MMR (carrier). Null = possible.</summary>
    public string CanTour(TourKind k)
    {
        if (ToursOff) return "tour_off";
        if (!Lobbies.Any()) return "tour_need_lobby";
        return k switch
        {
            TourKind.School or TourKind.Press when !Galleries.Any() => "tour_need_gallery",
            TourKind.Vip when BigCustomers().Count == 0 => "tour_need_customer",
            TourKind.Carrier when !Rooms.Any(r => r.Type == RoomType.MeetMe && r.Stage == Stage.Done) => "tour_need_mmr",
            _ => null,
        };
    }

    List<Deal> BigCustomers() => Deals.Where(d => d.State == DealState.Active && !d.Legacy && !d.Mirror && d.Racks >= 8 && d.RackIds.Count > 0).OrderBy(d => d.Id).ToList();

    /// <summary>
    /// How much a group likes the tour (0..1): a gallery onto running racks, the NOC behind glass, a canteen for a drink,
    /// a furnished lobby with a receptionist, certificates on the wall.
    /// </summary>
    public double TourScore(TourKind k)
    {
        var score = 0.3;
        if (HasGalleryView) score += 0.25;
        else if (Galleries.Any()) score += 0.1;
        if (Rooms.Any(r => r.Type == RoomType.Noc && HasGlassFront(r))) score += 0.1;
        if (Rooms.Any(r => r.Type == RoomType.Canteen && r.Stage == Stage.Done)) score += 0.1;
        score += LobbyPoints() / 8.0 * 0.15;
        score += Math.Min(0.1, Certs.Count(c => c.Valid) * 0.04);
        if (k == TourKind.Vip && Rooms.Any(r => r.Type == RoomType.Meeting && r.Stage == Stage.Done)) score += 0.05;
        return Math.Clamp(score, 0, 1);
    }

    /// <summary>Tours planned this week (Monday to Sunday of the current game date).</summary>
    public int ToursThisWeek()
    {
        var monday = Math.Floor(Day) - ((int)Date.DayOfWeek + 6) % 7;
        return Tours.Count(t => t.Hour >= monday * 24 && t.Hour < (monday + 7) * 24);
    }

    /// <summary>Expected tours of a kind per week.</summary>
    public double ToursPerWeek(TourKind k)
    {
        if (CanTour(k) != null) return 0;
        var marketing = Has(Exec.Marketing) ? 1 : 0;
        return k switch
        {
            TourKind.School => Math.Min(3, 1 + (Reputation >= 60 ? 0.6 : 0) + marketing * 0.5 + (HasGalleryView ? 0.4 : 0)),
            TourKind.Press => 0.25 + marketing * 0.15 + (Reputation >= 70 ? 0.15 : 0),
            TourKind.Vip => Math.Min(2, BigCustomers().Count / 6.0),
            _ => 0.25 + marketing * 0.1,
        };
    }

    /// <summary>Every Monday the marketing side books the week's tours, weekdays between 10:00 and 15:00 (own random stream).</summary>
    void PlanTours(int day)
    {
        if (Epoch.AddDays(day).DayOfWeek != DayOfWeek.Monday) return;
        var rng = GrowthRng(day, 13);
        var slots = new List<double>();
        foreach (var k in Enum.GetValues<TourKind>())
        {
            var per = ToursPerWeek(k);
            var n = (int)per + (rng.NextDouble() < per - (int)per ? 1 : 0);
            for (var i = 0; i < n; i++)
            {
                // Tuesday to Friday (a school never on Friday afternoon), a free slot
                double hour = 0;
                for (var tries = 0; tries < 8; tries++)
                {
                    var d = day + 1 + rng.Next(k == TourKind.School ? 3 : 4);
                    var h = k switch { TourKind.School => rng.Next(2) == 0 ? 10 : 13, TourKind.Press => 14, TourKind.Vip => 11, _ => 15 };
                    var at = d * 24 + h;
                    if (slots.Any(s => Math.Abs(s - at) < 2.5)) continue;
                    hour = at; break;
                }
                if (hour <= 0) continue;
                slots.Add(hour);
                var t = new Tour { Id = NextTourId++, Kind = k, Hour = hour };
                switch (k)
                {
                    case TourKind.School: t.Size = 10 + rng.Next(5); t.Who = Schools[rng.Next(Schools.Length)]; break;
                    case TourKind.Press: t.Size = 2; t.Who = Papers[rng.Next(Papers.Length)]; break;
                    case TourKind.Carrier: t.Size = 2; t.Who = CarrierNames[rng.Next(CarrierNames.Length)]; break;
                    default:
                        var big = BigCustomers();
                        var deal = big[rng.Next(big.Count)];
                        t.Size = 3; t.Deal = deal.Id; t.Who = deal.NameKey != null ? "@" + deal.NameKey + "|" + deal.Name : deal.Name;
                        break;
                }
                Tours.Add(t);
            }
        }
        Tours.Sort((a, b) => a.Hour.CompareTo(b.Hour));
        while (Tours.Count > MaxTours && Tours[0].Done) Tours.RemoveAt(0);
    }

    /// <summary>Tours that start (the effect is booked when the group arrives) and end; runs with the clock.</summary>
    void ToursTick()
    {
        foreach (var t in Tours)
        {
            if (!t.Applied && Hours >= t.Hour) ApplyTour(t);
            if (!t.Done && Hours >= t.Hour + TourHours) t.Done = true;
        }
    }

    /// <summary>
    /// What a tour brings: a school class a little reputation, a journalist more and a news item, a VIP customer
    /// satisfaction and sometimes a bigger order, a carrier a sales lead. All scaled by <see cref="TourScore"/>.
    /// A tour whose need has gone (gallery demolished, customer left) is called off.
    /// </summary>
    void ApplyTour(Tour t)
    {
        t.Applied = true;
        if (CanTour(t.Kind) is { } why && why != "tour_need_customer" || t.Kind == TourKind.Vip && Deals.FirstOrDefault(d => d.Id == t.Deal && d.State == DealState.Active) == null)
        {
            t.Done = true; t.Result = "tour_cancelled"; return;
        }
        t.Score = TourScore(t.Kind);
        // deterministic per tour: no draws from the shared random streams
        var roll = (t.Id * 2654435761u % 1000) / 1000.0;
        switch (t.Kind)
        {
            case TourKind.School:
            {
                var rep = 0.15 + 0.35 * t.Score;
                Reputation = Math.Min(100, Reputation + rep);
                t.Result = "tour_res_rep"; t.ResultArg = rep.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                break;
            }
            case TourKind.Press:
            {
                var rep = 0.4 + 1.2 * t.Score;
                Reputation = Math.Min(100, Reputation + rep);
                AddNews(t.Score >= 0.6 ? "news_press_tour_good" : "news_press_tour", $"{t.Who}¦{Head.Options.Company}", 1);
                t.Result = "tour_res_rep"; t.ResultArg = rep.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                break;
            }
            case TourKind.Vip:
            {
                var d = Deals.First(x => x.Id == t.Deal);
                var sat = 2 + 6 * t.Score;
                d.Satisfaction = Math.Min(100, d.Satisfaction + sat);
                if (roll < t.Score * 0.5 && Deals.Count(x => x.State == DealState.Lead) < Org.MaxLeads)
                {
                    var lead = MakeLead((int)Day, new Random(t.Id * 7919 + 17), d.Type);
                    Deals.Add(lead);
                    t.Result = "tour_res_lead"; t.ResultArg = Org.Customers[d.Type].Key;
                }
                else { t.Result = "tour_res_sat"; t.ResultArg = sat.ToString("0", System.Globalization.CultureInfo.InvariantCulture); }
                break;
            }
            default:
            {
                Reputation = Math.Min(100, Reputation + 0.2);
                if (roll < 0.2 + t.Score * 0.5 && Deals.Count(x => x.State == DealState.Lead) < Org.MaxLeads)
                {
                    Deals.Add(MakeLead((int)Day, new Random(t.Id * 7919 + 29), CustomerType.Cloud));
                    t.Result = "tour_res_lead"; t.ResultArg = Org.Customers[CustomerType.Cloud].Key;
                }
                else { t.Result = "tour_res_rep"; t.ResultArg = "0.2"; }
                break;
            }
        }
        var lobby = Lobbies.FirstOrDefault();
        var key = "msg_tour_" + t.Kind.ToString().ToLowerInvariant();
        if (lobby != null) Note(key, t.Who, NotePlace.Of(lobby)); else Notes.Add((key, t.Who));
        Log("ev_tour", "tour_kind_" + t.Kind.ToString().ToLowerInvariant());
        Touch(false);
    }

    public void SetToursOff(bool off) { ToursOff = off; Touch(false); }
}
